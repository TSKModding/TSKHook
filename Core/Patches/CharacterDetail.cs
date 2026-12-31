using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TKS.Network.Domain;
using TKS.Popup.View;
using TSKHook.Core.Manager;
using TSKHook.Core.Services;
using TSKHook.Core.Translator;

namespace TSKHook.Core.Patches;

public class CharacterDetail
{
    private static void ApplyFont(TKSTextTMPGUI label, bool resetLineSpacing = false, bool forceMeshUpdate = true)
    {
        if (label == null || label.text == null || FontManager.TMPTranslateFont == null) return;

        label.text.font = FontManager.TMPTranslateFont;
        if (resetLineSpacing)
        {
            label.text.lineSpacing = 0f;
        }
        if (forceMeshUpdate)
        {
            label.text.ForceMeshUpdate(true, true);
        }
    }

    private static void ApplyReplaceFontOnly(TKSTextTMPGUI label, bool disableAutoSizing)
    {
        if (label == null || label.text == null || FontManager.TMPTranslateFont == null) return;

        label.text.ReplaceFontOnly(FontManager.TMPTranslateFont, disableAutoSizing);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CharaDetailExSkillItemModel), "InjectData")]
    public static void InjectData(ExSkillDataListEntity entity, string unlockCondition)
    {
        if (!TSKConfig.TranslationEnabled || entity == null) return;

        var charId = (entity.ex_skill_id / 10).ToString();

        entity.ex_skill_name = CharacterTranslator.TranslateSkill(charId, entity.ex_skill_name);
        entity.detail = CharacterTranslator.TranslateSkill(charId, entity.detail);

        if (!string.IsNullOrEmpty(entity.specific_skill_name))
        {
            entity.specific_skill_name =
                CharacterTranslator.TranslateSkill(charId, entity.specific_skill_name);
            entity.specific_skill_detail =
                CharacterTranslator.TranslateSkill(charId, entity.specific_skill_detail);
        }

        if (entity.ex_skill_lv_list != null)
        {
            foreach (var lvList in entity.ex_skill_lv_list)
            {
                if (lvList == null) continue;

                lvList.ex_skill_name = CharacterTranslator.TranslateSkill(charId, lvList.ex_skill_name);
                lvList.detail = CharacterTranslator.TranslateSkill(charId, lvList.detail);

                if (!string.IsNullOrEmpty(lvList.specific_skill_name))
                {
                    lvList.specific_skill_name =
                        CharacterTranslator.TranslateSkill(charId, lvList.specific_skill_name);
                    lvList.specific_skill_detail =
                        CharacterTranslator.TranslateSkill(charId, lvList.specific_skill_detail);
                }
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CharaDetailLimitBreakModel), "InjectData")]
    public static void InjectData(RarityUpDataResultEntity entity, ICharaDetailModel charaModel)
    {
        if (!TSKConfig.TranslationEnabled || entity?.unique_skill_data_list == null) return;

        foreach (var unique in entity.unique_skill_data_list)
        {
            if (unique?.skill_lv_list == null) continue;

            foreach (var lvList in unique.skill_lv_list)
            {
                if (lvList == null) continue;
                lvList.detail = CharacterTranslator.TranslateSkill("limit_break", lvList.detail);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaDetailExSkillItemView), "UpdateView")]
    public static void UpdateView(ISkillModel skillModel, int strengthenCount, bool canMaxClick, ref CharaDetailExSkillItemView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.skillNameText);
        ApplyFont(__instance.skillDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupSkillDetailViewItem), "Awake")]
    public static void PopupSkillDetailViewItemAwake(ref PopupSkillDetailViewItem __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.nameText);
        ApplyFont(__instance.detailText, resetLineSpacing: true);
        ApplyFont(__instance.specificTitle);
        ApplyFont(__instance.specificDetail, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupCharaExSkillStrengthenItemView), "UpdateView")]
    public static void PopupCharaExSkillStrengthenItemViewUpdateView(ref PopupCharaExSkillStrengthenItemView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.skillNameText);
        ApplyFont(__instance.skillDetailText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupDialogView), "UpdateView")]
    public static void PopupDialogViewUpdateView(TKS.Popup.IPopupModel IModel, ref PopupDialogView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        if (__instance.title != null)
        {
            __instance.title.font = FontManager.TMPTranslateFont;
        }

        if (__instance.body != null)
        {
            __instance.body.font = FontManager.TMPTranslateFont;
            __instance.body.lineSpacing = 0f;
            __instance.body.ForceMeshUpdate(true, true);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaDetailView), "Awake")]
    public static void UnitListItemViewAwake(ref CharaDetailView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.nameText, false);
        ApplyReplaceFontOnly(__instance.nickNameText, false);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaSkillElementView), "UpdateLv")]
    public static void CharaSkillElementViewUpdateLv(ref CharaSkillElementView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.nameText, forceMeshUpdate: false);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaDetailStatusView), "Awake")]
    public static void CharaDetailStatusViewAwake(ref CharaDetailStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.abilityText, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaDetailLimitBreakView), "Awake")]
    public static void CharaDetailLimitBreakViewAwake(ref CharaDetailLimitBreakView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.UniqueSkillDetail, resetLineSpacing: true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PictureBookUnitProfileRootView), "Awake")]
    public static void PictureBookUnitProfileRootViewAwake(ref PictureBookUnitProfileRootView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.m_CharaDetailNameText, false);
        ApplyReplaceFontOnly(__instance.m_CharaDetailNicknameText, false);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TallIconView), "UpdateNameText")]
    public static void TallIconViewUpdateNameText(ref TallIconView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.nameText, false);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TallIconView), "UpdateNickNameText")]
    public static void TallIconViewUpdateNickNameText(ref TallIconView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.nickNameText, false);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupPicturebookProfileView), "UpdateView")]
    public static void PopupPicturebookProfileViewUpdateView(ref PopupPicturebookProfileView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.m_NameText, true);
        ApplyReplaceFontOnly(__instance.m_NickNameText, true);
        ApplyReplaceFontOnly(__instance.m_GuardianText, true);
        ApplyReplaceFontOnly(__instance.m_ProfileText, true);
        ApplyReplaceFontOnly(__instance.m_HobbyText, true);
        ApplyReplaceFontOnly(__instance.m_PositionText, true);

        if (__instance.m_ProfileText != null && __instance.m_ProfileText.text != null)
        {
            __instance.m_ProfileText.text.lineSpacing = 0f;
        }

        //var textComponents = __instance.GetComponentsInChildren<TKSTextTMPGUI>(true);

        //foreach (var textComp in textComponents)
        //{
        //    if (textComp == null || textComp.text == null || string.IsNullOrEmpty(textComp.text.text)) continue;

        //    string currentText = textComp.text.text.Trim().Replace("\n", " ");

        //    // Get current object name
        //    string displayName = textComp.name;

        //    // If name is a generic identifier, search upwards for a meaningful parent container name
        //    if (displayName == "TKSTextTMPGUI" || displayName == "Text")
        //    {
        //        Transform currentTrans = textComp.transform.parent;
        //        List<string> hierarchyNames = new List<string>();

        //        while (currentTrans != null && currentTrans != __instance.transform)
        //        {
        //            hierarchyNames.Add(currentTrans.name);
        //            // Stop searching upwards if a clear Root or functional container name is encountered
        //            if (currentTrans.name.EndsWith("Root") || currentTrans.name.Contains("Window") || currentTrans.name.Contains("Header"))
        //            {
        //                break;
        //            }
        //            currentTrans = currentTrans.parent;
        //        }

        //        // Reverse combination path: e.g., AbilityRoot -> Header -> Text
        //        hierarchyNames.Reverse();
        //        hierarchyNames.Add(textComp.name);
        //        displayName = string.Join("/", hierarchyNames);
        //    }

        //    Plugin.Global.Log.LogMessage($"[{displayName}]: {currentText}");
        //}
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GachaGetCharaIntro), "SetupAnim")]
    public static void GachaGetCharaIntroSetupAnimPrefix(int charaId, ref string _serif)
    {
        if (!TSKConfig.TranslationEnabled || charaId <= 0 || string.IsNullOrEmpty(_serif)) return;

        _serif = CharacterTranslator.TranslateInfo(charaId.ToString(), _serif);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GachaGetCharaIntro), "SetupAnim")]
    public static void GachaGetCharaIntroSetupAnim(ref GachaGetCharaIntro __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.serifText, false);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GachaGetCharaNameAnim), "SetupAnim")]
    public static void GachaGetCharaNameAnimSetupAnimPrefix(int charaId, ref string _charaName, ref string _unitName)
    {
        if (!TSKConfig.TranslationEnabled || charaId <= 0) return;

        string charId = charaId.ToString();
        _charaName = CharacterTranslator.TranslateInfo(charId, _charaName);
        _unitName = CharacterTranslator.TranslateInfo(charId, _unitName);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GachaGetCharaNameAnim), "SetupAnim")]
    public static void GachaGetCharaNameAnimSetupAnim(ref GachaGetCharaNameAnim __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyReplaceFontOnly(__instance.m_CharaName, false);
        ApplyReplaceFontOnly(__instance.m_UnitName, false);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PictureBookUnitProfileListModel), "InjectData")]
    public static void InjectData(PictureBookUnitListEntity _entity)
    {
        if (!TSKConfig.TranslationEnabled || _entity?.unit_list == null) return;

        foreach (var entity in _entity.unit_list)
        {
            if (entity == null) continue;

            var charId = entity.unit_id.ToString();

            if (!CharacterTranslator.infoDict.ContainsKey(charId))
            {
                continue;
            }

            entity.character_name = CharacterTranslator.TranslateInfo(charId, entity.character_name);
            entity.character_name_kana = CharacterTranslator.TranslateInfo(charId, entity.character_name_kana);
            entity.full_name = CharacterTranslator.TranslateInfo(charId, entity.full_name);
            entity.unit_name = CharacterTranslator.TranslateInfo(charId, entity.unit_name);
            entity.committee = CharacterTranslator.TranslateInfo(charId, entity.committee);
            entity.profile = CharacterTranslator.TranslateInfo(charId, entity.profile);
            entity.hobby = CharacterTranslator.TranslateInfo(charId, entity.hobby);
            entity.guardian_star = CharacterTranslator.TranslateInfo(charId, entity.guardian_star);

            if (entity.direction_list != null)
            {
                foreach (var d in entity.direction_list)
                {
                    if (d != null && !string.IsNullOrEmpty(d.dialogue))
                    {
                        d.dialogue = CharacterTranslator.TranslateInfo(charId, d.dialogue);
                    }
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TeamSkillView), "UpdateSkill")]
    public static void UpdateSkill(ref TeamSkillView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null || __instance.elements == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        foreach (var element in __instance.elements)
        {
            if (element == null) continue;
            ApplyFont(element.nameText);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(UnitModel), "InjectData", new Type[] { typeof(UnitEntity) })]
    public static void InjectData(UnitEntity entity)
    {
        if (!TSKConfig.TranslationEnabled) return;

        CharacterTranslator.TranslateUnitEntity(entity, true);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(UnitModel), "InjectData", new Type[]{typeof(UnitEntity), typeof(bool)})]
    public static void InjectData(UnitEntity entity, bool transformed)
    {
        if (!TSKConfig.TranslationEnabled) return;

        CharacterTranslator.TranslateUnitEntity(entity, false);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CharaDetailModel), "InjectData")]
    public static void InjectData(Il2CppReferenceArray<UnitEntity> _unitEntityList)
    {
        if (!TSKConfig.TranslationEnabled || _unitEntityList == null) return;

        foreach (var entity in _unitEntityList)
        {
            CharacterTranslator.TranslateUnitEntity(entity, false);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(TSKBattleMain), "Initialize")]
    public static void BattleMainInitialize(BattleStartResultEntity result)
    {
        if (!TSKConfig.TranslationEnabled || result?.player_unit_list == null) return;

        foreach (var unit in result.player_unit_list)
        {
            CharacterTranslator.TranslateUnitEntity(unit, true);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(StoryDetailSubListItem), "UpdateView")]
    public static void UpdateView(IListItemModel model, ref StoryDetailSubListItem __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        ApplyFont(__instance.storyText);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(UnitStoryListModel), "SetUnitStoryList")]
    public static void SetUnitStoryList(UnitStoryChapterListEntity _list)
    {
        if (!TSKConfig.TranslationEnabled || _list?.unit_list == null) return;

        var titleDict = new Dictionary<string, string>();

        foreach (var unit in _list.unit_list)
        {
            if (unit?.scenario_list == null) continue;

            string charId = unit.unit_id.ToString();

            foreach (var sl in unit.scenario_list)
            {
                if (sl == null) continue;

                sl.scenario_name = CharacterTranslator.TranslateInfo(charId, sl.scenario_name);

                if (!string.IsNullOrEmpty(sl.adv_label_name)
                    && sl.adv_label_name.EndsWith("8")
                    && !string.IsNullOrEmpty(sl.scenario_name)
                    && sl.scenario_name.Length > 2)
                {
                    titleDict[sl.adv_label_name.Replace("Ch", "")] = sl.scenario_name;
                }
            }
        }

        if (titleDict.Count > 0)
        {
            _ = Task.Run(async () =>
            {
                await ScenarioSubmitter.FetchAndSubmitNewScenariosAsync(titleDict);
            });
        }
    }
}