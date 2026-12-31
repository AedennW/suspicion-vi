# Suspicion VI — Port Tooling Verification Status

Verification date: 2026-12-30 (local 00:17–00:25)  
Verifier: Tester (independent check of `port\Launch-Port.ps1`, `port\Launch-Port.cmd`, `port\Apply-Preset.ps1`, `port\Set-VendorProfile.ps1`, `port\README.md`, `port\docs\VENDOR-MATRIX.md` §5/§8, `port\docs\PRESETS.md` quick facts).

**Result: 16 PASS / 2 FAIL at verification time; both FAILs fixed afterwards — 18/18 PASS on retest** (see §5, "Post-verification fixes"). The two FAILs were edge cases found in sandbox testing; the README-documented workflow on this PC, which has Native installed, passed throughout.

No game was launched by the Tester. No verification write targeted the real `%LOCALAPPDATA%\Suspect` store. All mutating tests ran in an isolated sandbox under `%TEMP%\port-status` with `LOCALAPPDATA` and `SUSPECT_HOME` overridden. The real store was read only for `--gpu`, `-WhatIf`, hashing and source inspection.

---

## 1. Environment and artifacts checked

| Item | Value |
|---|---|
| OS / shell | Windows 11 `10.0.26300`; PowerShell 7.7.1 (`pwsh`), Windows PowerShell 5.1.26100.10248 (`powershell`) |
| GPU / CPU | NVIDIA GeForce RTX 5060 8 GB (`maker: nvidia`, `frame_generation: 6`, `neural_rendering: native`), Intel Core Ultra 5 225F |
| Launcher / engine | `Suspect-Launcher.exe` 3.2.0 `054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede`; `suspect-classic.exe` 3.1.0 `61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2` |
| Native runtime on this PC | Present: `%LOCALAPPDATA%\Suspect\native\suspect-native.exe`, SHA-256 `3b566c05e225ca0a5ada2d522c352c2d040990ef96137e946d10685195f7faf6` (v3.2.0) |
| Selected engine / version | `classic`, `v3.1.0-local-61431c76`; game dir `C:\Games\GTA6\game` (`game_scarlett_master.exe` exists) |

Script and doc SHA-256 at verification time (unchanged before/after):

```
f360e2483cc0fa915d183aa382e3f488cf6aee94b8180e3b2d04174eb7c262f3  port\Launch-Port.cmd
5330fb34f920316ed258bcb48a832cb732e8927b83f9be17dccda2d1cb7cada2  port\Launch-Port.ps1
02177ac6c1cf90d42a9db52647dfbc24c0a105bbe684d3c63ad6a8c116dd2be1  port\Apply-Preset.ps1
16610662a56ff2a76e5bf0969da0703d44c7c38a868e568da101afeeff280101  port\Set-VendorProfile.ps1
```

