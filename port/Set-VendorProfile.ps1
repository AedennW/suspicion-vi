<#
.SYNOPSIS
  Applies the Suspicion VI GTA VI port vendor profile for the detected GPU and,
  optionally, a built-in graphics preset.

.DESCRIPTION
  Detects the GPU vendor through the Suspect launcher (--gpu), picks the engine
  that vendor runs (Classic on NVIDIA, Native on AMD/Intel), applies the
  vendor's upscaler / frame generation options and, when -Preset is given,
  applies the built-in preset first.

  NVIDIA : engine classic; DLSS upscaler; frame generation backend auto
           (DLSS-G / Multi Frame Generation 2x-6x on RTX 40/50); Reflex or
           Reflex Boost from the preset; optional -DlssNr (DLSS 5 Neural
           Rendering, RTX cards, experimental).
  AMD    : engine native; FSR upscaler; FSR frame generation (2x, the most
           FSR FG produces); Reflex off. Native also carries XeSS FG and MVFG
           generators in its own F1 menu (not selected here). AMD Anti-Lag 2
           code exists in both engines, env-gated (SUSPECT_ANTILAG=1 Classic /
           SUSPECT_NATIVE_ANTILAG=1 Native, Radeon only), but the stock
           launcher strips inherited SUSPECT_* variables and has no Native
           env hook, so through the launcher the driver's Radeon Anti-Lag is
           the reachable low-latency switch. See docs\VENDOR-MATRIX.md §5.
  Intel  : engine native; FSR upscaler; FSR frame generation (2x); Reflex off.
           Native has no XeSS upscaler (launcher src-tauri/src/gpu.rs,
           native_can) but its F1 menu does offer XeSS FG (up to 4x on Intel
           per upstream docs, untested) and MVFG; the Classic TOML is still
           written with xess in case Classic ever runs on Intel.

  Classic engine options live in %LOCALAPPDATA%\Suspect\data\suspect.toml and
  are written through the launcher CLI (--settings --option section.key=word).
  Native engine options live in
  %LOCALAPPDATA%\Suspect\native\home\data\<profile>\settings.ini and
  menu_style.ini and are written directly, using the same key/value rules as
  launcher\src-tauri\src\native_settings.rs. Every vendor override after a
  preset flips meta.profile to "custom" (settings.rs change_in); the values
  are the preset's plus the vendor keys listed above.

  Backups of config.json, suspect.toml and the Native settings files go to
  <repo>\backups\launcher\ before anything is written.

.EXAMPLE
  .\Set-VendorProfile.ps1 -Preset low_spec_8gb
  Auto-detect the GPU, apply the 8 GB PC preset, then the vendor overrides.
.EXAMPLE
  .\Set-VendorProfile.ps1 -Preset high_end_pc -FgMultiplier 4x
.EXAMPLE
  .\Set-VendorProfile.ps1 -Preset ps5_pro -Vendor nvidia -WhatIf
  Show the planned changes without touching any file.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [ValidateSet('auto', 'nvidia', 'amd', 'intel')]
    [string]$Vendor = 'auto',

    [ValidateSet('none', 'ps5_pro', 'series_x', 'series_s', 'low_spec_8gb', 'high_end_pc', 'best_picture')]
    [string]$Preset = 'none',

    [ValidateSet('keep', 'off', '2x', '3x', '4x', '5x', '6x')]
    [string]$FgMultiplier = 'keep',

    [switch]$DlssNr
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:DryRun = [bool]$WhatIfPreference
$script:Stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

