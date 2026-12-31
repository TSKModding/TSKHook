using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TSKHook.Core.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace TSKHook.Core.Patches;

public static class LocalizedUiImage
{
    private static bool _isAssigning;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Image), "set_sprite")]
    public static bool SetSpritePrefix(Image __instance)
    {
        // Skip native set_sprite if the Image's underlying Unity object is already destroyed
        return __instance != null;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Image), "set_sprite")]
    public static void SetSpritePostfix(Image __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        TryReplaceImageSprite(__instance);
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Image), "set_sprite")]
    public static Exception SetSpriteFinalizer(Exception __exception)
    {
        // Native game code occasionally assigns Image.sprite during battle/scene teardown when
        // Graphic.SetLayoutDirty() hits a null RectTransform/destroyed layout target.
        // Without a Harmony patch, IL2CPP handles it internally; with a patch, Il2CppInterop
        // logs a loud trampoline error. Suppress only that specific benign SetLayoutDirty NRE.
        if (__exception is Il2CppException il2cppEx &&
            il2cppEx.Message != null &&
            il2cppEx.Message.Contains("SetLayoutDirty", StringComparison.Ordinal))
        {
            return null;
        }

        return __exception;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Image), "set_overrideSprite")]
    public static bool SetOverrideSpritePrefix(Image __instance)
    {
        return __instance != null;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Image), "set_overrideSprite")]
    public static void SetOverrideSpritePostfix(Image __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        TryReplaceOverrideSprite(__instance);
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(Image), "set_overrideSprite")]
    public static Exception SetOverrideSpriteFinalizer(Exception __exception)
    {
        if (__exception is Il2CppException il2cppEx &&
            il2cppEx.Message != null &&
            il2cppEx.Message.Contains("SetLayoutDirty", StringComparison.Ordinal))
        {
            return null;
        }

        return __exception;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Image), "OnEnable")]
    public static void OnEnablePostfix(Image __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        TryReplaceImageSprite(__instance);
        TryReplaceOverrideSprite(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RawImage), "set_texture")]
    public static bool SetRawImageTexturePrefix(RawImage __instance)
    {
        return __instance != null;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(RawImage), "set_texture")]
    public static void SetRawImageTexturePostfix(RawImage __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        Texture current = __instance.texture;
        if (current == null || LocalizedBundleProvider.IsLocalizedTexture(current))
            return;

        Texture2D localized = LocalizedBundleProvider.GetTexture(
            current.name,
            current,
            LocalizedAddressables.IsAdultRating());

        if (localized == null || localized == current)
            return;

        _isAssigning = true;
        try
        {
            __instance.texture = localized;
            __instance.SetMaterialDirty();
        }
        catch (Il2CppException)
        {
            // Ignore benign native layout/dirty exceptions on torn-down RawImages
        }
        finally
        {
            _isAssigning = false;
        }
    }

    private static void TryReplaceImageSprite(Image image)
    {
        if (image == null) return;

        Sprite current = image.sprite;
        if (current == null || LocalizedBundleProvider.IsLocalizedSprite(current))
            return;

        Sprite localized = LocalizedBundleProvider.GetSprite(
            current.name,
            current,
            LocalizedAddressables.IsAdultRating());

        if (localized == null || localized == current)
            return;

        _isAssigning = true;
        try
        {
            image.sprite = localized;
            image.SetMaterialDirty();
            image.SetVerticesDirty();
        }
        catch (Il2CppException)
        {
            // Ignore benign native SetLayoutDirty NRE on torn-down Images
        }
        finally
        {
            _isAssigning = false;
        }
    }

    private static void TryReplaceOverrideSprite(Image image)
    {
        if (image == null) return;

        Sprite current = image.overrideSprite;
        if (current == null || current == image.sprite || LocalizedBundleProvider.IsLocalizedSprite(current))
            return;

        Sprite localized = LocalizedBundleProvider.GetSprite(
            current.name,
            current,
            LocalizedAddressables.IsAdultRating());

        if (localized == null || localized == current)
            return;

        _isAssigning = true;
        try
        {
            image.overrideSprite = localized;
            image.SetMaterialDirty();
            image.SetVerticesDirty();
        }
        catch (Il2CppException)
        {
            // Ignore benign native SetLayoutDirty NRE on torn-down Images
        }
        finally
        {
            _isAssigning = false;
        }
    }
}