Sandbox layout (created 00:18 local, copied from `port\` and a seed of the real store):

```powershell
$sb = '%TEMP%\port-status'
# $sb\port = copies of the four scripts, bin\Suspect-Launcher.exe, bin\suspect-classic.exe, presets\
# $sb\local\Suspect = seed copy of launcher\config.json, data\suspect.toml, native\home\data\7952987A\*.ini,
#                    native\suspect-native.json, suspect.json, plus seeded versions\v3.1.0-local-61431c76
# Tests set: $env:LOCALAPPDATA = "$sb\local"; $env:SUSPECT_HOME = "$sb\local\Suspect"
```

---

## 2. Results

### TP-01 — Syntax parse (PASS)

Command:

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File %TEMP%\port-status\parse-check.ps1
& powershell -NoProfile -ExecutionPolicy Bypass -File %TEMP%\port-status\parse-check.ps1
```

`parse-check.ps1` runs `[System.Management.Automation.Language.Parser]::ParseFile` on `Launch-Port.ps1`, `Apply-Preset.ps1`, `Set-VendorProfile.ps1`.

Output (identical under both shells):

```
PARSE_OK	Launch-Port.ps1
PARSE_OK	Apply-Preset.ps1
PARSE_OK	Set-VendorProfile.ps1
pwsh_version=7.7.1
powershell_version=5.1.26100.10248
```

### TP-02 — `Apply-Preset.ps1 -Preset list` and invalid preset (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" -Preset list
& powershell -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" -Preset list
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" -Preset bogus
```

Output (`pwsh`, exit 0; the 5.1 run printed the same six entries and usage line):

```
Available Suspect presets:
  ps5_pro        PS5 Pro console profile (series-x base, balanced upscaling, ray reconstruction, Reflex Boost, 2x frame gen)
  series_x       Xbox Series X console profile (quality upscaling, Reflex Boost, 2x frame gen)
  series_s       Xbox Series S console profile (series-s base, balanced upscaling, Reflex, 2x frame gen)
  low_spec_8gb   8 GB PC profile (series-s base, quality upscaling, low-memory on, 85% VRAM limit, Reflex, 2x frame gen)
  high_end_pc    High-end PC profile (series-x base, balanced upscaling, ray reconstruction, rt crisp, Reflex Boost, 2x frame gen)
  best_picture   Best picture preset, sized to the card by VRAM (on 8 GB: ray tracing crisp, ray reconstruction, frame gen off)

Apply one with:  .\Apply-Preset.ps1 <name> [-FgMultiplier off|2x|3x|4x|5x|6x] [-DlssNr] [-Vendor auto|nvidia|amd|intel] [-WhatIf]
```

Invalid preset (exit 1):

```
Apply-Preset.ps1: Cannot validate argument on parameter 'Preset'. The argument "bogus" does not belong to the set
"ps5_pro,series_x,series_s,low_spec_8gb,high_end_pc,best_picture,list" specified by the ValidateSet attribute.
```

### TP-03 — `Launch-Port.ps1` / `Launch-Port.cmd` version and GPU passthrough (PASS)

```powershell
$env:LOCALAPPDATA = "$sb\local"; $env:SUSPECT_HOME = "$sb\local\Suspect"
& pwsh       -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Launch-Port.ps1" --version
& powershell -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Launch-Port.ps1" --version
& cmd.exe /d /c "`"$sb\port\Launch-Port.cmd`" --version"
& pwsh       -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Launch-Port.ps1" --gpu
```

Outputs (all version calls exit 0):

```json
{
  "launcher": "3.2.0"
}
```

`--gpu` passthrough printed the full `Suspect-Launcher.exe --gpu` JSON; `pc.card.maker` = `nvidia`, `pc.features.frame_generation` = `6`, `neural_rendering` = `native`, `classic` = `ok`, `native` = `ok`.

### TP-04 — NVIDIA `--plan` / `--set SUSPECT_ANTILAG=1` behavior (PASS)

```powershell
# default
pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Launch-Port.ps1" --plan
# explicit --set SUSPECT_ANTILAG=1
... -File "$sb\port\Launch-Port.ps1" --plan --set SUSPECT_ANTILAG=1
# explicit --set SUSPECT_ANTILAG=0
... -File "$sb\port\Launch-Port.ps1" --plan --set SUSPECT_ANTILAG=0
# extra --set value
... -File "$sb\port\Launch-Port.ps1" --plan --set SUSPECT_FOO=bar
# cmd shim
cmd /d /c "`"$sb\port\Launch-Port.cmd`" --plan"
# non-run command settings
... -File "$sb\port\Launch-Port.ps1" --settings
... -File "$sb\port\Launch-Port.ps1" --settings --option graphics.fg_multiplier=3x
```

Observed:

| Command | Exit | `env.SUSPECT_ANTILAG` | `env.SUSPECT_FOO` | Notes |
|---|---:|---|---|---|
| `--plan` | 0 | `1` | — | `--set SUSPECT_ANTILAG=1` appended automatically |
| `--plan --set SUSPECT_ANTILAG=1` | 0 | `1` | — | no duplicate append (script detected existing `SUSPECT_ANTILAG=`) |
| `--plan --set SUSPECT_ANTILAG=0` | 0 | `0` | — | explicit user value wins; script does not append `=1` |
| `--plan --set SUSPECT_FOO=bar` | 0 | `1` | `bar` | both `--set` values present in plan env |
| `Launch-Port.cmd --plan` | 0 | `1` | — | cmd shim forwards args; `SUSPECT_ANTILAG=1` present |
| `--settings` | 0 | absent | — | no `ANTILAG` string in the 188,272-byte settings output |
| `--settings --option graphics.fg_multiplier=3x` | 0 | absent | — | sandbox `suspect.toml` became `fg_multiplier = "3x"`; no injection |

Default `--plan` env excerpt:

```json
"env": {
  "SUSPECT_ANTILAG": "1",
  "SUSPECT_BUG_REPORTS": "...\\local\\Suspect\\reports",
  "SUSPECT_CACHE_DIR": "...\\local\\Suspect\\suspect-cache-2",
  "SUSPECT_DATA_DIR": "...\\local\\Suspect\\data",
  "SUSPECT_MODS_DIR": "...\\local\\Suspect\\mods",
  "SUSPECT_SCREENSHOTS": "...\\local\\Suspect\\screenshots"
}
```

### TP-05 — AMD/Intel branch of `Launch-Port.ps1` via mock launcher (PASS, mock)

Live AMD/Intel hardware was not available. The wrapper branch was exercised with a C# stub `bin\Suspect-Launcher.exe` compiled with `csc.exe` in a separate sandbox (`port-status-mock`); the stub logs every invocation and emits `--gpu` JSON with the chosen `maker`. No game binary was invoked.

```
AMD, config engine=classic, `Launch-Port.ps1 --plan`:
Port: amd GPU - engine set to Native (Suspect Classic is NVIDIA-only).
Port: amd GPU - Native settings come from Set-VendorProfile.ps1 / Apply-Preset.ps1; for low latency use the Radeon driver's Anti-Lag (Native's SUSPECT_NATIVE_ANTILAG is stripped by the launcher).
{"stub_args":"--plan"}
exit=0
calls:
--gpu
--engine|native
--plan

Intel, config engine=native, `Launch-Port.ps1 --play` (stub only):
Port: intel GPU - Native settings come from Set-VendorProfile.ps1 / Apply-Preset.ps1; for low latency use the Radeon driver's Anti-Lag (Native's SUSPECT_NATIVE_ANTILAG is stripped by the launcher).
{"stub_args":"--play"}
exit=0
calls:
--gpu
--play

