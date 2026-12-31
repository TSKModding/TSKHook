using HarmonyLib;
using TKS.Network.Domain;
using TKS.Popup.Model;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;

namespace TSKHook.Core.Patches;

public class EquipDetail
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(PopupEquipDetailModel), "InjectData")]
    public static void InjectData(EquipDetailEntity _equipDates)
    {
        if (!TSKConfig.TranslationEnabled || _equipDates == null) return;

        string equipId = _equipDates.equip_id.ToString();

        _equipDates.equip_name = EquipTranslator.Translate(equipId, _equipDates.equip_name);

        if (_equipDates.exclusive_unit_id > 0)
        {
            _equipDates.exclusive_unit_name =
                EquipTranslator.Translate(equipId, _equipDates.exclusive_unit_name);
        }

        if (_equipDates.phase_status_list != null)
        {
            foreach (var phase in _equipDates.phase_status_list)
            {
                if (phase?.skill_data == null) continue;

                phase.skill_data.skill_detail =
                    EquipTranslator.Translate(equipId, phase.skill_data.skill_detail);
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(EquipPartDataModel), "InjectData")]
    public static void InjectData(PictureBookEquipListEntity _entity)
    {
        if (!TSKConfig.TranslationEnabled || _entity?.equip_list == null) return;

        foreach (var equip in _entity.equip_list)
        {
            if (equip == null) continue;

            string equipId = equip.equip_id.ToString();

            equip.equip_name = EquipTranslator.Translate(equipId, equip.equip_name);

            if (equip.exclusive_unit_id > 0)
            {
                equip.exclusive_unit_name =
                    EquipTranslator.Translate(equipId, equip.exclusive_unit_name);
            }

            if (equip.phase_status_list != null)
            {
                foreach (var phase in equip.phase_status_list)
                {
                    if (phase?.skill_data == null) continue;

                    phase.skill_data.skill_detail =
                        EquipTranslator.Translate(equipId, phase.skill_data.skill_detail);
                }
            }
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(EquipTopModel), "InjectEquipPartData")]
    public static void InjectEquipPartData(EquipListRepository _repository)
    {
        if (!TSKConfig.TranslationEnabled || _repository?.result?.equip_part_list == null) return;

        foreach (var list in _repository.result.equip_part_list)
        {
            if (list?.equip_list == null) continue;

            foreach (var equip in list.equip_list)
            {
                if (equip == null) continue;

                string equipId = equip.equip_id.ToString();

                equip.equip_name = EquipTranslator.Translate(equipId, equip.equip_name);

                if (equip.exclusive_unit_id > 0)
                {
                    equip.exclusive_unit_name =
                        EquipTranslator.Translate(equipId, equip.exclusive_unit_name);
                }

                if (equip.skill_data != null)
                {
                    equip.skill_data.skill_detail =
                        EquipTranslator.Translate(equipId, equip.skill_data.skill_detail);
                }

                if (equip.equipped_unit != null && equip.equipped_unit.unit_id > 0)
                {
                    string charId = equip.equipped_unit.unit_id.ToString();
                    equip.equipped_unit.character_name =
                        CharacterTranslator.TranslateInfo(charId, equip.equipped_unit.character_name);
                    equip.equipped_unit.unit_name =
                        CharacterTranslator.TranslateInfo(charId, equip.equipped_unit.unit_name);
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupEquipListDetailViewItem), "EquipUpdateView")]
    public static void EquipUpdateView(ref PopupEquipListDetailViewItem __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        var equipInfo = __instance.m_EquipInfo;
        if (equipInfo == null) return;

        var nameText = equipInfo.Name != null ? equipInfo.Name.text : null;
        var detailText = equipInfo.Detail != null ? equipInfo.Detail.text : null;

        if (nameText != null)
        {
            nameText.ReplaceFontOnly(FontManager.TMPTranslateFont, fontSizeMultiplier: 1.5f);
            nameText.ForceMeshUpdate(true, true);
        }

        if (detailText != null)
        {
            detailText.ReplaceFontOnly(FontManager.TMPTranslateFont);
            detailText.lineSpacing = 0f;
            detailText.ForceMeshUpdate(true, true);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CharaDetailEquipView), "SetEquipInfoSingle")]
    public static void SetEquipInfoSingle(ref CharaDetailEquipView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        var equipInfos = __instance.m_EquipInfo;
        if (equipInfos == null) return;

        foreach (var equip in equipInfos)
        {
            if (equip == null) continue;

            if (equip.Name != null)
            {
                var nameTmp = equip.Name.text;
                if (nameTmp != null)
                {
                    nameTmp.ReplaceFontOnly(FontManager.TMPTranslateFont);
                    nameTmp.ForceMeshUpdate(true, true);
                }
            }

            if (equip.Detail != null)
            {
                var detailTmp = equip.Detail.text;
                if (detailTmp != null)
                {
                    detailTmp.ReplaceFontOnly(FontManager.TMPTranslateFont);
                    detailTmp.lineSpacing = 0f;
                    detailTmp.ForceMeshUpdate(true, true);
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TeamEquipDataView), "ResetView")]
    public static void TeamEquipDataView(ref TeamEquipDataView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        var nameText = __instance.equipName != null ? __instance.equipName.text : null;
        if (nameText == null) return;

        nameText.font = FontManager.TMPTranslateFont;

        nameText.ForceMeshUpdate(true, true);
    }
}
