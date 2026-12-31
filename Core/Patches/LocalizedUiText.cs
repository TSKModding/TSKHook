using HarmonyLib;
using TMPro;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;
using UnityEngine;

namespace TSKHook.Core.Patches;

public static class LocalizedUiText
{
    private static bool _isAssigning;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]
    public static void OnEnablePostfix(TextMeshProUGUI __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || __instance == null)
            return;

        if (UiTextTranslator.IsLoaded)
        {
            TryTranslateComponent(__instance);
        }

        EnsureLocalizedMaterial(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TMP_Text), "set_text", new[] { typeof(string) })]
    public static void SetTextPropertyPostfix(TMP_Text __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !UiTextTranslator.IsLoaded || __instance == null)
            return;

        TryTranslateComponent(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TMP_Text), "SetText", new[] { typeof(string), typeof(bool) })]
    public static void SetTextMethodPostfix(TMP_Text __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || !UiTextTranslator.IsLoaded || __instance == null)
            return;

        TryTranslateComponent(__instance);
    }

    // Tabs and Toggle buttons swap TMP materials between ON/OFF presets referencing Official's JP Rodin atlas.
    // If a TMP_Text is already using FontManager.TMPTranslateFont, remap any newly assigned JP material to
    // a cached notosanscjktc material preset so TMP never samples Rodin's atlas with notosanscjktc UVs.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(TMP_Text), "set_fontSharedMaterial", new[] { typeof(Material) })]
    public static void SetFontSharedMaterialPostfix(TMP_Text __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || __instance == null)
            return;

        EnsureLocalizedMaterial(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TMP_Text), "set_fontMaterial", new[] { typeof(Material) })]
    public static void SetFontMaterialPostfix(TMP_Text __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || __instance == null)
            return;

        EnsureLocalizedMaterial(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TKSTextTMPGUI), "SetFontMaterial", new[] { typeof(Material) })]
    public static void TksSetFontMaterialPostfix(TKSTextTMPGUI __instance)
    {
        if (_isAssigning || !TSKConfig.TranslationEnabled || __instance == null || __instance.text == null)
            return;

        EnsureLocalizedMaterial(__instance.text);
    }

    private static void TryTranslateComponent(TMP_Text textComp)
    {
        string current = textComp.text;
        if (string.IsNullOrEmpty(current))
            return;

        if (!UiTextTranslator.TryTranslate(current, out string translated))
            return;

        FontManager.Initialize();

        _isAssigning = true;
        try
        {
            if (FontManager.TMPTranslateFont != null && textComp.font != FontManager.TMPTranslateFont)
            {
                var ugui = textComp.TryCast<TextMeshProUGUI>();
                if (ugui != null)
                {
                    ugui.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
                }
                else
                {
                    textComp.font = FontManager.TMPTranslateFont;
                }
            }

            textComp.text = translated;
        }
        finally
        {
            _isAssigning = false;
        }
    }

    private static void EnsureLocalizedMaterial(TMP_Text textComp)
    {
        if (FontManager.TMPTranslateFont == null || textComp.font != FontManager.TMPTranslateFont)
            return;

        Material currentMat = textComp.fontSharedMaterial;
        if (currentMat == null || FontManager.IsLocalizedMaterial(currentMat))
            return;

        bool isBold = (textComp.fontStyle & FontStyles.Bold) != 0 || textComp.fontWeight >= FontWeight.Bold;
        Material localizedMat = FontManager.GetOrCreateLocalizedMaterial(currentMat, FontManager.TMPTranslateFont, isBold);
        if (localizedMat == null || localizedMat == currentMat)
            return;

        _isAssigning = true;
        try
        {
            textComp.fontSharedMaterial = localizedMat;
            textComp.SetMaterialDirty();
            textComp.UpdateMeshPadding();
        }
        finally
        {
            _isAssigning = false;
        }
    }
}