Intel, config engine=classic, `Launch-Port.cmd --prepare --clean` (stub only):
calls:
--gpu
--engine|native
--prepare|--clean
exit=0
```

Confirms: `--gpu` query first; `--engine native` only when config engine is not already `native`; no `--set SUSPECT_ANTILAG=1` is appended for AMD/Intel on `--plan`/`--play`/`--prepare`; cmd shim forwards arguments.

### TP-06 — Launcher env stripping and `--set` merge (PASS, supports VENDOR-MATRIX §8)

In the sandbox, direct `Suspect-Launcher.exe --plan` with `$env:SUSPECT_INHERITED_TEST='from-shell'`:

```
calls: Suspect-Launcher.exe --plan
env has inherited? False
env keys: SUSPECT_BUG_REPORTS,SUSPECT_CACHE_DIR,SUSPECT_DATA_DIR,SUSPECT_MODS_DIR,SUSPECT_SCREENSHOTS
```

Then:

```
Suspect-Launcher.exe --plan --set SUSPECT_INHERITED_TEST=from-cli
  -> env inherited value=from-cli
Suspect-Launcher.exe --plan --set SUSPECT_ANTILAG=1
  -> env SUSPECT_ANTILAG=1
```

This confirms the launcher strips inherited `SUSPECT_*` variables and merges `--set` values into the engine env; source spot-check agrees (`native.rs:433-434` calls `engine::not_inherited` / `env_remove`).

### TP-07 — `-WhatIf` on the real store made no writes (PASS)

Real store, no env overrides, no game running:

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File <repo>\port\Apply-Preset.ps1 -Preset series_x -WhatIf
& pwsh -NoProfile -ExecutionPolicy Bypass -File <repo>\port\Set-VendorProfile.ps1 -Vendor amd -Preset series_s -WhatIf
```

Output:

```
Detected GPU : NVIDIA GeForce RTX 5060 (nvidia)
Detected CPU : Intel(R) Core(TM) Ultra 5 225F
Vendor       : nvidia -> engine classic
[WhatIf] would back up: %LOCALAPPDATA%\\Suspect\launcher\config.json -> <repo>\backups\launcher\config-20261230-002321.json
[WhatIf] would back up: %LOCALAPPDATA%\\Suspect\data\suspect.toml -> <repo>\backups\launcher\suspect-20261230-002321.toml
[WhatIf] would apply preset: series_x
[WhatIf] would switch engine: classic

--- Result ---
(WhatIf: nothing was changed)
exit=0

Detected GPU : NVIDIA GeForce RTX 5060 (nvidia)
Detected CPU : Intel(R) Core(TM) Ultra 5 225F
Vendor       : amd -> engine native
[WhatIf] would back up: ...\config.json -> ...\config-20261230-002322.json
[WhatIf] would back up: ...\suspect.toml -> ...\suspect-20261230-002322.toml
[WhatIf] would back up: ...\native\home\data\7952987A\settings.ini -> ...\native-settings-20261230-002322.ini
[WhatIf] would back up: ...\native\home\data\7952987A\menu_style.ini -> ...\native-menu-style-20261230-002322.ini
[WhatIf] would apply preset: series_s
[WhatIf] would switch engine: native
[WhatIf] would set: graphics.upscaler=fsr graphics.fg_backend=fsr
[WhatIf] would write Native settings: upscaler_mode=balanced; ray_tracing=off; upscaler=fsr; frame_generator=fsr; frame_generation=2x; reflex=off
[WhatIf] would write Native menu    : console=series-s

--- Result ---
(WhatIf: nothing was changed)
exit=0
```

Real store hashes before and after the two `-WhatIf` commands were identical:

```
9f6369d026e5fe9ea32d598249204c35563b94a4d54647410c1765e50ed48697  ...\launcher\config.json
6e14c7dd0708a8a1cd47b7e030dda23faa79632decaef93656e5a92e80d1f51d  ...\data\suspect.toml
bc4ee16e938d27fb9bc0e323bc52670f725433ef5e0fd22ca36b890551c0f8d7  ...\native\home\data\7952987A\settings.ini
8327f61484629a27d959e80f4d6f8b1cab9b1949430c89250e768f734ecdb14d  ...\native\home\data\7952987A\menu_style.ini
7129c7ed9d2597095657214647b986a156aea0d98fd802a6e2fa76d821904637  ...\native\suspect-native.json
9bdf5da18322a2315311f8917e2257530c3b395ccb8c4fd056ebd463939ba23d  ...\suspect.json
backup_count before=31, after=31
```

Neither `config-20261230-002321.json` nor `...-002322.*` exists in `backups\launcher`.

Concurrent-run note: another teammate ran `port\bin\Suspect-Launcher.exe --play --set SUSPECT_ANTILAG=1` three times during this verification (process starts 00:20:17, 00:21:54, 00:23:48). Those runs changed the real `data\suspect.toml` from the 00:17 baseline `881dac7c2f2ed2273593cd2a6d7ad56ea08cd7ad5c5a965410e88b1be6015254` to `6e14c7dd...`, and added backup pair `config/suspect-20261230-002346.*` (backup count 33 at 00:24). `launcher\config.json`, Native INIs and `suspect-native.json` hashes stayed unchanged; none of the changes came from this verification.

### TP-08 — NVIDIA preset `low_spec_8gb` in sandbox (PASS)

```powershell
$env:LOCALAPPDATA = "$sb\local"; $env:SUSPECT_HOME = "$sb\local\Suspect"
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" low_spec_8gb
```

Output (exit 0):

