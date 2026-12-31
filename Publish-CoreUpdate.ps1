#requires -Version 7.2
<#
.SYNOPSIS
Rebuild the shared TSKHook core and refresh an existing release on both hosts.
.DESCRIPTION
The default run builds and verifies both packages locally. Use -Publish to
replace the four assets and push a signed checksum commit to both v2 branches.
#>
[CmdletBinding()]
param(
    [switch] $Publish,
    [string] $GamePath,
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$repo = 'TSKModding/TSKHook'
$branch = 'v2'
$coreName = 'TSKHook.dll'
$pluginPath = "BepInEx/plugins/$coreName"
$manifestPath = Join-Path $PSScriptRoot 'update.json'
$releaseDir = Join-Path $PSScriptRoot 'bin/Release'
$dist = Join-Path $releaseDir 'distribution'
$runId = [guid]::NewGuid().ToString('N').Substring(0, 12)
$work = Join-Path $releaseDir "core-update-$runId"
$client = [Net.Http.HttpClient]::new()
$client.Timeout = [TimeSpan]::FromMinutes(3)

function Invoke-Git {
    $result = git @args
    if ($LASTEXITCODE) { throw "git $($args[0]) failed." }
    return $result
}

function Assert-Checkout {
    if ((Invoke-Git branch --show-current) -cne $branch -or (Invoke-Git rev-parse HEAD) -ne $base) {
        throw "Expected the original checkout on $branch."
    }

    $changes = Invoke-Git status --porcelain --untracked-files=all -- Core Updater TSKHook.sln config.json update.json 'Directory.*' global.json
    if ($changes) { throw "Commit or set aside pending build inputs first: $changes" }

    foreach ($site in $sites) {
        $ref = Invoke-Git ls-remote --exit-code $site.Remote "refs/heads/$branch"
        if (($ref -split '\s+')[0] -ne $base) { throw "$($site.Remote)/$branch differs from local HEAD." }
    }
}

function Get-Sha256([string] $Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-ZipContents([string] $Path) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.Name -ieq $coreName -and $entry.FullName -cne $pluginPath) {
                throw "Unexpected core path in ZIP: $($entry.FullName)"
            }

            $stream = $entry.Open()
            try { $files.Add($entry.FullName, [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant()) }
            finally { $stream.Dispose() }
        }

        if (!$files.ContainsKey($pluginPath)) { throw "Missing $pluginPath in $Path." }
        return $files
    }
    finally {
        $sha.Dispose()
        $zip.Dispose()
    }
}

function Update-Package([string] $Original, [string] $Output) {
    $expected = Get-ZipContents $Original
    if ($expected[$pluginPath] -cne $oldHash) { throw "$Original disagrees with update.json." }

    [IO.File]::Copy($Original, $Output)
    $zip = [IO.Compression.ZipFile]::Open($Output, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry($pluginPath)
        $stream = $entry.Open()
        try {
            $stream.SetLength(0)
            $stream.Write([IO.File]::ReadAllBytes($binary))
        }
        finally { $stream.Dispose() }

        $entry.LastWriteTime = [IO.File]::GetLastWriteTime($binary)
    }
    finally { $zip.Dispose() }

    $expected[$pluginPath] = $newHash
    $actual = Get-ZipContents $Output
    if ($actual.Count -ne $expected.Count) { throw "ZIP entry count changed in $Output." }
    foreach ($name in $expected.Keys) {
        if ($actual[$name] -cne $expected[$name]) { throw "ZIP verification failed for $name in $Output." }
    }
    Write-Host "Verified all $($actual.Count) entries in $Output"
}