# --- vendor table (source of truth: Suspect launcher gpu.rs + engine settings) ---
$vendorTable = @{
    nvidia = @{
        Engine            = 'classic'
        ClassicUpscaler   = 'dlss'
        ClassicFg         = 'auto'
        NativeUpscaler    = $null
        NativeFg          = $null
        NativeFgMax       = 0
        FeatureListEngine = 'classic_can'
    }
    amd    = @{
        Engine            = 'native'
        ClassicUpscaler   = 'fsr'
        ClassicFg         = 'fsr'
        NativeUpscaler    = 'fsr'
        NativeFg          = 'fsr'
        NativeFgMax       = 2
        FeatureListEngine = 'native_can'
    }
    intel  = @{
        Engine            = 'native'
        ClassicUpscaler   = 'xess'
        ClassicFg         = 'xess'
        NativeUpscaler    = 'fsr'
        NativeFg          = 'fsr'
        NativeFgMax       = 2
        FeatureListEngine = 'native_can'
    }
}

# Native equivalent of each Classic preset (native_settings.rs: CONSOLES, PS5_PRO).
# Best-effort for every preset except ps5_pro, which gets the launcher's full
# PS5 Pro profile (minus Classic-only keys, as native_settings.rs PS5_PRO does).
$nativePresetMap = @{
    ps5_pro      = @{ Console = 'series-x'; RayTracing = 'hardware'; UpscalerMode = 'balanced' }
    series_x     = @{ Console = 'series-x'; RayTracing = 'hardware'; UpscalerMode = 'quality' }
    series_s     = @{ Console = 'series-s'; RayTracing = 'off';      UpscalerMode = 'balanced' }
    low_spec_8gb = @{ Console = 'series-s'; RayTracing = 'off';      UpscalerMode = 'quality' }
    high_end_pc  = @{ Console = 'series-x'; RayTracing = 'hardware'; UpscalerMode = 'balanced' }
    best_picture = @{ Console = 'series-x'; RayTracing = 'hardware'; UpscalerMode = 'quality' }
}

# native_settings.rs PS5_PRO: Native's words for Classic's ps5_pro preset.
$ps5ProNative = @(
    @('upscaler', 'dlss'), @('upscaler_mode', 'balanced'), @('upscaler_sharpening', 'off'),
    @('ray_reconstruction', 'on'), @('rr_raw', 'on'), @('rr_preset', ''), @('dlss_preset', ''),
    @('frame_generation', '2x'), @('frame_generator', ''), @('reflex', 'boost'),
    @('texture_detail', ''), @('mip_bias', ''), @('aniso', ''), @('stream_budget', ''),
    @('card_budget', ''), @('object_detail_distance', ''), @('texture_distance_all', ''),
    @('ray_tracing', 'hardware'), @('rt_local_shadows', ''), @('rt_directional_shadows', 'low'),
    @('rt_lod_light_shadows', 'on'), @('rt_dynamic_shadows', 'on'), @('bvh_quality', 'ultra'),
    @('global_illumination_quality', 'high'), @('reflection_quality', 'high'), @('mirror_quality', 'high'),
    @('directional_shadow_quality', 'high'), @('local_shadow_quality', 'high'),
    @('shadow_soft_shadows', 'high'), @('directional_screen_space_shadow_quality', '2'),
    @('shadow_alpha_shadow_quality', 'high'), @('shadow_alpha_tinted_shadows', 'on'),
    @('shadow_grass_shadows', 'high'), @('shadow_long_shadows', 'on'), @('shadow_particle_shadows', 'on'),
    @('lighting_quality', 'high'), @('particle_quality', 'high'), @('subsurface_scatter_quality', 'high'),
    @('tessellation', 'high'), @('decal_quality', 'high'), @('deepsurface_quality', 'high'),
    @('fur_display_quality', 'high'), @('hair_gpu_memory_budget', 'high'),
    @('hair_simulation_quality', 'high'), @('pom_quality', 'high'), @('damage_models_enabled', 'on'),
    @('decoration_texture_shift', '0'), @('texture_upgrades_a_frame', '20'),
    @('texture_streaming_quality', 'high'), @('people_texture_limit', 'ultra'),
    @('people_props_texture_limit', 'ultra'), @('vehicle_texture_limit', 'ultra'),
    @('weapon_texture_limit', 'high'), @('vehicle_hd_count', '2'),
    @('volumetrics_lighting_quality', 'medium'), @('volumetrics_raymarch_resolution_unclamped', 'on'),
    @('water_lighting_quality', 'high'), @('water_simulation_quality', 'high'),
    @('water_surface_wave_sim_quality', 'high'), @('map_msaa', 'on'), @('timecycle_quality', 'medium'),
    @('async_compute_enabled', 'off'), @('frame_rate', 'unlimited'), @('motion_blur', 'on'),
    @('first_person', 'off'), @('scaling_mode', '1/1')
)

