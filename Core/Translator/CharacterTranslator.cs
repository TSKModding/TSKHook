using System;
using System.Collections.Generic;
using System.Net.Http;
using TKS.Network.Domain;
using UtageExtensions;

namespace TSKHook.Core.Translator;

public class CharacterTranslator
{
    public static HttpClient client = new();
    public static Dictionary<string, Dictionary<string, string>> infoDict = [];
    public static Dictionary<string, SkillTranslator> skillDict = [];

    static CharacterTranslator()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}");
        client.Timeout = TimeSpan.FromSeconds(15);
    }

    public static void ParseAndStoreLimitBreakTranslation(Dictionary<string, string> fullDict)
    {
        if (fullDict == null)
        {
            skillDict["limit_break"] = new SkillTranslator(new Dictionary<string, string>());
            return;
        }
        skillDict["limit_break"] = new SkillTranslator(fullDict);
    }

    public static void ParseAndStoreCharacterTranslation(string characterId, Dictionary<string, string> fullDict)
    {
        if (fullDict == null)
        {
            infoDict[characterId] = [];
            skillDict[characterId] = new SkillTranslator(new Dictionary<string, string>());
            return;
        }

        var generalDict = new Dictionary<string, string>();
        var skDict = new Dictionary<string, string>();
        bool isSkillSection = false;

        foreach (var kvp in fullDict)
        {
            if (kvp.Key == "skill_info")
            {
                isSkillSection = true;
                continue;
            }

            if (kvp.Key == "scenario_info")
            {
                isSkillSection = false;
                continue;
            }

            if (isSkillSection)
            {
                skDict[kvp.Key] = kvp.Value;
            } 
            else
            {
                generalDict[kvp.Key] = kvp.Value;
            }
        }

        infoDict[characterId] = generalDict;
        skillDict[characterId] = new SkillTranslator(skDict);
    }

    public static string TranslateInfo(string charId, string input)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(charId) || input.IsNullOrEmpty()) return input;

        if (infoDict.TryGetValue(charId, out var dict) && dict != null && dict.TryGetValue(input, out string result))
        {
            return result.IsNullOrEmpty() ? input : result;
        }

        return input;
    }

    public static string TranslateSkill(string charId, string input)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(charId) || input.IsNullOrEmpty()) return input;

        if (skillDict.TryGetValue(charId, out var translator) && translator != null && translator.TryGetValue(input, out string result))
        {
            return result.IsNullOrEmpty() ? input : result;
        }

        return input;
    }

    public static void TranslateUnitEntity(UnitEntity entity, bool downloadDisabled)
    {
        if (!TSKConfig.TranslationEnabled || entity == null) return;

        string charId = entity.unit_id.ToString();

        if (!downloadDisabled && !infoDict.ContainsKey(charId))
        {
            Cacher.FetchAndCacheTranslationAsync(
                "tsk_characters", 
                charId, 
                "character", 
                fullDict => ParseAndStoreCharacterTranslation(charId, fullDict)
                ).Wait();
        }

        if (!downloadDisabled && !skillDict.ContainsKey("limit_break"))
        {
            Cacher.FetchAndCacheTranslationAsync(
                "tsk_characters",
                "limit_break",
                "limit_break",
                ParseAndStoreLimitBreakTranslation
                ).Wait();
        }

        entity.character_name = TranslateInfo(charId, entity.character_name);
        entity.unit_name = TranslateInfo(charId, entity.unit_name);

        if (entity.skill_data != null)
        {
            foreach (var skill in entity.skill_data)
            {
                if (skill == null) continue;

                skill.skill_name = TranslateSkill(charId, skill.skill_name);
                skill.skill_detail = TranslateSkill(charId, skill.skill_detail);

                if (!string.IsNullOrEmpty(skill.specific_skill_name))
                {
                    skill.specific_skill_name = TranslateSkill(charId, skill.specific_skill_name);
                    skill.specific_skill_detail = TranslateSkill(charId, skill.specific_skill_detail);
                }
            }
        }

        if (entity.specific_gauge_data != null && !string.IsNullOrEmpty(entity.specific_gauge_data.specific_name))
        {
            entity.specific_gauge_data.specific_name = TranslateSkill(charId, entity.specific_gauge_data.specific_name);
            entity.specific_gauge_data.specific_detail = TranslateSkill(charId, entity.specific_gauge_data.specific_detail);
        }

        if (entity.unique_skill_data != null)
        {
            foreach (var unique in entity.unique_skill_data)
            {
                if (unique == null) continue;
                unique.detail = TranslateSkill("limit_break", unique.detail);
            }
        }

        if (entity.equip_data != null)
        {
            foreach (var equip in entity.equip_data)
            {
                if (equip == null) continue;

                string equipId = equip.equip_id.ToString();

                equip.equip_name = EquipTranslator.Translate(equipId, equip.equip_name);
                if (equip.skill_data != null)
                {
                    equip.skill_data.skill_detail = EquipTranslator.Translate(equipId, equip.skill_data.skill_detail);
                }
            }
        }
    }

    public static void TranslateUnitEntity(BattleStartUnitListEntity entity, bool downloadDisabled)
    {
        if (!TSKConfig.TranslationEnabled || entity == null) return;

        string charId = entity.unit_id.ToString();

        if (!downloadDisabled && !infoDict.ContainsKey(charId))
        {
            Cacher.FetchAndCacheTranslationAsync(
                "tsk_characters",
                charId,
                "character",
                fullDict => ParseAndStoreCharacterTranslation(charId, fullDict)
                ).Wait();
        }

        if (!downloadDisabled && !skillDict.ContainsKey("limit_break"))
        {
            Cacher.FetchAndCacheTranslationAsync(
                "tsk_characters",
                "limit_break",
                "limit_break",
                ParseAndStoreLimitBreakTranslation
                ).Wait();
        }

        entity.character_name = TranslateInfo(charId, entity.character_name);
        entity.unit_name = TranslateInfo(charId, entity.unit_name);

        if (entity.skill_data != null)
        {
            foreach (var skill in entity.skill_data)
            {
                if (skill == null) continue;

                skill.skill_name = TranslateSkill(charId, skill.skill_name);
                skill.detail = TranslateSkill(charId, skill.detail);
            }
        }

        if (entity.specific_gauge_data != null && !string.IsNullOrEmpty(entity.specific_gauge_data.specific_name))
        {
            entity.specific_gauge_data.specific_name = TranslateSkill(charId, entity.specific_gauge_data.specific_name);
            entity.specific_gauge_data.specific_detail = TranslateSkill(charId, entity.specific_gauge_data.specific_detail);
        }
    }
}