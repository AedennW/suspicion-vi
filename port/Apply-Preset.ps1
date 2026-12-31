<#
.SYNOPSIS
  Applies one of the built-in Suspect graphics presets to the Suspicion VI GTA VI
  port, then the vendor profile for this PC's GPU.

.DESCRIPTION
  Thin wrapper around Set-VendorProfile.ps1 -Preset <name>:
    1. backs up launcher config, classic suspect.toml and Native settings,
    2. applies the built-in preset through the launcher CLI
       (--settings --option meta.profile=<name>),
    3. selects the engine for this GPU vendor (classic on NVIDIA, native on
       AMD/Intel) and applies the vendor's upscaler / frame generation options,
    4. prints the resulting options.

  Presets: ps5_pro, series_x, series_s, low_spec_8gb, high_end_pc, best_picture.
  Use -Preset list to see one-line descriptions.

.EXAMPLE
  .\Apply-Preset.ps1 series_x
.EXAMPLE
  .\Apply-Preset.ps1 low_spec_8gb -FgMultiplier 2x
.EXAMPLE
  .\Apply-Preset.ps1 high_end_pc -WhatIf
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('ps5_pro', 'series_x', 'series_s', 'low_spec_8gb', 'high_end_pc', 'best_picture', 'list')]
    [string]$Preset,

    [ValidateSet('auto', 'nvidia', 'amd', 'intel')]
    [string]$Vendor = 'auto',

    [ValidateSet('keep', 'off', '2x', '3x', '4x', '5x', '6x')]
    [string]$FgMultiplier = 'keep',

    [switch]$DlssNr
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$presets = @(
    @{ Name = 'ps5_pro';      Description = 'PS5 Pro console profile (series-x base, balanced upscaling, ray reconstruction, Reflex Boost, 2x frame gen)' },
    @{ Name = 'series_x';     Description = 'Xbox Series X console profile (quality upscaling, Reflex Boost, 2x frame gen)' },
    @{ Name = 'series_s';     Description = 'Xbox Series S console profile (series-s base, balanced upscaling, Reflex, 2x frame gen)' },
    @{ Name = 'low_spec_8gb'; Description = '8 GB PC profile (series-s base, quality upscaling, low-memory on, 85% VRAM limit, Reflex, 2x frame gen)' },
    @{ Name = 'high_end_pc';  Description = 'High-end PC profile (series-x base, balanced upscaling, ray reconstruction, rt crisp, Reflex Boost, 2x frame gen)' },
    @{ Name = 'best_picture'; Description = 'Best picture preset, sized to the card by VRAM (on 8 GB: ray tracing crisp, ray reconstruction, frame gen off)' }
)

if ($Preset -eq 'list') {
    Write-Host 'Available Suspect presets:'
    foreach ($p in $presets) {
        Write-Host ("  {0,-14} {1}" -f $p.Name, $p.Description)
    }
    Write-Host ''
    Write-Host 'Apply one with:  .\Apply-Preset.ps1 <name> [-FgMultiplier off|2x|3x|4x|5x|6x] [-DlssNr] [-Vendor auto|nvidia|amd|intel] [-WhatIf]'
    exit 0
}

$core = Join-Path $PSScriptRoot 'Set-VendorProfile.ps1'
if (-not (Test-Path -LiteralPath $core -PathType Leaf)) {
    throw "Set-VendorProfile.ps1 not found beside Apply-Preset.ps1 ($core)"
}

$call = @{ Vendor = $Vendor; Preset = $Preset; FgMultiplier = $FgMultiplier; DlssNr = [bool]$DlssNr }
if ($WhatIfPreference) { $call['WhatIf'] = $true }
& $core @call
if ($?) { exit 0 } else { exit 1 }
