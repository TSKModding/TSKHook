using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;

namespace TSKHook.Core.Manager;

public static class FontManager
{
    public static string FontName = "notosanscjktc";
    public static AssetBundle FontBundle;
    public static Font TranslateFont;
    public static TMP_FontAsset TMPTranslateFont;

    private static readonly Dictionary<(IntPtr MatPtr, bool IsBold), Material> _clonedMaterialCache = new();
    private static readonly HashSet<IntPtr> _localizedMaterialPointers = new();

    public static bool IsLocalizedMaterial(Material mat)
    {
        if (mat == null) return false;
        if (_localizedMaterialPointers.Contains(mat.Pointer)) return true;
        if (TMPTranslateFont != null && TMPTranslateFont.material != null)
        {
            if (mat.Pointer == TMPTranslateFont.material.Pointer) return true;
            if (mat.mainTexture != null && TMPTranslateFont.material.mainTexture != null &&
                mat.mainTexture.Pointer == TMPTranslateFont.material.mainTexture.Pointer)
            {
                return true;
            }
        }
        return false;
    }

    public static Material GetOrCreateLocalizedMaterial(Material origMat, TMP_FontAsset newFont, bool isBold)
    {
        if (origMat == null || newFont == null || newFont.material == null)
            return null;

        if (IsLocalizedMaterial(origMat))
            return origMat;

        var cacheKey = (origMat.Pointer, isBold);
        if (_clonedMaterialCache.TryGetValue(cacheKey, out Material clonedMat) && clonedMat != null)
            return clonedMat;

        clonedMat = new Material(newFont.material);
        clonedMat.name = origMat.name + "_Localized";
        clonedMat.hideFlags = HideFlags.DontUnloadUnusedAsset;

        // Preserve shader keywords (e.g. OUTLINE_ON, UNDERLAY_ON, GLOW_ON)
        if (origMat.shaderKeywords != null)
        {
            foreach (string keyword in origMat.shaderKeywords)
            {
                clonedMat.EnableKeyword(keyword);
            }
        }

        // Preserve FaceDilate without over-bloating already-bold NotoSansCJKtc-Bold
        if (clonedMat.HasProperty(ShaderUtilities.ID_FaceDilate))
        {
            float origDilate = origMat.HasProperty(ShaderUtilities.ID_FaceDilate) ? origMat.GetFloat(ShaderUtilities.ID_FaceDilate) : 0f;
            float targetDilate = Mathf.Max(origDilate, 0.01f);
            clonedMat.SetFloat(ShaderUtilities.ID_FaceDilate, targetDilate);
        }

        // Preserve outline, face color, and underlay styling from original material preset
        CopyColorProp(origMat, clonedMat, ShaderUtilities.ID_FaceColor);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_OutlineWidth);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_OutlineSoftness);
        CopyColorProp(origMat, clonedMat, ShaderUtilities.ID_OutlineColor);
        CopyColorProp(origMat, clonedMat, ShaderUtilities.ID_UnderlayColor);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_UnderlayOffsetX);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_UnderlayOffsetY);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_UnderlayDilate);
        CopyFloatProp(origMat, clonedMat, ShaderUtilities.ID_UnderlaySoftness);

        _clonedMaterialCache[cacheKey] = clonedMat;
        _localizedMaterialPointers.Add(clonedMat.Pointer);
        return clonedMat;
    }

    private static void CopyFloatProp(Material src, Material dst, int propId)
    {
        if (src.HasProperty(propId) && dst.HasProperty(propId))
        {
            dst.SetFloat(propId, src.GetFloat(propId));
        }
    }

    private static void CopyColorProp(Material src, Material dst, int propId)
    {
        if (src.HasProperty(propId) && dst.HasProperty(propId))
        {
            dst.SetColor(propId, src.GetColor(propId));
        }
    }

    public static void Initialize()
    {
        // Re-load check if fonts are garbage collected by Unity GC
        if ((TranslateFont == null || TMPTranslateFont == null) && File.Exists($"{Paths.PluginPath}/font/{FontName}"))
        {
            if (FontBundle == null)
            {
                FontBundle = AssetBundle.LoadFromFile($"{Paths.PluginPath}/font/{FontName}");
            }

            if (FontBundle == null)
            {
                Plugin.Global.Log?.LogWarning($"[FontManager] Failed to load font AssetBundle: {FontName}");
                return;
            }

            var rawFont = BundleAssets.Load(FontBundle, FontName);
            TranslateFont = rawFont != null ? rawFont.TryCast<Font>() : null;

            var rawTmpFont = BundleAssets.Load(FontBundle, FontName + " SDF");
            TMPTranslateFont = rawTmpFont != null ? rawTmpFont.TryCast<TMP_FontAsset>() : null;

            // Fix: Commented out FontBundle.Unload(false) to prevent Unity GC from destroying font assets during unused asset cleanup
            // FontBundle.Unload(false);

            if (TranslateFont != null && TMPTranslateFont != null)
            {
                // Fix: Attach DontUnloadUnusedAsset flag to protect fonts from being collected during scene transitions via Resources.UnloadUnusedAssets
                TranslateFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
                TMPTranslateFont.hideFlags = HideFlags.DontUnloadUnusedAsset;

                if (OperatingSystem.IsWindows())
                {
                    MakeFontTextureReadable(TMPTranslateFont);
                }
                else
                {
                    // The Android bundle already contains a populated atlas. Avoid a large
                    // GPU readback and stop TMP from writing to its non-readable texture.
                    TMPTranslateFont.atlasPopulationMode = AtlasPopulationMode.Static;
                }

                Plugin.Global.Log.LogInfo("Font loaded.");
            }
            else
            {
                Plugin.Global.Log.LogWarning($"[FontManager] Missing {FontName} font or SDF asset.");
            }
        }
    }

    // Disable unreadable warning
    private static void MakeFontTextureReadable(TMP_FontAsset fontAsset)
    {
        if (fontAsset == null || fontAsset.atlasTextures == null) return;

        for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
        {
            Texture2D originalAtlas = fontAsset.atlasTextures[i];
            if (originalAtlas == null || originalAtlas.isReadable) continue;

            int width = originalAtlas.width;
            int height = originalAtlas.height;

            // 1. Copy unreadable GPU texture pixels to a temporary RenderTexture
            RenderTexture rt = RenderTexture.GetTemporary(
                width,
                height,
                0,
                RenderTextureFormat.Default,
                RenderTextureReadWrite.Linear
            );
            Graphics.Blit(originalAtlas, rt);

            // 2. Create a brand-new CPU-readable Texture2D instance
            RenderTexture activeRt = RenderTexture.active;
            RenderTexture.active = rt;

            Texture2D readableAtlas = new Texture2D(width, height, TextureFormat.RGBA32, false);
            readableAtlas.name = originalAtlas.name + "_Readable";
            readableAtlas.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readableAtlas.Apply(false, false); // Mark as readable and update GPU memory

            RenderTexture.active = activeRt;
            RenderTexture.ReleaseTemporary(rt);

            // Fix: Prevent newly generated atlas texture from being collected by Unity GC
            readableAtlas.hideFlags = HideFlags.DontUnloadUnusedAsset;

            // 3. Replace the unreadable texture reference in the FontAsset atlas table
            fontAsset.atlasTextures[i] = readableAtlas;

            // 4. Update the font's material texture reference
            if (fontAsset.material != null)
            {
                fontAsset.material.mainTexture = readableAtlas;
            }
        }
    }

    public static void ReplaceFontOnly(
        this TextMeshProUGUI textComponent,
        TMP_FontAsset newFont,
        bool disableAutoSizing = false,
        bool forceBold = false,
        float fontSizeMultiplier = 1.0f)
    {
        if (textComponent == null || newFont == null) return;

        // 1. Preserve original component-level styling
        TMP_FontAsset origFont = textComponent.font;
        float origLineSpacing = textComponent.lineSpacing;
        Color origColor = textComponent.color;
        FontStyles origFontStyle = textComponent.fontStyle;
        FontWeight origFontWeight = textComponent.fontWeight;
        bool origEnableGradient = textComponent.enableVertexGradient;
        VertexGradient origGradient = textComponent.colorGradient;
        TMP_ColorGradient origGradientPreset = textComponent.colorGradientPreset;

        float origFontSize = textComponent.fontSize;
        float origFontSizeMin = textComponent.fontSizeMin;
        float origFontSizeMax = textComponent.fontSizeMax;
        bool origEnableAutoSizing = textComponent.enableAutoSizing;

        Material origMat = textComponent.fontSharedMaterial;

        // 2. Assign target font & calculate combined FontStyle
        textComponent.font = newFont;

        // Compensate negative lineSpacing authored for taller-lineHeight JP fonts (e.g. FOT-RodinNTLGPro-B: 2.00 em)
        // when switching to a tighter localized font (e.g. notosanscjktc: 1.48 em).
        if (origFont != null && origFont != newFont && origLineSpacing < 0f)
        {
            var origFace = origFont.faceInfo;
            var newFace = newFont.faceInfo;
            if (origFace != null && newFace != null &&
                origFace.pointSize > 0 && newFace.pointSize > 0 &&
                origFace.lineHeight > 0f && newFace.lineHeight > 0f)
            {
                float origRatio = origFace.lineHeight / origFace.pointSize;
                float newRatio = newFace.lineHeight / newFace.pointSize;
                float deltaEmHundredths = (origRatio - newRatio) * 100f;
                if (deltaEmHundredths > 1f)
                {
                    textComponent.lineSpacing = Mathf.Clamp(origLineSpacing + deltaEmHundredths, -35f, 0f);
                }
            }
        }

        bool isBold = forceBold || (origFontStyle & FontStyles.Bold) != 0 || origFontWeight >= FontWeight.Bold;
        if (isBold)
        {
            textComponent.fontStyle = origFontStyle | FontStyles.Bold;
            textComponent.fontWeight = FontWeight.Bold;
        }
        else
        {
            textComponent.fontStyle = origFontStyle;
            textComponent.fontWeight = origFontWeight;
        }

        // Apply multiplied font sizes to match original visual size
        if (disableAutoSizing)
        {
            textComponent.enableAutoSizing = false;
            textComponent.fontSize = origFontSize * fontSizeMultiplier;
        }
        else
        {
            textComponent.enableAutoSizing = origEnableAutoSizing;
            textComponent.fontSizeMin = origFontSizeMin * fontSizeMultiplier;
            textComponent.fontSizeMax = origFontSizeMax * fontSizeMultiplier;
            textComponent.fontSize = origFontSize * fontSizeMultiplier;
        }

        // 3. Restore vertex colors, gradients, and gradient presets
        textComponent.color = origColor;
        textComponent.enableVertexGradient = origEnableGradient;
        if (origEnableGradient)
        {
            textComponent.colorGradient = origGradient;
        }
        if (origGradientPreset != null)
        {
            textComponent.colorGradientPreset = origGradientPreset;
        }

        // 4. Clone (or reuse cached) target font's material preset and apply SDF Face Dilate + Outline
        if (origMat != null && newFont.material != null)
        {
            Material clonedMat = GetOrCreateLocalizedMaterial(origMat, newFont, isBold);
            if (clonedMat != null)
            {
                textComponent.fontSharedMaterial = clonedMat;
            }
        }

        // 5. Force layout & canvas mesh recalculation
        textComponent.SetAllDirty();
        textComponent.UpdateMeshPadding();
    }
}