# --- helpers ---
function Get-JsonProp {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $prop = $Object.PSObject.Properties[$Name]
    if ($null -eq $prop) { return $null }
    return $prop.Value
}

function Format-CliArgs {
    param([string[]]$Arguments)
    return ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
}

function Invoke-LauncherCli {
    param([string[]]$Arguments, [switch]$AllowFailure)
    $shown = Format-CliArgs $Arguments
    if ($script:DryRun) {
        Write-Host "[WhatIf] would run: Suspect-Launcher.exe $shown"
        return $null
    }
    # Pipeline keeps PowerShell waiting for the GUI-subsystem launcher and sets $LASTEXITCODE.
    $text = (& $script:Exe @Arguments 2>$null | Out-String).Trim()
    $code = $LASTEXITCODE
    if ($code -ne 0 -and -not $AllowFailure) {
        if ($text) { Write-Host $text }
        throw "Suspect-Launcher.exe $shown exited with code $code"
    }
    if ([string]::IsNullOrWhiteSpace($text)) { return $null }
    try { return ($text | ConvertFrom-Json) } catch { return $text }
}

function ConvertTo-IniEntry {
    param([string]$Line)
    $t = $Line.TrimStart([char]0xFEFF).Trim()
    if ($t.Length -eq 0) { return $null }
    if ($t.StartsWith(';') -or $t.StartsWith('#') -or $t.StartsWith('[')) { return $null }
    $idx = $t.IndexOf('=')
    if ($idx -lt 0) { return $null }
    $k = $t.Substring(0, $idx).Trim()
    $v = $t.Substring($idx + 1)
    $cut = $v.IndexOfAny([char[]]@(';', '#'))
    if ($cut -ge 0) { $v = $v.Substring(0, $cut) }
    return @{ Key = $k; Value = $v.Trim() }
}

# Mirrors native_settings.rs `with(text, def, value)`: replace the last line of
# the key, else add it to the end of [picture] (or append the line for the
# menu file, which has no sections). Empty value resets to "default" or drops
# the menu line.
function Set-IniValue {
    param([string]$Text, [string]$Key, [string]$Value, [switch]$Menu)
    $bom = ''
    if ($Text.Length -gt 0 -and [int]$Text[0] -eq 0xFEFF) {
        $bom = [string][char]0xFEFF
        $Text = $Text.Substring(1)
    }
    $nl = if ($Text -match "`r`n") { "`r`n" } else { "`n" }
    $lines = New-Object 'System.Collections.Generic.List[string]'
    if ($Text.Length -gt 0) {
        $arr = $Text -split "`r?`n"
        $count = $arr.Length
        if ($count -gt 0 -and $arr[$count - 1] -eq '') { $count-- }
        for ($i = 0; $i -lt $count; $i++) { $lines.Add($arr[$i]) }
    }
    $last = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $e = ConvertTo-IniEntry $lines[$i]
        if ($null -ne $e -and $e.Key -eq $Key) { $last = $i }
    }
    if ($Menu -and [string]::IsNullOrEmpty($Value)) {
        if ($last -lt 0) { return ($bom + $Text) }
        for ($i = $lines.Count - 1; $i -ge 0; $i--) {
            $e = ConvertTo-IniEntry $lines[$i]
            if ($null -ne $e -and $e.Key -eq $Key) { $lines.RemoveAt($i) }
        }
    }
    else {
        $lineValue = if ([string]::IsNullOrEmpty($Value)) { 'default' } else { $Value }
        $line = "$Key = $lineValue"
        if ($last -ge 0) {
            $lines[$last] = $line
        }
        elseif ([string]::IsNullOrEmpty($Value)) {
            return ($bom + $Text)
        }
        elseif ($Menu) {
            $lines.Add($line)
        }
        else {
            $header = -1
            for ($i = 0; $i -lt $lines.Count; $i++) {
                if ($lines[$i].Trim() -eq '[picture]') { $header = $i; break }
            }
            if ($header -ge 0) {
                $end = $lines.Count
                for ($i = $header + 1; $i -lt $lines.Count; $i++) {
                    if ($lines[$i].Trim().StartsWith('[')) { $end = $i; break }
                }
                $insertAt = $header + 1
                for ($i = $end - 1; $i -gt $header; $i--) {
                    if ($null -ne (ConvertTo-IniEntry $lines[$i])) { $insertAt = $i + 1; break }
                }
                $lines.Insert($insertAt, $line)
            }
            else {
                $lines.Add('[picture]')
                $lines.Add($line)
            }
        }
    }
    $out = $bom + ($lines -join $nl)
    if ($lines.Count -gt 0) { $out += $nl }
    return $out
}

