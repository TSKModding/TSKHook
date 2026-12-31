using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace TSKHook.Core.Translator;

public class Cacher
{
    public static HttpClient client = new();

    static Cacher()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}");
        client.Timeout = TimeSpan.FromSeconds(15);
    }

    public static string CacheDir => Path.Combine(Paths.PluginPath, "Caches");

    public static async Task InitializeTranslationsAsync()
    {
        if (!TSKConfig.TranslationEnabled) return;

        await PreloadTranslationsAsync("tsk_characters");
        await PreloadTranslationsAsync("tsk_equipment");
        await PreloadTranslationsAsync("tsk_sisters");
        await PreloadTranslationsAsync("tsk_ui");
    }

    public static async Task PreloadTranslationsAsync(string folderName, CancellationToken cancellationToken = default)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrWhiteSpace(folderName)) return;

        var statsUrl = $"https://translation.lolida.best/api/projects/{folderName}/statistics/?format=json";
        var zipUrl = $"https://translation.lolida.best/download/{folderName}/?format=zip";

        if (!Directory.Exists(CacheDir))
        {
            Directory.CreateDirectory(CacheDir);
        }

        try
        {
            var statsResponse = await client.GetAsync(statsUrl, cancellationToken);
            if (statsResponse.StatusCode != HttpStatusCode.OK)
            {
                Plugin.Global.Log.LogWarning($"[Cacher] Failed to check stats API for {folderName}. Fallback to local cache.");
                return;
            }

            var stats = await statsResponse.Content.ReadFromJsonAsync<StatsResponse>(options: null, cancellationToken);
            if (stats == null || string.IsNullOrEmpty(stats.LastChange))
            {
                Plugin.Global.Log.LogWarning($"[Cacher] Invalid response from stats API for {folderName}. Fallback to local cache.");
                return;
            }

            var remoteDateTime = DateTimeOffset.Parse(stats.LastChange);
            long remoteUnixTime = remoteDateTime.ToUnixTimeSeconds();

            long localUnixTime = GetLocalTimestamp(folderName);

            if (localUnixTime >= remoteUnixTime)
            {
                Plugin.Global.Log.LogMessage($"[Cacher] Translations for {folderName} are up to date.");
                return;
            }

            Plugin.Global.Log.LogMessage($"[Cacher] New version found for {folderName}. Downloading translations...");

            using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            downloadCts.CancelAfter(TimeSpan.FromSeconds(30));

            var response = await client.GetAsync(zipUrl, HttpCompletionOption.ResponseHeadersRead, downloadCts.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                await using var zipStream = await response.Content.ReadAsStreamAsync(downloadCts.Token);
                using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);

                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;

                    var destinationPath = Path.Combine(CacheDir, entry.FullName);
                    var destinationDir = Path.GetDirectoryName(destinationPath);

                    if (!Directory.Exists(destinationDir) && destinationDir != null)
                    {
                        Directory.CreateDirectory(destinationDir);
                    }

                    entry.ExtractToFile(destinationPath, true);
                }

                SaveLocalTimestamp(folderName, remoteUnixTime);
                Plugin.Global.Log.LogMessage($"[Cacher] Translation zip archive for {folderName} extracted successfully.");
            }
            else
            {
                Plugin.Global.Log.LogError($"[Cacher] Failed to download or extract {folderName} translations zip.");
            }
        }
        catch (OperationCanceledException)
        {
            Plugin.Global.Log.LogWarning($"[Cacher] Request timed out while updating {folderName}. Fallback to local cache.");
        }
        catch (HttpRequestException ex)
        {
            Plugin.Global.Log.LogWarning($"[Cacher] Network error while updating {folderName}: {ex.Message}. Fallback to local cache.");
        }
        catch (Exception ex)
        {
            Plugin.Global.Log.LogError($"[Cacher] Unexpected error updating {folderName}: {ex.Message}. Fallback to local cache.");
        }
    }

    public static async Task FetchAndCacheTranslationAsync(
        string subDir,
        string id,
        string entityType,
        Action<Dictionary<string, string>> onParsed,
        CancellationToken cancellationToken = default)
    {
        if (!TSKConfig.TranslationEnabled) return;

        var url = $"https://translation.lolida.best/download/{subDir}/{id}/zh_Hant/?format=json";

        try
        {
            var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                string jsonContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                SaveJsonToCache(subDir, id, entityType, jsonContent);

                var fullDict = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonContent);

                onParsed?.Invoke(fullDict);
                return;
            }
        }
        catch
        {
            Plugin.Global.Log.LogWarning($"[Cacher] Failed to fetch {entityType} translation for {id}");
        }

        onParsed?.Invoke(null);
    }

    public static void SaveJsonToCache(string subDir, string id, string entityType, string jsonContent)
    {
        try
        {
            string dirPath;
            string filePath;

            if (subDir == "tsk_story")
            {
                int trimLen = id.StartsWith("ch1") ? 1 : 2;
                string folderName = id.Length > trimLen ? id.Substring(0, id.Length - trimLen) : id;

                dirPath = Path.Combine(CacheDir, subDir, folderName);
                filePath = Path.Combine(dirPath, $"{id}.json");
            }
            else
            {
                dirPath = Path.Combine(CacheDir, subDir, id);
                filePath = Path.Combine(dirPath, "zh_Hant.json");
            }

            if (!Directory.Exists(dirPath))
            {
                Directory.CreateDirectory(dirPath);
            }

            File.WriteAllText(filePath, jsonContent);
            Plugin.Global.Log.LogInfo($"[Translator] Saved fetched translation for {entityType} {id} to local cache.");
        }
        catch
        {
            Plugin.Global.Log.LogError($"[Translator] Failed to save {entityType} {id} translation to cache.");
        }
    }

    private static bool TryParseTimestampFile(string filePath, string folderName, out long timestamp)
    {
        timestamp = 0;
        string fileName = Path.GetFileName(filePath);
        string prefix = folderName + "_";
        if (!fileName.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        string suffix = fileName.Substring(prefix.Length);
        return suffix.Length > 0 && long.TryParse(suffix, out timestamp);
    }

    private static long GetLocalTimestamp(string folderName)
    {
        try
        {
            var files = Directory.GetFiles(CacheDir, $"{folderName}_*");
            foreach (var file in files)
            {
                if (TryParseTimestampFile(file, folderName, out long timestamp))
                {
                    return timestamp;
                }
            }
        }
        catch
        {
            // Do nothing
        }

        return 0;
    }

    private static void SaveLocalTimestamp(string folderName, long timestamp)
    {
        try
        {
            var files = Directory.GetFiles(CacheDir, $"{folderName}_*");
            foreach (var file in files)
            {
                if (TryParseTimestampFile(file, folderName, out _))
                {
                    File.Delete(file);
                }
            }

            string newFilePath = Path.Combine(CacheDir, $"{folderName}_{timestamp}");
            File.Create(newFilePath).Dispose();
        }
        catch
        {
            // Do nothing
        }
    }
}

public class StatsResponse
{
    [JsonPropertyName("last_change")]
    public string LastChange { get; set; }
}