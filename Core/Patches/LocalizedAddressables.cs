using HarmonyLib;
using System;
using TSKHook.Core.Localization;
using UnityEngine;

namespace TSKHook.Core.Patches;

public static class LocalizedAddressables
{
    internal static bool IsAdultRating()
    {
        try
        {
            var gm = SingletonMonoBehaviour<GameManager>.Instance;
            return gm != null && gm.GameRating == GameRatingType.adult;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Exact full-path dynamic replacement for callers retrieving assets via AddressableManager.GetDataAsset(path).
    /// Returns an 8-byte UnityEngine.Object pointer (no IL2CPP struct-return ABI hazard).
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AddressableManager), "GetDataAsset", new[] { typeof(string) })]
    public static void GetDataAssetPostfix(string path, ref UnityEngine.Object __result)
    {
        if (!TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __result == null || string.IsNullOrEmpty(path))
            return;

        if (!LocalizationIndex.TryGetDynamicAsset(path, IsAdultRating(), out var entry) || entry == null)
            return;

        if (!entry.LocalizedAssetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return;

        if (__result.TryCast<Sprite>() != null)
        {
            Sprite localized = LocalizedBundleProvider.LoadDynamicSprite(entry);
            if (localized != null)
            {
                __result = localized;
            }
        }
        else if (__result.TryCast<Texture2D>() != null)
        {
            Texture2D localized = LocalizedBundleProvider.LoadDynamicTexture(entry);
            if (localized != null)
            {
                __result = localized;
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AddressableManager), "ReleaseAll")]
    public static void ReleaseAllPostfix()
    {
        LocalizedBundleProvider.ClearDynamicCaches();
    }
}