function Get-IniValue {
    param([string]$Text, [string]$Key)
    $value = ''
    foreach ($line in ($Text -split "`r?`n")) {
        $e = ConvertTo-IniEntry $line
        if ($null -ne $e -and $e.Key -eq $Key -and $e.Value.Length -gt 0) { $value = $e.Value }
    }
    if ($value -ieq 'default') { return '' }
    return $value.ToLowerInvariant()
}

function Get-TomlValue {
    param([string]$Text, [string]$Key)
    $m = [regex]::Match($Text, "(?m)^$([regex]::Escape($Key)) = `"([^`"]*)`"")
    if ($m.Success) { return $m.Groups[1].Value }
    $m = [regex]::Match($Text, "(?m)^$([regex]::Escape($Key)) = ([^\r\n#]+)")
    if ($m.Success) { return $m.Groups[1].Value.Trim() }
    return ''
}

function Read-TextFile {
    param([string]$Path)
    if (Test-Path -LiteralPath $Path -PathType Leaf) { return [System.IO.File]::ReadAllText($Path) }
    return ''
}

function Write-TextFile {
    param([string]$Path, [string]$Text)
    $enc = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text, $enc)
}

function Find-NativeSettingsDir {
    param([string]$LocalAppData)
    $root = Join-Path (Join-Path (Join-Path (Join-Path $LocalAppData 'Suspect') 'native') 'home') 'data'
    if (-not (Test-Path -LiteralPath $root -PathType Container)) { return $null }
    $candidates = @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^[0-9A-Fa-f]{8}$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'settings.ini') -PathType Leaf) })
    if ($candidates.Count -eq 0) { return $null }
    $preferred = $candidates | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'GraphicsProfiles') -PathType Container } | Select-Object -First 1
    if ($null -ne $preferred) { return $preferred.FullName }
    return $candidates[0].FullName
}

function Backup-File {
    param([string]$Source, [string]$BackupDir, [string]$Name)
    if (-not (Test-Path -LiteralPath $Source -PathType Leaf)) { return $null }
    if ($script:DryRun) {
        Write-Host "[WhatIf] would back up: $Source -> $BackupDir\$Name"
        return $null
    }
    if (-not (Test-Path -LiteralPath $BackupDir -PathType Container)) {
        New-Item -ItemType Directory -Path $BackupDir -Force | Out-Null
    }
    $target = Join-Path $BackupDir $Name
    if (Test-Path -LiteralPath $target) {
        $n = 1
        while (Test-Path -LiteralPath $target) {
            $target = Join-Path $BackupDir ("{0}-{1}{2}" -f [System.IO.Path]::GetFileNameWithoutExtension($Name), $n, [System.IO.Path]::GetExtension($Name))
            $n++
        }
    }
    Copy-Item -LiteralPath $Source -Destination $target -Force
    Write-Host "Backed up: $Source -> $target"
    return $target
}

