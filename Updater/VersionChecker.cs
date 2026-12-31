using BepInEx;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace TSKHook.Updater;

public class VersionChecker
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    static VersionChecker()
    {
        HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}");
    }

    public static void Run()
    {
        // Keep desktop's synchronous startup order.
        Finish(CheckAsync(android: false));
    }

    internal static void Finish(Task check)
    {
        try
        {
            check.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            UpdaterPlugin.Global.Log?.LogWarning($"Update failed, using local files: {ex.Message}");
        }

        Loader.Boot();
    }

    internal static async Task CheckAsync(bool android)
    {
        LocalizationPack.Recover(Paths.PluginPath);
        var manifest = await UpdateManifest.FetchAsync(HttpClient).ConfigureAwait(false);

        int updated = 0;
        int failed = 0;
        foreach (var file in manifest.Files)
        {
            try
            {
                var source = manifest.GetSource(file, android);
                if (await source.InstallAsync(HttpClient, Paths.PluginPath, file.DownloadPath ?? file.Name)
                                .ConfigureAwait(false))
                {
                    UpdaterPlugin.Global.Log?.LogMessage($"Updated '{file.Name}'.");
                    updated++;
                }
            }
            catch (Exception ex)
            {
                failed++;
                UpdaterPlugin.Global.Log?.LogWarning($"Could not update '{file?.Name}': {ex.Message}");
            }
        }

        var pack = manifest.GetLocalization(android);
        if (pack != null)
        {
            var platform = android ? "Android" : "Windows";
            try
            {
                if (await pack.InstallPackAsync(HttpClient, Paths.PluginPath).ConfigureAwait(false))
                {
                    UpdaterPlugin.Global.Log?.LogMessage($"Updated {platform} UI localization.");
                    updated++;
                }
                else
                {
                    UpdaterPlugin.Global.Log?.LogInfo($"{platform} UI localization is up to date.");
                }
            }
            catch (Exception ex)
            {
                failed++;
                UpdaterPlugin.Global.Log?.LogWarning($"Could not update {platform} UI localization: {ex.Message}");
            }
        }

        UpdaterPlugin.Global.Log?.LogMessage(updated == 0 && failed == 0
            ? "All files are up to date."
            : $"Update finished: {updated} updated, {failed} failed.");
    }
}
