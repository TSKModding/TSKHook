using System.Collections.Generic;
using TKS.Network.Domain;
using UtageExtensions;

namespace TSKHook.Core.Translator;

public class SisterTranslator
{
    public static Dictionary<string, SkillTranslator> sisterDict = [];

    public static void ParseAndStore(string sisterId, Dictionary<string, string> skillDict)
    {
        if (skillDict == null)
        {
            sisterDict[sisterId] = new SkillTranslator(new Dictionary<string, string>());
            return;
        }
        sisterDict[sisterId] = new SkillTranslator(skillDict);
    }

    public static string TranslateSisterSkill(string sisterId, string input)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(sisterId) || input.IsNullOrEmpty()) return input;

        if (sisterDict.TryGetValue(sisterId, out var translator) && translator != null && translator.TryGetValue(input, out string result))
        {
            return result.IsNullOrEmpty() ? input : result;
        }

        return input;
    }

    public static void TranslateEntity(SisterEntity entity, bool downloadDisabled)
    {
        if (!TSKConfig.TranslationEnabled || entity == null) return;

        string sisterId = entity.sister_unit_id.ToString();

        if (!downloadDisabled && !sisterDict.ContainsKey(sisterId))
        {
            Cacher.FetchAndCacheTranslationAsync(
                "tsk_sisters",
                sisterId,
                "sister",
                fullDict => ParseAndStore(sisterId, fullDict)).Wait();
        }

        entity.character_name = TranslateSisterSkill(sisterId, entity.character_name);
        entity.character_name_kana = TranslateSisterSkill(sisterId, entity.character_name_kana);
        entity.sister_name = TranslateSisterSkill(sisterId, entity.sister_name);

        if (entity.support_skill_data != null)
        {
            entity.support_skill_data.skill_name = TranslateSisterSkill(sisterId, entity.support_skill_data.skill_name);
            entity.support_skill_data.skill_detail = TranslateSisterSkill(sisterId, entity.support_skill_data.skill_detail);

            if (entity.support_skill_data.next_lv_list != null)
            {
                foreach (var lvList in entity.support_skill_data.next_lv_list)
                {
                    if (lvList == null) continue;
                    lvList.skill_name = TranslateSisterSkill(sisterId, lvList.skill_name);
                    lvList.skill_detail = TranslateSisterSkill(sisterId, lvList.skill_detail);
                }
            }
        }

        if (entity.active_skill_data != null)
        {
            entity.active_skill_data.skill_name = TranslateSisterSkill(sisterId, entity.active_skill_data.skill_name);
            entity.active_skill_data.skill_detail = TranslateSisterSkill(sisterId, entity.active_skill_data.skill_detail);

            if (entity.active_skill_data.next_lv_list != null)
            {
                foreach (var lvList in entity.active_skill_data.next_lv_list)
                {
                    if (lvList == null) continue;
                    lvList.skill_name = TranslateSisterSkill(sisterId, lvList.skill_name);
                    lvList.skill_detail = TranslateSisterSkill(sisterId, lvList.skill_detail);
                }
            }
        }
    }

    public static void TranslatePictureBookEntity(PictureBookSisterEntity entity)
    {
        if (!TSKConfig.TranslationEnabled || entity == null) return;

        string sisterId = entity.sister_unit_id.ToString();
        if (!sisterDict.ContainsKey(sisterId)) return;

        entity.character_name = TranslateSisterSkill(sisterId, entity.character_name);
        entity.character_name_kana = TranslateSisterSkill(sisterId, entity.character_name_kana);
        entity.sister_name = TranslateSisterSkill(sisterId, entity.sister_name);
    }
}

