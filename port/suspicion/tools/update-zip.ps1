<#
.SYNOPSIS
  Stages the Suspicion VI release zip and publishes it (plus .sha256 + SHA256SUMS.txt)
  to GitHub Releases with a body regenerated from the real build hashes.
.DESCRIPTION
  1. Runs tools\stage-ship.ps1 (VERSION marker, allowlist, SHA256SUMS.txt, deterministic zip).
  2. Verifies SHA256SUMS.txt against the ship folder and the zip entry list.
  3. Generates the release body from the actual zip / launcher / native / engine hashes and sizes.
  4. Pushes tag v<version> if missing and creates/updates the GitHub release via REST, replacing
     the three assets (names are immutable on GitHub) and asserting the uploaded zip digest.
  Token: read from $env:GITHUB_TOKEN only; never logged. Use -SkipUpload for a local dry run.
.EXAMPLE
  $env:GITHUB_TOKEN = '<token>'; pwsh -NoProfile -File tools\update-zip.ps1
  pwsh -NoProfile -File tools\update-zip.ps1 -SkipUpload
#>
param(
    [switch]$SkipUpload,
    [switch]$SkipStage,
    [switch]$AllowDirty,
    [string]$ZipPath = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent (Split-Path -Parent $root)
$owner = 'AedennW'
$repoName = 'suspicion-vi'
$slug = "$owner/$repoName"

# --- version (single source: Brand.cs) ---
$brandPath = Join-Path $root 'launcher-src\SuspicionLauncher\Brand.cs'
$brandText = Get-Content -LiteralPath $brandPath -Raw
$vm = [regex]::Match($brandText, 'public\s+const\s+string\s+Version\s*=\s*"([^"]+)"')
if (-not $vm.Success) { throw "Could not read Brand.Version from $brandPath" }
$version = $vm.Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Brand.Version is not x.y.z: '$version'" }
$tag = "v$version"
$zipName = "SuspicionVI-$version-win-x64.zip"

$distDir = Join-Path $root 'dist'
$shipDir = Join-Path $distDir 'suspicion'
$sumsPath = Join-Path $distDir 'SHA256SUMS.txt'

# --- 1. stage ---
if (-not $SkipStage) {
    & (Join-Path $PSScriptRoot 'stage-ship.ps1')
    if ($LASTEXITCODE -ne 0) { throw "stage-ship.ps1 failed with exit code $LASTEXITCODE" }
}
if (-not (Test-Path -LiteralPath $shipDir -PathType Container)) { throw "Ship folder missing: $shipDir" }
if (-not $ZipPath) { $ZipPath = Join-Path $distDir $zipName }
$ZipPath = [IO.Path]::GetFullPath($ZipPath)
if (-not (Test-Path -LiteralPath $ZipPath -PathType Leaf)) { throw "Release zip missing: $ZipPath" }
if (-not (Test-Path -LiteralPath $sumsPath -PathType Leaf)) { throw "SHA256SUMS.txt missing: $sumsPath" }
if (-not (Test-Path -LiteralPath "$ZipPath.sha256" -PathType Leaf)) { throw "Zip .sha256 missing: $ZipPath.sha256" }
if ((Split-Path -Leaf $ZipPath) -ne $zipName) {
    throw "Zip name '$((Split-Path -Leaf $ZipPath))' does not match release $tag (expected $zipName)"
}

# --- 2. verify SHA256SUMS.txt and zip entry list ---
$sumLines = @(Get-Content -LiteralPath $sumsPath | Where-Object { $_.Trim().Length -gt 0 })
if ($sumLines.Count -eq 0) { throw "SHA256SUMS.txt is empty" }
$sumMap = [ordered]@{}
foreach ($line in $sumLines) {
    $m = [regex]::Match($line, '^([0-9a-f]{64})  (.+)$')
    if (-not $m.Success) { throw "Malformed SHA256SUMS.txt line: $line" }
    $rel = $m.Groups[2].Value
    if ($sumMap.Contains($rel)) { throw "Duplicate SHA256SUMS.txt entry: $rel" }
    $sumMap[$rel] = $m.Groups[1].Value
}
$shipFiles = @(Get-ChildItem -LiteralPath $shipDir -Recurse -Force -File |
    ForEach-Object { $_.FullName.Substring($shipDir.Length + 1) -replace '\\', '/' } | Sort-Object)
$sumFiles = @($sumMap.Keys | Sort-Object)
if ($shipFiles.Count -ne $sumFiles.Count) {
    throw "SHA256SUMS.txt has $($sumFiles.Count) entries but ship folder has $($shipFiles.Count) files"
}
foreach ($rel in $shipFiles) {
    if (-not $sumMap.Contains($rel)) { throw "Ship file missing from SHA256SUMS.txt: $rel" }
    $actualHash = (Get-FileHash -LiteralPath (Join-Path $shipDir ($rel -replace '/', '\')) -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $sumMap[$rel]) { throw "SHA256 mismatch for $rel`: SHA256SUMS.txt says $($sumMap[$rel]), file is $actualHash" }
}
if (-not $sumMap.Contains('VERSION')) { throw "SHA256SUMS.txt has no VERSION entry" }
$stagedVersion = (Get-Content -LiteralPath (Join-Path $shipDir 'VERSION') -Raw).Trim()
if ($stagedVersion -ne $version) { throw "VERSION marker is '$stagedVersion' but Brand.Version is '$version'" }

Add-Type -AssemblyName System.IO.Compression | Out-Null
$zipEntries = New-Object System.Collections.Generic.List[string]
$zipStream = [IO.File]::OpenRead($ZipPath)
try {
    $archive = New-Object System.IO.Compression.ZipArchive($zipStream, [System.IO.Compression.ZipArchiveMode]::Read)
    try {
        foreach ($entry in $archive.Entries) { $zipEntries.Add($entry.FullName) }
    } finally { $archive.Dispose() }
} finally { $zipStream.Dispose() }
$expectedEntries = @($sumFiles | ForEach-Object { 'SuspicionVI/' + $_ })
if ($zipEntries.Count -ne $expectedEntries.Count) {
    throw "Zip has $($zipEntries.Count) entries but SHA256SUMS.txt lists $($expectedEntries.Count) files"
}
foreach ($name in $expectedEntries) {
    if ($name -notin $zipEntries) { throw "Zip is missing entry: $name" }
}

# --- hashes and sizes (actual files) ---
function Get-FileFacts([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [pscustomobject]@{
        Name   = $item.Name
        Bytes  = $item.Length
        Sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}
$zipFacts = Get-FileFacts $ZipPath
$shaAssetPath = "$ZipPath.sha256"
$shaAssetFacts = Get-FileFacts $shaAssetPath
$sumsFacts = Get-FileFacts $sumsPath
$launcherFacts = Get-FileFacts (Join-Path $shipDir 'SuspicionLauncher.exe')
$nativeFacts = Get-FileFacts (Join-Path $shipDir 'SuspicionNative.exe')
$engineFacts = Get-FileFacts (Join-Path $shipDir 'SuspicionVI.exe')

# .sha256 text must name the zip and match its real hash
$shaText = (Get-Content -LiteralPath $shaAssetPath -Raw).Trim()
$shaMatch = [regex]::Match($shaText, '^([0-9a-f]{64})  (.+)$')
if (-not $shaMatch.Success -or $shaMatch.Groups[1].Value -ne $zipFacts.Sha256 -or $shaMatch.Groups[2].Value -ne $zipName) {
    throw "Release zip .sha256 does not match the actual zip hash ('$($zipFacts.Sha256)')"
}
if ($zipFacts.Bytes -ge 2GB) { throw "Zip exceeds GitHub's 2 GiB release asset limit: $($zipFacts.Bytes) bytes" }

# --- 3. release body (regenerated from actual files, never hand-typed) ---
function Format-Bytes([long]$n) { '{0:N0} bytes ({1:N1} MB)' -f $n, ($n / 1MB) }
$newline = "`n"
$bodyLines = New-Object System.Collections.Generic.List[string]
$bodyLines.Add("# Suspicion VI $version")
$bodyLines.Add("")
$bodyLines.Add("**Suspicion VI $version** — own midnight-glass launcher, own Native host and branded Classic engine build, tuned around **Fidelity 30** (30 fps cap, frame generation off, DLSS Quality + Ray Reconstruction on). Ships no game files: it runs against your own GTA VI PC files at ``C:\Games\GTA6`` (read-only).")
$bodyLines.Add("")
if ([version]$version -ge [version]'3.2.0') {
    $bodyLines.Add("## What's new in $version")
    $bodyLines.Add("")
    $bodyLines.Add("- **In-app updater** — top-right **Check updates** button and a Home banner for update states. One silent check per launch (cached 6 h; ``SUSPICION_UPDATE_AUTOCHECK=0`` turns it off). A **Check updates** click always refreshes from the GitHub release feed.")
    $bodyLines.Add("- **Verified updates** — the full ``~977 MB`` zip downloads to ``%LOCALAPPDATA%\SuspicionVI\updates``; its SHA-256 must match both the release ``.sha256`` file and the GitHub asset digest, and every extracted file is verified against ``SHA256SUMS.txt`` before **Restart & update** swaps the install folder and relaunches.")
    $bodyLines.Add("- **Safe by default** — the store (``%LOCALAPPDATA%\SuspicionVI``) and ``C:\Games\GTA6`` are never touched; needs ~4 GB free on the install drive; failures leave the old install intact and log to ``%LOCALAPPDATA%\SuspicionVI\logs\update.log``.")
    $bodyLines.Add("- **No Authenticode signing** — verification is TLS + the release SHA-256 hashes below.")
    $bodyLines.Add("")
}
$bodyLines.Add("## Release artifacts")
$bodyLines.Add("")
$bodyLines.Add("| Asset | Size | SHA-256 |")
$bodyLines.Add("|---|---|---|")
$bodyLines.Add(("| ``{0}`` | {1} | ``{2}`` |" -f $zipFacts.Name, (Format-Bytes $zipFacts.Bytes), $zipFacts.Sha256))
$bodyLines.Add(("| ``{0}`` | {1} | ``{2}`` |" -f $shaAssetFacts.Name, (Format-Bytes $shaAssetFacts.Bytes), $shaAssetFacts.Sha256))
$bodyLines.Add(("| ``{0}`` | {1} | ``{2}`` |" -f $sumsFacts.Name, (Format-Bytes $sumsFacts.Bytes), $sumsFacts.Sha256))
$bodyLines.Add("")
$bodyLines.Add("Inside the zip (top-level ``SuspicionVI/`` folder, $($sumFiles.Count) files):")
$bodyLines.Add("")
$bodyLines.Add("| File | Size | SHA-256 |")
$bodyLines.Add("|---|---|---|")
$bodyLines.Add(("| ``SuspicionLauncher.exe`` | {0} | ``{1}`` |" -f (Format-Bytes $launcherFacts.Bytes), $launcherFacts.Sha256))
$bodyLines.Add(("| ``SuspicionNative.exe`` | {0} | ``{1}`` |" -f (Format-Bytes $nativeFacts.Bytes), $nativeFacts.Sha256))
$bodyLines.Add(("| ``SuspicionVI.exe`` | {0} | ``{1}`` |" -f (Format-Bytes $engineFacts.Bytes), $engineFacts.Sha256))
$bodyLines.Add("")
$bodyLines.Add("Every file in the zip is listed in ``SHA256SUMS.txt`` (paths relative to the ``SuspicionVI/`` folder). ``VERSION`` contains ``$version``.")
$bodyLines.Add("")
$bodyLines.Add("## How to install")
$bodyLines.Add("")
$bodyLines.Add("1. Download ``$zipName`` from the assets below (optionally also ``$zipName.sha256`` and ``SHA256SUMS.txt``).")
$bodyLines.Add("2. Extract the whole zip somewhere you own, for example ``D:\SuspicionVI\``. It contains one top-level ``SuspicionVI\`` folder.")
$bodyLines.Add("3. Double-click ``SuspicionLauncher.exe``. No installer is needed. Windows SmartScreen may warn because the build is unsigned — **More info → Run anyway**.")
if ([version]$version -ge [version]'3.2.0') {
    $bodyLines.Add("4. Users on 3.2.0 or later can update from the launcher itself with **Check updates**; users on older versions install this zip once.")
} else {
    $bodyLines.Add("4. No in-app updater in this build; install newer zips the same way.")
}
$bodyLines.Add("")
$bodyLines.Add("## Verify the download")
$bodyLines.Add("")
$bodyLines.Add('```powershell')
$bodyLines.Add("Get-FileHash .\$zipName -Algorithm SHA256")
$bodyLines.Add('```')
$bodyLines.Add("")
$bodyLines.Add("The hash must equal ``$($zipFacts.Sha256)`` and the first line of ``$zipName.sha256``. This build has no Authenticode signature; verification is TLS plus these release SHA-256 hashes.")
$bodyLines.Add("")
$bodyLines.Add("## Full details")
$bodyLines.Add("")
$bodyLines.Add("See the [README](https://github.com/$slug#readme) for setup, engines, Prepare Shaders, music, mods, CLI flags and environment variables.")
$body = ($bodyLines -join $newline) + $newline

$bodyPath = Join-Path $distDir 'release-body.md'
[IO.File]::WriteAllText($bodyPath, $body, (New-Object Text.UTF8Encoding($false)))

# Assert the body carries the real hashes (so a stale/mistyped body can never ship).
foreach ($must in @($zipFacts.Sha256, $launcherFacts.Sha256, $nativeFacts.Sha256, $engineFacts.Sha256, $version)) {
    if ($body -notmatch [regex]::Escape($must)) { throw "Release body is missing expected value: $must" }
}

Write-Output ("release     : {0} ({1})" -f $tag, $version)
Write-Output ("zip         : {0}  {1}" -f $zipName, (Format-Bytes $zipFacts.Bytes))
Write-Output ("zip sha256  : {0}" -f $zipFacts.Sha256)
Write-Output ("launcher    : {0}  {1}" -f $launcherFacts.Sha256, $launcherFacts.Bytes)
Write-Output ("native      : {0}  {1}" -f $nativeFacts.Sha256, $nativeFacts.Bytes)
Write-Output ("engine      : {0}  {1}" -f $engineFacts.Sha256, $engineFacts.Bytes)
Write-Output ("files       : {0}" -f $sumFiles.Count)
Write-Output ("body        : {0}" -f $bodyPath)

if ($SkipUpload) {
    Write-Output 'skip upload : -SkipUpload set; release body written, nothing sent to GitHub'
    return
}

# --- 4. publish ---
$token = $env:GITHUB_TOKEN
if ([string]::IsNullOrWhiteSpace($token)) { throw 'GITHUB_TOKEN is not set (read from the environment only; never committed or logged).' }

$git = Get-Command git -ErrorAction SilentlyContinue
if (-not $git) { throw 'git not found on PATH.' }
if (-not $AllowDirty) {
    $dirty = @(& git -C $repoRoot status --porcelain)
    if ($LASTEXITCODE -ne 0) { throw 'git status failed.' }
    if ($dirty.Count -gt 0) {
        throw "Working tree is not clean ($($dirty.Count) changed path(s)). Commit first, or pass -AllowDirty for a test release."
    }
}
$originUrl = (& git -C $repoRoot remote get-url origin 2>$null | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or $originUrl -notmatch [regex]::Escape($slug)) {
    throw "git remote 'origin' does not point at $slug (got '$originUrl')."
}

# Push tag v<version> if missing (local + remote).
$localTag = (& git -C $repoRoot rev-parse -q --verify "refs/tags/$tag" 2>$null | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or -not $localTag) {
    & git -C $repoRoot tag $tag
    if ($LASTEXITCODE -ne 0) { throw "git tag $tag failed." }
}
$remoteTag = (& git -C $repoRoot ls-remote --tags origin "refs/tags/$tag" 2>$null | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'git ls-remote failed.' }
if (-not $remoteTag) {
    & git -C $repoRoot push origin "refs/tags/$tag"
    if ($LASTEXITCODE -ne 0) { throw "git push tag $tag failed." }
    Write-Output ("tag         : pushed {0}" -f $tag)
} else {
    Write-Output ("tag         : {0} already on origin" -f $tag)
}

$apiBase = "https://api.github.com/repos/$slug"
$uploadBase = "https://uploads.github.com/repos/$slug"
$authHeaders = @{
    Authorization          = "Bearer $token"
    Accept                 = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
    'User-Agent'           = "SuspicionVI-Release-$version"
}

function Invoke-Api {
    param([string]$Method, [string]$Uri, [object]$Body = $null, [switch]$AllowNotFound)
    $params = @{ Method = $Method; Uri = $Uri; Headers = $authHeaders; ErrorAction = 'Stop' }
    if ($null -ne $Body) {
        $params['Body'] = ($Body | ConvertTo-Json -Depth 8)
        $params['ContentType'] = 'application/json; charset=utf-8'
    }
    try {
        return Invoke-RestMethod @params
    } catch {
        $status = 0
        if ($_.Exception.PSObject.Properties['Response'] -and $_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
        }
        if ($AllowNotFound -and $status -eq 404) { return $null }
        $detail = $_.ErrorDetails.Message
        if (-not $detail) { $detail = $_.Exception.Message }
        throw "GitHub API $Method $Uri failed (HTTP ${status}): $detail"
    }
}

$releaseName = "Suspicion VI $version — One-download release"
$existing = Invoke-Api -Method Get -Uri "$apiBase/releases/tags/$tag" -AllowNotFound
if ($existing) {
    $release = Invoke-Api -Method Patch -Uri "$apiBase/releases/$($existing.id)" -Body @{
        name               = $releaseName
        body               = $body
        draft              = $false
        prerelease         = $false
        target_commitish   = 'main'
    }
    Write-Output ("release     : updated id {0}" -f $release.id)
} else {
    $release = Invoke-Api -Method Post -Uri "$apiBase/releases" -Body @{
        tag_name         = $tag
        target_commitish = 'main'
        name             = $releaseName
        body             = $body
        draft            = $false
        prerelease       = $false
    }
    Write-Output ("release     : created id {0}" -f $release.id)
}

$assetPaths = @(
    @{ Path = $ZipPath; Name = $zipName; Sha256 = $zipFacts.Sha256; Bytes = $zipFacts.Bytes },
    @{ Path = $shaAssetPath; Name = (Split-Path -Leaf $shaAssetPath); Sha256 = $shaAssetFacts.Sha256; Bytes = $shaAssetFacts.Bytes },
    @{ Path = $sumsPath; Name = 'SHA256SUMS.txt'; Sha256 = $sumsFacts.Sha256; Bytes = $sumsFacts.Bytes }
)

# Asset names are immutable on GitHub and uploads cannot overwrite: upload every replacement under a
# temporary name first, so a failed upload leaves the published assets untouched; then delete the old
# assets and rename the new ones into place.
$tempSuffix = '.uploading'
$targetNames = @($assetPaths | ForEach-Object { $_.Name })
$tempNames = @($targetNames | ForEach-Object { $_ + $tempSuffix })
$fresh = Invoke-Api -Method Get -Uri "$apiBase/releases/$($release.id)"
foreach ($asset in @($fresh.assets)) {
    if ($asset.name -in $tempNames) {
        Invoke-Api -Method Delete -Uri "$apiBase/releases/assets/$($asset.id)" | Out-Null
        Write-Output ("cleaned tmp : {0} (asset {1})" -f $asset.name, $asset.id)
    }
}

$uploaded = New-Object System.Collections.Generic.List[object]
foreach ($a in $assetPaths) {
    $tempName = $a.Name + $tempSuffix
    $uploadUri = "$uploadBase/releases/$($release.id)/assets?name=$([uri]::EscapeDataString($tempName))"
    $headers = @{
        Authorization          = "Bearer $token"
        Accept                 = 'application/vnd.github+json'
        'X-GitHub-Api-Version' = '2022-11-28'
        'User-Agent'           = "SuspicionVI-Release-$version"
        'Content-Type'         = 'application/octet-stream'
    }
    # -InFile streams the file and sends Content-Length; timeout is generous for the ~1 GB zip.
    $resp = Invoke-RestMethod -Method Post -Uri $uploadUri -Headers $headers -InFile $a.Path -ContentType 'application/octet-stream' -TimeoutSec 7200 -ErrorAction Stop
    if ($null -eq $resp -or $resp.name -ne $tempName) { throw "Upload of $($a.Name) returned an unexpected response." }
    if ([long]$resp.size -ne [long]$a.Bytes) { throw "Uploaded $($a.Name) size $($resp.size) does not match local $($a.Bytes)." }
    if ($resp.PSObject.Properties['digest'] -and $resp.digest) {
        if ($resp.digest -ne "sha256:$($a.Sha256)") {
            throw "Uploaded $($a.Name) digest $($resp.digest) does not match local sha256:$($a.Sha256)."
        }
    } elseif ($a.Name -eq $zipName) {
        throw "GitHub upload response for $($a.Name) carried no digest; cannot assert the uploaded zip hash."
    }
    $uploaded.Add([pscustomobject]@{ Asset = $a; Id = $resp.id })
    Write-Output ("uploaded    : {0} as {1} ({2:N0} bytes, digest {3})" -f $a.Name, $tempName, [long]$resp.size, $resp.digest)
}

$fresh = Invoke-Api -Method Get -Uri "$apiBase/releases/$($release.id)"
foreach ($asset in @($fresh.assets)) {
    if ($asset.name -in $targetNames) {
        Invoke-Api -Method Delete -Uri "$apiBase/releases/assets/$($asset.id)" | Out-Null
        Write-Output ("deleted old : {0} (asset {1})" -f $asset.name, $asset.id)
    }
}
foreach ($u in $uploaded) {
    $finalName = $u.Asset.Name
    $renamed = Invoke-Api -Method Patch -Uri "$apiBase/releases/assets/$($u.Id)" -Body @{ name = $finalName }
    if ($renamed.name -ne $finalName) { throw "Renaming asset $($u.Id) to $finalName failed." }
    Write-Output ("renamed     : asset {0} -> {1}" -f $u.Id, $finalName)
}

# Re-read the release and assert the published body and the uploaded assets match the local build.
$verify = Invoke-Api -Method Get -Uri "$apiBase/releases/tags/$tag"
if ($verify.body -ne $body) { throw 'Published release body differs from the generated body.' }
foreach ($a in $assetPaths) {
    $pub = @($verify.assets | Where-Object { $_.name -eq $a.Name })
    if ($pub.Count -ne 1) { throw "Published release is missing asset $($a.Name)." }
    if ([long]$pub[0].size -ne [long]$a.Bytes) { throw "Published asset $($a.Name) size mismatch." }
    if ($pub[0].PSObject.Properties['digest'] -and $pub[0].digest -and $pub[0].digest -ne "sha256:$($a.Sha256)") {
        throw "Published asset $($a.Name) digest mismatch: $($pub[0].digest) vs sha256:$($a.Sha256)."
    }
}
if ($verify.body -notmatch [regex]::Escape("sha256:$($zipFacts.Sha256)") -and $verify.body -notmatch [regex]::Escape($zipFacts.Sha256)) {
    throw 'Published release body does not carry the real zip SHA-256.'
}
Write-Output ("url         : {0}" -f $verify.html_url)
Write-Output ("body sha256 : {0} -> matches uploaded zip digest" -f $zipFacts.Sha256)
Write-Output 'release OK'