function Assert-NoGameRunning {
    $names = @('game_scarlett_master', 'suspect-classic', 'suspect-native')
    $running = @(Get-Process -Name $names -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        throw ("Close the game and engine first ({0} running); settings are not written while a game is open." -f (($running | Select-Object -ExpandProperty ProcessName -Unique) -join ', '))
    }
}

# --- main ---
$script:Exe = Join-Path $PSScriptRoot 'bin\Suspect-Launcher.exe'
if (-not (Test-Path -LiteralPath $script:Exe -PathType Leaf)) {
    throw "Suspect launcher not found at $($script:Exe)"
}

$localAppData = $env:LOCALAPPDATA
if ([string]::IsNullOrWhiteSpace($localAppData)) { $localAppData = [Environment]::GetFolderPath('LocalApplicationData') }
if ([string]::IsNullOrWhiteSpace($localAppData)) { throw 'LOCALAPPDATA is not set.' }

$configPath = Join-Path (Join-Path (Join-Path $localAppData 'Suspect') 'launcher') 'config.json'
$tomlPath = Join-Path (Join-Path (Join-Path $localAppData 'Suspect') 'data') 'suspect.toml'
$projectRoot = Split-Path -Parent $PSScriptRoot
$backupDir = Join-Path (Join-Path $projectRoot 'backups') 'launcher'

Assert-NoGameRunning

# GPU / CPU detection (always live, including -WhatIf: it only reads hardware)
$rawGpu = (& $script:Exe --gpu 2>$null | Out-String)
if ($LASTEXITCODE -ne 0) { throw "Suspect-Launcher.exe --gpu exited with code $LASTEXITCODE" }
$gpu = ($rawGpu | ConvertFrom-Json)
$pc = Get-JsonProp $gpu 'pc'
$card = Get-JsonProp $pc 'card'
$detectedVendor = [string](Get-JsonProp $card 'maker')
$cardName = [string](Get-JsonProp $card 'name')
$cpuName = [string](Get-JsonProp $pc 'cpu')
$features = Get-JsonProp $pc 'features'

if ($Vendor -eq 'auto') {
    if ($detectedVendor -notin @('nvidia', 'amd', 'intel')) {
        throw "GPU vendor could not be detected (maker='$detectedVendor'). Pass -Vendor nvidia|amd|intel explicitly."
    }
    $vendorResolved = $detectedVendor
}
else {
    $vendorResolved = $Vendor
}
$v = $vendorTable[$vendorResolved]

# Preflight: AMD/Intel resolve to the Native engine, and the stock launcher refuses to
# activate Native (reports active=classic) when the Native runtime is not installed.
# Fail here, before any backup or write, instead of leaving a half-applied profile.
if ($v.Engine -eq 'native') {
    $nativeExePath = Join-Path $localAppData 'Suspect\native\suspect-native.exe'
    $nativeVerdict = [string](Get-JsonProp $features 'native')
    $nativeReady = (Test-Path -LiteralPath $nativeExePath -PathType Leaf) -and ($nativeVerdict -eq 'ok')
    if (-not $nativeReady) {
        $why = if (-not (Test-Path -LiteralPath $nativeExePath -PathType Leaf)) { "Native runtime not found at $nativeExePath" }
               elseif ($nativeVerdict -and $nativeVerdict -ne 'ok') { "Native verdict is '$nativeVerdict' (features.native)" }
               else { "Native runtime is not usable at $nativeExePath (features.native='$nativeVerdict')" }
        if ($script:DryRun) {
            Write-Warning "$why. A real run for $vendorResolved would stop here; nothing would be written."
        }
        else {
            throw "$why. $vendorResolved cards need the Native engine. Install/start Suspect Native once (Suspect-Launcher.exe --prepare or the launcher GUI) and re-run; nothing was changed."
        }
    }
}

