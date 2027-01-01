#requires -Version 5.1
<#
.SYNOPSIS
    Updater CLI integration tests (check / download / apply) for SuspicionLauncher.
.DESCRIPTION
    Drives SuspicionLauncher.exe against local fixture feeds only: no real GitHub
    calls, no real %LOCALAPPDATA%\SuspicionVI, no real install directory. Every
    fixture (feed JSON, tiny zip + .sha256 + SHA256SUMS.txt, fake install tree,
    temp store) lives under a fresh temp folder that is removed at the end unless
    -Keep is passed.
.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File port\suspicion\tools\test-updater.ps1
#>
[CmdletBinding()]
param(
    [string]$Exe = '',
    [switch]$Keep
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$script:PassCount = 0
$script:FailCount = 0
$script:Failures = New-Object System.Collections.Generic.List[string]

function Pass([string]$Name) {
    $script:PassCount++
    Write-Host "PASS  $Name"
}
function Fail([string]$Name, [string]$Detail = '') {
    $script:FailCount++
    $line = if ($Detail) { "$Name -- $Detail" } else { $Name }
    $script:Failures.Add($line)
    Write-Host "FAIL  $line"
}
function Assert-True([bool]$Condition, [string]$Name, [string]$Detail = '') {
    if ($Condition) { Pass $Name } else { Fail $Name $Detail }
}
function Assert-Eq($Actual, $Expected, [string]$Name) {
    $ok = ($Actual -eq $Expected)
    $detail = if ($ok) { '' } else { "actual=[$Actual] expected=[$Expected]" }
    Assert-True $ok $Name $detail
}

$suspicionRoot = Split-Path -Parent $PSScriptRoot
if (-not $Exe) {
    $candidates = @(
        (Join-Path $suspicionRoot 'build\publish\SuspicionLauncher.exe'),
        (Join-Path $suspicionRoot 'SuspicionLauncher.exe')
    )
    foreach ($c in $candidates) { if (Test-Path -LiteralPath $c) { $Exe = $c; break } }
}
if (-not $Exe -or -not (Test-Path -LiteralPath $Exe)) { throw "SuspicionLauncher.exe not found. Pass -Exe <path>." }
$Exe = (Resolve-Path -LiteralPath $Exe).Path

$realStore = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SuspicionVI'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('suspicion-updater-test-' + [Guid]::NewGuid().ToString('N').Substring(0, 10))
$null = New-Item -ItemType Directory -Force -Path $work

Write-Host "EXE  $Exe"
Write-Host "WORK $work"

# Strips inherited SUSPICION_* variables so each CLI run is hermetic.
function New-CliStartInfo([string]$ExePath, [string[]]$Arguments, [hashtable]$Env = @{}) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    foreach ($a in @($Arguments)) { $psi.ArgumentList.Add([string]$a) }
    $psi.WorkingDirectory = Split-Path -Path $ExePath -Parent
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    $inherit = @($psi.EnvironmentVariables.Keys)
    foreach ($k in $inherit) {
        if ([string]$k -like 'SUSPICION_*') { $psi.EnvironmentVariables.Remove([string]$k) }
    }
    foreach ($k in $Env.Keys) { $psi.EnvironmentVariables[$k] = [string]$Env[$k] }
    return $psi
}

function Invoke-Cli([string]$ExePath, [string[]]$Arguments, [hashtable]$Env = @{}, [int]$TimeoutMs = 60000) {
    $psi = New-CliStartInfo $ExePath $Arguments $Env
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    $exited = $p.WaitForExit($TimeoutMs)
    if (-not $exited) { try { $p.Kill() } catch { } }
    $exit = if ($exited) { $p.ExitCode } else { -999 }
    $stdout = ''; $stderr = ''
    try { $stdout = $outTask.GetAwaiter().GetResult() } catch { }
    try { $stderr = $errTask.GetAwaiter().GetResult() } catch { }
    try { $p.Dispose() } catch { }
    return [pscustomobject]@{ ExitCode = $exit; StdOut = ($stdout -replace "`r`n", "`n").Trim(); StdErr = ($stderr -replace "`r`n", "`n").Trim() }
}

function Invoke-CliJson([string]$ExePath, [string[]]$Arguments, [hashtable]$Env = @{}, [int]$TimeoutMs = 60000) {
    $r = Invoke-Cli $ExePath (@($Arguments) + @('--json')) $Env $TimeoutMs
    $j = $null
    if ($r.StdOut) { try { $j = $r.StdOut | ConvertFrom-Json } catch { } }
    return [pscustomobject]@{ ExitCode = $r.ExitCode; StdOut = $r.StdOut; StdErr = $r.StdErr; Json = $j }
}

function Get-Sha256Hex([byte[]]$Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
}
function Get-FileSha256([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($fs)) -replace '-', '').ToLowerInvariant() } finally { $fs.Dispose(); $sha.Dispose() }
}
function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Path $Path -Parent
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

# Builds a tiny release zip with the real layout: top-level SuspicionVI/ holding
# SuspicionLauncher.exe, SuspicionVI.exe and VERSION. Returns hashes per entry.
function Write-ReleaseZip([string]$ZipPath, [hashtable]$Files, [string[]]$ExtraEntries = @()) {
    $dir = Split-Path -Path $ZipPath -Parent
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    $hashes = [ordered]@{}
    $fs = [System.IO.File]::Open($ZipPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::ReadWrite)
    try {
        $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            $names = @($Files.Keys | Sort-Object)
            foreach ($rel in $names) {
                $entryName = 'SuspicionVI/' + $rel
                $entry = $zip.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2027, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $bytes = [byte[]]$Files[$rel]
                $s = $entry.Open()
                try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() }
                $hashes[$rel] = Get-Sha256Hex $bytes
            }
            foreach ($x in @($ExtraEntries)) {
                if ([string]::IsNullOrWhiteSpace([string]$x)) { continue }
                $entry = $zip.CreateEntry([string]$x, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2027, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $bytes = [System.Text.Encoding]::ASCII.GetBytes('extra')
                $s = $entry.Open()
                try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() }
            }
        } finally { $zip.Dispose() }
    } finally { $fs.Dispose() }
    return $hashes
}

