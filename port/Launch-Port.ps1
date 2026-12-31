<#
.SYNOPSIS
  Starts the Suspicion VI GTA VI port launcher with the engine that matches this
  PC's GPU vendor and the vendor switches the launcher can actually carry.

.DESCRIPTION
  Reads the GPU vendor from the Suspect launcher (--gpu, hardware read only).

  - NVIDIA: Suspect Classic, already the launcher default on RTX cards.
  - AMD / Intel: Suspect Classic is NVIDIA-only (launcher gpu.rs
    CLASSIC_NVIDIA_ONLY), so the launcher engine is switched to Native when it
    is not already. Native has its own settings store (settings.ini /
    menu_style.ini, written by Set-VendorProfile.ps1 / Apply-Preset.ps1).

  AMD Anti-Lag 2: the engine code exists in both engines, switched by
  SUSPECT_ANTILAG=1 (Classic, engine/crates/suspect-gpu/src/antilag.rs) and
  SUSPECT_NATIVE_ANTILAG=1 (Native, native/features.patch), AMD cards only.
  The launcher strips inherited SUSPECT_* environment variables before
  starting either engine (launcher src-tauri/src/engine.rs not_inherited /
  spawn; native.rs spawn), so a variable set in this shell never reaches an
  engine. What does reach Classic is the launcher's own --set switch on
  --play / --plan / --prepare (merged into the engine environment) or a
  [overrides] entry in suspect.toml. This script appends
  "`--set SUSPECT_ANTILAG=1" to those commands on NVIDIA so the Classic
  engine receives the opt-in; Anti-Lag 2 itself only activates on an AMD host,
  so on NVIDIA the switch is inert. Native's SUSPECT_NATIVE_ANTILAG has no
  launcher hook: the launcher builds Native's environment itself
  (native.rs plan()) and ignores --set for Native. On AMD cards the latency
  control available through the stock launcher is the Radeon driver's
  Anti-Lag setting; see port\docs\VENDOR-MATRIX.md for the source evidence.

  With arguments (--plan, --play, --settings ...) they are passed to
  Suspect-Launcher.exe and its output is shown; with none, the launcher
  window opens and this script exits.
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$LauncherArgs = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$exe = Join-Path $PSScriptRoot 'bin\Suspect-Launcher.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    Write-Error "Suspect launcher not found: $exe"
    exit 1
}

# GPU vendor (live query; --gpu only reads hardware)
$maker = ''
try {
    $raw = (& $exe --gpu 2>$null | Out-String)
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($raw)) {
        $gpu = $raw | ConvertFrom-Json
        if ($null -ne $gpu -and $null -ne $gpu.pc -and $null -ne $gpu.pc.card) {
            $maker = [string]$gpu.pc.card.maker
        }
    }
}
catch { $maker = '' }

# Classic is NVIDIA-only; AMD and Intel cards run Suspect Native.
if ($maker -in @('amd', 'intel')) {
    $cfgPath = Join-Path $env:LOCALAPPDATA 'Suspect\launcher\config.json'
    $current = ''
    if (Test-Path -LiteralPath $cfgPath -PathType Leaf) {
        try { $current = [string]((Get-Content -LiteralPath $cfgPath -Raw | ConvertFrom-Json).engine) } catch { $current = '' }
    }
    if ($current -ne 'native') {
        $null = (& $exe --engine native 2>$null | Out-String)
        Write-Host ("Port: {0} GPU - engine set to Native (Suspect Classic is NVIDIA-only)." -f $maker)
    }
    Write-Host ("Port: {0} GPU - Native settings come from Set-VendorProfile.ps1 / Apply-Preset.ps1; for low latency use the Radeon driver's Anti-Lag (Native's SUSPECT_NATIVE_ANTILAG is stripped by the launcher)." -f $maker)
}

# The launcher strips inherited SUSPECT_* variables; --set is its supported route for Classic one-run flags.
$isRunCommand = $false
if ($LauncherArgs.Count -gt 0) {
    $isRunCommand = $LauncherArgs[0] -in @('--play', '--plan', '--prepare')
}
if ($isRunCommand -and $maker -eq 'nvidia') {
    $hasAntiLag = $false
    for ($i = 0; $i -lt $LauncherArgs.Count; $i++) {
        $a = $LauncherArgs[$i]
        if ($a -eq '--set' -and ($i + 1) -lt $LauncherArgs.Count -and $LauncherArgs[$i + 1] -match '^SUSPECT_ANTILAG=') {
            $hasAntiLag = $true
        }
        elseif ($a -match '^SUSPECT_ANTILAG=') {
            $hasAntiLag = $true
        }
    }
    if (-not $hasAntiLag) {
        $LauncherArgs = @($LauncherArgs) + @('--set', 'SUSPECT_ANTILAG=1')
    }
}

if ($LauncherArgs.Count -gt 0) {
    & $exe @LauncherArgs 2>&1 | Out-Host
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 0 }
    exit $code
}

Start-Process -FilePath $exe
exit 0
