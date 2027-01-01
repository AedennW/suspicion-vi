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
    [string]$OutDir = ''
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

$topFiles = @(
    'SuspicionLauncher.exe',
    'SuspicionNative.exe',
    'SuspicionVI.exe',
    'fidelity30.toml',
    'LICENSE',
    'NOTICE.md',
    'NOTICE-SUSPICION.md'
)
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
$expected = @($topFiles) + $alias + $runtimeFiles

# 1. Every source must exist before the ship folder is touched.
$missing = New-Object System.Collections.Generic.List[string]
foreach ($rel in @($topFiles) + $alias + $runtimeFiles) {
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
$aliasPath = Join-Path $OutDir $alias
try {
    New-Item -ItemType HardLink -Path $aliasPath -Target (Join-Path $OutDir 'SuspicionVI.exe') -ErrorAction Stop | Out-Null
}
catch {
    Copy-Item -LiteralPath (Join-Path $OutDir 'SuspicionVI.exe') -Destination $aliasPath -Force
}
foreach ($rel in $runtimeFiles) {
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
    if ($d -notin @('dlss', 'dlssnr', 'streamline')) { throw "Ship folder contains non-allowlisted directory: $d" }
}
$banned = @($actual | Where-Object { $_ -match '(?i)(^|\\)(build|logs?|tools?|brand|engine-src|launcher-src|dist|bin|obj|target)(\\|$)|\.(pdb|log|md)$' -and $_ -notin @('NOTICE.md', 'NOTICE-SUSPICION.md') })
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
