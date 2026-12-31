using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TSKHook.Core.Localization;

public sealed class LocalizedAssetEntry
{
    public string LocalizedAssetPath { get; }
    public string OfficialRelativePath { get; }
    public string BundleFileName { get; }
    public string AssetName { get; }

    public LocalizedAssetEntry(string localizedAssetPath, string officialRelativePath, string bundleFileName)
    {
        LocalizedAssetPath = localizedAssetPath;
        OfficialRelativePath = officialRelativePath;
        BundleFileName = bundleFileName;
        AssetName = Path.GetFileNameWithoutExtension(localizedAssetPath);
    }
}

public static class LocalizationIndex
{
    public const string DefaultLocale = "zh-TW";

    public static string RootDir => Path.Combine(Paths.PluginPath, "Localization");
    public static string ManifestPath => Path.Combine(RootDir, "manifest.json");
    public static string BundlesDir => Path.Combine(RootDir, "bundles");

    public static bool IsLoaded { get; private set; }

    // Official Addressables path (e.g. "Assets/AssetBundles/Sprites/Banner/L/m_event_0001.png") -> entry
    private static Dictionary<string, LocalizedAssetEntry> _dynamicByPath = new(StringComparer.OrdinalIgnoreCase);

    // Dynamic Addressables PNG filename without extension -> candidate entries (disambiguated by size & adult rating)
    private static Dictionary<string, List<LocalizedAssetEntry>> _dynamicSpritesByName = new(StringComparer.OrdinalIgnoreCase);

    // Static UI sprite filename without extension (e.g. "btn_home") -> candidate entries
    private static Dictionary<string, List<LocalizedAssetEntry>> _staticSpritesByName = new(StringComparer.OrdinalIgnoreCase);

    // Spine skeleton/base name (e.g. "btn_chara_SkeletonData" or "btn_chara") -> entry
    private static Dictionary<string, LocalizedAssetEntry> _spineByName = new(StringComparer.OrdinalIgnoreCase);

    // Custom bitmap font texture name (e.g. "rank_l", "rank_silver_s") -> entry
    private static Dictionary<string, LocalizedAssetEntry> _customFontsByName = new(StringComparer.OrdinalIgnoreCase);

    public static int DynamicCount => _dynamicByPath.Count;
    public static int StaticSpriteKeyCount => _staticSpritesByName.Count;
    public static int SpineCount => _spineByName.Count;
    public static int CustomFontCount => _customFontsByName.Count;