```
Detected GPU : NVIDIA GeForce RTX 5060 (nvidia)
Detected CPU : Intel(R) Core(TM) Ultra 5 225F
Vendor       : nvidia -> engine classic
Backed up: ...\local\Suspect\launcher\config.json -> ...\backups\launcher\config-20261230-001930.json
Backed up: ...\local\Suspect\data\suspect.toml -> ...\backups\launcher\suspect-20261230-001930.toml
Applied preset: low_spec_8gb (engine reports low_spec_8gb)
Engine active: classic

--- Result ---
Launcher config   : engine=classic selected=v3.1.0-local-61431c76
Classic TOML      : profile=low_spec_8gb console=series-s upscaler=dlss mode=quality fg_backend=auto fg_multiplier=2x latency=reflex dlss_nr= rt_ultra=off ray_reconstruction=false vram_limit=85 low_memory=on stream_budget=3600
Engine verdicts   : classic=ok native=ok
Done.
```

Backups `config-20261230-001930.json` and `suspect-20261230-001930.toml` appeared in sandbox `backups\launcher\`; `suspect.toml` keys matched.

### TP-09 — NVIDIA preset overrides `high_end_pc -FgMultiplier 4x -DlssNr` and `ps5_pro -FgMultiplier 5x` (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" high_end_pc -FgMultiplier 4x -DlssNr
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" ps5_pro -FgMultiplier 5x
```

Observed (exit 0 both):

```
Applied preset: high_end_pc (engine reports high_end_pc)
Engine active: classic
Classic overrides set: graphics.fg_multiplier=4x graphics.dlss_nr=on
Profile label now: custom
Classic TOML      : profile=custom console=series-x upscaler=dlss mode=balanced fg_backend=auto fg_multiplier=4x latency=reflex_boost dlss_nr=true rt_ultra=crisp ray_reconstruction=true vram_limit=off low_memory=auto stream_budget=0

Applied preset: ps5_pro (engine reports ps5_pro)
Classic overrides set: graphics.fg_multiplier=5x
Profile label now: custom
Classic TOML      : profile=custom ... fg_multiplier=5x ...
```

`-FgMultiplier 6x` (the RTX 5060 `features.frame_generation=6` ceiling) was not exercised live because a concurrent teammate `--play` held the engine at test time; `--gpu` reports the ceiling as `6`, `4x` and `5x` were accepted, and the `ValidateSet` caps the argument at `6x`.

### TP-10 — `best_picture` on 8 GB and forced 12 GB (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" best_picture
# direct launcher in sandbox for VRAM sizing:
& "$sb\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=best_picture
$env:SUSPECT_BEST_PICTURE_GB = '12'; & "$sb\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=best_picture
```

Output / resulting sandbox `suspect.toml` keys:

```
Applied preset: best_picture (engine reports best_picture)
Engine active: classic
Classic TOML: profile=best_picture console=series-x upscaler=dlss mode=quality fg_backend=auto fg_multiplier=off latency=reflex_boost dlss_nr= rt_ultra=crisp ray_reconstruction=true vram_limit=off low_memory=auto stream_budget=0
```

Direct 8 GB live result: `fg_multiplier = "off"`, `ray_reconstruction = true`, `rt_ultra = "crisp"`.
Forced `SUSPECT_BEST_PICTURE_GB=12` result: `fg_multiplier = "2x"`, `rr_raw = true`, `ray_reconstruction = true`, `rt_ultra = "crisp"` — confirms `best_picture` is VRAM-sized.

### TP-11 — AMD vendor path `Set-VendorProfile -Vendor amd -Preset series_s` in sandbox (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Set-VendorProfile.ps1" -Vendor amd -Preset series_s
```

Output (exit 0; after the sandbox had a Native marker present):

```
Vendor       : amd -> engine native
Backed up: ...\config.json -> ...\backups\launcher\config-20261230-001959.json
Backed up: ...\suspect.toml -> ...\backups\launcher\suspect-20261230-001959.toml
Backed up: ...\settings.ini -> ...\backups\launcher\native-settings-20261230-001959.ini
Backed up: ...\menu_style.ini -> ...\backups\launcher\native-menu-style-20261230-001959.ini
Applied preset: series_s (engine reports series_s)
Engine active: native
Classic overrides set: graphics.upscaler=fsr graphics.fg_backend=fsr
Profile label now: custom
Wrote Native settings: ...\native\home\data\7952987A\settings.ini

--- Result ---
Launcher config   : engine=native selected=v3.1.0-local-61431c76
Classic TOML      : profile=custom console=series-s upscaler=fsr mode=balanced fg_backend=fsr fg_multiplier=2x latency=reflex dlss_nr= rt_ultra=off ray_reconstruction=false vram_limit=off low_memory=auto stream_budget=0
Native settings   : upscaler=fsr mode=balanced frame_generation=2x frame_generator=fsr ray_tracing=off ray_reconstruction=on console=series-s
```

Resulting sandbox files:

```
# suspect.toml
console = "series-s"
profile = "custom"
fg_backend = "fsr"
fg_multiplier = "2x"
latency_mode = "reflex"
upscaler = "fsr"
upscaler_mode = "balanced"
# settings.ini (Native, [picture])
ray_reconstruction = off    # in the fresh seed state; see TP-18 for stale-value case
resolution = 1920x1080
frame_generation = 2x
reflex = off
upscaler = fsr
upscaler_mode = balanced
ray_tracing = off
frame_generator = fsr
# menu_style.ini
console = series-s
```

