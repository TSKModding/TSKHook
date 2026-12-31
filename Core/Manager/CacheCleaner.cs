using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TSKHook.Core.Translator;

namespace TSKHook.Core.Manager
{
    public static class CatalogCleaner
    {
        // Remote Addressable catalog JSON containing active bundle Hash128 hex values
        private const string CatalogHash = "https://dz87n5pasv7ep.cloudfront.net/assetbundle-win/game/catalog_0.0.0.hash";
        private const string CatalogUrl = "https://dz87n5pasv7ep.cloudfront.net/assetbundle-win/game/catalog_0.0.0.json";
        private const string CatalogSoundBundleUrl = "https://dz87n5pasv7ep.cloudfront.net/assetbundle-win/game/catalog_sound.bundle";
        private static readonly HttpClient WebClient = new HttpClient();

        // Local cache filenames inside Cacher.CacheDir
        private const string LocalCatalogFileName = "catalog.json";
        private const string LocalHashFileName = "catalog.hash";
        private const string ScanTimestampFileName = "catalog_scan_last_check";

        // Interval between cache scans (24 hours = 1 day)
        private static readonly TimeSpan ScanInterval = TimeSpan.FromDays(1);

        // Minimum recoverable disk space threshold in MB required to trigger the deletion prompt
        private const double MinimumCleanupThresholdMB = 500.0;

        // Native Windows Win32 API import to display a modal popup dialog over the game window
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

        // Win32 MessageBox constants
        private const uint MB_YESNO = 0x00000004;
        private const uint MB_ICONQUESTION = 0x00000020;
        private const uint MB_SYSTEMMODAL = 0x00001000;
        private const int IDYES = 6;

        private static bool _isRegistered = false;
        private static bool _hasStartedScan = false;

        // Shared static buffer to store active catalog hashes outside the IL2CPP MonoBehaviour
        private static HashSet<string> _activeHashes = null;
        private static byte[] _soundBundleBytes = null;
        private static bool _scanReady = false;

        /// <summary>
        /// Entry point to call during Plugin.Load(). Schedules a delayed startup worker 
        /// to ensure Unity graphics and domain loops complete before scanning disk space.
        /// </summary>
        public static void ScanAndPromptOnStartup()
        {
            if (_hasStartedScan) return;
            _hasStartedScan = true;

            // Dynamically register the custom MonoBehaviour with IL2CPP interop domain
            if (!_isRegistered)
            {
                ClassInjector.RegisterTypeInIl2Cpp<StartupWorker>();
                _isRegistered = true;
            }

            // Spawn a temporary runner GameObject to bridge execution onto Unity's frame loop
            GameObject host = new GameObject("TSKHook_CacheCleanerStarter");
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<StartupWorker>();
        }

