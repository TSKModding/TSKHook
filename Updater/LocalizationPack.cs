using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TSKHook.Updater;

internal sealed class LocalizationPack : DownloadSource
{
    private const string Prefix = "BepInEx/plugins/Localization/";
    private const string Previous = ".TSKHook.Localization.previous";
    private const string Receipt = ".TSKHook.pack";
    private const long Limit = 512L * 1024 * 1024;
    private static readonly Regex Bundle = new(@"\Abundles/[a-f0-9]{32}\.bundle\z");

    // SHA-256 of the sorted file checksums. This also recognizes existing manual and APK installs.
    [JsonPropertyName("content_hash")] public string ContentHash { get; set; }

    internal static void Recover(string root)
    {
        // A process can be stopped between the two renames. Recover even when the server is offline.
        var previous = Path.Combine(root, Previous);
        var live = Path.Combine(root, "Localization");
        if (Directory.Exists(previous) && !Directory.Exists(live))
            Directory.Move(previous, live);
    }

    internal async Task<bool> InstallPackAsync(HttpClient client, string root)
    {
        Recover(root);
        if (ContentHash?.Length != 64 || Hash?.Length != 64)
            throw new InvalidDataException("Missing localization checksums.");
        var expected = Convert.ToHexString(Convert.FromHexString(ContentHash)).ToLowerInvariant();
        var live = Path.Combine(root, "Localization");
        if (IsCurrent(live, expected)) return false;

        // Stage on the same filesystem. The currently loaded pack survives any failed download or extraction.
        var work = Path.Combine(root, ".TSKHook.stage-" + Guid.NewGuid().ToString("N"));
        var staged = Path.Combine(work, "Localization");
        Directory.CreateDirectory(work);
        try
        {
            await InstallAsync(client, work, "pack.zip", Limit).ConfigureAwait(false);
            Extract(Path.Combine(work, "pack.zip"), staged);
            if (!IsCurrent(staged, expected))
                throw new InvalidDataException("Extracted localization checksums do not match.");

            var previous = Path.Combine(root, Previous);
            if (Directory.Exists(previous)) PreserveOrRemove(previous);
            if (Directory.Exists(live)) Directory.Move(live, previous);
            try
            {
                Directory.Move(staged, live);
            }
            catch
            {
                Recover(root);
                throw;
            }

            if (Directory.Exists(previous)) PreserveOrRemove(previous);
            return true;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // The full game catalog references many bundles intentionally omitted from the UI pack.
    // Check just the files delivered in the pack, including their names, in ordinal order.
    private static bool IsCurrent(string directory, string expected, bool checkReceiptOnly = false)
    {
        var manifest = new FileInfo(Path.Combine(directory, "manifest.json"));
        var bundles = new DirectoryInfo(Path.Combine(directory, "bundles"));
        if (!manifest.Exists || !bundles.Exists || IsLink(manifest) || IsLink(bundles)) return false;

        var files = new SortedDictionary<string, FileInfo>(StringComparer.Ordinal) { ["manifest.json"] = manifest };
        foreach (var file in bundles.EnumerateFiles("*.bundle"))
        {
            var name = "bundles/" + file.Name;
            if (Bundle.IsMatch(name)) files.Add(name, file);
        }
        if (files.Count < 2 || files.Values.Any(f => IsLink(f) || f.Length == 0)) return false;

        var receipt = Path.Combine(directory, Receipt);
        var metadata = new StringBuilder();
        foreach (var (name, file) in files)
            metadata.Append(FormattableString.Invariant($"{name} {file.Length} {file.LastWriteTimeUtc.Ticks}\n"));

        var fingerprint = Digest(metadata);
        var stamp = expected + "\n" + fingerprint;
        var info = new FileInfo(receipt);
        if (info.Exists && !IsLink(info) && info.Length == 129)
        {
            var saved = File.ReadAllText(receipt);
            if (checkReceiptOnly) return saved.EndsWith("\n" + fingerprint, StringComparison.Ordinal);
            if (saved == stamp) return true;
        }
        if (checkReceiptOnly) return false;

        var checksums = new StringBuilder();
        using var sha = SHA256.Create();
        foreach (var (name, file) in files)
        {
            using var stream = file.OpenRead();
            var hash = Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
            checksums.Append(hash).Append("  ").Append(name).Append('\n');
        }
        if (Digest(checksums) != expected) return false;

        // A receipt only accelerates startup. Read-only packs still work without it.
        try
        {
            if (!File.Exists(receipt) || !IsLink(new FileInfo(receipt))) File.WriteAllText(receipt, stamp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return true;
    }

    private static string Digest(StringBuilder text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();

    private static bool IsLink(FileSystemInfo file) => (file.Attributes & FileAttributes.ReparsePoint) != 0;

    private static void Extract(string zip, string directory)
    {
        using var archive = ZipFile.OpenRead(zip);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var remaining = Limit;
        Directory.CreateDirectory(Path.Combine(directory, "bundles"));
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName is "BepInEx/" or "BepInEx/plugins/" or Prefix or Prefix + "bundles/") continue;
            if (!entry.FullName.StartsWith(Prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Unexpected localization ZIP root.");

            var name = entry.FullName[Prefix.Length..];
            if ((name != "manifest.json" && !Bundle.IsMatch(name)) || !names.Add(name) ||
                (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000)
                throw new InvalidDataException("Invalid or duplicate localization ZIP entry.");
            if (entry.Length <= 0 || entry.Length > remaining || names.Count > 10000 ||
                (name == "manifest.json" && entry.Length > 16 * 1024 * 1024))
                throw new InvalidDataException("Invalid localization ZIP size.");

            remaining -= entry.Length;
            using var input = entry.Open();
            using var output = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write);
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (read > entry.Length - output.Length) throw new InvalidDataException("Oversized ZIP entry.");
                output.Write(buffer, 0, read);
            }
            if (output.Length != entry.Length) throw new InvalidDataException("Truncated ZIP entry.");
        }

        if (!names.Remove("manifest.json") || names.Count == 0)
            throw new InvalidDataException("Missing UI manifest or bundles.");
        var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllBytes(Path.Combine(directory, "manifest.json")));
        if (catalog == null || catalog.Keys.Any(k => !k.StartsWith("Assets/Localized/zh-TW/", StringComparison.Ordinal))
            || !names.IsSubsetOf(catalog.Values.Select(n => "bundles/" + n)))
            throw new InvalidDataException("Expected a zh-TW manifest matching the UI bundles.");

        var signature = new byte[8];
        foreach (var name in names)
        {
            using var file = File.OpenRead(Path.Combine(directory, name));
            if (file.Read(signature, 0, signature.Length) != signature.Length ||
                Encoding.ASCII.GetString(signature) != "UnityFS\0")
                throw new InvalidDataException("Expected UnityFS localization bundles.");
        }
    }

    private static void PreserveOrRemove(string previous)
    {
        // Never recursively delete a manual installation or an installation containing user additions.
        var old = new DirectoryInfo(previous);
        var bundles = new DirectoryInfo(Path.Combine(previous, "bundles"));
        if (!IsLink(old) && bundles.Exists && !IsLink(bundles) && IsCurrent(previous, "", checkReceiptOnly: true) &&
            old.EnumerateFileSystemInfos().All(f => !IsLink(f) &&
                (f is DirectoryInfo ? f.Name == "bundles" : f.Name is "manifest.json" or Receipt)) &&
            bundles.EnumerateFileSystemInfos().All(f => f is FileInfo && !IsLink(f) && Bundle.IsMatch("bundles/" + f.Name)))
        {
            old.Delete(recursive: true);
            return;
        }
        Directory.Move(previous, previous + "-" + Guid.NewGuid().ToString("N"));
    }
}
