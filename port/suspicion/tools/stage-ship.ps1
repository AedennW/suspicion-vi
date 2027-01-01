<#
.SYNOPSIS
  Stages a clean PC-port-only ship folder for Suspicion VI and prints SHA-256 hashes.
.DESCRIPTION
  Copies exactly the runtime allowlist into <port>\suspicion\dist\suspicion (override with -OutDir),
  fails if any allowlisted file is missing, fails if anything outside the allowlist ends up inside the
  ship folder (no dev trees, tools, logs, README, brand art, build output or %LOCALAPPDATA% store),
  then writes SHA256SUMS.txt beside the ship folder and prints the table.
#>
param(
    [string]$OutDir = '',
    [string]$ZipPath = '',
    [switch]$SkipZip
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'dist\suspicion' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
if ((Split-Path -Leaf $OutDir) -ne 'suspicion') {
    throw "Ship folder leaf must be 'suspicion': $OutDir"
}
# The ship folder is deleted and rebuilt below; it must live under <root>\dist\ so a bad -OutDir
# can never resolve to the project root (also named 'suspicion') or any source folder.
$rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
$distRoot = Join-Path $rootFull 'dist'
if ($OutDir -eq $rootFull -or -not $OutDir.StartsWith($distRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Ship folder must live under $distRoot (got $OutDir)"
}

# Version comes from Brand.cs (single source of truth); release builds assert the csproj and
# staged VERSION agree so the updater's VERSION marker can never drift from the binary.
$brandPath = Join-Path $root 'launcher-src\SuspicionLauncher\Brand.cs'
$brandText = Get-Content -LiteralPath $brandPath -Raw
$vm = [regex]::Match($brandText, 'public\s+const\s+string\s+Version\s*=\s*"([^"]+)"')
if (-not $vm.Success) { throw "Could not read Brand.Version from $brandPath" }
$version = $vm.Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Brand.Version is not x.y.z: '$version'" }
foreach ($projRel in @('launcher-src\SuspicionLauncher\SuspicionLauncher.csproj', 'launcher-src\SuspicionNative\SuspicionNative.csproj')) {
    $projPath = Join-Path $root $projRel
    $projText = Get-Content -LiteralPath $projPath -Raw
    foreach ($tag in @('Version', 'AssemblyVersion', 'FileVersion')) {
        $pm = [regex]::Match($projText, "<$tag>([^<]+)</$tag>")
        $wantValue = if ($tag -eq 'Version') { $version } else { "$version.0" }
        if (-not $pm.Success -or $pm.Groups[1].Value.Trim() -ne $wantValue) {
            throw "$projRel <$tag> is '$($pm.Groups[1].Value)' but Brand.Version is $version (expected $wantValue)"
        }
    }
}

$topFiles = @(
    'SuspicionLauncher.exe',
    'SuspicionNative.exe',
    'SuspicionVI.exe',
    'fidelity30.toml',
    'LICENSE',
    'NOTICE.md',
    'NOTICE-SUSPICION.md'
)
$generatedTop = @('VERSION')
$alias = 'suspect-classic.exe'
$runtimeFiles = @(
    'dlss\nvngx_dlss.dll',
    'dlss\nvngx_dlssd.dll',
    'dlss\nvngx_dlssnr.dll',
    'dlss\nvngx_dlss.license.txt',
    'dlssnr\fp8\nvngx_dlssnr.dll',
    'streamline\sl.common.dll',
    'streamline\sl.interposer.dll',
    'streamline\sl.dlss.dll',
    'streamline\sl.dlss_g.dll',
    'streamline\sl.reflex.dll',
    'streamline\sl.pcl.dll',
    'streamline\nvngx_dlssg.dll',
    'streamline\license.txt',
    'streamline\reflex.license.txt'
)
# Native payload bundled beside the launcher: the launcher provisions %LOCALAPPDATA%\Suspect\native from
# native\ on first use (starter, json, vendor sets for NVIDIA / AMD / Intel, licences). Listed in
# tools\native-payload.txt so the allowlist stays explicit.
$payloadManifest = Join-Path $PSScriptRoot 'native-payload.txt'
$nativePayload = @(Get-Content -LiteralPath $payloadManifest | Where-Object { $_.Trim().Length -gt 0 } | ForEach-Object { 'native\' + $_.Trim() })
if ($nativePayload.Count -eq 0) { throw "Native payload manifest is empty: $payloadManifest" }
$expected = @($topFiles) + $generatedTop + $alias + $runtimeFiles + $nativePayload

# 1. Every source must exist before the ship folder is touched.
$missing = New-Object System.Collections.Generic.List[string]
foreach ($rel in @($topFiles) + $alias + $runtimeFiles + $nativePayload) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $rel) -PathType Leaf)) { $missing.Add($rel) }
}
if ($missing.Count -gt 0) {
    throw ("Missing ship source file(s):`n  " + ($missing -join "`n  "))
}