        /// <summary>
        /// Reads the last scan timestamp from Cacher.CacheDir and determines if 24 hours have passed.
        /// </summary>
        private static bool ShouldRunScan()
        {
            try
            {
                if (!Directory.Exists(Cacher.CacheDir))
                {
                    Directory.CreateDirectory(Cacher.CacheDir);
                    return true;
                }

                string timestampFilePath = Path.Combine(Cacher.CacheDir, ScanTimestampFileName);
                if (!File.Exists(timestampFilePath))
                {
                    return true;
                }

                string timeText = File.ReadAllText(timestampFilePath)?.Trim();
                if (long.TryParse(timeText, out long lastScanUnixTime))
                {
                    DateTimeOffset lastScanTime = DateTimeOffset.FromUnixTimeSeconds(lastScanUnixTime);
                    TimeSpan elapsed = DateTimeOffset.UtcNow - lastScanTime;

                    if (elapsed < ScanInterval)
                    {
                        Plugin.Global.Log.LogMessage($"[CacheCleaner] Skipping scan. Last check was {elapsed.TotalHours:F1} hours ago (interval: {ScanInterval.TotalHours}h).");
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Global.Log.LogMessage($"[CacheCleaner] Error checking timestamp ({ex.Message}). Proceeding with scan.");
            }

            return true;
        }

        /// <summary>
        /// Updates the last scan timestamp file inside Cacher.CacheDir with current UTC Unix time.
        /// </summary>
        private static void UpdateLastScanTimestamp()
        {
            try
            {
                if (!Directory.Exists(Cacher.CacheDir))
                {
                    Directory.CreateDirectory(Cacher.CacheDir);
                }

                string timestampFilePath = Path.Combine(Cacher.CacheDir, ScanTimestampFileName);
                long currentUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                File.WriteAllText(timestampFilePath, currentUnixTime.ToString());
            }
            catch (Exception ex)
            {
                Plugin.Global.Log.LogMessage($"[CacheCleaner] Failed to save last scan timestamp: {ex.Message}");
            }
        }

        /// <summary>
        /// Static background fetch runner. Kept outside StartupWorker to prevent IL2CPP
        /// Interop from scanning async Task methods / closures and throwing reflection warnings.
        /// </summary>
        private static void ExecuteBackgroundFetch()
        {
            Task.Run(async () =>
            {
                // Check 24-hour interval threshold before proceeding
                if (!ShouldRunScan())
                {
                    return;
                }

                // Boot delay (5s) allows Unity's render window, graphics device, and main loop to settle
                await Task.Delay(5000);

                Plugin.Global.Log.LogMessage("Initiating asset cache scan...");

                var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                try
                {
                    // Ensure local cache directory exists
                    if (!Directory.Exists(Cacher.CacheDir))
                    {
                        Directory.CreateDirectory(Cacher.CacheDir);
                    }

                    string localJsonPath = Path.Combine(Cacher.CacheDir, LocalCatalogFileName);
                    string localHashPath = Path.Combine(Cacher.CacheDir, LocalHashFileName);

                    string jsonText = null;
                    bool needDownloadCatalog = true;

                    // 1. Fetch remote catalog hash string
                    string remoteHash = null;
                    try
                    {
                        remoteHash = (await WebClient.GetStringAsync(CatalogHash))?.Trim();
                    }
                    catch (Exception ex)
                    {
                        Plugin.Global.Log.LogMessage($"Remote hash fetch failed ({ex.Message}). Will try local catalog if available.");
                    }

                    // 2. Check local hash and json availability
                    if (File.Exists(localHashPath) && File.Exists(localJsonPath) && !string.IsNullOrEmpty(remoteHash))
                    {
                        string localHash = (File.ReadAllText(localHashPath))?.Trim();
                        if (string.Equals(localHash, remoteHash, StringComparison.Ordinal))
                        {
                            Plugin.Global.Log.LogMessage("Local catalog hash matches remote hash. Loading local catalog JSON.");
                            jsonText = File.ReadAllText(localJsonPath);
                            needDownloadCatalog = false;
                        }
                    }

                    // 3. Download fresh catalog if hash mismatched, files missing, or remote check updated
                    if (needDownloadCatalog)
                    {
                        jsonText = await WebClient.GetStringAsync(CatalogUrl);

                        if (!string.IsNullOrEmpty(jsonText))
                        {
                            File.WriteAllText(localJsonPath, jsonText);

                            if (!string.IsNullOrEmpty(remoteHash))
                            {
                                File.WriteAllText(localHashPath, remoteHash);
                            }
                        }
                    }

                    // 4. Parse 32-character hexadecimal Hash128 values from catalog JSON
                    if (!string.IsNullOrEmpty(jsonText))
                    {
                        MatchCollection matches = Regex.Matches(jsonText, @"\b[a-fA-F0-9]{32}\b");
                        for (int i = 0; i < matches.Count; i++)
                        {
                            hashes.Add(matches[i].Value.Trim());
                        }

                        Plugin.Global.Log.LogMessage($"Loaded {hashes.Count} active hashes from primary catalog.");
                    }
                }
                catch (Exception ex)
                {
                    // Fallback: If catalog fetch fails (offline/CDN error), scan evaluates based on last modified timestamps
                    Plugin.Global.Log.LogMessage($"Catalog fetch failed ({ex.Message}). Fallback to timestamp evaluation.");
                }

                byte[] soundBytes = null;
                try
                {
                    // Download sound catalog bundle bytes asynchronously on background thread
                    soundBytes = await WebClient.GetByteArrayAsync(CatalogSoundBundleUrl);
                }
                catch (Exception ex)
                {
                    Plugin.Global.Log.LogMessage($"Sound catalog download failed ({ex.Message}).");
                }

                // Update the last check timestamp after completing network checks
                UpdateLastScanTimestamp();

                // Handoff results to static fields and signal Update() on the main thread
                _activeHashes = hashes;
                _soundBundleBytes = soundBytes;
                _scanReady = true;
            });
        }

        public class StartupWorker : MonoBehaviour
        {
            public StartupWorker(IntPtr ptr) : base(ptr) { }

            public void Start()
            {
                // Kick off background fetch statically with no lambdas or delegates
                ExecuteBackgroundFetch();
            }

            public void Update()
            {
                // When background catalog fetch completes, execute disk evaluation on Unity's main thread
                if (_scanReady)
                {
                    _scanReady = false;

                    try
                    {
                        ExecuteScanAndPromptOnMainThread(_activeHashes, _soundBundleBytes);
                    }
                    finally
                    {
                        // ALWAYS destroy the temporary worker GameObject to avoid lingering memory
                        Destroy(gameObject);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private static void ExecuteScanAndPromptOnMainThread(HashSet<string> activeHashes, byte[] soundBundleBytes)
        {
            try
            {
                // Parse sound bundle on Main Thread from byte array
                if (soundBundleBytes != null && soundBundleBytes.Length > 0)
                {
                    try
                    {
                        Il2CppStructArray<byte> il2CppBytes = soundBundleBytes;
                        AssetBundle soundBundle = AssetBundle.LoadFromMemory(il2CppBytes);

                        if (soundBundle != null)
                        {
                            string[] allAssetNames = soundBundle.GetAllAssetNames();

                            if (allAssetNames != null && allAssetNames.Length > 0)
                            {
                                // Load using full asset path found in bundle ("Assets/AddressableAssetsData/TempCatalogFolder/catalog.json")
                                string catalogAssetPath = allAssetNames[0];
                                UnityEngine.Object rawAsset = soundBundle.LoadAsset(catalogAssetPath);

                                if (rawAsset != null)
                                {
                                    TextAsset catalogTextAsset = rawAsset.Cast<TextAsset>();
                                    if (catalogTextAsset != null)
                                    {
                                        string soundJson = catalogTextAsset.text;
                                        if (!string.IsNullOrEmpty(soundJson))
                                        {
                                            MatchCollection soundMatches = Regex.Matches(soundJson, @"\b[a-fA-F0-9]{32}\b");
                                            for (int i = 0; i < soundMatches.Count; i++)
                                            {
                                                activeHashes?.Add(soundMatches[i].Value.Trim());
                                            }

                                            Plugin.Global.Log.LogMessage($"Loaded {soundMatches.Count} active hashes from sound catalog.");
                                        }
                                    }
                                }
                            }

                            soundBundle.Unload(true);
                        }
                    }
                    catch (Exception ex)
                    {
                        Plugin.Global.Log.LogMessage($"Failed to parse sound catalog bundle: {ex.Message}");
                    }
                }

                Plugin.Global.Log.LogMessage($"Total hashes across all catalogs: {activeHashes?.Count ?? 0}");

                // Retrieve active cache path safely on Unity's main thread
                Cache currentCache = Caching.currentCacheForWriting;
                if (!currentCache.valid)
                {
                    if (Caching.cacheCount > 0) currentCache = Caching.GetCacheAt(0);
                    else return;
                }

                string path = currentCache.path;
                Plugin.Global.Log.LogMessage($"Root Cache Store: {path}");

                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;

                var outdatedFolders = new List<DirectoryInfo>();

                // Locate all Unity asset bundle payload markers recursively
                string[] dataFiles = Directory.GetFiles(path, "__data", SearchOption.AllDirectories);
                Plugin.Global.Log.LogMessage($"Discovered {dataFiles.Length} cached asset bundle files on disk.");

                var bundleGroups = new Dictionary<string, List<DirectoryInfo>>(StringComparer.OrdinalIgnoreCase);

                // Group version folders by their parent bundle family directory
                for (int i = 0; i < dataFiles.Length; i++)
                {
                    FileInfo fileInfo = new FileInfo(dataFiles[i]);
                    DirectoryInfo hashDirInfo = fileInfo.Directory; // Version folder
                    if (hashDirInfo == null || !hashDirInfo.Exists) continue;

                    DirectoryInfo parentBundleDir = hashDirInfo.Parent; // Family parent folder
                    if (parentBundleDir == null || !parentBundleDir.Exists) continue;

                    string parentPath = parentBundleDir.FullName;
                    if (!bundleGroups.ContainsKey(parentPath))
                    {
                        bundleGroups[parentPath] = new List<DirectoryInfo>();
                    }

                    bundleGroups[parentPath].Add(hashDirInfo);
                }

                Plugin.Global.Log.LogMessage($"Identified {bundleGroups.Count} distinct asset bundle families.");

                // Identify duplicate/outdated version folders within each bundle family
                foreach (var kvp in bundleGroups)
                {
                    List<DirectoryInfo> versionFolders = kvp.Value;

                    // Skip single-version bundles to prevent deleting local fallback cache before game downloads the update
                    if (versionFolders.Count <= 1) continue;

                    // Sort newest write time first as default fallback
                    versionFolders.Sort((a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));

                    // Layer 1: Validate active folder against the remote catalog Hash128 entries
                    DirectoryInfo activeFolder = null;
                    if (activeHashes != null && activeHashes.Count > 0)
                    {
                        for (int v = 0; v < versionFolders.Count; v++)
                        {
                            if (activeHashes.Contains(versionFolders[v].Name.Trim()))
                            {
                                activeFolder = versionFolders[v];
                                break;
                            }
                        }
                    }

                    // Layer 2: Fallback to the newest modified folder if hash is missing from catalog
                    if (activeFolder == null)
                    {
                        activeFolder = versionFolders[0];
                    }

                    // Collect outdated folders for deletion
                    for (int v = 0; v < versionFolders.Count; v++)
                    {
                        DirectoryInfo targetFolder = versionFolders[v];

                        // Skip active bundle folder
                        if (string.Equals(targetFolder.FullName, activeFolder.FullName, StringComparison.OrdinalIgnoreCase))
                            continue;

                        // Safety check: Skip folders currently locked by active Unity process file streams
                        if (File.Exists(Path.Combine(targetFolder.FullName, "__lock")))
                            continue;

                        outdatedFolders.Add(targetFolder);
                    }
                }

                if (outdatedFolders.Count == 0)
                {
                    Plugin.Global.Log.LogMessage("Cache scan complete. No old asset versions found.");
                    return;
                }

                // Calculate total disk size of candidates in MB
                long totalBytes = 0;
                foreach (var folder in outdatedFolders)
                {
                    totalBytes += GetDirectorySize(folder);
                }

                double totalMB = totalBytes / (1024.0 * 1024.0);

                Plugin.Global.Log.LogMessage($"Found {outdatedFolders.Count} outdated version folders ({totalMB:F2}MB).");

                // Threshold Check: Only prompt user if recoverable space exceeds configured limit (100 MB)
                if (totalMB < MinimumCleanupThresholdMB)
                {
                    Plugin.Global.Log.LogMessage($"Threshold requirement not met ({totalMB:F2}MB/{MinimumCleanupThresholdMB}MB). Cleanup skipped.");
                    return;
                }

                // Prompt user for cleanup via native modal dialog box
                string promptTitle = "[TSKHook] Asset Cache Cleaner";
                string promptMessage = $"Found {outdatedFolders.Count} outdated asset bundle file(s) in cache.\n\n" +
                                       $"Space to free: {totalMB:F2} MB\n\n" +
                                       $"Do you want to delete these old asset files now?";

                int dialogResult = MessageBox(IntPtr.Zero, promptMessage, promptTitle, MB_YESNO | MB_ICONQUESTION | MB_SYSTEMMODAL);

                if (dialogResult == IDYES)
                {
                    int deletedCount = 0;
                    foreach (var folder in outdatedFolders)
                    {
                        if (SafeDeleteDirectory(folder))
                        {
                            deletedCount++;
                        }
                    }

                    Plugin.Global.Log.LogMessage($"Cleanup complete. Successfully deleted {deletedCount}/{outdatedFolders.Count} old asset folders.");
                }
                else
                {
                    Plugin.Global.Log.LogMessage("User cancelled cache cleanup.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Global.Log.LogMessage($"Error during cache scan/prompt: {ex.Message}");
            }
        }

        /// <summary>
        /// Robust directory deletion that strips read-only attributes and handles locked files gracefully.
        /// </summary>
        private static bool SafeDeleteDirectory(DirectoryInfo dir)
        {
            if (dir == null || !dir.Exists) return false;

            try
            {
                // Remove read-only attributes recursively from all subfiles before deletion
                foreach (var file in dir.GetFiles("*", SearchOption.AllDirectories))
                {
                    if (file.IsReadOnly)
                    {
                        file.IsReadOnly = false;
                    }
                }

                dir.Delete(true);
                dir.Refresh();
                return !dir.Exists;
            }
            catch (Exception ex)
            {
                Plugin.Global.Log.LogMessage($"[WARNING] Failed to delete directory '{dir.Name}': {ex.Message}");
                return false;
            }
        }

        private static long GetDirectorySize(DirectoryInfo dir)
        {
            try
            {
                return dir.GetFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
            }
            catch
            {
                return 0;
            }
        }
    }
}