# Frame generation target
$maxFg = [int]$v.NativeFgMax
if ($vendorResolved -eq 'nvidia') {
    $fgFeature = Get-JsonProp $features 'frame_generation'
    if ($null -ne $fgFeature) { $maxFg = [Math]::Max(1, [int]$fgFeature) } else { $maxFg = 1 }
}
$fgRequested = switch ($FgMultiplier) { 'keep' { 0 } 'off' { -1 } default { [int]($FgMultiplier.TrimEnd('x')) } }
$fgNote = ''
$classicFgWord = $null
if ($fgRequested -eq -1) {
    $classicFgWord = 'off'
}
elseif ($fgRequested -gt 0) {
    if ($maxFg -lt 2) {
        $fgNote = "frame generation is not available on this card (features.frame_generation=$maxFg); requested $FgMultiplier downgraded to off"
        $classicFgWord = 'off'
    }
    elseif ($fgRequested -gt $maxFg) {
        $fgNote = "requested $FgMultiplier exceeds the $maxFg" + "x maximum here; clamped to ${maxFg}x"
        $classicFgWord = "${maxFg}x"
    }
    else {
        $classicFgWord = "${fgRequested}x"
    }
}

Write-Host ("Detected GPU : {0} ({1})" -f $(if ($cardName) { $cardName } else { 'unknown' }), $(if ($detectedVendor) { $detectedVendor } else { 'unknown' }))
Write-Host ("Detected CPU : {0}" -f $(if ($cpuName) { $cpuName } else { 'unknown' }))
Write-Host ("Vendor       : {0} -> engine {1}" -f $vendorResolved, $v.Engine)
if ($fgNote) { Write-Warning $fgNote }

# What Classic TOML overrides apply after the preset
$classicChanges = New-Object 'System.Collections.Generic.List[string]'
if ($vendorResolved -ne 'nvidia') {
    $classicChanges.Add("graphics.upscaler=$($v.ClassicUpscaler)")
    $classicChanges.Add("graphics.fg_backend=$($v.ClassicFg)")
}
if ($null -ne $classicFgWord) { $classicChanges.Add("graphics.fg_multiplier=$classicFgWord") }
if ($DlssNr) {
    if ($vendorResolved -eq 'nvidia') {
        $nr = [string](Get-JsonProp $features 'neural_rendering')
        if ($nr -in @('native', 'driver')) {
            $classicChanges.Add('graphics.dlss_nr=on')
        }
        else {
            Write-Warning "DLSS 5 Neural Rendering needs an RTX card (features.neural_rendering='$nr'); -DlssNr skipped."
        }
    }
    else {
        Write-Warning "-DlssNr is NVIDIA-only (DLSS 5 Neural Rendering); ignored for $vendorResolved."
    }
}

# Native settings to write (AMD/Intel only; Native has its own store)
$nativeSettingsDir = $null
$nativeWrites = $null
if ($vendorResolved -ne 'nvidia') {
    $nativeSettingsDir = Find-NativeSettingsDir -LocalAppData $localAppData
    $nativeFg = '2x'
    if ($null -ne $classicFgWord) { $nativeFg = $classicFgWord }
    $nativeWrites = @{
        Settings = New-Object 'System.Collections.Generic.List[object]'
        Menu     = New-Object 'System.Collections.Generic.List[object]'
    }
    if ($Preset -ne 'none') {
        $map = $nativePresetMap[$Preset]
        $nativeWrites.Menu.Add(@('console', $map.Console, $true))
        if ($Preset -eq 'ps5_pro') {
            foreach ($entry in $ps5ProNative) {
                $k = $entry[0]; $val = $entry[1]
                # vendor keys and NVIDIA-only options are set below / skipped
                if ($k -in @('upscaler', 'frame_generator', 'frame_generation', 'reflex')) { continue }
                $nativeWrites.Settings.Add(@($k, $val, $false))
            }
        }
        else {
            $nativeWrites.Settings.Add(@('upscaler_mode', $map.UpscalerMode, $false))
            $nativeWrites.Settings.Add(@('ray_tracing', $map.RayTracing, $false))
            # Clear the PS5 Pro profile's ray reconstruction so a later preset does not inherit it.
            $nativeWrites.Settings.Add(@('ray_reconstruction', 'off', $false))
            $nativeWrites.Settings.Add(@('rr_raw', 'off', $false))
        }
    }
    if ($null -ne $v.NativeUpscaler) { $nativeWrites.Settings.Add(@('upscaler', $v.NativeUpscaler, $false)) }
    if ($null -ne $v.NativeFg) { $nativeWrites.Settings.Add(@('frame_generator', $v.NativeFg, $false)) }
    $nativeWrites.Settings.Add(@('frame_generation', $nativeFg, $false))
    # NVIDIA Reflex does not apply to AMD/Intel cards (launcher Need::NV); keep the key explicit.
    $nativeWrites.Settings.Add(@('reflex', 'off', $false))
}

