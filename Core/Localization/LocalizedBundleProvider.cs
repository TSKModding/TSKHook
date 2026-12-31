using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Spine.Unity;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace TSKHook.Core.Localization;

public static class LocalizedBundleProvider
{
    private const int HeaderScanLimit = 128;
    private const int MaxDynamicCacheEntries = 256;

    // Static UI / Spine / CustomFont caches (pinned with DontUnloadUnusedAsset)
    private static readonly Dictionary<string, Sprite> _spriteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Texture2D> _textureCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, SkeletonDataAsset> _spineSkeletonCache = new(StringComparer.OrdinalIgnoreCase);

    // Dynamic Addressables caches (bounded FIFO/LRU, GC-reclaimable once no UI references them)
    private static readonly Dictionary<string, Sprite> _dynamicSpriteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> _dynamicSpriteOrder = new();
    private static readonly Dictionary<string, Texture2D> _dynamicTextureCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> _dynamicTextureOrder = new();

    private static readonly HashSet<string> _missingBundles = new(StringComparer.OrdinalIgnoreCase);

    // Tracks pointers of Sprite/Texture/SkeletonDataAsset instances loaded by us to prevent self-replacement loops
    private static readonly HashSet<IntPtr> _localizedSpritePointers = new();
    private static readonly HashSet<IntPtr> _localizedTexturePointers = new();
    private static readonly HashSet<IntPtr> _localizedSkeletonPointers = new();

    // Auto-detected flag: if Official's Unity refuses newer UnityFS patch headers directly, patch in-memory
    private static bool _requiresHeaderVersionPatch;

    public static bool IsLocalizedSprite(Sprite sprite)
    {
        return sprite != null && _localizedSpritePointers.Contains(sprite.Pointer);
    }

    public static bool IsLocalizedTexture(Texture texture)
    {
        return texture != null && _localizedTexturePointers.Contains(texture.Pointer);
    }

    public static bool IsLocalizedSkeletonData(SkeletonDataAsset skeletonData)
    {
        return skeletonData != null && _localizedSkeletonPointers.Contains(skeletonData.Pointer);
    }

