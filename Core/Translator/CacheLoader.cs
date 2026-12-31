using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TSKHook.Core.Translator;

public static class CacheLoader
{
    public static void PreloadAllCaches()
    {
        if (!TSKConfig.TranslationEnabled) return;

        LoadCategory("tsk_characters", (id, dict) =>
        {
            if (id == "limit_break")
            {
                CharacterTranslator.ParseAndStoreLimitBreakTranslation(dict);
            }
            else
            {
                CharacterTranslator.ParseAndStoreCharacterTranslation(id, dict);
            }
        });

        LoadCategory("tsk_equipment", EquipTranslator.ParseAndStore);
        LoadCategory("tsk_sisters", SisterTranslator.ParseAndStore);
    }

    private static void LoadCategory(string subDir, System.Action<string, Dictionary<string, string>> parseAction)
    {
        string cacheDir = Path.Combine(Cacher.CacheDir, subDir);
        if (!Directory.Exists(cacheDir)) return;

        int loadedCount = 0;
        foreach (var dirPath in Directory.GetDirectories(cacheDir))
        {
            string id = Path.GetFileName(dirPath);
            string filePath = Path.Combine(dirPath, "zh_Hant.json");

            if (File.Exists(filePath))
            {
                try
                {
                    string jsonContent = File.ReadAllText(filePath);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonContent);
                    parseAction(id, dict);
                    loadedCount++;
                }
                catch
                {
                    // Log error if needed
                }
            }
        }
        Plugin.Global.Log.LogMessage($"[Translator] Preloaded {loadedCount} entries for {subDir}.");
    }
}