function Get-GiteaHeaders([uri] $Remote) {
    # Keep credentials in memory and send them only to this remote's API.
    $lines = "url=$($Remote.AbsoluteUri)" + [Environment]::NewLine + [Environment]::NewLine
    $credential = $lines | git credential fill
    if ($LASTEXITCODE) { throw 'Cannot read the Gitea Git credential.' }
    $fields = @{}
    foreach ($line in $credential) {
        if ($line -match '^([^=]+)=(.*)$') { $fields[$Matches[1]] = $Matches[2] }
    }
    if (!$fields.password) { throw 'Missing Gitea credential.' }

    $basic = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("$($fields.username):$($fields.password)"))
    foreach ($auth in "Basic $basic", "token $($fields.password)") {
        $headers = @{ Authorization = $auth }
        $url = "$($Remote.GetLeftPart('Authority'))/api/v1/repos/$repo"
        $info = Invoke-RestMethod -Uri $url -Headers $headers -MaximumRedirection 0 -TimeoutSec 30 -SkipHttpErrorCheck -StatusCodeVariable status
        if ($status -eq 200 -and $info.full_name -ceq $repo -and $info.permissions.push) { return $headers }
    }
    throw 'The Gitea credential needs repository write access.'
}

function Get-Release($Site) {
    $release = Invoke-RestMethod -Uri "$($Site.Api)/tags/$tag" -Headers $Site.Headers -MaximumRedirection 0 -TimeoutSec 30
    if (!$release.id -or $release.tag_name -cne $tag -or $release.draft -or $release.immutable) {
        throw "Expected a published, mutable $tag release on $($Site.Name)."
    }
    if ($Site.Id -and $release.id -ne $Site.Id) { throw "$($Site.Name) release changed." }
    return $release
}

function Get-Asset($Release, [string] $Name) {
    $items = @($Release.assets | Where-Object name -ceq $Name)
    if ($items.Count -ne 1) { throw "Expected exactly one $Name on release $($Release.id)." }
    return $items[0]
}

