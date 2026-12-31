[CmdletBinding()]
param(
    [Parameter(Mandatory, ParameterSetName='Build')]
    [string] $AssetBundleRoot,
    [Parameter(ParameterSetName='Build')]
    [string] $GamePath,
    [Parameter(ParameterSetName='Build')]
    [switch] $NoRestore,
    [Parameter(Mandatory, ParameterSetName='Localization')]
    [switch] $LocalizationOnly,
    [string] $WindowsLocalizationZip,
    [string] $AndroidLocalizationZip
)

$ErrorActionPreference = 'Stop'
$release = Join-Path $PSScriptRoot 'bin/Release'
$build = Join-Path $release 'net6.0'
$dist = Join-Path $release 'distribution'
$manifestPath = Join-Path $PSScriptRoot 'update.json'

function Get-LocalizationContentHash([string] $Path) {
    $prefix = 'BepInEx/plugins/Localization/'
    $checksums = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName
            if ($name -cin @('BepInEx/', 'BepInEx/plugins/', $prefix, "${prefix}bundles/")) { continue }
            if (!$name.StartsWith($prefix, [StringComparison]::Ordinal)) { throw "Unexpected ZIP path $name" }
            $file = $name.Substring($prefix.Length)
            if ($file -cnotmatch '\A(manifest\.json|bundles/[a-f0-9]{32}\.bundle)\z' -or $entry.Length -eq 0) {
                throw "Invalid localization file $file"
            }
            $stream = $entry.Open()
            try { $checksums.Add($file, [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant()) }
            finally { $stream.Dispose() }
        }

        if (!$checksums.ContainsKey('manifest.json') -or $checksums.Count -lt 2) {
            throw 'The ZIP needs manifest.json and at least one bundle.'
        }
        $lines = foreach ($pair in $checksums.GetEnumerator()) { "$($pair.Value)  $($pair.Key)`n" }
        return [Convert]::ToHexString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join ''))).ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
        $archive.Dispose()
    }
}

if ($LocalizationOnly -and !$WindowsLocalizationZip -and !$AndroidLocalizationZip) {
    throw 'Supply -WindowsLocalizationZip, -AndroidLocalizationZip or both with -LocalizationOnly.'
}

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$core = $manifest.files | Where-Object name -eq 'TSKHook.dll'
$font = $manifest.files | Where-Object name -eq 'notosanscjktc'
$version = $core.version

$archives = [ordered]@{
    android_localization = @{ Path = $AndroidLocalizationZip; Name = 'TSKHook-Localization-Android-zh-TW.zip' }
    windows_localization = @{ Path = $WindowsLocalizationZip; Name = 'TSKHook-Localization-Windows-zh-TW.zip' }
}
$packs = [ordered]@{}
foreach ($key in $archives.Keys) {
    $archive = $archives[$key]
    if (!$archive.Path) { continue }
    $zip = Get-Item -LiteralPath $archive.Path
    if ($zip.Extension -ne '.zip') { throw "Expected a ZIP for $key." }
    if ($zip.Name -ne $archive.Name -and $zip.Name -in $archives.Values.Name) {
        throw "Wrong platform ZIP for $key."
    }
    if ($zip.FullName -in $packs.Values.Zip.FullName) {
        throw 'Windows and Android require separate localization ZIPs.'
    }

    $packs[$key] = @{
        Zip = $zip
        Name = $archive.Name
        ContentHash = Get-LocalizationContentHash $zip.FullName
    }
}

if (!$LocalizationOnly) {
    $windowsFont = Join-Path $AssetBundleRoot 'StandaloneWindows64/notosanscjktc'
    $androidFont = Join-Path $AssetBundleRoot 'Android/notosanscjktc'
    foreach ($path in $windowsFont, $androidFont) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing Unity font bundle $path" }
    }

    $buildArgs = @()
    if ($NoRestore) { $buildArgs += '--no-restore' }
    if ($GamePath) { $buildArgs += "-p:GamePath=$GamePath" }
    dotnet build (Join-Path $PSScriptRoot 'TSKHook.sln') --configuration Release @buildArgs
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    $version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $build 'TSKHook.dll')).Version.ToString(3)
}

$baseUrl = "https://github.com/TSKModding/TSKHook/releases/download/v$version"
New-Item -ItemType Directory -Force -Path $dist | Out-Null

if (!$LocalizationOnly) {
    Copy-Item -LiteralPath (Join-Path $build 'TSKHook.dll'), (Join-Path $build 'TSKHook.Updater.dll') -Destination $dist
    Copy-Item -LiteralPath $windowsFont -Destination (Join-Path $dist 'notosanscjktc')
    Copy-Item -LiteralPath $androidFont -Destination (Join-Path $dist 'notosanscjktc-android')

    foreach ($file in $core, $font) {
        $file.version = $version
        $file.download_url = "$baseUrl/$($file.name)"
        $file.hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $dist $file.name)).Hash.ToLowerInvariant()
    }

    $manifest.android.notosanscjktc.download_url = "$baseUrl/notosanscjktc-android"
    $manifest.android.notosanscjktc.hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $dist 'notosanscjktc-android')).Hash.ToLowerInvariant()
}

foreach ($key in $packs.Keys) {
    $zip = $packs[$key].Zip
    $name = $packs[$key].Name
    $target = Join-Path $dist $name
    if ($zip.FullName -ne $target) { Copy-Item -LiteralPath $zip.FullName -Destination $target }
    $pack = [ordered]@{
        download_url = "$baseUrl/$name"
        hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
        content_hash = $packs[$key].ContentHash
    }
    $manifest | Add-Member -NotePropertyName $key -NotePropertyValue $pack -Force
}

$json = ($manifest | ConvertTo-Json -Depth 6) + [Environment]::NewLine
[IO.File]::WriteAllText($manifestPath, $json, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath $manifestPath -Destination $dist

Write-Host "Prepared TSKHook v$version in $dist"
