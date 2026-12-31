using HarmonyLib;
using System;
using System.Collections.Generic;
using TSKHook.Core.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace TSKHook.Core.Patches;

public static class LocalizedCustomFont
{
    private static readonly Dictionary<string, Material> _materialCache = new(StringComparer.OrdinalIgnoreCase);

    public static void ClearCache()
    {
        _materialCache.Clear();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Text), "OnEnable")]
    public static void OnEnablePostfix(Text __instance)
    {
        if (!TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        Font font = __instance.font;
        if (font == null || font.material == null || font.material.mainTexture == null)
            return;

        string texName = font.material.mainTexture.name;
        if (!LocalizationIndex.TryGetCustomFontTexture(texName, out var entry))
            return;

        if (!_materialCache.TryGetValue(texName, out var localizedMat) || localizedMat == null)
        {
            Texture2D locTex = LocalizedBundleProvider.LoadTexture(entry);
            if (locTex == null) return;

            localizedMat = new Material(font.material);
            localizedMat.name = font.material.name + "_Localized";
            localizedMat.mainTexture = locTex;
            localizedMat.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _materialCache[texName] = localizedMat;
        }

        if (__instance.material != localizedMat)
        {
            __instance.material = localizedMat;
        }
    }
}
