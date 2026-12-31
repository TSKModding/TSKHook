using System;
using HarmonyLib;
using TKS.Network.Domain;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;

namespace TSKHook.Core.Patches;

public class Sd
{
    private static void ApplyFont(TKSTextTMPGUI label, bool resetLineSpacing = false)
    {
        if (label == null || label.text == null || FontManager.TMPTranslateFont == null) return;

        label.text.font = FontManager.TMPTranslateFont;
        if (resetLineSpacing)
        {
            label.text.lineSpacing = 0f;
        }
        label.text.ForceMeshUpdate(true, true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(RewardSisterDetailStatusView), "UpdateView")]
    public static void RewardSisterDetailStatusViewUpdateView(ISisterModel sisterModel, bool isMax, ref RewardSisterDetailStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.activeSkillNameText);
        ApplyFont(__instance.activeSkillDetailText, resetLineSpacing: true);
        ApplyFont(__instance.supportSkillNameText);
        ApplyFont(__instance.supportSkillDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(SisterDetailView), "Awake")]
    public static void SisterDetailViewAwake(ref SisterDetailView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        if (__instance.nameText != null && __instance.nameText.text != null)
        {
            __instance.nameText.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        }
        if (__instance.nickNameText != null && __instance.nickNameText.text != null)
        {
            __instance.nickNameText.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(SisterDetailStatusSkillView), "UpdateView")]
    public static void SisterDetailStatusSkillViewUpdateView(ref SisterDetailStatusSkillView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.skillNameText);
        ApplyFont(__instance.skillDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TeamStatusView), "UpdateSisterSkillDetailText")]
    public static void UpdateSisterSkillDetailText(ref TeamStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.skillNameText);
        ApplyFont(__instance.skillDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupSisterSkillDetailViewItem), "UpdateActive")]
    public static void UpdateActive(ref PopupSisterSkillDetailViewItem __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.m_SisterName);
        ApplyFont(__instance.m_ActiveName);
        ApplyFont(__instance.m_ActiveDetailText, resetLineSpacing: true);
        ApplyFont(__instance.m_SupportName);
        ApplyFont(__instance.m_SupportDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PictureBookSisterProfileRootView), "UpdateSisterInfo")]
    public static void PictureBookSisterProfileRootViewUpdateSisterInfo(ref PictureBookSisterProfileRootView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        if (__instance.nameText != null && __instance.nameText.text != null)
        {
            __instance.nameText.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        }
        if (__instance.nickNameText != null && __instance.nickNameText.text != null)
        {
            __instance.nickNameText.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PictureBookUnitTopModel), "InjectData")]
    public static void InjectPictureBookSisterData(PictureBookSisterListEntity sisterEntity)
    {
        if (!TSKConfig.TranslationEnabled || sisterEntity?.sister_unit_list == null) return;

        foreach (var sister in sisterEntity.sister_unit_list)
        {
            SisterTranslator.TranslatePictureBookEntity(sister);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SisterModel), "InjectData", new Type[]{ typeof(SisterEntity) })]
    public static void InjectData(SisterEntity entity)
    {
        if (!TSKConfig.TranslationEnabled) return;

        SisterTranslator.TranslateEntity(entity, true);
    }
}