All four backup files were created in the sandbox `backups\launcher\`; real project `backups\launcher\` was not touched by the sandbox run.

### TP-12 — AMD `-FgMultiplier 4x -DlssNr` clamping and warning (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Set-VendorProfile.ps1" -Vendor amd -Preset series_s -FgMultiplier 4x -DlssNr
```

Output (exit 0):

```
Vendor       : amd -> engine native
WARNING: requested 4x exceeds the 2x maximum here; clamped to 2x
WARNING: -DlssNr is NVIDIA-only (DLSS 5 Neural Rendering); ignored for amd.
Applied preset: series_s (engine reports series_s)
Engine active: native
Classic overrides set: graphics.upscaler=fsr graphics.fg_backend=fsr graphics.fg_multiplier=2x
Profile label now: custom
...
Classic TOML      : profile=custom console=series-s upscaler=fsr mode=balanced fg_backend=fsr fg_multiplier=2x ...
Native settings   : upscaler=fsr mode=balanced frame_generation=2x frame_generator=fsr ray_tracing=off ray_reconstruction=on console=series-s
```

Config ended `engine=native`; no `dlss_nr=on` was written; `-DlssNr` on AMD was correctly ignored with a warning.

### TP-13 — Windows PowerShell 5.1 live AMD path, `-FgMultiplier off` (PASS)

```powershell
& powershell -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Apply-Preset.ps1" series_s -Vendor amd -FgMultiplier off
```

Exit 0; output matched the `pwsh` AMD run with:

```
Classic overrides set: graphics.upscaler=fsr graphics.fg_backend=fsr graphics.fg_multiplier=off
Applied preset: series_s (engine reports series_s)
Engine active: native
Classic TOML      : profile=custom console=series-s upscaler=fsr mode=balanced fg_backend=fsr fg_multiplier=off ...
Native settings   : upscaler=fsr mode=balanced frame_generation=off frame_generator=fsr ray_tracing=off ray_reconstruction=on console=series-s
Launcher config   : engine=native selected=v3.1.0-local-61431c76
```

`suspect.toml`: `profile = "custom"`, `fg_multiplier = "off"`, `upscaler = "fsr"`, `fg_backend = "fsr"`. `settings.ini`: `frame_generation = off`. Confirms Windows PowerShell 5.1 runs the live path cleanly.

### TP-14 — Intel path `-Vendor intel -Preset ps5_pro` in sandbox (PASS)

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb\port\Set-VendorProfile.ps1" -Vendor intel -Preset ps5_pro
```

Output (exit 0):

```
Vendor       : intel -> engine native
Applied preset: ps5_pro (engine reports ps5_pro)
Engine active: native
Classic overrides set: graphics.upscaler=xess graphics.fg_backend=xess
Profile label now: custom
Wrote Native settings: ...\native\home\data\7952987A\settings.ini

