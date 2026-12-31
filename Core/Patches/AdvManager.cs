using HarmonyLib;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;
using Utage;
using UtageExtensions;

namespace TSKHook.Core.Patches;

public class AdvManager
{
    private static string currentAdvId;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AdvDataManager), "DownloadChaperKeyFileUsed")]
    public static void DownloadChaperKeyFileUsed(ref string scenarioLabel)
    {
        if (!TSKConfig.TranslationEnabled)
        {
            return;
        }

        if (!string.IsNullOrEmpty(scenarioLabel))
        {
            FontManager.Initialize();

            currentAdvId = scenarioLabel.ToLower();
            if (!AdvTranslator.chapterDicts.ContainsKey(currentAdvId))
            {
                AdvTranslator.FetchChapterTranslationAsync(currentAdvId).Wait();
            }
            Plugin.Global.Log.LogInfo(scenarioLabel);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AdventureTitleBandView), "Initialize")]
    public static void AdvIniPre(AdventureTitleBandView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null || string.IsNullOrEmpty(currentAdvId) || string.IsNullOrEmpty(__instance.TitleText))
        {
            return;
        }

        if (AdvTranslator.chapterDicts.TryGetValue(currentAdvId, out var chapterDict)
            && chapterDict != null
            && chapterDict.TryGetValue(__instance.TitleText, out var value))
        {
            __instance.TitleText = value.IsNullOrEmpty() ? __instance.TitleText : value;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AdventureTitleBandView), "Initialize")]
    public static void AdvInitPost(AdventureTitleBandView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null)
        {
            return;
        }

        if (FontManager.TMPTranslateFont != null)
        {
            if (__instance.upTextComp != null && __instance.upTextComp.text != null)
            {
                __instance.upTextComp.text.font = FontManager.TMPTranslateFont;
            }

            if (__instance.donwTextComp != null && __instance.donwTextComp.text != null)
            {
                __instance.donwTextComp.text.font = FontManager.TMPTranslateFont;
            }

            if (__instance.titleText != null)
            {
                for (int i = 0; i < __instance.titleText.Length; i++)
                {
                    if (__instance.titleText[i] != null)
                    {
                        __instance.titleText[i].font = FontManager.TMPTranslateFont;
                    }
                }
            }

            if (__instance.donwTextObject != null)
            {
                for (int i = 0; i < __instance.donwTextObject.Length; i++)
                {
                    if (__instance.donwTextObject[i] == null) continue;
                    TKSTextTMPGUI component = __instance.donwTextObject[i].GetComponent<TKSTextTMPGUI>();
                    if (component != null && component.text != null)
                    {
                        component.text.font = FontManager.TMPTranslateFont;
                    }
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(UguiNovelText), "OnEnable")]
    public static void FontPatch(ref UguiNovelText __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null)
        {
            return;
        }

        if (FontManager.TranslateFont != null)
        {
            __instance.font = FontManager.TranslateFont;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AdvPage), "get_NameText")]
    public static void get_NameText(ref string __result)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(__result) || AdvTranslator.nameDicts == null)
        {
            return;
        }

        if (AdvTranslator.nameDicts.TryGetValue(__result, out var value))
        {
            __result = value.IsNullOrEmpty() ? __result : value;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(AdvBacklog), "get_MainCharacterNameText")]
    public static void get_MainCharacterNameText(ref string __result)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(__result) || AdvTranslator.nameDicts == null)
        {
            return;
        }

        if (AdvTranslator.nameDicts.TryGetValue(__result, out var value))
        {
            __result = value.IsNullOrEmpty() ? __result : value;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(LanguageManagerBase), "ParseCellLocalizedTextBySwapDefaultLanguage")]
    public static void ParseCellLocalizedTextBySwapDefaultLanguage(ref StringGridRow row, ref string defaultColumnName,
        ref string __result)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(currentAdvId) || string.IsNullOrEmpty(__result))
        {
            return;
        }

        if (AdvTranslator.chapterDicts.TryGetValue(currentAdvId, out var chapterDict)
            && chapterDict != null
            && chapterDict.TryGetValue(__result, out var value))
        {
            __result = value.IsNullOrEmpty() ? __result : value;
        }
    }
}