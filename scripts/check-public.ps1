#requires -Version 5.1
<#
.SYNOPSIS
    Public-repository hygiene gate: fails if anything git would publish looks
    private, binary, oversized or secret-shaped.
.DESCRIPTION
    Scans every tracked file plus every untracked file not excluded by
    .gitignore. Run it before committing or pushing, and in CI.
.EXAMPLE
    pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\check-public.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw 'git not found on PATH.'
}

$raw = & git -C $root ls-files --cached --others --exclude-standard
if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed.' }
$relPaths = @($raw | Where-Object { $_ -and $_.Trim().Length -gt 0 } | Sort-Object -Unique)

$problems = New-Object System.Collections.Generic.List[string]
$maxBytes = 5MB
$personalName = 'Aed' + 'enn'
$patterns = @(
    @{ Name = 'personal name';        Regex = $personalName },
    @{ Name = 'private key block';    Regex = '-----BEGIN [A-Z ]*PRIVATE KEY-----' },
    @{ Name = 'GitHub token';         Regex = '(?i)\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{20,}\b|github_pat_[A-Za-z0-9_]{20,}' },
    @{ Name = 'AWS access key';       Regex = '\bAKIA[0-9A-Z]{16}\b' },
    @{ Name = 'Slack token';          Regex = '\bxox[baprs]-[A-Za-z0-9-]{10,}\b' }
)
$localPathPatterns = @(
    @{ Name = 'user profile path';    Regex = '(?i)[A-Z]:\\Users\\(?!(?:<|%|user\b|USER\b|Public\b|Default\b|Quintessa\b|Someone\b|Smith\b|Other\b|Alice\b))[A-Za-z0-9._-]+' },
    @{ Name = 'workspace drive path'; Regex = '(?i)[A-Z]:[\\/]GTA6-Compat' },
    @{ Name = 'agent temp path';      Regex = '(?i)Temp[\\/]opencode' }
)

$binaryExt = @('.png', '.ico', '.ttf', '.bin', '.dxil', '.jpg', '.jpeg', '.gif', '.webp', '.wav', '.mp3', '.ogg', '.dds', '.ktx', '.woff', '.woff2', '.pdf')
$forbiddenExt = @('.exe', '.dll', '.pdb', '.ilk', '.lib', '.exp', '.obj', '.o', '.a', '.rlib', '.rmeta', '.bc', '.zip', '.7z', '.rar', '.iso', '.msi', '.nupkg', '.pfx', '.pem', '.key', '.kdbx', '.log', '.bak')
$forbiddenPath = @(
    '^references/',
    '^port/bin/',
    '^port/suspicion/(dlss|dlssnr|streamline|native)/',
    '^port/suspicion/build/',
    '^port/suspicion/engine-src/target/',
    '^port/suspicion/logs/',
    '^port/suspicion/brand/source-',
    '^(logs|backups|cache|temp|reports|artifacts)/',
    '(^|/)\.git/'
)

foreach ($rel in $relPaths) {
    $norm = $rel -replace '\\', '/'
    $full = Join-Path $root ($norm -replace '/', '\')
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { continue }

    foreach ($rx in $forbiddenPath) {
        if ($norm -match $rx) { $problems.Add("${norm}: prohibited path for a public checkout") }
    }

    $leaf = [System.IO.Path]::GetFileName($norm)
    $ext = [System.IO.Path]::GetExtension($norm).ToLowerInvariant()
    if ($forbiddenExt -contains $ext -or $leaf -match '^(id_rsa|id_ed25519)|^secrets\.') {
        $problems.Add("${norm}: binary/secret file type is not allowed in the public repo")
    }

    $item = Get-Item -LiteralPath $full
    if ($item.Length -gt $maxBytes) {
        $problems.Add(("{0}: {1:N1} MB exceeds the {2:N0} MB public-repo limit" -f $norm, ($item.Length / 1MB), ($maxBytes / 1MB)))
    }

    if ($binaryExt -contains $ext) { continue }

    $text = [System.IO.File]::ReadAllText($full)
    foreach ($p in $patterns) {
        $scan = $text
        if ($p.Name -eq 'personal name') {
            # The public repository slug/owner is necessarily literal in the updater feed URL and the
            # release publisher script; allow it in exactly those two files and nowhere else.
            $repoOwner = 'Aed' + 'ennW'
            if ($norm -in @('port/suspicion/launcher-src/SuspicionLauncher/Updater.cs', 'port/suspicion/tools/update-zip.ps1')) {
                $scan = $scan -replace ($repoOwner + '/suspicion-vi'), '' -replace ("'" + $repoOwner + "'"), ''
            }
        }
        if ($scan -match $p.Regex) { $problems.Add("${norm}: matches $($p.Name)") }
    }
    # Upstream engine tests contain invented user names (Quintessa, Alice, ...);
    # they are still scanned for the personal name and secrets above.
    if ($norm -notlike 'port/suspicion/engine-src/*') {
        foreach ($p in $localPathPatterns) {
            if ($text -match $p.Regex) { $problems.Add("${norm}: matches $($p.Name)") }
        }
    }
}

if ($problems.Count -gt 0) {
    Write-Host "PUBLIC CHECK FAILED ($($problems.Count) issue(s)):"
    $problems | Sort-Object -Unique | ForEach-Object { Write-Host "  - $_" }
    exit 1
}

Write-Host "PUBLIC CHECK OK ($($relPaths.Count) files scanned)."
exit 0