# Backups
Backup-File -Source $configPath -BackupDir $backupDir -Name ("config-{0}.json" -f $script:Stamp) | Out-Null
Backup-File -Source $tomlPath -BackupDir $backupDir -Name ("suspect-{0}.toml" -f $script:Stamp) | Out-Null
if ($nativeSettingsDir) {
    Backup-File -Source (Join-Path $nativeSettingsDir 'settings.ini') -BackupDir $backupDir -Name ("native-settings-{0}.ini" -f $script:Stamp) | Out-Null
    Backup-File -Source (Join-Path $nativeSettingsDir 'menu_style.ini') -BackupDir $backupDir -Name ("native-menu-style-{0}.ini" -f $script:Stamp) | Out-Null
}

# 1) preset first (single -option so change_on applies the built-in preset whole)
if ($Preset -ne 'none') {
    if ($script:DryRun) {
        Write-Host "[WhatIf] would apply preset: $Preset"
    }
    else {
        $presetView = Invoke-LauncherCli -Arguments @('--settings', '--option', "meta.profile=$Preset")
        Write-Host ("Applied preset: {0} (engine reports {1})" -f $Preset, (Get-JsonProp $presetView 'preset'))
    }
}

# 2) engine for the vendor
if ($script:DryRun) {
    Write-Host "[WhatIf] would switch engine: $($v.Engine)"
}
else {
    $engineView = Invoke-LauncherCli -Arguments @('--engine', $v.Engine)
    $active = [string](Get-JsonProp $engineView 'active')
    Write-Host ("Engine active: {0}" -f $active)
    if ($active -ne $v.Engine) { throw "Engine switch did not stick: expected $($v.Engine), got '$active'" }
}

# 3) Classic TOML vendor overrides
if ($classicChanges.Count -gt 0) {
    $cliArgs = @('--settings')
    foreach ($c in $classicChanges) { $cliArgs += @('--option', $c) }
    if ($script:DryRun) {
        Write-Host ("[WhatIf] would set: {0}" -f ($classicChanges -join ' '))
    }
    else {
        $overView = Invoke-LauncherCli -Arguments $cliArgs
        Write-Host ("Classic overrides set: {0}" -f ($classicChanges -join ' '))
        Write-Host ("Profile label now: {0}" -f (Get-JsonProp $overView 'preset'))
    }
}