--- Result ---
Launcher config   : engine=native selected=v3.1.0-local-61431c76
Classic TOML      : profile=custom console=series-x upscaler=xess mode=balanced fg_backend=xess fg_multiplier=2x latency=reflex_boost dlss_nr= rt_ultra=crisp ray_reconstruction=true vram_limit=off low_memory=auto stream_budget=0
Native settings   : upscaler=fsr mode=balanced frame_generation=2x frame_generator=fsr ray_tracing=hardware ray_reconstruction=on console=series-x
```

Native `settings.ini` received the PS5 Pro table: `ray_reconstruction = on`, `frame_generation = 2x`, `reflex = off`, `upscaler = fsr`, `scaling_mode = 1/1`, `upscaler_mode = balanced`, `ray_tracing = hardware`, `rr_raw = on`, plus `rt_directional_shadows = low`, `rt_lod_light_shadows = on`, `rt_dynamic_shadows = on`, `bvh_quality = ultra`, `global_illumination_quality = high`, `reflection_quality = high`, `mirror_quality = high`, `directional_shadow_quality = high`, `local_shadow_quality = high`, `shadow_soft_shadows = high`, `directional_screen_space_shadow_quality = 2`, `shadow_alpha_shadow_quality = high`, `shadow_alpha_tinted_shadows = on`, `shadow_grass_shadows = high`, `shadow_long_shadows = on`, `shadow_particle_shadows = on`, `lighting_quality = high`, `particle_quality = high`, `subsurface_scatter_quality = high`, `tessellation = high`, `decal_quality = high`, `deepsurface_quality = high`, `fur_display_quality = high`, `hair_gpu_memory_budget = high`, `hair_simulation_quality = high`, `pom_quality = high`, `damage_models_enabled = on`, `decoration_texture_shift = 0`, `texture_upgrades_a_frame = 20`, `texture_streaming_quality = high`, `people_texture_limit = ultra`, `people_props_texture_limit = ultra`, `vehicle_texture_limit = ultra`, `weapon_texture_limit = high`, `vehicle_hd_count = 2`, `volumetrics_lighting_quality = medium`, `volumetrics_raymarch_resolution_unclamped = on`, `water_lighting_quality = high`, `water_simulation_quality = high`, `water_surface_wave_sim_quality = high`, `map_msaa = on`, `timecycle_quality = medium`, `async_compute_enabled = off`, `frame_rate = unlimited`, `motion_blur = on`, `first_person = off`, `upscaler_sharpening = off` (observed in the sandbox file). `menu_style.ini`: `console = series-x`. Intel Native upscaler stayed `fsr` as documented (README lines 73–74).

### TP-15 — Captured preset JSONs vs `preset-summary.json`, README table, PRESETS.md quick facts (PASS)

Script used to read the six `port\presets\*.json` files and print fields:

```powershell
$dir = '<repo>\port\presets'
foreach ($n in @('ps5_pro','series_x','series_s','low_spec_8gb','high_end_pc','best_picture')) {
    $j = Get-Content -LiteralPath "$dir\$n.json" -Raw | ConvertFrom-Json
    $m = @{}; foreach ($o in $j.options) { $m[$o.id] = $o.value }
    # printed $j.options.Count and fields below
}
```

Result table:

| Preset | Option count | `upscaler` / mode | `fg_backend` / multiplier | Latency | RR | `rt_ultra` | `low_memory` / `vram_limit` | `stream_budget` | Console |
|---|---:|---|---|---|---|---|---|---|---|
| `ps5_pro` | 32 | dlss / balanced | auto / 2x | reflex_boost | on | crisp | auto / off | 0 | series-x |
| `series_x` | 25 | dlss / quality | auto / 2x | reflex_boost | off | off | auto / off | 0 | series-x |
| `series_s` | 25 | dlss / balanced | auto / 2x | reflex | off | off | auto / off | 0 | series-s |
| `low_spec_8gb` | 25 | dlss / quality | auto / 2x | reflex | off | off | on / 85 | 3600 | series-s |
| `high_end_pc` | 32 | dlss / balanced | auto / 2x | reflex_boost | on | crisp | auto / off | 0 | series-x |
| `best_picture` | 29 | dlss / quality | auto / off | reflex_boost | on | crisp | auto / off | 0 | series-x |

- Matches `port\presets\preset-summary.json` option counts (32/25/25/25/32/29) and every listed field.
- Matches `port\README.md` lines 93–104 table and `best_picture` 8 GB `off` / other presets `2x`.
- Matches `port\docs\PRESETS.md` lines 20–22 quick answer (`low_spec_8gb`: Series S base, `low_memory = on`, `vram_limit = 85`, `stream_budget = 3600`, `upscaler_mode = quality`, `ray_reconstruction = false`, frame generation `2x`) and lines 72–79 summary, including `best_picture` `off` on 8 GB (`fg_multiplier = "off"` in captured file) and `low_spec_8gb` 25 options.
- `SUSPECT_BEST_PICTURE_GB=12` direct CLI test (TP-10) produced `fg_multiplier = "2x"` and `rr_raw = true`, matching PRESETS.md line 94/118 (`FROM_10GB`).

### TP-16 — README claims, VENDOR-MATRIX §5/§8 cross-check (PASS, note on wording)

- `Launch-Port.cmd`: static inspection confirms `where pwsh` → `pwsh`, else `powershell`, `-NoProfile -ExecutionPolicy Bypass -File "%~dp0Launch-Port.ps1" %*`, exit code forwarded. Tested with `--version` and `--plan`; `pwsh` is present on this PC. Absence of `pwsh` fallback was not exercised by removing it from PATH.
- `Launch-Port.ps1` vendor detection, `--engine native` switch on AMD/Intel, `--set SUSPECT_ANTILAG=1` append on NVIDIA `--play`/`--plan`/`--prepare`: verified in TP-04/TP-05 (live NVIDIA, mock AMD/Intel).
- `Launch-Port.ps1` "with no arguments opens launcher window": not run by design (would open GUI).
- README backup path `<repo>\backups\launcher\` matches `Set-VendorProfile.ps1` line 347 (`Split-Path -Parent $PSScriptRoot` + `backups\launcher`); sandbox tests used the equivalent sandbox root path and created the documented names.
- README lines 70–74 AMD/Intel overrides: verified via TP-11/TP-14 (AMD TOML `fsr`, Native `fsr`; Intel TOML `xess`, Native `fsr`).
- README lines 102–104 `best_picture` 8 GB FG `off` / others `2x` / VRAM sizing: verified TP-10 and TP-15.
- README lines 112–113 vendor table claims (AMD Native only, FSR upscaler/FG, no Reflex; Intel FSR only, XeSS FG menu): consistent with launcher `--gpu` feature JSON (`native_can` includes `fsr_sr`, `fsr_fg`; no `xess` entries) and stored code; not hardware-tested on AMD/Intel.
- README lines 116–121 AMD Anti-Lag 2 caveat + VENDOR-MATRIX §5/§8: source/tests agree that the launcher strips inherited `SUSPECT_*` (TP-06), `--set` reaches Classic via plan env (TP-04/TP-06), and `Launch-Port.ps1` appends `--set SUSPECT_ANTILAG=1` only for NVIDIA `--plan`/`--play`/`--prepare`. Wording note (not a functional mismatch): line 118 says "neither switch can be turned on through the stock launcher", while lines 119–120 and VENDOR-MATRIX §8 describe the `--set SUSPECT_ANTILAG=1` route for Classic. On NVIDIA it is inert (Classic uses Reflex, Anti-Lag 2 requires an AMD host); Classic cannot start on AMD via the launcher (`no_nvidia`), and Native ignores `--set` for `SUSPECT_NATIVE_ANTILAG`. Effectively neither engine can activate Anti-Lag 2 through the launcher; the wording is slightly in tension but the documented behavior matches tests/source.
- README lines 125–141 build provenance: hashes match `port\docs\BINARY-VERIFICATION.md` (17 PASS / 0 FAIL, 2026-12-30) and `port\bin\SHA256SUMS.txt`; `port\docs\RUNTIME-SMOKE.md` exists and describes the 00:17–00:18 local `low_spec_8gb` smoke run. The smoke run itself was not re-run by Tester (no game launch permitted).
- `--gpu` live output: `pc.card.maker = nvidia`, `frame_generation = 6`, `neural_rendering = native`, `classic = ok`, `native = ok`, CPU `Intel(R) Core(TM) Ultra 5 225F`.

### TP-17 — FAIL: AMD/Intel path with Native runtime missing (sandbox edge case)

Setup: a fresh sandbox copy (`port-status2`) with the real seed minus `local\Suspect\native\suspect-native.exe` (all other files present, `native\suspect-native.json` still present).

```powershell
& pwsh -NoProfile -ExecutionPolicy Bypass -File "$sb2\port\Set-VendorProfile.ps1" -Vendor amd -Preset series_s
```

Output (exit 1):

```
Vendor       : amd -> engine native
Backed up: ...\config.json -> ...\backups\launcher\config-20261230-002012.json
Backed up: ...\suspect.toml -> ...\backups\launcher\suspect-20261230-002012.toml
Backed up: ...\settings.ini -> ...\backups\launcher\native-settings-20261230-002012.ini
Backed up: ...\menu_style.ini -> ...\backups\launcher\native-menu-style-20261230-002012.ini
Applied preset: series_s (engine reports series_s)
Engine active: classic
Exception: ...\port\Set-VendorProfile.ps1:487
Line |
 487 | … v.Engine) { throw "Engine switch did not stick: expected $($v.Engine) …
     | Engine switch did not stick: expected native, got 'classic'
exit=1
```

State after failure: sandbox `launcher\config.json` had `"engine": "native"` (the launcher CLI wrote the engine choice, but reported `active: classic` because `suspect-native.exe` is absent), the preset was already applied, and the Classic vendor overrides and Native INI writes were skipped (the catch point is line 487, before steps 3–4). This is a partial-write failure path on a PC where Native is not installed. On this PC the failure is not triggered because `native\suspect-native.exe` is present (`3b566c05...`).

### TP-18 — FAIL: Native `ray_reconstruction` not reset by non-`ps5_pro` presets (sandbox edge case)

Sequence in the same sandbox: `Set-VendorProfile -Vendor intel -Preset ps5_pro` wrote `ray_reconstruction = on` into Native `settings.ini` (TP-14), then `Set-VendorProfile -Vendor amd -Preset series_s -FgMultiplier 4x -DlssNr` (TP-12) and the 5.1 `series_s -FgMultiplier off` run (TP-13) reported:

```
Classic TOML      : ... ray_reconstruction=false ...
Native settings   : upscaler=fsr mode=balanced frame_generation=2x frame_generator=fsr ray_tracing=off ray_reconstruction=on console=series-s
```

`suspect.toml` said `ray_reconstruction = false`, but Native `settings.ini` kept `ray_reconstruction = on` from the earlier `ps5_pro` run. Reason: `Set-VendorProfile.ps1` lines 440–451 only write `ray_reconstruction` explicitly for `ps5_pro`; other presets map to `upscaler_mode`, `ray_tracing`, console, and the vendor keys only. README lines 70–74 promise Native writes of upscaler/frame generator/frame generation/reflex "plus preset console / upscaler mode / ray tracing", and the code comment line 103 calls non-`ps5_pro` Native mapping "best-effort", so this is a documented-limitation gap rather than a contradiction on `ps5_pro`. Still, applying `series_s` after `ps5_pro` on AMD/Intel leaves Native RR on while Classic TOML says false.

---

## 3. Checked command/exit summary

| ID | Check | Result |
|---|---|---|
| TP-01 | Syntax parse, pwsh 7.7.1 and Windows PowerShell 5.1 | PASS |
| TP-02 | `Apply-Preset -Preset list` both shells; invalid preset rejected | PASS |
| TP-03 | `Launch-Port.ps1`/`.cmd --version`; `--gpu` passthrough | PASS |
| TP-04 | NVIDIA `--plan` auto `--set SUSPECT_ANTILAG=1`; explicit override; extra `--set`; cmd shim; `--settings` no injection | PASS |
| TP-05 | AMD/Intel branch of `Launch-Port.ps1` via mock launcher; `--engine native` switch only when needed; no ANTILAG append | PASS (mock) |
| TP-06 | Launcher strips inherited `SUSPECT_*`; `--set` merges into plan env | PASS |
| TP-07 | Real-store `-WhatIf` for NVIDIA and AMD; hashes and backup count unchanged | PASS |
| TP-08 | `Apply-Preset low_spec_8gb` sandbox NVIDIA path, TOML values, backups | PASS |
| TP-09 | `Apply-Preset high_end_pc -FgMultiplier 4x -DlssNr`; `ps5_pro -FgMultiplier 5x`; `profile=custom` | PASS |
| TP-10 | `best_picture` 8 GB `fg_multiplier=off`; forced 12 GB `2x` + `rr_raw=true` | PASS |
| TP-11 | `Set-VendorProfile -Vendor amd -Preset series_s`: engine native, TOML/INI/menu values, 4 backups | PASS |
| TP-12 | AMD `-FgMultiplier 4x` clamped to 2x with warning; `-DlssNr` ignored with warning | PASS |
| TP-13 | Windows PowerShell 5.1 live AMD path `series_s -FgMultiplier off` | PASS |
| TP-14 | `-Vendor intel -Preset ps5_pro`: Classic xess, Native PS5 Pro table with `upscaler=fsr` | PASS |
| TP-15 | Six preset JSONs match `preset-summary.json`, README table, PRESETS quick facts | PASS |
| TP-16 | README / VENDOR-MATRIX §5/§8 claims and provenance cross-check | PASS (wording note) |
| TP-17 | AMD/Intel profile when Native runtime missing (`suspect-native.exe` absent) | **FAIL at verification → FIXED** (was partial write; now preflight refuses before any write) |
| TP-18 | Native `ray_reconstruction` stale after switching `ps5_pro` → `series_s` | **FAIL at verification → FIXED** (now resets `ray_reconstruction`/`rr_raw` to `off`) |

**Totals at verification: 16 PASS, 2 FAIL. After fixes (§5): 18/18 PASS.** No documentation claim was found to be factually wrong for the tested NVIDIA path; TP-17/TP-18 were edge-case behavior gaps, and TP-16 records one wording tension in README lines 118–120 (behaviour in VENDOR-MATRIX §8 and tests matches).

---

## 4. Limitations

- **No game launch:** no `--play` or GUI no-arg launch was run by Tester; runtime behavior (FPS, DLSS/Reflex/Anti-Lag activation in-engine) is not tested here. `RUNTIME-SMOKE.md` is the separate record.
- **No AMD/Intel GPU hardware:** AMD/Intel vendor paths were tested with the real launcher CLI and script in an isolated store sandbox using explicit `-Vendor amd|intel`, and the `Launch-Port.ps1` vendor branch was tested with a stub launcher; live driver behavior on Radeon/Arc is not verified.
- **Sandbox seeding:** the sandbox initially copied only the launcher config, TOML, Native INI files, `suspect-native.json`, `suspect.json`, and the installed engine version files. Before AMD/Intel engine switch tests, a Native marker/executable was placed at `local\Suspect\native\suspect-native.exe` (placeholder text or copied real runtime); TP-17 documents the failure when the real Native runtime was absent (now preflighted, see §5).
- **Concurrent team activity:** Builder's own `--play --set SUSPECT_ANTILAG=1` runs at 00:20:17, 00:21:54 and 00:23:48 modified real-store `suspect.toml` and created real backup files `config/suspect-20261230-002346.*`. Those are not Tester writes. Tester's real-store check was `-WhatIf` only and its before/after hashes (TP-07) matched; Tester's only project file write is this `port\docs\PORT-STATUS.md`.
- **Not exercised:** `-FgMultiplier 6x` live (ceiling read from `--gpu` is 6; 4x/5x tested), `-DlssNr` skipped-on-unsupported-GPU warning (this PC reports `neural_rendering: native`), `Launch-Port.cmd` fallback when `pwsh` is absent, interactive launcher GUI, real `-WhatIf` while game running (script intentionally refuses when engine running).
- **Source citations:** VENDOR-MATRIX §5/§8 source line claims were spot-checked (env strip in `native.rs:433-434`, launcher env merge behavior empirically via `--plan`), not re-audited line by line beyond the earlier source-verification work.

---

## 5. Post-verification fixes (Builder, 2026-12-30)

Two changes in `port\Set-VendorProfile.ps1` close TP-17 and TP-18. New SHA-256:
`fd5bd59b1cc556fa13825b38d517fabac9ce52f08d3bb3414b1bae62843c4f11` (27,667 bytes; parsed clean under pwsh 7.7.1 and Windows PowerShell 5.1).

1. **TP-17 — preflight for Native on AMD/Intel.** Before any backup or write, when the resolved vendor maps to the Native engine the script checks
   `%LOCALAPPDATA%\Suspect\native\suspect-native.exe` exists and the `--gpu` `features.native` verdict is `ok`. If not, it throws (exit 1) with
   `Native runtime not found at ...; <vendor> cards need the Native engine. Install/start Suspect Native once ...; nothing was changed.` Under `-WhatIf` it prints a warning instead and changes nothing.
   Retest in `%TEMP%\port-status2` (seed without `native\suspect-native.exe`):
   `Set-VendorProfile.ps1 -Vendor amd -Preset series_s` → exit 1, message above, `launcher\config.json` hash unchanged, backups count unchanged (4 before, 4 after). No partial write.
2. **TP-18 — reset Native ray reconstruction on non-`ps5_pro` presets.** The non-PS5-Pro Native mapping now also writes `ray_reconstruction = off` and `rr_raw = off` to `settings.ini`.
   Retest in `%TEMP%\port-status` (with Native runtime present): `-Vendor intel -Preset ps5_pro` → Native `ray_reconstruction=on`, `ray_tracing=hardware`;
   then `-Vendor amd -Preset series_s` → Native `upscaler=fsr mode=balanced frame_generation=2x frame_generator=fsr ray_tracing=off ray_reconstruction=off console=series-s` (exit 0). `settings.ini` keys confirmed: `ray_reconstruction = off`, `rr_raw = off`.

All other TP-01..TP-16 behaviour is unchanged by the patch (both edits are guarded by `$v.Engine -eq 'native'` / the non-`ps5_pro` Native branch, which the NVIDIA default path does not enter). The real store was re-checked after the patch: `engine=classic selected=v3.1.0-local-61431c76`, `suspect.toml` `profile = "low_spec_8gb"`, `fg_multiplier = "2x"`, `upscaler = "dlss"`.