function Save-Download([string] $Url, [string] $Path) {
    $stream = $client.GetStreamAsync($Url).GetAwaiter().GetResult()
    try {
        $output = [IO.File]::Create($Path)
        try { $stream.CopyTo($output) }
        finally { $output.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Test-Download($Item, [string] $Name) {
    $url = "$($Item.Site.Download)/$Name"
    $path = Join-Path $work 'download.tmp'
    for ($attempt = 1; $attempt -le 4; $attempt++) {
        try {
            Save-Download $url $path
            if ((Get-Sha256 $path) -ceq $Item.Hash) { return }
            throw "Unexpected checksum for $url."
        }
        catch {
            if ($attempt -eq 4) { throw }
            Write-Warning "Retrying $Name on $($Item.Site.Name) after a failed download or checksum mismatch."
            Start-Sleep -Seconds (3 * $attempt)
        }
    }
}

function Send-Asset($Item) {
    $site = $Item.Site
    $path = "$($site.Id)/assets?name=$($Item.Stage)"
    $options = @{ Method = 'Post'; Headers = $site.Headers; MaximumRedirection = 0; TimeoutSec = 300 }
    if ($site.Name -eq 'GitHub') {
        $mime = if ($Item.Name -eq $coreName) { 'application/x-msdownload' } else { 'application/x-zip-compressed' }
        $url = "https://uploads.github.com/repos/$repo/releases/$path"
        return Invoke-RestMethod @options -Uri $url -ContentType $mime -InFile $Item.File
    }

    $form = @{ attachment = Get-Item -LiteralPath $Item.File }
    return Invoke-RestMethod @options -Uri "$($site.Api)/$path" -Form $form
}

function Set-AssetName($Site, [long] $Id, [string] $Name) {
    $url = "$($Site.Assets)/$Id"
    $json = @{ name = $Name } | ConvertTo-Json -Compress
    $options = @{ Headers = $Site.Headers; MaximumRedirection = 0; TimeoutSec = 30 }
    $asset = Invoke-RestMethod @options -Method Patch -Uri $url -ContentType 'application/json' -Body $json
    if ($asset.id -ne $Id -or $asset.name -cne $Name) { throw "Failed renaming asset $Id to $Name." }
}

function Remove-ReleaseAsset($Site, [long] $Id) {
    $url = "$($Site.Assets)/$Id"
    Invoke-RestMethod -Method Delete -Uri $url -Headers $Site.Headers -MaximumRedirection 0 -TimeoutSec 30 | Out-Null
}

function Restore-Asset($Item) {
    # Re-read the IDs even after a timeout. The server may have completed the rename.
    $release = Get-Release $Item.Site
    $original = $release.assets | Where-Object id -eq $Item.OldId
    $uploaded = $release.assets | Where-Object { $_.id -eq $Item.NewId -or $_.name -ceq $Item.Stage }
    if ($original.name -cnotin $Item.Name, $Item.Backup) { throw "Unexpected original asset $($Item.OldId)." }

    if ($uploaded.name -ceq $Item.Name) { Set-AssetName $Item.Site $uploaded.id $Item.Stage }
    if ($original.name -ceq $Item.Backup) { Set-AssetName $Item.Site $original.id $Item.Name }
    if ($uploaded.id) { Remove-ReleaseAsset $Item.Site $uploaded.id }
}

function Assert-AssetIds([switch] $Switched) {
    foreach ($site in $sites) {
        $current = Get-Release $site
        foreach ($item in $items.Where({ $_.Site -eq $site })) {
            $oldName = if ($Switched) { $item.Backup } else { $item.Name }
            $newName = if ($Switched) { $item.Name } else { $item.Stage }
            if ((Get-Asset $current $oldName).id -ne $item.OldId -or
                (Get-Asset $current $newName).id -ne $item.NewId) {
                throw "Unexpected release assets on $($site.Name)."
            }
        }
    }
}

function Publish-Assets {
    $attempted = [Collections.Generic.List[object]]::new()
    $manifestWritten = $false
    try {
        foreach ($item in $items) {
            Write-Host "Staging $($item.Name) on $($item.Site.Name)"
            $attempted.Add($item)
            $upload = Send-Asset $item
            if (!$upload.id -or $upload.name -cne $item.Stage) { throw "Unexpected upload for $($item.Stage)." }
            $item.NewId = $upload.id
            Test-Download $item $item.Stage
        }

        Assert-Checkout
        Assert-AssetIds

        # Switch ZIPs first, then the two DLLs used by the updater.
        foreach ($item in $items) {
            Write-Host "Replacing $($item.Name) on $($item.Site.Name)"
            Set-AssetName $item.Site $item.OldId $item.Backup
            Set-AssetName $item.Site $item.NewId $item.Name
            Test-Download $item $item.Name
        }

        Assert-Checkout
        [IO.File]::Copy($stagedManifest, $manifestPath, $true)
        $manifestWritten = $true
        Invoke-Git commit -S --only -m "Update the TSKHook $version core checksum for $($base.Substring(0, 12))" -- update.json | Out-Host
    }
    catch {
        if ($manifestWritten) {
            if ((Invoke-Git rev-parse HEAD) -ne $base) { throw }
            if ((Get-Sha256 $manifestPath) -eq (Get-Sha256 $stagedManifest)) {
                [IO.File]::WriteAllBytes($manifestPath, $originalManifest)
            }
        }

        $attempted.Reverse()
        foreach ($item in $attempted) {
            try { Restore-Asset $item }
            catch { Write-Warning "Check $($item.Site.Name) $($item.Name) and $($item.Backup) manually. $_" }
        }
        throw
    }

    # Never revert live files once either branch might point at the new checksum.
    $commit = Invoke-Git rev-parse HEAD
    Invoke-Git verify-commit $commit
    if ((Invoke-Git rev-parse 'HEAD^') -ne $base -or
        (Invoke-Git rev-parse HEAD:update.json) -ne (Invoke-Git hash-object --path=update.json $stagedManifest) -or
        ((Invoke-Git diff --name-only $base $commit) -join ',') -cne 'update.json') {
        throw "Check the signed manifest commit $commit before pushing."
    }

    foreach ($site in $sites) {
        try {
            Invoke-Git push --no-follow-tags $site.Remote "$($commit):refs/heads/$branch" | Out-Host
            $ref = Invoke-Git ls-remote --exit-code $site.Remote "refs/heads/$branch"
            if (($ref -split '\s+')[0] -ne $commit) { throw "Unexpected remote commit." }
        }
        catch {
            Write-Warning "Verify both v2 branches. For each missing push, run git push --no-follow-tags <remote> $($commit):refs/heads/$branch"
            throw
        }
    }

    Assert-AssetIds -Switched
    foreach ($item in $items) { Remove-ReleaseAsset $item.Site $item.OldId }

    foreach ($site in $sites) {
        $current = Get-Release $site
        foreach ($item in $items.Where({ $_.Site -eq $site })) {
            if ((Get-Asset $current $item.Name).id -ne $item.NewId -or $item.OldId -in $current.assets.id) {
                throw "Check final assets on $($site.Name)."
            }
        }
    }
    Write-Host "Published signed manifest $commit on both hosts."
}

Push-Location -LiteralPath $PSScriptRoot
$keepWork = $false
$workDir = $null
try {
    $base = Invoke-Git rev-parse HEAD
    $originalManifest = [IO.File]::ReadAllBytes($manifestPath)
    $raw = [Text.Encoding]::UTF8.GetString($originalManifest)
    $manifest = $raw | ConvertFrom-Json
    $core = @($manifest.files | Where-Object name -ceq $coreName)
    if ($core.Count -ne 1 -or $null -eq $manifest.android -or $manifest.android.$coreName) {
        throw 'Expected one shared TSKHook.dll entry for Windows and Android.'
    }

    $version = $core[0].version
    $oldHash = $core[0].hash
    $tag = "v$version"
    $zipName = "TSKHook_$tag.zip"
    $github = "https://github.com/$repo"
    if ($version -notmatch '^\d+\.\d+\.\d+$' -or $core[0].download_path -cne $coreName -or
        $core[0].download_url -cne "$github/releases/download/$tag/$coreName" -or
        $oldHash -cnotmatch '^[a-f0-9]{64}$' -or [regex]::Matches($raw, $oldHash).Count -ne 1) {
        throw 'Unexpected core manifest. Check update.json before replacing any files.'
    }

    $origin = Invoke-Git remote get-url --push --all origin
    $mirror = Invoke-Git remote get-url --push --all self_git
    if (@($origin).Count -ne 1 -or @($mirror).Count -ne 1 -or
        $origin -notin $github, "$github.git" -or $mirror -notmatch "^https://[^/@?#]+/$repo(\.git)?$") {
        throw "Expected HTTPS origin and self_git push URLs for $repo."
    }

    $gitea = ([uri]$mirror).GetLeftPart('Authority')
    $sites = @(
        @{ Name = 'Gitea'; Remote = 'self_git'; Api = "$gitea/api/v1/repos/$repo/releases"
           Download = "$gitea/$repo/releases/download/$tag"; Headers = @{} }
        @{ Name = 'GitHub'; Remote = 'origin'; Api = "https://api.github.com/repos/$repo/releases"
           Download = "$github/releases/download/$tag"; Headers = @{} }
    )
    if ($Publish) {
        Assert-Checkout
        $sites[0].Headers = Get-GiteaHeaders $mirror
        $token = gh auth token --hostname github.com
        if ($LASTEXITCODE -or !$token) { throw 'Sign in to github.com with gh first.' }
        $sites[1].Headers = @{ Authorization = "Bearer $token" }
    }

    $buildArgs = @('build', 'TSKHook.sln', '--configuration', 'Release', '--no-incremental')
    if ($NoRestore) { $buildArgs += '--no-restore' }
    else { $buildArgs += '-p:RestoreIgnoreFailedSources=true' }
    if ($GamePath) { $buildArgs += "-p:GamePath=$GamePath" }
    dotnet @buildArgs
    if ($LASTEXITCODE) { throw 'Release build failed.' }

    $workDir = New-Item -ItemType Directory -Path $work
    $binary = Join-Path $work $coreName
    [IO.File]::Copy((Join-Path $releaseDir "net6.0/$coreName"), $binary)
    $assembly = [Reflection.AssemblyName]::GetAssemblyName($binary)
    if ($assembly.Name -cne 'TSKHook' -or $assembly.Version.ToString(3) -ne $version) {
        throw "The rebuilt assembly must match $tag."
    }

    $newHash = Get-Sha256 $binary
    Write-Host "$tag core SHA-256 $newHash"
    $stagedManifest = Join-Path $work 'update.json'
    [IO.File]::WriteAllText($stagedManifest, $raw.Replace($oldHash, $newHash), [Text.UTF8Encoding]::new($false))

    $items = foreach ($site in $sites) {
        $release = Get-Release $site
        $site.Id = $release.id
        # GitHub scopes edits and deletions to the repository. Gitea also needs the release ID.
        $site.Assets = if ($site.Name -eq 'GitHub') {
            "$($site.Api)/assets"
        }
        else {
            "$($site.Api)/$($site.Id)/assets"
        }
        $coreAsset = Get-Asset $release $coreName
        $zipAsset = Get-Asset $release $zipName

        $oldDll = Join-Path $work "$($site.Name)-original.dll"
        $oldZip = Join-Path $work "$($site.Name)-original.zip"
        $newZip = Join-Path $work "$($site.Name)-new.zip"
        Save-Download "$($site.Download)/$($coreName)?baseline=$runId" $oldDll
        Save-Download "$($site.Download)/$($zipName)?baseline=$runId" $oldZip
        if ((Get-Sha256 $oldDll) -cne $oldHash -or ($coreAsset.digest -and $coreAsset.digest -ne "sha256:$oldHash") -or
            ($zipAsset.digest -and $zipAsset.digest -ne "sha256:$(Get-Sha256 $oldZip)")) {
            throw "Unexpected original assets on $($site.Name)."
        }

        Update-Package $oldZip $newZip
        [pscustomobject]@{
            Site = $site; Name = $zipName; File = $newZip; Hash = Get-Sha256 $newZip
            OldId = $zipAsset.id; NewId = $null; Stage = "new-$runId-$zipName"; Backup = "old-$runId-$zipName"
        }
        [pscustomobject]@{
            Site = $site; Name = $coreName; File = $binary; Hash = $newHash
            OldId = $coreAsset.id; NewId = $null; Stage = "new-$runId-$coreName"; Backup = "old-$runId-$coreName"
        }
    }
    $items = $items | Sort-Object -Stable { $_.Name -eq $coreName }

    if (!$Publish) {
        Write-Host 'Preview complete. Run with -Publish to replace the assets and push update.json.'
        return
    }
    if ($oldHash -ceq $newHash) {
        Write-Host 'Both releases already contain this build.'
        return
    }

    $keepWork = $true
    Publish-Assets

    $null = New-Item -ItemType Directory -Path $dist -Force
    Copy-Item -LiteralPath $binary, $stagedManifest -Destination $dist
    Copy-Item -LiteralPath (Join-Path $work 'Gitea-new.zip') -Destination (Join-Path $dist $zipName)
    $keepWork = $false
}
finally {
    $client.Dispose()
    Pop-Location
    if ($keepWork) {
        Write-Warning "Retained recovery files in $work. Check both v2 branches and assets containing $runId before retrying."
    }
    elseif ($workDir -and $workDir.FullName -eq $work -and !$workDir.LinkType) {
        foreach ($file in $workDir.GetFiles()) { $file.Delete() }
        $workDir.Delete()
    }
}