    public static bool HasBundleOnDisk(LocalizedAssetEntry entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.BundleFileName)) return false;
        if (_missingBundles.Contains(entry.BundleFileName)) return false;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return false;
        }
        return true;
    }

    public static void ClearCaches()
    {
        _missingBundles.Clear();
        _spriteCache.Clear();
        _textureCache.Clear();
        _spineSkeletonCache.Clear();
        ClearDynamicCaches();
        _localizedSpritePointers.Clear();
        _localizedTexturePointers.Clear();
        _localizedSkeletonPointers.Clear();
    }

    public static void ClearDynamicCaches()
    {
        _dynamicSpriteCache.Clear();
        _dynamicSpriteOrder.Clear();
        _dynamicTextureCache.Clear();
        _dynamicTextureOrder.Clear();
    }

    public static string ResolveBundleDiskPath(string bundleFileName)
    {
        if (string.IsNullOrEmpty(bundleFileName)) return null;

        string dir = LocalizationIndex.BundlesDir;
        if (!Directory.Exists(dir)) return null;

        string direct = Path.Combine(dir, bundleFileName);
        if (File.Exists(direct)) return direct;

        // Also accept .unity3d extension (used by assetbundles_erolabs dumps)
        if (bundleFileName.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
        {
            string unity3d = Path.Combine(dir, bundleFileName.Substring(0, bundleFileName.Length - 7) + ".unity3d");
            if (File.Exists(unity3d)) return unity3d;
        }
        else if (bundleFileName.EndsWith(".unity3d", StringComparison.OrdinalIgnoreCase))
        {
            string bundle = Path.Combine(dir, bundleFileName.Substring(0, bundleFileName.Length - 8) + ".bundle");
            if (File.Exists(bundle)) return bundle;
        }

        return null;
    }

    public static Sprite GetSprite(string spriteName, Sprite originalSprite, bool preferAdult)
    {
        if (originalSprite == null || string.IsNullOrEmpty(spriteName))
            return null;

        // 1. Check pinned static UI sprites first
        if (LocalizationIndex.TryGetStaticSprites(spriteName, out var staticCandidates))
        {
            Sprite result = SelectBestSpriteCandidate(staticCandidates, originalSprite, preferAdult, isDynamic: false);
            if (result != null) return result;
        }

        // 2. Check dynamic Addressables sprites (Banner, Shop, Gacha, LoginBonus, Recommend, etc.)
        if (LocalizationIndex.TryGetDynamicSpritesByName(spriteName, out var dynamicCandidates))
        {
            return SelectBestSpriteCandidate(dynamicCandidates, originalSprite, preferAdult, isDynamic: true);
        }

        return null;
    }

    public static Texture2D GetTexture(string textureName, Texture originalTexture, bool preferAdult)
    {
        if (originalTexture == null || string.IsNullOrEmpty(textureName))
            return null;

        if (LocalizationIndex.TryGetStaticSprites(textureName, out var staticCandidates))
        {
            Texture2D result = SelectBestTextureCandidate(staticCandidates, originalTexture, preferAdult, isDynamic: false);
            if (result != null) return result;
        }

        if (LocalizationIndex.TryGetDynamicSpritesByName(textureName, out var dynamicCandidates))
        {
            return SelectBestTextureCandidate(dynamicCandidates, originalTexture, preferAdult, isDynamic: true);
        }

        return null;
    }

    public static Sprite GetStaticSprite(string spriteName, Sprite originalSprite)
    {
        if (originalSprite == null || !LocalizationIndex.TryGetStaticSprites(spriteName, out var candidates))
            return null;

        return SelectBestSpriteCandidate(candidates, originalSprite, preferAdult: false, isDynamic: false);
    }

    private static Sprite SelectBestSpriteCandidate(
        List<LocalizedAssetEntry> candidates,
        Sprite originalSprite,
        bool preferAdult,
        bool isDynamic)
    {
        if (candidates.Count == 1)
        {
            return isDynamic ? LoadDynamicSprite(candidates[0]) : LoadSprite(candidates[0]);
        }

        // Disambiguate duplicate filenames (e.g. Banner/L vs Banner/S, /adult/ vs general, Sprites/Quest vs Sprites/UI/Quest)
        // by matching dimensions and adult preference.
        Rect origRect = originalSprite.rect;
        Sprite bestMatch = null;
        int bestScore = -1;

        for (int i = 0; i < candidates.Count; i++)
        {
            var entry = candidates[i];
            if (!HasBundleOnDisk(entry)) continue;

            Sprite candidateSprite = isDynamic ? LoadDynamicSprite(entry) : LoadSprite(entry);
            if (candidateSprite == null) continue;

            int score = 0;
            Rect candRect = candidateSprite.rect;
            if (Mathf.Approximately(candRect.width, origRect.width) &&
                Mathf.Approximately(candRect.height, origRect.height))
            {
                score += 4;
            }

            bool entryIsAdult = entry.LocalizedAssetPath.IndexOf("/adult/", StringComparison.OrdinalIgnoreCase) >= 0;
            if (entryIsAdult == preferAdult)
            {
                score += 2;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestMatch = candidateSprite;
                if (score == 6) return bestMatch;
            }
        }

        return bestMatch;
    }

    private static Texture2D SelectBestTextureCandidate(
        List<LocalizedAssetEntry> candidates,
        Texture originalTexture,
        bool preferAdult,
        bool isDynamic)
    {
        if (candidates.Count == 1)
        {
            return isDynamic ? LoadDynamicTexture(candidates[0]) : LoadTexture(candidates[0]);
        }

        int origW = originalTexture.width;
        int origH = originalTexture.height;
        Texture2D bestMatch = null;
        int bestScore = -1;

        for (int i = 0; i < candidates.Count; i++)
        {
            var entry = candidates[i];
            if (!HasBundleOnDisk(entry)) continue;

            Texture2D candidateTex = isDynamic ? LoadDynamicTexture(entry) : LoadTexture(entry);
            if (candidateTex == null) continue;

            int score = 0;
            if (candidateTex.width == origW && candidateTex.height == origH)
            {
                score += 4;
            }

            bool entryIsAdult = entry.LocalizedAssetPath.IndexOf("/adult/", StringComparison.OrdinalIgnoreCase) >= 0;
            if (entryIsAdult == preferAdult)
            {
                score += 2;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestMatch = candidateTex;
                if (score == 6) return bestMatch;
            }
        }

        return bestMatch;
    }

    public static Sprite LoadSprite(LocalizedAssetEntry entry)
    {
        if (entry == null) return null;

        if (_spriteCache.TryGetValue(entry.LocalizedAssetPath, out var cached))
        {
            if (cached != null) return cached;
            _spriteCache.Remove(entry.LocalizedAssetPath);
        }

        if (_missingBundles.Contains(entry.BundleFileName))
            return null;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        AssetBundle bundle = LoadAssetBundleSafe(diskPath);
        if (bundle == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        try
        {
            Sprite sprite = ExtractSprite(bundle, entry.LocalizedAssetPath, entry.AssetName);
            if (sprite != null)
            {
                ProtectFromGC(sprite);
                _spriteCache[entry.LocalizedAssetPath] = sprite;
                _localizedSpritePointers.Add(sprite.Pointer);
                Plugin.Global.Log?.LogInfo($"[Localization] Loaded Sprite '{entry.AssetName}' ({entry.BundleFileName})");
                return sprite;
            }

            Plugin.Global.Log?.LogWarning(
                $"[Localization] Sprite '{entry.LocalizedAssetPath}' not found inside bundle '{entry.BundleFileName}'.");
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError(
                $"[Localization] Failed loading Sprite '{entry.LocalizedAssetPath}' from '{entry.BundleFileName}': {ex.Message}");
            return null;
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    public static Texture2D LoadTexture(LocalizedAssetEntry entry)
    {
        if (entry == null) return null;

        if (_textureCache.TryGetValue(entry.LocalizedAssetPath, out var cached))
        {
            if (cached != null) return cached;
            _textureCache.Remove(entry.LocalizedAssetPath);
        }

        // If the Sprite was already loaded, reuse its backing texture
        if (_spriteCache.TryGetValue(entry.LocalizedAssetPath, out var cachedSprite) &&
            cachedSprite != null && cachedSprite.texture != null)
        {
            _textureCache[entry.LocalizedAssetPath] = cachedSprite.texture;
            return cachedSprite.texture;
        }

        if (_missingBundles.Contains(entry.BundleFileName))
            return null;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        AssetBundle bundle = LoadAssetBundleSafe(diskPath);
        if (bundle == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        try
        {
            Texture2D tex = ExtractTexture(bundle, entry.LocalizedAssetPath, entry.AssetName);
            if (tex != null)
            {
                tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _textureCache[entry.LocalizedAssetPath] = tex;
                _localizedTexturePointers.Add(tex.Pointer);
                Plugin.Global.Log?.LogInfo($"[Localization] Loaded Texture2D '{entry.AssetName}' ({entry.BundleFileName})");
                return tex;
            }

            Plugin.Global.Log?.LogWarning(
                $"[Localization] Texture2D '{entry.LocalizedAssetPath}' not found inside bundle '{entry.BundleFileName}'.");
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError(
                $"[Localization] Failed loading Texture2D '{entry.LocalizedAssetPath}' from '{entry.BundleFileName}': {ex.Message}");
            return null;
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    /// <summary>
    /// Loads a self-contained Erolabs Spine SkeletonDataAsset (matching .skel, .atlas, materials, and Texture2D)
    /// so repacked localized Spine UVs match the localized atlas texture exactly.
    /// </summary>
    public static SkeletonDataAsset LoadSpineSkeletonData(LocalizedAssetEntry entry, SkeletonDataAsset originalSkeletonData)
    {
        if (entry == null) return null;

        if (_spineSkeletonCache.TryGetValue(entry.LocalizedAssetPath, out var cached))
        {
            if (cached != null) return cached;
            _spineSkeletonCache.Remove(entry.LocalizedAssetPath);
        }

        if (_missingBundles.Contains(entry.BundleFileName))
            return null;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        AssetBundle bundle = LoadAssetBundleSafe(diskPath);
        if (bundle == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        try
        {
            var rawSkel = BundleAssets.Load(bundle, entry.LocalizedAssetPath, Il2CppType.Of<SkeletonDataAsset>());
            var skelData = rawSkel != null ? rawSkel.TryCast<SkeletonDataAsset>() : null;
            if (skelData == null)
            {
                _missingBundles.Add(entry.BundleFileName);
                Plugin.Global.Log?.LogWarning(
                    $"[Localization] SkeletonDataAsset '{entry.LocalizedAssetPath}' not found inside '{entry.BundleFileName}'.");
                return null;
            }

            // Build lookup of Official's shaders by shader name from the original SkeletonDataAsset
            // so blend-mode shaders (e.g. Spine/SkeletonGraphic, Screen, Multiply) bind cleanly to Official's shaders.
            var origShadersByName = new Dictionary<string, Shader>(StringComparer.OrdinalIgnoreCase);
            CollectShaders(originalSkeletonData, origShadersByName);

            // Protect SkeletonDataAsset and all embedded sub-assets from Unity GC before unloading bundle header
            skelData.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (skelData.skeletonJSON != null)
            {
                skelData.skeletonJSON.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }

            if (skelData.atlasAssets != null)
            {
                for (int i = 0; i < skelData.atlasAssets.Length; i++)
                {
                    var atlasAsset = skelData.atlasAssets[i];
                    if (atlasAsset == null) continue;
                    atlasAsset.hideFlags = HideFlags.DontUnloadUnusedAsset;

                    var spineAtlas = atlasAsset.TryCast<SpineAtlasAsset>();
                    if (spineAtlas != null)
                    {
                        if (spineAtlas.atlasFile != null)
                        {
                            spineAtlas.atlasFile.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        }

                        if (spineAtlas.materials != null)
                        {
                            for (int m = 0; m < spineAtlas.materials.Length; m++)
                            {
                                ProtectAndRebindMaterial(spineAtlas.materials[m], origShadersByName);
                            }
                        }

                        spineAtlas.GetAtlas(false);
                    }
                    else if (atlasAsset.PrimaryMaterial != null)
                    {
                        ProtectAndRebindMaterial(atlasAsset.PrimaryMaterial, origShadersByName);
                    }
                }
            }

            // Eagerly parse .skel + .atlas while bundle is still mounted
            skelData.GetSkeletonData(false);

            _spineSkeletonCache[entry.LocalizedAssetPath] = skelData;
            _localizedSkeletonPointers.Add(skelData.Pointer);
            Plugin.Global.Log?.LogInfo($"[Localization] Loaded Spine SkeletonData '{entry.AssetName}' ({entry.BundleFileName})");
            return skelData;
        }
        catch (Exception ex)
        {
            _missingBundles.Add(entry.BundleFileName);
            Plugin.Global.Log?.LogError(
                $"[Localization] Failed loading Spine SkeletonData from '{entry.BundleFileName}': {ex.Message}");
            return null;
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    private static void CollectShaders(SkeletonDataAsset skelData, Dictionary<string, Shader> shaderMap)
    {
        if (skelData == null || skelData.atlasAssets == null) return;

        for (int i = 0; i < skelData.atlasAssets.Length; i++)
        {
            var atlasAsset = skelData.atlasAssets[i];
            if (atlasAsset == null) continue;

            var spineAtlas = atlasAsset.TryCast<SpineAtlasAsset>();
            if (spineAtlas != null && spineAtlas.materials != null)
            {
                for (int m = 0; m < spineAtlas.materials.Length; m++)
                {
                    var mat = spineAtlas.materials[m];
                    if (mat != null && mat.shader != null && !string.IsNullOrEmpty(mat.shader.name))
                    {
                        shaderMap[mat.shader.name] = mat.shader;
                    }
                }
            }
            else if (atlasAsset.PrimaryMaterial != null && atlasAsset.PrimaryMaterial.shader != null &&
                     !string.IsNullOrEmpty(atlasAsset.PrimaryMaterial.shader.name))
            {
                shaderMap[atlasAsset.PrimaryMaterial.shader.name] = atlasAsset.PrimaryMaterial.shader;
            }
        }
    }

    private static void ProtectAndRebindMaterial(Material mat, Dictionary<string, Shader> origShadersByName)
    {
        if (mat == null) return;

        mat.hideFlags = HideFlags.DontUnloadUnusedAsset;
        if (mat.mainTexture != null)
        {
            mat.mainTexture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        if (mat.shader != null && !string.IsNullOrEmpty(mat.shader.name))
        {
            if (origShadersByName.TryGetValue(mat.shader.name, out var origShader) && origShader != null)
            {
                mat.shader = origShader;
            }
            else
            {
                var found = Shader.Find(mat.shader.name);
                if (found != null)
                {
                    mat.shader = found;
                }
            }
        }
    }

    /// <summary>
    /// Loads a dynamic Addressables Sprite (Banner, Shop, Gacha, LoginBonus, etc.) into a bounded cache
    /// without DontUnloadUnusedAsset so Unity can reclaim memory across scene transitions.
    /// </summary>
    public static Sprite LoadDynamicSprite(LocalizedAssetEntry entry)
    {
        if (entry == null) return null;

        if (_dynamicSpriteCache.TryGetValue(entry.LocalizedAssetPath, out var cached))
        {
            if (cached != null) return cached;
            _dynamicSpriteCache.Remove(entry.LocalizedAssetPath);
        }

        // Reuse if already loaded via static sprite cache
        if (_spriteCache.TryGetValue(entry.LocalizedAssetPath, out var staticCached) && staticCached != null)
        {
            return staticCached;
        }

        if (_missingBundles.Contains(entry.BundleFileName))
            return null;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        AssetBundle bundle = LoadAssetBundleSafe(diskPath);
        if (bundle == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        try
        {
            Sprite sprite = ExtractSprite(bundle, entry.LocalizedAssetPath, entry.AssetName);
            if (sprite != null)
            {
                CacheDynamicSprite(entry.LocalizedAssetPath, sprite);
                _localizedSpritePointers.Add(sprite.Pointer);
                Plugin.Global.Log?.LogInfo($"[Localization] Loaded Dynamic Sprite '{entry.AssetName}' ({entry.BundleFileName})");
                return sprite;
            }

            Plugin.Global.Log?.LogWarning(
                $"[Localization] Dynamic Sprite '{entry.LocalizedAssetPath}' not found inside bundle '{entry.BundleFileName}'.");
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError(
                $"[Localization] Failed loading Dynamic Sprite '{entry.LocalizedAssetPath}' from '{entry.BundleFileName}': {ex.Message}");
            return null;
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    /// <summary>
    /// Loads a dynamic Addressables Texture2D into a bounded cache.
    /// </summary>
    public static Texture2D LoadDynamicTexture(LocalizedAssetEntry entry)
    {
        if (entry == null) return null;

        if (_dynamicTextureCache.TryGetValue(entry.LocalizedAssetPath, out var cached))
        {
            if (cached != null) return cached;
            _dynamicTextureCache.Remove(entry.LocalizedAssetPath);
        }

        // Reuse backing texture if dynamic or static Sprite is already cached
        if (_dynamicSpriteCache.TryGetValue(entry.LocalizedAssetPath, out var dynSprite) &&
            dynSprite != null && dynSprite.texture != null)
        {
            CacheDynamicTexture(entry.LocalizedAssetPath, dynSprite.texture);
            return dynSprite.texture;
        }

        if (_spriteCache.TryGetValue(entry.LocalizedAssetPath, out var staticSprite) &&
            staticSprite != null && staticSprite.texture != null)
        {
            return staticSprite.texture;
        }

        if (_missingBundles.Contains(entry.BundleFileName))
            return null;

        string diskPath = ResolveBundleDiskPath(entry.BundleFileName);
        if (diskPath == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        AssetBundle bundle = LoadAssetBundleSafe(diskPath);
        if (bundle == null)
        {
            _missingBundles.Add(entry.BundleFileName);
            return null;
        }

        try
        {
            Texture2D tex = ExtractTexture(bundle, entry.LocalizedAssetPath, entry.AssetName);
            if (tex != null)
            {
                CacheDynamicTexture(entry.LocalizedAssetPath, tex);
                _localizedTexturePointers.Add(tex.Pointer);
                Plugin.Global.Log?.LogInfo($"[Localization] Loaded Dynamic Texture2D '{entry.AssetName}' ({entry.BundleFileName})");
                return tex;
            }

            Plugin.Global.Log?.LogWarning(
                $"[Localization] Dynamic Texture2D '{entry.LocalizedAssetPath}' not found inside bundle '{entry.BundleFileName}'.");
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError(
                $"[Localization] Failed loading Dynamic Texture2D '{entry.LocalizedAssetPath}' from '{entry.BundleFileName}': {ex.Message}");
            return null;
        }
        finally
        {
            bundle.Unload(false);
        }
    }

    private static void CacheDynamicSprite(string key, Sprite sprite)
    {
        if (!_dynamicSpriteCache.ContainsKey(key))
        {
            _dynamicSpriteOrder.Enqueue(key);
        }
        _dynamicSpriteCache[key] = sprite;

        while (_dynamicSpriteCache.Count > MaxDynamicCacheEntries && _dynamicSpriteOrder.Count > 0)
        {
            string oldest = _dynamicSpriteOrder.Dequeue();
            if (_dynamicSpriteCache.TryGetValue(oldest, out var oldSprite))
            {
                if (oldSprite != null) _localizedSpritePointers.Remove(oldSprite.Pointer);
                _dynamicSpriteCache.Remove(oldest);
            }
        }
    }

    private static void CacheDynamicTexture(string key, Texture2D texture)
    {
        if (!_dynamicTextureCache.ContainsKey(key))
        {
            _dynamicTextureOrder.Enqueue(key);
        }
        _dynamicTextureCache[key] = texture;

        while (_dynamicTextureCache.Count > MaxDynamicCacheEntries && _dynamicTextureOrder.Count > 0)
        {
            string oldest = _dynamicTextureOrder.Dequeue();
            if (_dynamicTextureCache.TryGetValue(oldest, out var oldTex))
            {
                if (oldTex != null) _localizedTexturePointers.Remove(oldTex.Pointer);
                _dynamicTextureCache.Remove(oldest);
            }
        }
    }

    private static Sprite ExtractSprite(AssetBundle bundle, string assetPath, string assetName)
    {
        var spriteType = Il2CppType.Of<Sprite>();

        var raw = BundleAssets.Load(bundle, assetPath, spriteType);
        if (raw != null)
        {
            var sprite = raw.TryCast<Sprite>();
            if (sprite != null) return sprite;
        }

        // Case-insensitive / basename fallback across all sprites in bundle
        var all = BundleAssets.LoadAll(bundle, spriteType);
        if (all != null && all.Length > 0)
        {
            Sprite fallback = null;
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i]?.TryCast<Sprite>();
                if (s == null) continue;
                fallback ??= s;
                if (string.Equals(s.name, assetName, StringComparison.OrdinalIgnoreCase))
                    return s;
            }
            if (all.Length == 1) return fallback;
        }

        return null;
    }

    private static Texture2D ExtractTexture(AssetBundle bundle, string assetPath, string assetName)
    {
        var texType = Il2CppType.Of<Texture2D>();

        var raw = BundleAssets.Load(bundle, assetPath, texType);
        if (raw != null)
        {
            var tex = raw.TryCast<Texture2D>();
            if (tex != null) return tex;
        }

        var all = BundleAssets.LoadAll(bundle, texType);
        if (all != null && all.Length > 0)
        {
            Texture2D fallback = null;
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i]?.TryCast<Texture2D>();
                if (t == null) continue;
                fallback ??= t;
                if (string.Equals(t.name, assetName, StringComparison.OrdinalIgnoreCase))
                    return t;
            }
            if (all.Length == 1) return fallback;
        }

        return null;
    }

    private static void ProtectFromGC(Sprite sprite)
    {
        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        if (sprite.texture != null)
        {
            sprite.texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }
    }

    private static AssetBundle LoadAssetBundleSafe(string diskPath)
    {
        if (!_requiresHeaderVersionPatch)
        {
            var direct = AssetBundle.LoadFromFile(diskPath);
            if (direct != null) return direct;
        }

        // Fallback: patch UnityFS header version string (e.g. "2021.3.45f2" -> Application.unityVersion)
        // in memory when loading a slightly newer 2021.3.x bundle on an older 2021.3.x runtime.
        try
        {
            byte[] rawBytes = File.ReadAllBytes(diskPath);
            if (TryPatchUnityFsVersionHeader(rawBytes, Application.unityVersion))
            {
                Il2CppStructArray<byte> il2CppBytes = rawBytes;
                var patched = AssetBundle.LoadFromMemory(il2CppBytes);
                if (patched != null)
                {
                    if (!_requiresHeaderVersionPatch)
                    {
                        _requiresHeaderVersionPatch = true;
                        Plugin.Global.Log?.LogInfo(
                            $"[Localization] Enabled in-memory UnityFS version header patch (-> {Application.unityVersion}).");
                    }
                    return patched;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogWarning($"[Localization] Fallback bundle load failed for '{diskPath}': {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// UnityFS header layout: "UnityFS\0" + uint32 format + null-terminated playerVersion (e.g. "5.x.x\0")
    /// + null-terminated engineVersion (e.g. "2021.3.45f2\0").
    /// Overwrites engineVersion in-place only when the replacement fits within the existing null-terminated slot.
    /// </summary>
    private static bool TryPatchUnityFsVersionHeader(byte[] data, string targetVersion)
    {
        if (data == null || data.Length < 32 || string.IsNullOrEmpty(targetVersion))
            return false;

        // Verify "UnityFS\0" magic
        if (data[0] != (byte)'U' || data[1] != (byte)'n' || data[2] != (byte)'i' ||
            data[3] != (byte)'t' || data[4] != (byte)'y' || data[5] != (byte)'F' ||
            data[6] != (byte)'S' || data[7] != 0)
        {
            return false;
        }

        int scanMax = Math.Min(data.Length, HeaderScanLimit);

        // Skip uint32 format (bytes 8..11), then find end of playerVersion string
        int pos = 12;
        while (pos < scanMax && data[pos] != 0) pos++;
        if (pos >= scanMax) return false;

        int engineVerStart = pos + 1;
        int engineVerEnd = engineVerStart;
        while (engineVerEnd < scanMax && data[engineVerEnd] != 0) engineVerEnd++;
        if (engineVerEnd >= scanMax) return false;

        int existingLen = engineVerEnd - engineVerStart;
        byte[] targetBytes = Encoding.ASCII.GetBytes(targetVersion);

        // In-place patch requires identical length so all downstream UnityFS offsets remain valid
        if (targetBytes.Length != existingLen)
            return false;

        Buffer.BlockCopy(targetBytes, 0, data, engineVerStart, targetBytes.Length);
        return true;
    }
}
