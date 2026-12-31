using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TSKHook.Core.Translator;

public class AdvTranslator
{
    public static HttpClient client = new();
    public static Dictionary<string, string> nameDicts = [];
    public static Dictionary<string, Dictionary<string, string>> chapterDicts = [];

    static AdvTranslator()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}");
        client.Timeout = TimeSpan.FromSeconds(15);
    }

    public static async Task InitAsync(CancellationToken cancellationToken = default)
    {
        if (!TSKConfig.TranslationEnabled) return;

        var loadedNames = await FetchNameDictsAsync(cancellationToken);
        if (loadedNames != null)
        {
            nameDicts = loadedNames;
        }
    }

    public static async Task<Dictionary<string, string>> FetchNameDictsAsync(CancellationToken cancellationToken = default)
    {
        if (!TSKConfig.TranslationEnabled) return null;

        var loadedNames = new Dictionary<string, string>();

        try
        {
            var response =
                await client.GetAsync(
                    "https://translation.lolida.best/download/tsk/tsk_name/zh_Hant/?format=json", cancellationToken);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var responseContent = response.Content;

                var primaryNames = await responseContent.ReadFromJsonAsync<Dictionary<string, string>>(options: null, cancellationToken);
                if (primaryNames != null)
                {
                    foreach (var pair in primaryNames)
                    {
                        loadedNames[pair.Key] = pair.Value;
                    }
                }

                Plugin.Global.Log.LogInfo("[Translator] Character name translation loaded. Total: " + loadedNames.Count);
            }
            else
            {
                Plugin.Global.Log.LogWarning(
                    "[Translator] Character name translation failed to load, character name wouldn't translate.");
            }

            var response2 =
                await client.GetAsync(
                    "https://translation.lolida.best/download/tsk/tsk_subname/zh_Hant/?format=json", cancellationToken);
            if (response2.StatusCode == HttpStatusCode.OK)
            {
                var responseContent2 = response2.Content;

                var subNameDicts = await responseContent2.ReadFromJsonAsync<Dictionary<string, string>>(options: null, cancellationToken);
                if (subNameDicts != null)
                {
                    foreach (var pair in subNameDicts)
                    {
                        loadedNames[pair.Key] = pair.Value;
                    }

                    Plugin.Global.Log.LogInfo("[Translator] Rando name translation loaded. Total: " + subNameDicts.Count);
                }
            }
            else
            {
                Plugin.Global.Log.LogWarning(
                    "[Translator] Rando name translation failed to load, rando name wouldn't translate.");
            }
        }
        catch
        {
            Plugin.Global.Log.LogError($"[Translator] Error during name translation fetch.");
        }

        return loadedNames;
    }

    public static async Task FetchChapterTranslationAsync(string label, CancellationToken cancellationToken = default)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(label)) return;

        if (loadLocalTranslationFile(label, false))
        {
            return;
        }

        try
        {
            var response = await client.GetAsync($"https://translation.lolida.best/download/tsk/{label}/zh_Hant/?format=json", cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                string jsonContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                Cacher.SaveJsonToCache("tsk_story", label, "story", jsonContent);

                chapterDicts[label] = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonContent) ?? [];
                Plugin.Global.Log.LogInfo("[Translator] Chapter translation loaded. Total: " + chapterDicts[label].Count);
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Global.Log.LogWarning($"[Translator] Error fetching chapter translation for {label}: {ex.Message}");
        }

        Plugin.Global.Log.LogWarning(
            "[Translator] Chapter translation failed to load, fallback to cached translation if exists.");

        if (loadLocalTranslationFile(label, true))
        {
            return;
        }

        chapterDicts[label] = [];
    }

    public static bool loadLocalTranslationFile(string label, bool useCache)
    {
        if (string.IsNullOrEmpty(label)) return false;

        int trimLen = label.StartsWith("ch1") ? 1 : 2;
        var dirName = label.Length > trimLen ? label.Substring(0, label.Length - trimLen) : label;

        var localRoot = OperatingSystem.IsWindows() ? "./translation" : Path.Join(BepInEx.Paths.PluginPath, "translation");
        var localFilePath = Path.Join(localRoot, dirName, label + ".json");
        var cacheFilePath = Path.Join(Cacher.CacheDir, "tsk_story", dirName, label + ".json");

        string targetPath = null;

        if (File.Exists(localFilePath))
        {
            targetPath = localFilePath;
        }
        else if (useCache && File.Exists(cacheFilePath))
        {
            targetPath = cacheFilePath;
        }

        if (targetPath != null)
        {
            try
            {
                var body = File.ReadAllText(targetPath, System.Text.Encoding.UTF8);
                chapterDicts[label] = JsonSerializer.Deserialize<Dictionary<string, string>>(body) ?? [];
                Plugin.Global.Log.LogInfo("[Translator] Chapter translation loaded. Total: " + chapterDicts[label].Count);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Global.Log.LogWarning($"[Translator] Failed to parse local chapter translation '{targetPath}': {ex.Message}");
            }
        }

        return false;
    }
}