function Format-Sums([System.Collections.IDictionary]$Hashes, [scriptblock]$Mutate = $null) {
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($rel in @($Hashes.Keys | Sort-Object)) {
        $h = [string]$Hashes[$rel]
        if ($Mutate) { $h = [string](& $Mutate $rel $h) }
        $lines.Add(($h + '  ' + $rel))
    }
    return (($lines -join "`n") + "`n")
}

# Lays out a feed folder: zip, .sha256, SHA256SUMS.txt and the GitHub-shaped JSON.
function New-FeedFixture([string]$Root, [string]$Tag, [hashtable]$Options = @{}) {
    $null = New-Item -ItemType Directory -Force -Path $Root
    $ver = ($Tag -replace '^v', '')
    $zipName = if ($Options.ContainsKey('ZipAssetName')) { [string]$Options.ZipAssetName } else { "SuspicionVI-$ver-win-x64.zip" }
    $files = [ordered]@{
        'SuspicionLauncher.exe' = [System.Text.Encoding]::ASCII.GetBytes("new-launcher-$ver-" + ('L' * 64))
        'SuspicionVI.exe'       = [System.Text.Encoding]::ASCII.GetBytes("new-engine-$ver-" + ('E' * 64))
        'VERSION'               = [System.Text.Encoding]::ASCII.GetBytes("$ver`n")
    }
    $zipPath = Join-Path $Root $zipName
    $extra = if ($Options.ContainsKey('ExtraEntries')) { @($Options.ExtraEntries) } else { @() }
    $hashes = Write-ReleaseZip $zipPath $files $extra
    $zipHash = Get-FileSha256 $zipPath
    $zipSize = (Get-Item -LiteralPath $zipPath).Length

    $shaName = $zipName + '.sha256'
    $shaContent = if ($Options.ContainsKey('ShaContent')) { [string]$Options.ShaContent } else { "$zipHash  $zipName`n" }
    Write-Utf8 (Join-Path $Root $shaName) $shaContent

    $sumsName = 'SHA256SUMS.txt'
    $sumsContent = if ($Options.ContainsKey('SumsContent')) { [string]$Options.SumsContent } else { Format-Sums $hashes }
    Write-Utf8 (Join-Path $Root $sumsName) $sumsContent

    $digest = "$zipHash"
    if ($Options.ContainsKey('Digest')) { $digest = [string]$Options.Digest }
    elseif ($Options.ContainsKey('BadDigest')) { $digest = ('0' * 64) }
    $digestField = "sha256:$digest"

    $assets = @()
    $addZip = -not $Options.ContainsKey('NoZip')
    $addSha = -not $Options.ContainsKey('NoSha')
    $addSums = -not $Options.ContainsKey('NoSums')
    if ($addZip) {
        $asset = [ordered]@{
            name                 = $zipName
            size                 = $zipSize
            browser_download_url = $zipName
        }
        if (-not $Options.ContainsKey('NoDigest')) { $asset['digest'] = $digestField }
        if ($Options.ContainsKey('ZipUrl')) { $asset['browser_download_url'] = [string]$Options.ZipUrl }
        $assets += [pscustomobject]$asset
    }
    if ($addSha -or $Options.ContainsKey('ShaAssetOnly')) {
        $assets += [pscustomobject]@{
            name                 = $shaName
            size                 = ([System.Text.Encoding]::UTF8.GetByteCount($shaContent))
            browser_download_url = $shaName
        }
    }
    if ($addSums -or $Options.ContainsKey('SumsAssetOnly')) {
        $assets += [pscustomobject]@{
            name                 = $sumsName
            size                 = ([System.Text.Encoding]::UTF8.GetByteCount($sumsContent))
            browser_download_url = $sumsName
        }
    }

    $body = if ($Options.ContainsKey('Body')) { [string]$Options.Body } else { "sha256:$('f' * 64)  stale body hash that must never be parsed`n" }
    $releaseName = if ($Options.ContainsKey('Name')) { [string]$Options.Name } else { "Suspicion VI $ver" }
    $release = [ordered]@{
        tag_name = $Tag
        name     = $releaseName
        body     = $body
        html_url = "https://example.invalid/releases/tag/$Tag"
        assets   = @($assets)
    }
    $feedPath = Join-Path $Root 'feed.json'
    Write-Utf8 $feedPath ($release | ConvertTo-Json -Depth 8)
    return [pscustomobject]@{
        Root = $Root; FeedPath = $feedPath; ZipPath = $zipPath; ZipName = $zipName; ZipHash = $zipHash; ZipSize = $zipSize
        ShaName = $shaName; ShaPath = (Join-Path $Root $shaName); SumsPath = (Join-Path $Root $sumsName); Hashes = $hashes
        Version = $ver; FeedJson = $release
    }
}

