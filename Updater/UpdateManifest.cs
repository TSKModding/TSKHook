using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace TSKHook.Updater;

internal sealed class UpdateManifest
{
    private const string GitHubManifest = "https://raw.githubusercontent.com/TSKModding/TSKHook/v2/update.json";

    internal static async Task<UpdateManifest> FetchAsync(HttpClient client)
    {
        var json = await client.GetStringAsync(GitHubManifest).ConfigureAwait(false);
        var manifest = JsonSerializer.Deserialize<UpdateManifest>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (manifest?.Files == null || manifest.Files.Count == 0)
            throw new InvalidDataException("Empty update manifest.");
        return manifest;
    }

    [JsonPropertyName("files")] public List<UpdateFileInfo> Files { get; set; }

    // Older desktop updaters ignore this map and continue to use files as-is.
    [JsonPropertyName("android")] public Dictionary<string, DownloadSource> Android { get; set; }

    // Keep archives out of files: older updaters only know how to install individual files.
    [JsonPropertyName("windows_localization")] public LocalizationPack WindowsLocalization { get; set; }
    [JsonPropertyName("android_localization")] public LocalizationPack AndroidLocalization { get; set; }

    public LocalizationPack GetLocalization(bool android)
    {
        // Unity bundles are platform-specific. Never fall back to the other platform's ZIP.
        if (!android) return WindowsLocalization;
        return Android != null ? AndroidLocalization : null;
    }

    public DownloadSource GetSource(UpdateFileInfo file, bool android)
    {
        if (!android) return file;

        // An older, desktop-only manifest must not downgrade an Android install.
        if (Android == null)
            throw new InvalidDataException("Manifest does not support Android.");

        return Android.TryGetValue(file.Name, out var source) ? source : file;
    }
}

internal sealed class UpdateFileInfo : DownloadSource
{
    [JsonPropertyName("name")] public string Name { get; set; }
    [JsonPropertyName("version")] public string Version { get; set; }
    [JsonPropertyName("download_path")] public string DownloadPath { get; set; }
}

internal class DownloadSource
{
    [JsonPropertyName("hash")] public string Hash { get; set; }
    [JsonPropertyName("download_url")] public string DownloadUrl { get; set; }

    private static Uri HttpsUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0)
            throw new InvalidDataException("Expected an HTTPS URL without embedded credentials.");
        return uri;
    }

    public async Task<bool> InstallAsync(HttpClient client, string root, string relativePath,
        long maxBytes = long.MaxValue)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException("Expected a relative plugin path.");

        var path = Path.GetFullPath(relativePath, Path.GetFullPath(root));
        var relative = Path.GetRelativePath(root, path);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative))
            throw new InvalidDataException("Destination outside the plugin directory.");

        var uri = HttpsUrl(DownloadUrl);
        if (Hash?.Length != 64) throw new InvalidDataException("Expected a SHA-256 digest.");

        var expected = Convert.FromHexString(Hash);
        if (File.Exists(path) && Matches(path, expected)) return false;

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(maxBytes == long.MaxValue ? 60 : 180));
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                                             .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength > maxBytes)
                throw new InvalidDataException("Download exceeds size limit.");
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                                    81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) != 0)
                {
                    if (read > maxBytes - output.Length) throw new InvalidDataException("Download exceeds size limit.");
                    await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                }
            }

            if (!Matches(temp, expected))
                throw new InvalidDataException("Downloaded file failed SHA-256 verification.");

            File.Move(temp, path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static bool Matches(string path, byte[] expected)
    {
        using var input = File.OpenRead(path);
        using var sha = SHA256.Create();
        return input.Length > 0 && sha.ComputeHash(input).AsSpan().SequenceEqual(expected);
    }
}