# 4) Native settings.ini / menu_style.ini (AMD/Intel)
if ($null -ne $nativeWrites) {
    if (-not $nativeSettingsDir) {
        Write-Warning "Native profile not found under $localAppData\Suspect\native\home\data; Native settings were not written. Start Suspect Native once, then re-run this script."
    }
    else {
        $settingsPath = Join-Path $nativeSettingsDir 'settings.ini'
        $menuPath = Join-Path $nativeSettingsDir 'menu_style.ini'
        $settingsText = Read-TextFile -Path $settingsPath
        $menuText = Read-TextFile -Path $menuPath
        foreach ($w in $nativeWrites.Settings) {
            $settingsText = Set-IniValue -Text $settingsText -Key ([string]$w[0]) -Value ([string]$w[1])
        }
        foreach ($w in $nativeWrites.Menu) {
            $menuText = Set-IniValue -Text $menuText -Key ([string]$w[0]) -Value ([string]$w[1]) -Menu
        }
        if ($script:DryRun) {
            Write-Host ("[WhatIf] would write Native settings: {0}" -f (($nativeWrites.Settings | ForEach-Object { "$($_[0])=$($_[1])" }) -join '; '))
            Write-Host ("[WhatIf] would write Native menu    : {0}" -f (($nativeWrites.Menu | ForEach-Object { "$($_[0])=$($_[1])" }) -join '; '))
        }
        else {
            Write-TextFile -Path $settingsPath -Text $settingsText
            if ($nativeWrites.Menu.Count -gt 0) { Write-TextFile -Path $menuPath -Text $menuText }
            Write-Host ("Wrote Native settings: {0}" -f $settingsPath)
        }
    }
}

# 5) verification / summary
Write-Host ''
Write-Host '--- Result ---'
if ($script:DryRun) {
    Write-Host '(WhatIf: nothing was changed)'
    return
}

$config = $null
if (Test-Path -LiteralPath $configPath) { $config = (Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json) }
Write-Host ("Launcher config   : engine={0} selected={1}" -f (Get-JsonProp $config 'engine'), (Get-JsonProp $config 'selected'))

$toml = Read-TextFile -Path $tomlPath
if ($toml) {
    Write-Host ("Classic TOML      : profile={0} console={1} upscaler={2} mode={3} fg_backend={4} fg_multiplier={5} latency={6} dlss_nr={7} rt_ultra={8} ray_reconstruction={9} vram_limit={10} low_memory={11} stream_budget={12}" -f `
            (Get-TomlValue $toml 'profile'), (Get-TomlValue $toml 'console'), (Get-TomlValue $toml 'upscaler'), (Get-TomlValue $toml 'upscaler_mode'), `
            (Get-TomlValue $toml 'fg_backend'), (Get-TomlValue $toml 'fg_multiplier'), (Get-TomlValue $toml 'latency_mode'), (Get-TomlValue $toml 'dlss_nr'), `
            (Get-TomlValue $toml 'rt_ultra'), (Get-TomlValue $toml 'ray_reconstruction'), (Get-TomlValue $toml 'vram_limit'), (Get-TomlValue $toml 'low_memory'), (Get-TomlValue $toml 'stream_budget'))
}
if ($nativeSettingsDir) {
    $s = Read-TextFile -Path (Join-Path $nativeSettingsDir 'settings.ini')
    $m = Read-TextFile -Path (Join-Path $nativeSettingsDir 'menu_style.ini')
    Write-Host ("Native settings   : upscaler={0} mode={1} frame_generation={2} frame_generator={3} ray_tracing={4} ray_reconstruction={5} console={6}" -f `
            (Get-IniValue $s 'upscaler'), (Get-IniValue $s 'upscaler_mode'), (Get-IniValue $s 'frame_generation'), (Get-IniValue $s 'frame_generator'), `
            (Get-IniValue $s 'ray_tracing'), (Get-IniValue $s 'ray_reconstruction'), (Get-IniValue $m 'console'))
    Write-Host ("Native settings at: {0}" -f $nativeSettingsDir)
}

$canList = @(Get-JsonProp $features $v.FeatureListEngine)
if ($canList.Count -gt 0) {
    Write-Host ("Engine features   : {0} = {1}" -f $v.FeatureListEngine, ($canList -join ', '))
}
Write-Host ("Engine verdicts   : classic={0} native={1}" -f [string](Get-JsonProp $features 'classic'), [string](Get-JsonProp $features 'native'))
if ($Preset -ne 'none' -and $classicChanges.Count -gt 0) {
    Write-Host ("Note              : preset '{0}' base applied, then vendor overrides; meta.profile is 'custom' by design (settings.rs change_in)." -f $Preset)
}
Write-Host 'Done.'