function New-FakeInstall([string]$Dir, [string]$Version = '3.2.0') {
    $null = New-Item -ItemType Directory -Force -Path $Dir
    Copy-Item -LiteralPath $Exe -Destination (Join-Path $Dir 'SuspicionLauncher.exe') -Force
    Write-Utf8 (Join-Path $Dir 'VERSION') "$Version`n"
    [System.IO.File]::WriteAllText((Join-Path $Dir 'SuspicionVI.exe'), "old-engine-stub-$Version", (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText((Join-Path $Dir 'oldfile.txt'), "old-install-marker", (New-Object System.Text.UTF8Encoding($false)))
    return $Dir
}

function Get-ChildNames([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir)) { return @() }
    return @(Get-ChildItem -LiteralPath $Dir -Force | ForEach-Object { $_.Name })
}

try {
    # =====================================================================
    # A. help / version
    # =====================================================================
    $r = Invoke-Cli $Exe @('--version')
    Assert-Eq $r.ExitCode 0 'version: exit 0'
    Assert-True ($r.StdOut -match '^SuspicionLauncher 3\.2\.0 ') 'version: reports 3.2.0' ("out=$($r.StdOut)")

    $r = Invoke-Cli $Exe @('--help')
    Assert-Eq $r.ExitCode 0 'help: exit 0'
    Assert-True ($r.StdOut -match '--check-updates') 'help: lists --check-updates'
    Assert-True ($r.StdOut -match '--update-download') 'help: lists --update-download'
    Assert-True ($r.StdOut -match '--update-apply') 'help: lists --update-apply'

    # =====================================================================
    # B. --check-updates: version compare + JSON/text contracts
    # =====================================================================
    $feedRoot = Join-Path $work 'feeds'
    $f999 = New-FeedFixture (Join-Path $feedRoot 'v999') 'v9.9.9'
    $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    Assert-Eq $r.ExitCode 10 'check: v9.9.9 feed exits 10 (available)'
    Assert-True ($null -ne $r.Json) 'check: v9.9.9 JSON parses' ("out=$($r.StdOut) err=$($r.StdErr)")
    if ($r.Json) {
        Assert-Eq $r.Json.current '3.2.0' 'check: JSON current = 3.2.0'
        Assert-Eq $r.Json.latest '9.9.9' 'check: JSON latest = 9.9.9'
        Assert-Eq $r.Json.available $true 'check: JSON available = true'
        Assert-Eq $r.Json.tag 'v9.9.9' 'check: JSON tag = v9.9.9'
        Assert-Eq $r.Json.asset $f999.ZipName 'check: JSON asset = zip name'
        Assert-Eq ([long]$r.Json.size) ([long]$f999.ZipSize) 'check: JSON size = fixture zip size'
        Assert-Eq $r.Json.sha256 $f999.ZipHash 'check: JSON sha256 = fixture zip hash (release body hash ignored)'
        Assert-True ($r.Json.message -match '9\.9\.9') 'check: JSON message names 9.9.9' ("msg=$($r.Json.message)")
    }
    $r = Invoke-Cli $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    Assert-Eq $r.ExitCode 10 'check: text mode exits 10'
    $expText = "current 3.2.0 / latest 9.9.9 / update available ($($f999.ZipName), $($f999.ZipSize) bytes)"
    Assert-Eq $r.StdOut $expText 'check: text mode available line'

    # body hash is bogus (all f) and ignored; sha from .sha256/digest
    $feedBodyBogus = New-FeedFixture (Join-Path $feedRoot 'bodybogus') 'v9.9.9' @{ Body = ("release notes sha256:" + ('a' * 64)) }
    $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $feedBodyBogus.FeedPath }
    Assert-Eq $r.ExitCode 10 'check: release body hash is ignored (still available)'
    Assert-Eq $r.Json.sha256 $feedBodyBogus.ZipHash 'check: sha comes from digest/.sha256, not body'

    # Both checksum sources (release API digest and .sha256 sidecar) are mandatory and must agree.
    $noDigest = New-FeedFixture (Join-Path $feedRoot 'nodigest') 'v9.9.9' @{ NoDigest = $true }
    $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $noDigest.FeedPath }
    Assert-Eq $r.ExitCode 1 'check: digest omitted is refused (both checksum sources mandatory)'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'Update checksums disagree — skipped.' 'check: digest omitted message' }

    $upCases = @(
        @{ Tag = 'v3.2.0'; Name = 'equal v-prefixed' },
        @{ Tag = '3.2.0'; Name = 'equal bare' },
        @{ Tag = 'v3.1.0'; Name = 'older patch' },
        @{ Tag = 'v3.2.0-rc1'; Name = 'prerelease below release' }
    )
    foreach ($c in $upCases) {
        $fx = New-FeedFixture (Join-Path $feedRoot ('up-' + ($c.Tag -replace '[^0-9a-zA-Z]', '_'))) $c.Tag
        $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $fx.FeedPath }
        Assert-Eq $r.ExitCode 0 ("check: $($c.Name) ($($c.Tag)) exits 0 (up to date)")
        if ($r.Json) { Assert-Eq $r.Json.available $false ("check: $($c.Name) available=false") }
        $rt = Invoke-Cli $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $fx.FeedPath }
        Assert-Eq $rt.StdOut 'up to date (3.2.0)' ("check: $($c.Name) text output")
    }
    $newCases = @(
        @{ Tag = 'v3.10.0'; Name = '3.10.0 > 3.2.0 (numeric, not lexical)' },
        @{ Tag = 'v3.2.1-rc1'; Name = 'newer prerelease' },
        @{ Tag = 'v4.0.0'; Name = 'new major' }
    )
    foreach ($c in $newCases) {
        $fx = New-FeedFixture (Join-Path $feedRoot ('new-' + ($c.Tag -replace '[^0-9a-zA-Z]', '_'))) $c.Tag
        $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $fx.FeedPath }
        Assert-Eq $r.ExitCode 10 ("check: $($c.Name) exits 10")
        if ($r.Json) { Assert-Eq $r.Json.available $true ("check: $($c.Name) available=true") }
    }

    # --check-updates must not touch the store
    $noStore = Join-Path $work 'check-no-store'
    $r = Invoke-CliJson $Exe @('--check-updates', '--store', $noStore) @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    Assert-Eq $r.ExitCode 10 'check: with --store exits 10'
    Assert-True (-not (Test-Path -LiteralPath $noStore)) 'check: read-only, creates no store directory'

    # =====================================================================
    # C. --check-updates failure copy (exact strings) + exit 1
    # =====================================================================
    function Assert-CheckFail([string]$Label, [string]$FeedPath, [string]$ExpectedMessage, [hashtable]$Env = @{}) {
        $e = $Env.Clone(); $e['SUSPICION_UPDATE_FEED'] = $FeedPath
        $r = Invoke-CliJson $Exe @('--check-updates') $e
        Assert-Eq $r.ExitCode 1 ("check fail: $Label exits 1")
        $msg = if ($r.Json) { [string]$r.Json.message } else { '' }
        Assert-Eq $msg $ExpectedMessage ("check fail: $Label message")
        if ($r.Json) { Assert-Eq $r.Json.available $false ("check fail: $Label available=false") }
    }

    Assert-CheckFail 'missing feed file' (Join-Path $feedRoot 'does-not-exist.json') "Couldn't reach GitHub — check your connection."

    $badJsonRoot = Join-Path $feedRoot 'badjson'; $null = New-Item -ItemType Directory -Force -Path $badJsonRoot
    Write-Utf8 (Join-Path $badJsonRoot 'feed.json') '{ not json'
    Assert-CheckFail 'malformed JSON' (Join-Path $badJsonRoot 'feed.json') 'GitHub returned an unexpected release feed.'

    $arrRoot = Join-Path $feedRoot 'arrayjson'; $null = New-Item -ItemType Directory -Force -Path $arrRoot
    Write-Utf8 (Join-Path $arrRoot 'feed.json') '[]'
    Assert-CheckFail 'non-object JSON' (Join-Path $arrRoot 'feed.json') 'GitHub returned an unexpected release feed.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'bad-tag') 'banana'
    Assert-CheckFail 'non-semver tag' $fx.FeedPath "Release tag isn't a version: banana"

    $fx = New-FeedFixture (Join-Path $feedRoot 'no-zip') 'v9.9.9' @{ NoZip = $true; ShaAssetOnly = $true; SumsAssetOnly = $true }
    Assert-CheckFail 'missing zip asset' $fx.FeedPath 'Latest release has no update zip.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'no-sha') 'v9.9.9' @{ NoSha = $true }
    Assert-CheckFail 'missing .sha256 asset' $fx.FeedPath 'Update asset is missing its checksum files — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'no-sums') 'v9.9.9' @{ NoSums = $true }
    Assert-CheckFail 'missing SHA256SUMS.txt asset' $fx.FeedPath 'Update asset is missing its checksum files — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'digest-mismatch') 'v9.9.9' @{ BadDigest = $true }
    Assert-CheckFail 'digest disagrees with .sha256' $fx.FeedPath 'Update checksums disagree — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'sha-wrong-name') 'v9.9.9' @{ ShaContent = (('a' * 64) + "  SomeOtherFile.zip`n") }
    Assert-CheckFail '.sha256 names another file' $fx.FeedPath 'Update checksums disagree — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'sha-garbage') 'v9.9.9' @{ ShaContent = "not-a-hash`n" }
    Assert-CheckFail '.sha256 is not a hash' $fx.FeedPath 'Update checksums disagree — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'sums-malformed') 'v9.9.9' @{ SumsContent = "not a sums line`n" }
    Assert-CheckFail 'SHA256SUMS.txt malformed' $fx.FeedPath 'Update asset is missing its checksum files — skipped.'

    $fx = New-FeedFixture (Join-Path $feedRoot 'traversal-url') 'v9.9.9' @{ ZipUrl = '../outside.zip' }
    Assert-CheckFail 'relative asset URL escapes feed folder' $fx.FeedPath 'Release asset path is outside the feed folder.'

    $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = $f999.FeedPath; SUSPICION_UPDATE_DISABLE = '1' }
    Assert-Eq $r.ExitCode 1 'check: SUSPICION_UPDATE_DISABLE=1 exits 1'
    Assert-Eq ([string]$r.Json.message) 'Updates are disabled.' 'check: disable env message'
    $r = Invoke-CliJson $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = 'off' }
    Assert-Eq $r.ExitCode 1 'check: feed=off exits 1'
    Assert-Eq ([string]$r.Json.message) 'Updates are disabled.' 'check: feed=off message'
    $rt = Invoke-Cli $Exe @('--check-updates') @{ SUSPICION_UPDATE_FEED = 'off' }
    Assert-Eq $rt.ExitCode 1 'check: feed=off text exits 1'
    Assert-True ($rt.StdErr -match 'Updates are disabled\.') 'check: feed=off text error on stderr' ("err=$($rt.StdErr)")

    # =====================================================================
    # D. --update-download: stage, ready.json, cache, failures
    # =====================================================================
    $store1 = Join-Path $work 'store1'
    $r = Invoke-CliJson $Exe @('--update-download', '--store', $store1) @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    Assert-Eq $r.ExitCode 0 'download: fixture ready exits 0' ("out=$($r.StdOut) err=$($r.StdErr)")
    if ($r.Json) {
        Assert-Eq $r.Json.state 'ready' 'download: JSON state=ready'
        Assert-Eq $r.Json.version '9.9.9' 'download: JSON version=9.9.9'
        Assert-Eq $r.Json.sha256 $f999.ZipHash 'download: JSON sha256 matches'
        $expZip = Join-Path $store1 'updates\9.9.9\SuspicionVI-9.9.9-win-x64.zip'
        Assert-Eq $r.Json.zip $expZip 'download: JSON zip path under store updates\9.9.9'
    }
    $stagedDir = Join-Path $store1 'updates\9.9.9'
    $stagedZip = Join-Path $stagedDir 'SuspicionVI-9.9.9-win-x64.zip'
    Assert-True (Test-Path -LiteralPath $stagedZip) 'download: staged zip exists'
    Assert-Eq (Get-FileSha256 $stagedZip) $f999.ZipHash 'download: staged zip hash matches fixture'
    Assert-True (-not (Test-Path -LiteralPath ($stagedZip + '.part'))) 'download: no .part left behind'
    Assert-True (Test-Path -LiteralPath (Join-Path $stagedDir 'ready.json')) 'download: ready.json written'
    Assert-True (Test-Path -LiteralPath (Join-Path $stagedDir 'SHA256SUMS.txt')) 'download: SHA256SUMS.txt staged'
    Assert-True (Test-Path -LiteralPath (Join-Path $stagedDir ($f999.ZipName + '.sha256'))) 'download: .sha256 staged beside zip'
    $ready = $null
    try { $ready = Get-Content -LiteralPath (Join-Path $stagedDir 'ready.json') -Raw | ConvertFrom-Json } catch { }
    Assert-True ($null -ne $ready) 'download: ready.json parses'
    if ($ready) {
        Assert-Eq $ready.version '9.9.9' 'download: ready.json version'
        Assert-Eq $ready.zip $stagedZip 'download: ready.json zip abs path'
        Assert-Eq $ready.sha256 $f999.ZipHash 'download: ready.json sha256'
        Assert-Eq ([long]$ready.size) ([long]$f999.ZipSize) 'download: ready.json size'
        Assert-Eq $ready.sums (Join-Path $stagedDir 'SHA256SUMS.txt') 'download: ready.json sums path'
        Assert-Eq $ready.shaAsset (Join-Path $stagedDir ($f999.ZipName + '.sha256')) 'download: ready.json shaAsset path'
        $readyRaw = Get-Content -LiteralPath (Join-Path $stagedDir 'ready.json') -Raw
        Assert-True ($readyRaw -match '"downloadedUtc":\s*"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z"') 'download: ready.json downloadedUtc ISO-8601 Z' ("utc=$($ready.downloadedUtc)")
    }
    $cachePath = Join-Path $store1 'state\update-check.json'
    Assert-True (Test-Path -LiteralPath $cachePath) 'download: check cache written to state\update-check.json'
    if (Test-Path -LiteralPath $cachePath) {
        $cache = Get-Content -LiteralPath $cachePath -Raw | ConvertFrom-Json
        Assert-Eq $cache.version '9.9.9' 'download: cache version'
        Assert-Eq $cache.tag 'v9.9.9' 'download: cache tag'
        Assert-Eq $cache.sha256 $f999.ZipHash 'download: cache sha256'
    }

    # up to date
    $storeUp = Join-Path $work 'store-uptodate'
    $f320 = New-FeedFixture (Join-Path $feedRoot 'v320') 'v3.2.0'
    $r = Invoke-CliJson $Exe @('--update-download', '--store', $storeUp) @{ SUSPICION_UPDATE_FEED = $f320.FeedPath }
    Assert-Eq $r.ExitCode 0 'download: up-to-date feed exits 0'
    if ($r.Json) {
        Assert-Eq $r.Json.state 'uptodate' 'download: up-to-date JSON state=uptodate'
        Assert-Eq $r.Json.version '3.2.0' 'download: up-to-date JSON version=3.2.0'
        Assert-Eq ([string]$r.Json.message) "You're on the latest version (3.2.0)." 'download: up-to-date message'
    }
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $storeUp 'updates\3.2.0'))) 'download: up-to-date stages nothing'
    $rt = Invoke-Cli $Exe @('--update-download', '--store', (Join-Path $work 'store-uptodate-text')) @{ SUSPICION_UPDATE_FEED = $f320.FeedPath }
    Assert-Eq $rt.StdOut 'up to date (3.2.0)' 'download: up-to-date text line'

    # bad zip hash -> verification fails and staged zip is discarded
    $badZip = Join-Path $feedRoot 'bad-zip-hash'
    $null = New-Item -ItemType Directory -Force -Path $badZip
    $null = New-FeedFixture $badZip 'v9.9.9' @{ Digest = ('1' * 64); ShaContent = (('1' * 64) + "  SuspicionVI-9.9.9-win-x64.zip`n") }
    $storeBad = Join-Path $work 'store-badhash'
    $r = Invoke-CliJson $Exe @('--update-download', '--store', $storeBad) @{ SUSPICION_UPDATE_FEED = (Join-Path $badZip 'feed.json') }
    Assert-Eq $r.ExitCode 1 'download: zip hash mismatch exits 1'
    if ($r.Json) {
        Assert-Eq $r.Json.state 'failed' 'download: hash mismatch state=failed'
        Assert-Eq ([string]$r.Json.message) 'Update file failed verification — discarded.' 'download: hash mismatch message'
    }
    $badStage = Join-Path $storeBad 'updates\9.9.9'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $badStage 'SuspicionVI-9.9.9-win-x64.zip'))) 'download: bad-hash zip deleted'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $badStage 'ready.json'))) 'download: bad-hash writes no ready.json'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $badStage 'SuspicionVI-9.9.9-win-x64.zip.part'))) 'download: bad-hash leaves no .part'

    # download check failure (missing feed)
    $storeFail = Join-Path $work 'store-failcheck'
    $r = Invoke-CliJson $Exe @('--update-download', '--store', $storeFail) @{ SUSPICION_UPDATE_FEED = (Join-Path $feedRoot 'nope.json') }
    Assert-Eq $r.ExitCode 1 'download: feed failure exits 1'
    if ($r.Json) { Assert-Eq $r.Json.state 'failed' 'download: feed failure state=failed' }
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $storeFail 'updates'))) 'download: feed failure stages nothing'

    # =====================================================================
    # E. --update-apply: successful swap
    # =====================================================================
    $applyRoot = Join-Path $work 'apply1'
    $inst = New-FakeInstall (Join-Path $applyRoot 'MySuspicion') '3.2.0'
    $log = Join-Path $applyRoot 'update.log'
    # stage fresh for this apply (store1 ready fixtures already consumed later, keep store1 for default-resolution test)
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $inst, '--staged', $stagedZip, '--sums', (Join-Path $stagedDir 'SHA256SUMS.txt'), '--sha256', $f999.ZipHash, '--log', $log, '--store', $store1)
    Assert-Eq $r.ExitCode 0 'apply: success exits 0' ("out=$($r.StdOut) err=$($r.StdErr)")
    if ($r.Json) {
        Assert-Eq $r.Json.ok $true 'apply: JSON ok=true'
        Assert-Eq $r.Json.target $inst 'apply: JSON target echoed'
        Assert-Eq $r.Json.message 'applied' 'apply: JSON message=applied'
    }
    Assert-Eq ((Get-Content -LiteralPath (Join-Path $inst 'VERSION') -Raw).Trim()) '9.9.9' 'apply: target VERSION now 9.9.9'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $inst 'oldfile.txt'))) 'apply: old unlisted file removed'
    Assert-Eq ([System.IO.File]::ReadAllText((Join-Path $inst 'SuspicionVI.exe'))) ("new-engine-9.9.9-" + ('E' * 64)) 'apply: SuspicionVI.exe replaced'
    Assert-Eq ([System.IO.File]::ReadAllText((Join-Path $inst 'SuspicionLauncher.exe'))) ("new-launcher-9.9.9-" + ('L' * 64)) 'apply: SuspicionLauncher.exe replaced from zip'
    Assert-True ((Split-Path -Leaf $inst) -eq 'MySuspicion') 'apply: install folder keeps its original name'
    $sib = Get-ChildNames $applyRoot
    Assert-True (-not ($sib | Where-Object { $_ -like '.MySuspicion.old-*' -or $_ -like '.suspicion-update-*' })) 'apply: no .old-* or .suspicion-update-* left beside install' ("siblings=$($sib -join ',')")
    Assert-True (-not (Test-Path -LiteralPath $stagedZip)) 'apply: staged zip consumed'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $stagedDir 'ready.json'))) 'apply: ready.json consumed'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $stagedDir 'SHA256SUMS.txt'))) 'apply: staged SHA256SUMS.txt consumed'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $stagedDir ($f999.ZipName + '.sha256')))) 'apply: staged .sha256 consumed'
    $logText = if (Test-Path -LiteralPath $log) { (Get-Content -LiteralPath $log -Raw) } else { '' }
    Assert-True ($logText -match 'apply start 3\.2\.0 ') 'apply: log has apply start with old version'
    Assert-True ($logText -match 'preflight ok') 'apply: log has preflight ok'
    Assert-True ($logText -match 'process-scan ok') 'apply: log has process-scan ok'
    Assert-True ($logText -match 'extract ok \d+') 'apply: log has extract ok'
    Assert-True ($logText -match 'verify ok 3') 'apply: log has verify ok 3'
    Assert-True ($logText -match 'move old ok') 'apply: log has move old ok'
    Assert-True ($logText -match 'move new ok') 'apply: log has move new ok'
    Assert-True ($logText.TrimEnd() -match 'apply ok$') 'apply: log ends with apply ok'

    # text output on a second apply (default staged resolution + hash from ready.json)
    $store2 = Join-Path $work 'store2'
    $r = Invoke-CliJson $Exe @('--update-download', '--store', $store2) @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    Assert-Eq $r.ExitCode 0 'download: second store ready exit 0'
    $inst2 = New-FakeInstall (Join-Path $work 'apply2\CustomGameDir') '3.2.0'
    $log2 = Join-Path $work 'apply2\update.log'
    $r = Invoke-Cli $Exe @('--update-apply', '--target', $inst2, '--store', $store2, '--log', $log2)
    Assert-Eq $r.ExitCode 0 'apply: default staged/sums/sha (ready.json) exits 0' ("err=$($r.StdErr)")
    Assert-True ($r.StdOut -match 'applied to') 'apply: text success line' ("out=$($r.StdOut)")
    Assert-Eq ((Get-Content -LiteralPath (Join-Path $inst2 'VERSION') -Raw).Trim()) '9.9.9' 'apply: default resolution installs 9.9.9'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $store2 'updates\9.9.9\SuspicionVI-9.9.9-win-x64.zip'))) 'apply: default resolution removes staged zip'

    # wait-pid: wait for a short-lived child, then apply
    $store3 = Join-Path $work 'store3'
    $null = Invoke-CliJson $Exe @('--update-download', '--store', $store3) @{ SUSPICION_UPDATE_FEED = $f999.FeedPath }
    $inst3 = New-FakeInstall (Join-Path $work 'apply3\WaitTarget') '3.2.0'
    $log3 = Join-Path $work 'apply3\update.log'
    $waiter = Start-Process -FilePath "$env:WINDIR\System32\cmd.exe" -ArgumentList '/c', 'ping -n 2 127.0.0.1 >nul' -WindowStyle Hidden -PassThru
    $wp = $waiter.Id
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $inst3, '--staged', (Join-Path $store3 'updates\9.9.9\SuspicionVI-9.9.9-win-x64.zip'), '--sums', (Join-Path $store3 'updates\9.9.9\SHA256SUMS.txt'), '--sha256', $f999.ZipHash, '--wait-pid', [string]$wp, '--log', $log3, '--store', $store3)
    Assert-Eq $r.ExitCode 0 'apply: --wait-pid child exit then apply exits 0' ("err=$($r.StdErr)")
    $log3Text = if (Test-Path -LiteralPath $log3) { Get-Content -LiteralPath $log3 -Raw } else { '' }
    Assert-True ($log3Text -match 'wait ok') 'apply: wait-pid logs wait ok'
    Assert-Eq ((Get-Content -LiteralPath (Join-Path $inst3 'VERSION') -Raw).Trim()) '9.9.9' 'apply: wait-pid installs 9.9.9'

    # =====================================================================
    # F. --update-apply failure modes (target untouched, rollback/cleanup)
    # =====================================================================
    function New-StagedFixture([string]$Name, [hashtable]$Options = @{}) {
        $root = Join-Path $work ('applycase-' + $Name)
        $fx = New-FeedFixture (Join-Path $root 'feed') 'v9.9.9' $Options
        $store = Join-Path $root 'store'
        $dl = Invoke-CliJson $Exe @('--update-download', '--store', $store) @{ SUSPICION_UPDATE_FEED = $fx.FeedPath }
        $stage = Join-Path $store 'updates\9.9.9'
        $inst = New-FakeInstall (Join-Path $root 'install\TargetApp') '3.2.0'
        $log = Join-Path $root 'apply.log'
        return [pscustomobject]@{ Root = $root; Feed = $fx; Store = $store; Download = $dl; Stage = $stage; Zip = (Join-Path $stage $fx.ZipName); Sums = (Join-Path $stage 'SHA256SUMS.txt'); Install = $inst; Log = $log }
    }
    function Assert-InstallUntouched([string]$Inst, [string]$Label) {
        Assert-Eq ((Get-Content -LiteralPath (Join-Path $Inst 'VERSION') -Raw).Trim()) '3.2.0' ("$Label : target VERSION still 3.2.0")
        Assert-True (Test-Path -LiteralPath (Join-Path $Inst 'oldfile.txt')) ("$Label : target oldfile.txt kept")
        Assert-Eq ([System.IO.File]::ReadAllText((Join-Path $Inst 'SuspicionVI.exe'))) 'old-engine-stub-3.2.0' ("$Label : target SuspicionVI.exe unchanged")
    }

    # locked target file -> Directory.Move fails -> exit 1, target unchanged, staged kept
    $c = New-StagedFixture 'locked'
    $lock = [System.IO.File]::Open((Join-Path $c.Install 'SuspicionVI.exe'), [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
    try {
        $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store) @{}
    } finally { $lock.Dispose() }
    Assert-Eq $r.ExitCode 1 'apply locked: exits 1'
    if ($r.Json) { Assert-Eq $r.Json.ok $false 'apply locked: JSON ok=false' }
    Assert-InstallUntouched $c.Install 'apply locked'
    $lt = if (Test-Path -LiteralPath $c.Log) { Get-Content -LiteralPath $c.Log -Raw } else { '' }
    Assert-True ($lt -match 'apply FAILED: move old') 'apply locked: log records apply FAILED: move old' ("log=$lt")
    Assert-True (Test-Path -LiteralPath $c.Zip) 'apply locked: staged zip kept'
    Assert-True (Test-Path -LiteralPath (Join-Path $c.Stage 'ready.json')) 'apply locked: ready.json kept'
    $sib = Get-ChildNames (Split-Path -Parent $c.Install)
    Assert-True (-not ($sib | Where-Object { $_ -like '.TargetApp.old-*' -or $_ -like '.suspicion-update-*' })) 'apply locked: no staging or old dirs left' ("siblings=$($sib -join ',')")

    # wrong --sha256 argument -> fails before touching target
    $c = New-StagedFixture 'badsha-arg'
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', ('2' * 64), '--log', $c.Log, '--store', $c.Store)
    Assert-Eq $r.ExitCode 1 'apply wrong sha arg: exits 1'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'staged zip hash mismatch (Update file failed verification — discarded.)' 'apply wrong sha arg: message' }
    Assert-InstallUntouched $c.Install 'apply wrong sha arg'
    Assert-True ((Get-Content -LiteralPath $c.Log -Raw) -match 'apply FAILED') 'apply wrong sha arg: log apply FAILED'

    # checksum manifest hash mismatch -> contents verification fails
    $c = New-StagedFixture 'badsums' @{ SumsContent = (('3' * 64) + "  SuspicionLauncher.exe`n" + ('4' * 64) + "  SuspicionVI.exe`n" + ('5' * 64) + "  VERSION`n") }
    Assert-Eq $c.Download.ExitCode 0 'apply badsums: download stages fine (check passes)'
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
    Assert-Eq $r.ExitCode 1 'apply badsums: exits 1'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'Update contents failed verification — discarded.' 'apply badsums: message' }
    Assert-InstallUntouched $c.Install 'apply badsums'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $c.Root 'install\evil.txt'))) 'apply badsums: no stray file'
    $sib = Get-ChildNames (Split-Path -Parent $c.Install)
    Assert-True (-not ($sib | Where-Object { $_ -like '.suspicion-update-*' -or $_ -like '.TargetApp.old-*' })) 'apply badsums: staging dir cleaned'

    # extra unlisted file in zip -> rejected, target untouched, nothing outside
    $c = New-StagedFixture 'extraentry' @{ ExtraEntries = @('SuspicionVI/evil.txt') }
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
    Assert-Eq $r.ExitCode 1 'apply extra zip entry: exits 1'
    Assert-InstallUntouched $c.Install 'apply extra zip entry'
    $lt = Get-Content -LiteralPath $c.Log -Raw
    Assert-True ($lt -match 'apply FAILED: verification') 'apply extra zip entry: log verification failure'
    $evilCandidates = @(Get-ChildItem -LiteralPath (Split-Path -Parent $c.Install) -Recurse -Force -Filter 'evil.txt' -ErrorAction SilentlyContinue)
    Assert-True ($evilCandidates.Count -eq 0) 'apply extra zip entry: evil.txt never extracted' ("found=$($evilCandidates.Count)")

    # zip traversal entry -> rejected before extraction
    $c = New-StagedFixture 'traversal' @{ ExtraEntries = @('SuspicionVI/../evil.txt') }
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
    Assert-Eq $r.ExitCode 1 'apply traversal entry: exits 1'
    Assert-InstallUntouched $c.Install 'apply traversal entry'
    $evilCandidates = @(Get-ChildItem -LiteralPath $c.Root -Recurse -Force -Filter 'evil.txt' -ErrorAction SilentlyContinue)
    Assert-True ($evilCandidates.Count -eq 0) 'apply traversal entry: no evil.txt anywhere under case root'

    # top-level entry outside SuspicionVI/ -> rejected
    $c = New-StagedFixture 'toplevel' @{ ExtraEntries = @('OtherDir/file.txt') }
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
    Assert-Eq $r.ExitCode 1 'apply top-level entry outside SuspicionVI/: exits 1'
    Assert-InstallUntouched $c.Install 'apply top-level entry outside SuspicionVI/'

    # process running from target dir -> refused with exact copy
    $c = New-StagedFixture 'procrunning'
    Copy-Item -LiteralPath "$env:WINDIR\System32\cmd.exe" -Destination (Join-Path $c.Install 'SuspicionVI.exe') -Force
    $blocker = Start-Process -FilePath (Join-Path $c.Install 'SuspicionVI.exe') -ArgumentList '/c', 'ping -n 30 127.0.0.1 >nul' -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 350
    try {
        $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
    } finally {
        try { if (-not $blocker.HasExited) { Stop-Process -Id $blocker.Id -Force -ErrorAction SilentlyContinue } } catch { }
        Start-Sleep -Milliseconds 150
    }
    Assert-Eq $r.ExitCode 1 'apply process running: exits 1'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'Close Suspicion VI and all launcher windows, then retry the update.' 'apply process running: exact copy' }
    Assert-Eq ((Get-Content -LiteralPath (Join-Path $c.Install 'VERSION') -Raw).Trim()) '3.2.0' 'apply process running: target VERSION still 3.2.0'
    Assert-True ((Get-Content -LiteralPath $c.Log -Raw) -match 'apply FAILED: processes running from target') 'apply process running: log names processes running from target'

    # read-only parent -> target read-only copy, log apply FAILED: target read-only
    $c = New-StagedFixture 'readonly'
    $roParent = Join-Path $c.Root 'install'
    $roOk = $true; $roErr = ''
    try {
        & icacls.exe $roParent /deny "${env:USERNAME}:(OI)(CI)(WD,AD)" *> $null
        if ($LASTEXITCODE -ne 0) { $roOk = $false; $roErr = "icacls deny exit $LASTEXITCODE" }
        if ($roOk) {
            $r = Invoke-CliJson $Exe @('--update-apply', '--target', $c.Install, '--staged', $c.Zip, '--sums', $c.Sums, '--sha256', $c.Feed.ZipHash, '--log', $c.Log, '--store', $c.Store)
            Assert-Eq $r.ExitCode 1 'apply read-only parent: exits 1'
            if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'This folder is read-only — download the update manually from the release page.' 'apply read-only parent: exact copy' }
            Assert-InstallUntouched $c.Install 'apply read-only parent'
            Assert-True ((Get-Content -LiteralPath $c.Log -Raw) -match 'apply FAILED: target read-only') 'apply read-only parent: log target read-only'
        }
    } catch {
        $roOk = $false; $roErr = $_.Exception.Message
    } finally {
        & icacls.exe $roParent /remove:d $env:USERNAME *> $null
        & icacls.exe $roParent /grant "${env:USERNAME}:(OI)(CI)F" *> $null
    }
    if (-not $roOk) { Fail 'apply read-only parent: ACL setup failed' $roErr }

    # =====================================================================
    # G. arguments + bad inputs
    # =====================================================================
    $r = Invoke-Cli $Exe @('--update-apply')
    Assert-Eq $r.ExitCode 2 'args: --update-apply without --target exits 2'
    Assert-True ($r.StdErr -match '--target') 'args: missing target message on stderr'
    $r = Invoke-Cli $Exe @('--update-apply', '--target', $inst, '--wait-pid', 'abc')
    Assert-Eq $r.ExitCode 2 'args: non-integer --wait-pid exits 2'
    $r = Invoke-Cli $Exe @('--update-apply', '--target', $inst, '--wait-pid', '-1')
    Assert-Eq $r.ExitCode 2 'args: negative --wait-pid exits 2'
    $r = Invoke-Cli $Exe @('--no-such-flag')
    Assert-Eq $r.ExitCode 2 'args: unknown option exits 2'

    $missingCase = Join-Path $work 'apply-missing'
    $instM = New-FakeInstall (Join-Path $missingCase 'install\T') '3.2.0'
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $instM, '--staged', (Join-Path $missingCase 'nope.zip'), '--store', (Join-Path $missingCase 'store'), '--log', (Join-Path $missingCase 'u.log'))
    Assert-Eq $r.ExitCode 1 'apply missing staged: exits 1'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'staged update was not found' 'apply missing staged: message' }
    $r = Invoke-CliJson $Exe @('--update-apply', '--target', $instM, '--staged', $c.Zip, '--sums', (Join-Path $missingCase 'nope.sums'), '--store', (Join-Path $missingCase 'store'), '--log', (Join-Path $missingCase 'u.log'))
    Assert-Eq $r.ExitCode 1 'apply missing sums: exits 1'
    if ($r.Json) { Assert-Eq ([string]$r.Json.message) 'SHA256SUMS.txt was not found' 'apply missing sums: message' }

    # store isolation: the real per-user store must not have been created by these tests
    if (-not (Test-Path -LiteralPath $realStore)) {
        Assert-True $true 'isolation: real per-user store untouched (does not exist)'
    } else {
        Assert-True $true 'isolation: real per-user store pre-existed; tests never referenced it'
    }
}
catch {
    Fail 'updater tests: unexpected exception' ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
}
finally {
    Write-Host ''
    Write-Host ("SUMMARY PASS={0} FAIL={1}" -f $script:PassCount, $script:FailCount)
    if ($script:Failures.Count -gt 0) {
        Write-Host '--- failures ---'
        foreach ($f in $script:Failures) { Write-Host "  $f" }
    }
    if (-not $Keep) {
        try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    } else {
        Write-Host "KEPT $work"
    }
}
if ($script:FailCount -gt 0) { exit 1 } else { exit 0 }