# 2. Clean the ship folder (guarded by the leaf-name check above).
if (Test-Path -LiteralPath $OutDir) { Remove-Item -LiteralPath $OutDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# 3. Copy the allowlist only.
foreach ($rel in $topFiles) {
    Copy-Item -LiteralPath (Join-Path $root $rel) -Destination (Join-Path $OutDir $rel) -Force
}
[IO.File]::WriteAllText((Join-Path $OutDir 'VERSION'), ($version + "`n"), [Text.Encoding]::ASCII)
$aliasPath = Join-Path $OutDir $alias
try {
    New-Item -ItemType HardLink -Path $aliasPath -Target (Join-Path $OutDir 'SuspicionVI.exe') -ErrorAction Stop | Out-Null
}
catch {
    Copy-Item -LiteralPath (Join-Path $OutDir 'SuspicionVI.exe') -Destination $aliasPath -Force
}
foreach ($rel in @($runtimeFiles) + @($nativePayload)) {
    $dst = Join-Path $OutDir $rel
    $dir = Split-Path -Parent $dst
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    Copy-Item -LiteralPath (Join-Path $root $rel) -Destination $dst -Force
}

# 4. Allowlist audit: nothing extra, nothing missing, no junk names anywhere.
$actual = @(Get-ChildItem -LiteralPath $OutDir -Recurse -Force | Where-Object { -not $_.PSIsContainer } |
    ForEach-Object { $_.FullName.Substring($OutDir.Length + 1) } | Sort-Object)
$want = @($expected | Sort-Object)
$extra = @($actual | Where-Object { $_ -notin $want })
$absent = @($want | Where-Object { $_ -notin $actual })
if ($extra.Count -gt 0) { throw ("Ship folder contains non-allowlisted file(s):`n  " + ($extra -join "`n  ")) }
if ($absent.Count -gt 0) { throw ("Ship folder is missing file(s):`n  " + ($absent -join "`n  ")) }
$topDirs = @(Get-ChildItem -LiteralPath $OutDir -Directory -Force | ForEach-Object Name)
foreach ($d in $topDirs) {
    if ($d -notin @('dlss', 'dlssnr', 'streamline', 'native')) { throw "Ship folder contains non-allowlisted directory: $d" }
}
$banned = @($actual | Where-Object { $_ -match '(?i)(^|\\)(build|logs?|tools?|brand|engine-src|launcher-src|dist|bin|obj|target|home|dlss-int8|cache-next)(\\|$)|\.(pdb|log|md)$' -and $_ -notin @('NOTICE.md', 'NOTICE-SUSPICION.md', 'native\fsr\LICENSE.md', 'native\streamline\3rd-party-licenses.md') })
if ($banned.Count -gt 0) { throw ("Ship folder contains excluded path(s):`n  " + ($banned -join "`n  ")) }
foreach ($required in @('README.md', 'brand', 'tools', 'logs', 'build', 'engine-src', 'launcher-src')) {
    if (Test-Path -LiteralPath (Join-Path $OutDir $required)) { throw "Ship folder contains excluded path: $required" }
}

# 5. Hashes: write SHA256SUMS.txt beside the ship folder, outside it.
$sumsPath = Join-Path (Split-Path -Parent $OutDir) 'SHA256SUMS.txt'
$lines = New-Object System.Collections.Generic.List[string]
$rows = New-Object System.Collections.Generic.List[object]
foreach ($rel in $want) {
    $full = Join-Path $OutDir $rel
    $h = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash.ToLowerInvariant()
    $len = (Get-Item -LiteralPath $full).Length
    $lines.Add(("{0}  {1}" -f $h, ($rel -replace '\\', '/')))
    $rows.Add([pscustomobject]@{ SHA256 = $h; Bytes = $len; Path = $rel })
}
$lines | Set-Content -LiteralPath $sumsPath -Encoding ascii
$total = ($rows | Measure-Object -Property Bytes -Sum).Sum
Write-Output ("ship folder : {0}" -f $OutDir)
Write-Output ("files       : {0} (allowlist only, {1:N0} bytes / {2:N1} MB)" -f $rows.Count, $total, ($total / 1MB))
Write-Output ("hashes      : {0}" -f $sumsPath)
Write-Output ''
$rows | Sort-Object Path | ForEach-Object { "{0}  {1,10}  {2}" -f $_.SHA256, $_.Bytes, $_.Path }
Write-Output 'ship staging OK'

# 6. One-download zip: top-level SuspicionVI\ folder holding the allowlisted ship folder byte for byte.
if (-not $SkipZip) {
    if (-not $ZipPath) { $ZipPath = Join-Path (Split-Path -Parent $OutDir) ("SuspicionVI-$version-win-x64.zip") }
    $ZipPath = [IO.Path]::GetFullPath($ZipPath)
    $distDir = Split-Path -Parent $ZipPath
    if (-not (Test-Path -LiteralPath $distDir)) { New-Item -ItemType Directory -Force -Path $distDir | Out-Null }
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    # Reproducible archive: fixed entry timestamp (SOURCE_DATE_EPOCH override) and sorted entry order,
    # so staging the same files twice yields the same zip hash and the release body cannot go stale.
    $entryTime = [DateTimeOffset]::Parse('2027-01-01T00:00:00Z', [Globalization.CultureInfo]::InvariantCulture)
    if ($env:SOURCE_DATE_EPOCH) {
        $epochSeconds = [long]$env:SOURCE_DATE_EPOCH
        $entryTime = [DateTimeOffset]::FromUnixTimeSeconds($epochSeconds)
    }
    Add-Type -AssemblyName System.IO.Compression | Out-Null
    $fs = [IO.File]::Open($ZipPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        $archive = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($rel in $want) {
                $srcFull = Join-Path $OutDir $rel
                $entryName = 'SuspicionVI/' + ($rel -replace '\\', '/')
                $entry = $archive.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = $entryTime
                $inStream = [IO.File]::OpenRead($srcFull)
                try {
                    $outStream = $entry.Open()
                    try { $inStream.CopyTo($outStream, 1048576) } finally { $outStream.Dispose() }
                } finally { $inStream.Dispose() }
            }
        } finally { $archive.Dispose() }
    } finally { $fs.Dispose() }
    $zipLen = (Get-Item -LiteralPath $ZipPath).Length
    if ($zipLen -ge 2GB) { throw ("Zip exceeds GitHub's 2 GiB release asset limit: {0:N0} bytes" -f $zipLen) }
    $zipHash = (Get-FileHash -LiteralPath $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $zipSums = Join-Path $distDir ((Split-Path -Leaf $ZipPath) + '.sha256')
    ("{0}  {1}" -f $zipHash, (Split-Path -Leaf $ZipPath)) | Set-Content -LiteralPath $zipSums -Encoding ascii
    Write-Output ("zip         : {0} ({1:N0} bytes / {2:N1} MB)" -f $ZipPath, $zipLen, ($zipLen / 1MB))
    Write-Output ("zip sha256  : {0}" -f $zipHash)
    Write-Output ("zip sums    : {0}" -f $zipSums)
}
