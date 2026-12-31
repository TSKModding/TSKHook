# TSKHook for Windows and Android

Both targets load the same .NET 6 `TSKHook.Updater.dll` and `TSKHook.dll`. Build them once against the desktop TSK interop assemblies. The game supplies its own interop assemblies on each platform.

## Preparing a release

Set the core version in `Core/TSKHook.Core.csproj`. Use a recent .NET SDK and PowerShell 7. Set `$gamePath` to the Windows game directory containing `BepInEx/interop` and `$assetBundles` to the Unity output directory containing `StandaloneWindows64` and `Android`.

```powershell
./Prepare-Release.ps1 -GamePath $gamePath -AssetBundleRoot $assetBundles
```

You can omit `-GamePath` if the game is installed in `Twinkle_StarKnightsX` under your Windows profile.

The script builds Release, reads the two prebuilt Unity bundles, stages files in `bin/Release/distribution`, and regenerates the repository's `update.json` from the exact staged files. It does not publish anything. Use `-NoRestore` if the NuGet packages have already been restored.

| Distribution file | Windows plugin directory | Android plugin directory |
| --- | --- | --- |
| `TSKHook.Updater.dll` | `TSKHook.Updater.dll` | `TSKHook.Updater.dll` |
| `TSKHook.dll` | `TSKHook.dll` | `TSKHook.dll` |
| `notosanscjktc` | `font/notosanscjktc` | |
| `notosanscjktc-android` | | `font/notosanscjktc` |

For a standalone APK, put the Android column under `BepInEx/plugins/` in `assets/bep-runtime.zip` and regenerate the standalone extraction ID. Bundling the core and font lets a fresh install work offline. Android uses the prebuilt TMP atlas, so include the required glyphs when building that bundle. Optional local story overrides go in `plugins/translation/` on Android and in the existing game-relative `translation/` directory on Windows.

## Refreshing the core on an existing release

Use PowerShell 7.2 or later from the public checkout. The script reads the version from `update.json` and expects `TSKHook.dll` and `TSKHook_v<version>.zip` on both releases. It uses the HTTPS remotes `origin` (GitHub) and `self_git` (Gitea) for `TSKModding/TSKHook`.

```powershell
# Preview the rebuild and check both downloads without publishing
./Publish-CoreUpdate.ps1

# Rebuild, publish both packages and push the signed manifest
./Publish-CoreUpdate.ps1 -Publish
```

Both commands accept `-GamePath` and `-NoRestore`. Restore can continue with warnings if a feed is unreachable and all required packages are available. Use `-NoRestore` to reuse an existing restore.

Publishing requires local `v2` and both remote `v2` branches at the same commit, clean build inputs and manifest, Git signing, GitHub CLI authentication and a Gitea Git credential with release write access.

The script checks the old DLL against the manifest, updates `BepInEx/plugins/TSKHook.dll` in each host’s own ZIP, and verifies every entry. It stages and downloads the four replacements before switching filenames. Once the live downloads match, it signs and pushes only the core checksum change. Tags, the updater and localization assets stay unchanged. The local `bin/Release/distribution` folder receives the DLL, manifest and Gitea ZIP.

If an upload or rename fails, the script attempts to restore the original assets. If a push fails, check both branches and finish pushing the same signed commit using the command printed by the script. Keep the recovery folder and the release backups named `old-<runId>-*` until both branches and downloads match. Remove only that run’s backups after verifying them.

## Updating

Publish the staged assets under the matching `v<version>` release, then publish [update.json](https://raw.githubusercontent.com/TSKModding/TSKHook/v2/update.json) at the root of the `v2` branch of `TSKModding/TSKHook`. Rebuilding can change the DLL digest. Use the same artifacts that generated the manifest.

The `files` list keeps the desktop format. The `android` map overrides the download URL and SHA-256 for a named file while keeping its destination. An empty map means all files are shared. Android ignores manifests without the map to avoid installing desktop-only releases.

The updater reads each full HTTPS `download_url` directly from `update.json`. It checks each file before replacing it, then starts the core on the Unity thread. A failed download leaves the old file intact. Windows waits at startup. Android runs the check in the background and starts the core after the check completes. Changes to the updater itself require distributing a new bootstrap DLL. The manifest is fetched over HTTPS and has no independent signature.

## Windows and Android UI localization

Install `TSKHook.Updater.dll` 2.0.0 or later once in `BepInEx/plugins/` on Windows. The same DLL works on Android. APKs with updater 1.1.0 already support Android packs. Keep the core and Android font in the APK and omit `BepInEx/plugins/Localization`.

The shared manifest has optional `windows_localization` and `android_localization` entries. Each platform reads only its own entry. If it is absent, the updater leaves the local UI files in place. The release script uses stable filenames for each platform. The updater detects changes through the checksums in the manifest.

Each ZIP contains only `BepInEx/plugins/Localization/manifest.json` and `BepInEx/plugins/Localization/bundles/<32 hex digits>.bundle` files for that platform. Exclude the local `.TSKHook.pack` receipt. For a UI-only release, use PowerShell 7.2 or later and supply either ZIP or both.

```powershell
$windows = './bin/Release/distribution/TSKHook-Localization-Windows-zh-TW.zip'
$android = './bin/Release/distribution/TSKHook-Localization-Android-zh-TW.zip'
./Prepare-Release.ps1 -LocalizationOnly -WindowsLocalizationZip $windows -AndroidLocalizationZip $android
```

The script copies the supplied ZIPs to `bin/Release/distribution` and writes their full HTTPS URLs under the existing GitHub release for the core version. Omit a platform's ZIP to preserve its entry. For a full release, pass the ZIP parameters alongside `-AssetBundleRoot` instead of `-LocalizationOnly`. Upload the archives first, then the new `update.json`. The script does not publish files.

The script generates both SHA-256 values automatically. `hash` verifies the downloaded ZIP. `content_hash` identifies the extracted files by their relative names and SHA-256 values, so repacking identical files does not trigger another download.

Both platforms check for missing or changed files before loading the core. The updater recognizes matching manual installations and files installed by older APKs, even without a receipt. It checks only the selected bundles because the catalog lists additional optional assets. A matching local receipt avoids reading every bundle on each start. The updater verifies the archive SHA-256 and the extracted file checksums before switching directories. It removes the temporary ZIP. A failed update uses the existing pack. A fresh offline installation uses the original UI until a download succeeds. UI text dictionaries continue to update separately.