    public static void Load(string locale = DefaultLocale)
    {
        if (!TSKConfig.TranslationEnabled) return;

        var dynamicByPath = new Dictionary<string, LocalizedAssetEntry>(StringComparer.OrdinalIgnoreCase);
        var dynamicSpritesByName = new Dictionary<string, List<LocalizedAssetEntry>>(StringComparer.OrdinalIgnoreCase);
        var staticSpritesByName = new Dictionary<string, List<LocalizedAssetEntry>>(StringComparer.OrdinalIgnoreCase);
        var spineByName = new Dictionary<string, LocalizedAssetEntry>(StringComparer.OrdinalIgnoreCase);
        var customFontsByName = new Dictionary<string, LocalizedAssetEntry>(StringComparer.OrdinalIgnoreCase);

        if (!File.Exists(ManifestPath))
        {
            Plugin.Global.Log?.LogInfo($"[Localization] Manifest not found at '{ManifestPath}'; UI texture replacement inactive.");
            ApplyTables(dynamicByPath, dynamicSpritesByName, staticSpritesByName, spineByName, customFontsByName, loaded: false);
            return;
        }

        try
        {
            string json = File.ReadAllText(ManifestPath);
            var rawMap = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (rawMap == null || rawMap.Count == 0)
            {
                Plugin.Global.Log?.LogWarning($"[Localization] Manifest '{ManifestPath}' is empty.");
                ApplyTables(dynamicByPath, dynamicSpritesByName, staticSpritesByName, spineByName, customFontsByName, loaded: false);
                return;
            }

            string localePrefix = $"Assets/Localized/{locale}/";

            foreach (var kvp in rawMap)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || string.IsNullOrWhiteSpace(kvp.Value))
                    continue;

                string normalizedKey = kvp.Key.Replace('\\', '/');
                if (!normalizedKey.StartsWith(localePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string relativeAfterLocale = normalizedKey.Substring(localePrefix.Length);
                string officialPath = "Assets/" + relativeAfterLocale;
                string bundleFile = kvp.Value.Trim();

                var entry = new LocalizedAssetEntry(normalizedKey, officialPath, bundleFile);

                // 1. Spine skeleton assets (*_SkeletonData.asset)
                if (normalizedKey.EndsWith("_SkeletonData.asset", StringComparison.OrdinalIgnoreCase))
                {
                    string skeletonName = entry.AssetName; // e.g. btn_chara_SkeletonData
                    spineByName[skeletonName] = entry;

                    const string suffix = "_SkeletonData";
                    if (skeletonName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && skeletonName.Length > suffix.Length)
                    {
                        string baseName = skeletonName.Substring(0, skeletonName.Length - suffix.Length);
                        if (!spineByName.ContainsKey(baseName))
                        {
                            spineByName[baseName] = entry;
                        }
                    }

                    // Also index under dynamic path if it lives under AssetBundles/
                    if (relativeAfterLocale.StartsWith("AssetBundles/", StringComparison.OrdinalIgnoreCase))
                    {
                        dynamicByPath[officialPath] = entry;
                    }
                    continue;
                }

                // 2. Custom bitmap font textures (Battle_New/CustomFont/*)
                if (relativeAfterLocale.StartsWith("Battle_New/CustomFont/", StringComparison.OrdinalIgnoreCase))
                {
                    customFontsByName[entry.AssetName] = entry;
                    continue;
                }

                // 3. Dynamic Addressables assets (AssetBundles/*)
                if (relativeAfterLocale.StartsWith("AssetBundles/", StringComparison.OrdinalIgnoreCase))
                {
                    dynamicByPath[officialPath] = entry;

                    // Some UI sprites under AssetBundles/ (e.g. Home/Header/BtnCampaign/btn_campaign.png,
                    // Home/Footer/gacha/free_gacha*.png, MiniGame/common/btn_*.png) are pinned as static UI;
                    // all other AssetBundles/*.png are indexed in dynamicSpritesByName for bounded-cache replacement.
                    if (ShouldAlsoIndexAsStaticSprite(relativeAfterLocale))
                    {
                        AddStaticSpriteEntry(staticSpritesByName, entry);
                    }
                    else if (relativeAfterLocale.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    {
                        AddStaticSpriteEntry(dynamicSpritesByName, entry);
                    }
                    continue;
                }

                // 4. Static prefab / scene UI sprites (Sprites/*, ResourceAssets/*)
                AddStaticSpriteEntry(staticSpritesByName, entry);
            }

            ApplyTables(dynamicByPath, dynamicSpritesByName, staticSpritesByName, spineByName, customFontsByName, loaded: true);
            Plugin.Global.Log?.LogMessage(
                $"[Localization] Loaded manifest ({locale}): " +
                $"{staticSpritesByName.Count} static UI keys, " +
                $"{spineByName.Count} Spine keys, " +
                $"{customFontsByName.Count} custom font textures, " +
                $"{dynamicByPath.Count} dynamic assets ({dynamicSpritesByName.Count} dynamic name keys).");
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError($"[Localization] Failed to load manifest '{ManifestPath}': {ex.Message}");
            ApplyTables(dynamicByPath, dynamicSpritesByName, staticSpritesByName, spineByName, customFontsByName, loaded: false);
        }
    }

    private static void ApplyTables(
        Dictionary<string, LocalizedAssetEntry> dynamicByPath,
        Dictionary<string, List<LocalizedAssetEntry>> dynamicSpritesByName,
        Dictionary<string, List<LocalizedAssetEntry>> staticSpritesByName,
        Dictionary<string, LocalizedAssetEntry> spineByName,
        Dictionary<string, LocalizedAssetEntry> customFontsByName,
        bool loaded)
    {
        _dynamicByPath = dynamicByPath;
        _dynamicSpritesByName = dynamicSpritesByName;
        _staticSpritesByName = staticSpritesByName;
        _spineByName = spineByName;
        _customFontsByName = customFontsByName;
        IsLoaded = loaded;
    }

    public static bool TryGetStaticSprites(string spriteName, out List<LocalizedAssetEntry> entries)
    {
        if (!IsLoaded || string.IsNullOrEmpty(spriteName))
        {
            entries = null;
            return false;
        }
        return _staticSpritesByName.TryGetValue(spriteName, out entries) && entries != null && entries.Count > 0;
    }

    public static bool TryGetDynamicSpritesByName(string spriteName, out List<LocalizedAssetEntry> entries)
    {
        if (!IsLoaded || string.IsNullOrEmpty(spriteName))
        {
            entries = null;
            return false;
        }
        return _dynamicSpritesByName.TryGetValue(spriteName, out entries) && entries != null && entries.Count > 0;
    }

    public static bool TryGetSpineAsset(string skeletonOrBaseName, out LocalizedAssetEntry entry)
    {
        if (!IsLoaded || string.IsNullOrEmpty(skeletonOrBaseName))
        {
            entry = null;
            return false;
        }
        return _spineByName.TryGetValue(skeletonOrBaseName, out entry) && entry != null;
    }

    public static bool TryGetCustomFontTexture(string textureName, out LocalizedAssetEntry entry)
    {
        if (!IsLoaded || string.IsNullOrEmpty(textureName))
        {
            entry = null;
            return false;
        }
        return _customFontsByName.TryGetValue(textureName, out entry) && entry != null;
    }

    private static void AddStaticSpriteEntry(Dictionary<string, List<LocalizedAssetEntry>> map, LocalizedAssetEntry entry)
    {
        if (!map.TryGetValue(entry.AssetName, out var list))
        {
            list = new List<LocalizedAssetEntry>(1);
            map[entry.AssetName] = list;
        }
        list.Add(entry);
    }

    private static bool ShouldAlsoIndexAsStaticSprite(string relativeAfterLocale)
    {
        if (!relativeAfterLocale.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return false;

        return relativeAfterLocale.StartsWith("AssetBundles/Home/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Quest/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Sprites/Home/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Sprites/Campaign/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Sprites/Icon/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Sprites/Stamp/", StringComparison.OrdinalIgnoreCase)
            || relativeAfterLocale.StartsWith("AssetBundles/Sprites/MiniGame/", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryGetDynamicAsset(string officialPath, out LocalizedAssetEntry entry)
    {
        return TryGetDynamicAsset(officialPath, preferAdult: false, out entry);
    }

    public static bool TryGetDynamicAsset(string officialPath, bool preferAdult, out LocalizedAssetEntry entry)
    {
        if (!IsLoaded || string.IsNullOrEmpty(officialPath))
        {
            entry = null;
            return false;
        }

        string normalized = officialPath.Replace('\\', '/');
        if (!normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Assets/" + normalized.TrimStart('/');
        }

        if (preferAdult)
        {
            string adultPath = ToAdultPath(normalized);
            if (!string.Equals(adultPath, normalized, StringComparison.OrdinalIgnoreCase) &&
                _dynamicByPath.TryGetValue(adultPath, out entry) &&
                entry != null &&
                LocalizedBundleProvider.HasBundleOnDisk(entry))
            {
                return true;
            }
        }

        return _dynamicByPath.TryGetValue(normalized, out entry) && entry != null;
    }

    public static string ToAdultPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.IndexOf("/adult/", StringComparison.OrdinalIgnoreCase) >= 0)
            return path;

        int lastSlash = path.LastIndexOf('/');
        if (lastSlash < 0) return path;

        return path.Insert(lastSlash, "/adult");
    }
}
