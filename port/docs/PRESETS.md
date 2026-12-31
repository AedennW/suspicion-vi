# Suspect — Built-in Presets and Picture Modes

Reference compiled read-only from the Suspect clone at `references/Suspect` (commit `25ca103d50972ad54d207c3a1b63c377ba34d807`, matching the commit in `port/bin/*-build-info.json`: launcher 3.2.0, engine 3.1.0). No file under `references/Suspect` was modified and the game was not run.

**Source shorthand**

| Shorthand | File under `references/Suspect/` |
|---|---|
| `presets.rs` | `engine/crates/suspect-settings-core/src/presets.rs` |
| `size.rs` | `engine/crates/suspect-settings-core/src/presets/size.rs` |
| `adaptive.rs` | `engine/crates/suspect-settings-core/src/adaptive.rs` |
| `registry.rs` | `engine/crates/suspect-settings-core/src/registry.rs` |
| `own.rs` | `engine/crates/suspect-settings-core/src/own.rs` |
| `settings.rs` | `launcher/src-tauri/src/settings.rs` |
| `cli.rs` | `launcher/src-tauri/src/cli.rs` |
| `fit.rs` | `launcher/src-tauri/src/settings/fit.rs` |
| `i18n.js` | `launcher/ui/i18n.js` |
| `en.json` | `engine/locales/suspect/en.json` |

## Quick answer — RTX 5060 8GB / 16GB RAM / 1080p 240Hz

**Fit: `low_spec_8gb`.** It is the built-in preset aimed at 8 GB cards and low system memory: Series S base, `graphics.low_memory = on`, `graphics.vram_limit = 85`, `graphics.stream_budget = 3600` MB, `upscaler_mode = quality`, `ray_reconstruction = false`, frame generation `2x`. See [Fit for RTX 5060 8GB / 16GB RAM / 1080p240](#fit-for-rtx-5060-8gb--16gb-ram--1080p240) for the trade-off against `series_s` when 240 fps is the hard target.

Apply it:

```powershell
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=low_spec_8gb
```

## Applying a built-in preset (CLI)

The launcher is `port/bin/Suspect-Launcher.exe`; `--settings` prints JSON (or writes it to `--out <file>`) and exits 0 when it worked (`cli.rs:2-3`, `cli.rs:13-14`). `--option` takes `section.key=word` (`cli.rs:80-84`).

**PowerShell — exact command for any built-in preset:**

```powershell
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=<name>
```

**cmd.exe — same command:**

```bat
"<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=<name>
```

Replace `<name>` with one of the six built-in ids:

```powershell
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=ps5_pro
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=series_x
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=series_s
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=low_spec_8gb
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=high_end_pc
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=best_picture
```

There is also a port wrapper, `port\Apply-Preset.ps1 <name>`, that calls `port\Set-VendorProfile.ps1 -Preset <name>`: it backs up `config.json`, `suspect.toml` (and Native `settings.ini` / `menu_style.ini` on AMD/Intel), runs this same preset command through the launcher CLI, then switches the engine and applies the vendor profile for the detected GPU (NVIDIA: Classic, DLSS / `fg_backend = auto`; AMD/Intel: Native, FSR upscaler + FSR FG 2x plus Native `settings.ini`), and prints a summary. Optional `-FgMultiplier off|2x|3x|4x|5x|6x`, `-DlssNr`, `-Vendor auto|nvidia|amd|intel`, `-WhatIf`. See `port\README.md`.

How the command behaves:

- `meta.profile` is a normal registry option (`registry.rs:210`) whose choices include the six built-in ids (plus `custom` and three legacy words). `change_on` special-cases a single change to `meta.profile=<built-in>` and routes it to `settings::apply` (`settings.rs:746-755`), which runs the preset instead of merely writing the word (`settings.rs:1185-1209`).
- A built-in preset **owns and resets** every `PresetScope::Quality` registry row plus all `[raw_block]` keys, and stamps its own values over them (`presets.rs:160-173`, `presets.rs:227-236`, `presets.rs:465-487`). After a built-in apply, the launcher also removes every `[suspect]` key in the Performance/RayTracing groups plus `picture_mode`, `anisotropy` and `neural_rendering_scale` so those return to their defaults (`settings.rs:1201-1205`, `settings.rs:191-199`). Non-quality settings such as controls, display resolution and audio are left alone (`i18n.js:525`).
- Finally it writes `meta.profile = <name>` (`settings.rs:1206`).
- `best_picture` is resized to the card: the CLI passes the real card's VRAM (`cli.rs:139`, `settings.rs:1158-1160`, `settings.rs:1193`). Force a size with the env var or `[overrides]` key `SUSPECT_BEST_PICTURE_GB=<1..1024>` (`presets.rs:146-158`).
- Close the engine first: if the settings file is in use the launcher refuses with `settings_running` (`settings.rs:540-543`).
- Picture modes use the same CLI with the `suspect.picture_mode` option instead — see [Picture modes](#picture-modes).

## Built-in presets — summary

Defined in `BUILTIN_PRESETS` (`presets.rs:79-95`) through `builtin()` (`presets.rs:175-243`); `best_picture` is built by `best_picture()` (`presets.rs:117-133`). Labels and one-line descriptions are from `i18n.js:526-527` and `options.js:456-461`.

| id | Launcher label | Description | Console | Upscaler mode | Ray Reconstruction | Latency | Low memory | VRAM cap | Stream budget | RT ultra | Game table |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `ps5_pro` | PS5 Pro | Series X with better ray tracing. For strong cards. | `series-x` | `balanced` | `true` | `reflex_boost` | `auto` | `off` | `0` | `crisp` | `PS5_PRO_GAME` |
| `series_x` | Series X | The larger console’s picture. | `series-x` | `quality` | `false` | `reflex_boost` | `auto` | `off` | `0` | `off` | none |
| `series_s` | Series S | The lighter console’s picture. | `series-s` | `balanced` | `false` | `reflex` | `auto` | `off` | `0` | `off` | none |
| `low_spec_8gb` | 8 GB cards | Series S using less graphics memory. Also for cards with less than 8 GB. | `series-s` | `quality` | `false` | `reflex` | `on` | `85` | `3600` MB | `off` | none |
| `high_end_pc` | High-end PC | The highest detail. For the strongest cards. | `series-x` | `balanced` | `true` | `reflex_boost` | `auto` | `off` | `0` | `crisp` | `HIGH_END_GAME` |
| `best_picture` | Best picture | The best picture your card’s memory allows. It is different with 8 GB, 10 to 12 GB, and 16 GB or more. It lowers FPS. | `series-x` | `quality` | `true` | `reflex_boost` | `auto` | `off` | `0` | `crisp` | `BEST_PICTURE_8GB` + tier overlays |

Source for the arguments of each `builtin(...)` call: `presets.rs:81-93`; the flags map to `reflex_boost`/`reflex`, `low_memory`, `vram_limit`, `rt_ultra`, `rr_raw`, `stream_budget` at `presets.rs:184-225`. For `best_picture`, the `best_picture` column above is its 8 GB base size; the 10–12 GB and 16 GB+ overlays are in its section.

## Keys stamped by every built-in preset

`builtin()` sets these keys for all six presets; the values depend on the per-preset arguments (`presets.rs:81-93`, `presets.rs:184-225`). Anything not in this matrix and not in the preset's game table is **inherited** (removed from the file, so the engine's/title's default applies) — `presets.rs:227-236`, `presets.rs:465-487`.

| Key | `ps5_pro` | `series_x` | `series_s` | `low_spec_8gb` | `high_end_pc` | `best_picture` | presets.rs line(s) |
|---|---|---|---|---|---|---|---|
| `meta.console` | `series-x` | `series-x` | `series-s` | `series-s` | `series-x` | `series-x` | 186; args 81-93 |
| `graphics.upscaler` | `dlss` | `dlss` | `dlss` | `dlss` | `dlss` | `dlss` | 188 |
| `graphics.upscaler_mode` | `balanced` | `quality` | `balanced` | `quality` | `balanced` | `quality` | 189; args 81-93 |
| `graphics.rr_mode` | `default` | `default` | `default` | `default` | `default` | `default` | 190 |
| `graphics.fg_backend` | `auto` | `auto` | `auto` | `auto` | `auto` | `auto` | 191 |
| `graphics.fg_multiplier` | `2x` | `2x` | `2x` | `2x` | `2x` | `off` (8 GB base; `2x` on 10 GB+ via `FROM_10GB`) | 192; 779; 831 |
| `graphics.latency_mode` | `reflex_boost` | `reflex_boost` | `reflex` | `reflex` | `reflex_boost` | `reflex_boost` | 194-195; args 81-93 |
| `graphics.low_memory` | `auto` | `auto` | `auto` | `on` | `auto` | `auto` | 197 |
| `graphics.ui_half` | `default` | `default` | `default` | `default` | `default` | `default` | 198 |
| `graphics.vram_limit` | `off` | `off` | `off` | `85` | `off` | `off` | 199 |
| `graphics.rr_rt_blend` | `off` | `off` | `off` | `off` | `off` | `off` | 200 |
| `graphics.rt_ultra` | `crisp` | `off` | `off` | `off` | `crisp` | `crisp` (`BEST_PICTURE_8GB`) | 201; args 81-93; 777 |
| `graphics.dlss_preset` | `default` | `default` | `default` | `default` | `default` | `default` | 202 |
| `graphics.ray_reconstruction` | `true` | `false` | `false` | `false` | `true` | `true` | 207; args 81-93 |
| `graphics.tree_tessellation` | `false` | `false` | `false` | `false` | `false` | `false` | 208 |
| `graphics.rt_gi_ultra` | `false` | `false` | `false` | `false` | `false` | `false` (16 GB+ `on` via `FROM_16GB`) | 209; 885 |
| `graphics.hair_tile_shadows` | `true` | `true` | `true` | `true` | `true` | `true` | 210 |
| `graphics.aniso_16` | `true` | `true` | `true` | `true` | `true` | `true` | 211 |
| `graphics.weather_fix` | `true` | `true` | `true` | `true` | `true` | `true` | 212 |
| `graphics.rain_fix` | `true` | `true` | `true` | `true` | `true` | `true` | 213 |
| `graphics.water_disturber_order` | `true` | `true` | `true` | `true` | `true` | `true` | 214 |
| `graphics.stream_budget` | `0` | `0` | `0` | `3600` | `0` | `0` | 218-222 |
| `graphics.rr_raw` | `true` | not stamped | not stamped | not stamped | `true` | not stamped in shared block; `on` on 10 GB+ via `FROM_10GB` | 223-225; 830 |

Notes:

- `graphics.low_memory`, `graphics.vram_limit` choices `auto`/`on`, `off`..`95`, and `graphics.stream_budget` (integer MB) are registry options (`registry.rs:246`, `registry.rs:323`, `registry.rs:325`).
- Boolean switches stamped from the `rr` parameter and the fixed arrays are set as booleans (`true`/`false`, `presets.rs:206-217`); game-table switches use the words `on`/`off` and pass through `validated` against the registry (`presets.rs:230-235`; tolerant boolean parse imported at `presets.rs:8`). `rr_raw` for `best_picture` 10 GB+ comes from `FROM_10GB` as `on` (`presets.rs:830`).
- `series_x`, `series_s` and `low_spec_8gb` pass an empty game table (`&[]`, `presets.rs:82-84`). For those three, the shared matrix above is the complete stamped set; every other Quality-scope key and every `[raw_block]` key is removed so the engine default applies.
- All built-in presets have `rr_raw` only when stamped: `ps5_pro` and `high_end_pc` (`presets.rs:185`, `presets.rs:223-225`); `best_picture` gets it from the 10 GB+ overlay.

## Per-preset detail

### `ps5_pro`

Shared matrix values above (`series-x` console, `balanced` DLSS, Ray Reconstruction `true`, `reflex_boost`, `rt_ultra = crisp`, `rr_raw = true`) plus `PS5_PRO_GAME` (47 entries). No resolution is set — display resolution is UserPersonal and stays as the player has it.

| Key (graphics / raw_block) | Value | presets.rs line |
|---|---|---|
| `raw_block.lighting_quality` | `high` | 721 |
| `raw_block.particle_quality` | `high` | 722 |
| `raw_block.subsurface_scatter_quality` | `high` | 723 |
| `raw_block.tessellation` | `high` | 724 |
| `raw_block.texture_quality` | `high` | 725 |
| `graphics.volumetrics_quality` | `high` | 726 |
| `graphics.water_quality` | `high` | 727 |
| `raw_block.async_compute_enabled` | `off` | 728 |
| `raw_block.damage_models_enabled` | `on` | 729 |
| `raw_block.decal_quality` | `high` | 730 |
| `raw_block.decoration_resolution_shift` | `0` | 731 |
| `raw_block.deepsurface_quality` | `high` | 732 |
| `raw_block.fur_display_quality` | `high` | 733 |
| `raw_block.hair_gpu_memory_budget` | `high` | 734 |
| `raw_block.hair_simulation_quality` | `high` | 735 |
| `raw_block.max_tex_upgrades_per_frame` | `20` | 736 |
| `raw_block.texture_streaming_quality` | `high` | 737 |
| `raw_block.ped_max_texture_quality` | `ultra` | 738 |
| `raw_block.ped_prop_max_texture_quality` | `ultra` | 739 |
| `raw_block.pom_quality` | `high` | 740 |
| `raw_block.shadow_alpha_shadow_quality` | `high` | 741 |
| `raw_block.shadow_alpha_tinted_shadows` | `on` | 742 |
| `raw_block.shadow_grass_shadows` | `high` | 743 |
| `raw_block.shadow_long_shadows` | `on` | 744 |
| `raw_block.shadow_particle_shadows` | `on` | 745 |
| `raw_block.vehicle_max_texture_quality` | `ultra` | 746 |
| `raw_block.vehicle_hd_count` | `2` | 747 |
| `raw_block.volumetrics_lighting_quality` | `medium` | 748 |
| `raw_block.volumetrics_raymarch_resolution_unclamped` | `on` | 749 |
| `raw_block.water_lighting_quality` | `high` | 750 |
| `raw_block.water_simulation_quality` | `high` | 751 |
| `raw_block.water_surface_wave_sim_quality` | `high` | 752 |
| `raw_block.weapon_max_texture_quality` | `high` | 753 |
| `raw_block.map_msaa` | `on` | 754 |
| `raw_block.vrs_enabled` | `off` | 755 |
| `raw_block.timecycle_quality` | `medium` | 756 |
| `raw_block.bvh_quality` | `ultra` | 757 |
| `raw_block.rt_directional_shadows` | `low` | 758 |
| `raw_block.rt_lod_light_shadows` | `on` | 759 |
| `raw_block.rt_dynamic_shadows` | `on` | 760 |
| `raw_block.global_illumination_quality` | `high` | 761 |
| `graphics.reflection_quality` | `high` | 762 |
| `raw_block.mirror_quality` | `high` | 763 |
| `graphics.directional_shadow_quality` | `high` | 764 |
| `graphics.local_shadow_quality` | `medium` | 765 |
| `graphics.soft_shadows` | `high` | 766 |
| `raw_block.directional_screen_space_shadow_quality` | `2` | 767 |

### `series_x`

Shared matrix values above only: `meta.console = series-x`, `upscaler = dlss`, `upscaler_mode = quality`, `ray_reconstruction = false`, `latency_mode = reflex_boost`, `rt_ultra = off`, no `rr_raw`, all other shared keys as listed. No game table (`presets.rs:82`). Everything else quality-related is removed/inherited.

### `series_s`

Shared matrix values above only: `meta.console = series-s`, `upscaler = dlss`, `upscaler_mode = balanced`, `ray_reconstruction = false`, `latency_mode = reflex`, `rt_ultra = off`, no `rr_raw`. No game table (`presets.rs:83`). This is the lightest of the six stamped sets.

### `low_spec_8gb`

Shared matrix values above only, with three memory controls turned on: `graphics.low_memory = on` (`presets.rs:197`), `graphics.vram_limit = 85` (`presets.rs:199`), `graphics.stream_budget = 3600` (`presets.rs:218-222`). Also `meta.console = series-s`, `upscaler = dlss`, `upscaler_mode = quality`, `ray_reconstruction = false`, `latency_mode = reflex`, `rt_ultra = off`. No game table (`presets.rs:84`).

### `high_end_pc`

Shared matrix values above (`series-x` console, `balanced` DLSS, Ray Reconstruction `true`, `reflex_boost`, `rt_ultra = crisp`, `rr_raw = true`) plus `HIGH_END_GAME` (63 entries). No resolution is set.

| Key (graphics / raw_block) | Value | presets.rs line |
|---|---|---|
| `raw_block.lighting_quality` | `ultra` | 655 |
| `raw_block.particle_quality` | `ultra` | 656 |
| `raw_block.subsurface_scatter_quality` | `ultra` | 657 |
| `raw_block.tessellation` | `ultra` | 658 |
| `raw_block.texture_quality` | `ultra` | 659 |
| `graphics.volumetrics_quality` | `ultra` | 660 |
| `graphics.water_quality` | `high` | 661 |
| `raw_block.async_compute_enabled` | `off` | 662 |
| `raw_block.damage_models_enabled` | `on` | 663 |
| `raw_block.decal_quality` | `ultra` | 664 |
| `raw_block.decoration_resolution_shift` | `0` | 665 |
| `raw_block.deepsurface_quality` | `high` | 666 |
| `raw_block.fur_display_quality` | `ultra` | 667 |
| `raw_block.hair_gpu_memory_budget` | `ultra` | 668 |
| `raw_block.hair_simulation_quality` | `ultra` | 669 |
| `raw_block.tex_lod_scale_global` | `4` | 670 |
| `raw_block.tex_lod_scale_mat_high` | `1` | 671 |
| `raw_block.tex_lod_scale_mat_med` | `2` | 672 |
| `raw_block.tex_lod_scale_mat_low` | `2` | 673 |
| `raw_block.tex_lod_scale_buildings` | `2` | 674 |
| `raw_block.tex_lod_scale_objects` | `2` | 675 |
| `raw_block.tex_lod_scale_hd` | `4` | 676 |
| `raw_block.tex_lod_scale_orphan_hd` | `4` | 677 |
| `raw_block.tex_lod_scale_lod` | `8` | 678 |
| `raw_block.tex_lod_scale_slod1` | `16` | 679 |
| `raw_block.tex_lod_scale_slod2` | `32` | 680 |
| `raw_block.tex_lod_scale_slod3` | `64` | 681 |
| `raw_block.tex_lod_scale_slod4` | `128` | 682 |
| `raw_block.max_tex_upgrades_per_frame` | `40` | 683 |
| `raw_block.texture_streaming_quality` | `ultra` | 684 |
| `raw_block.ped_max_texture_quality` | `ultra` | 685 |
| `raw_block.ped_prop_max_texture_quality` | `ultra` | 686 |
| `raw_block.pom_quality` | `ultra` | 687 |
| `raw_block.shadow_alpha_shadow_quality` | `high` | 688 |
| `raw_block.shadow_alpha_tinted_shadows` | `on` | 689 |
| `raw_block.shadow_grass_shadows` | `ultra` | 690 |
| `raw_block.shadow_long_shadows` | `on` | 691 |
| `raw_block.shadow_particle_shadows` | `on` | 692 |
| `raw_block.ssro_sample_count` | `8` | 693 |
| `raw_block.vehicle_lod_bias` | `-0.5` | 694 |
| `raw_block.vehicle_max_texture_quality` | `ultra` | 695 |
| `raw_block.vehicle_hd_count` | `8` | 696 |
| `raw_block.volumetrics_lighting_quality` | `ultra` | 697 |
| `raw_block.volumetrics_raymarch_resolution_unclamped` | `on` | 698 |
| `raw_block.water_lighting_quality` | `ultra` | 699 |
| `raw_block.water_simulation_quality` | `ultra` | 700 |
| `raw_block.water_surface_wave_sim_quality` | `ultra` | 701 |
| `raw_block.water_tessellation_quality` | `ultra` | 702 |
| `raw_block.weapon_max_texture_quality` | `ultra` | 703 |
| `raw_block.map_msaa` | `on` | 704 |
| `raw_block.vrs_enabled` | `off` | 705 |
| `raw_block.timecycle_quality` | `ultra` | 706 |
| `raw_block.bvh_quality` | `ultra+` | 707 |
| `raw_block.rt_directional_shadows` | `low` | 708 |
| `raw_block.rt_lod_light_shadows` | `on` | 709 |
| `raw_block.rt_dynamic_shadows` | `on` | 710 |
| `raw_block.global_illumination_quality` | `high` | 711 |
| `graphics.reflection_quality` | `ultra` | 712 |
| `raw_block.mirror_quality` | `ultra` | 713 |
| `graphics.directional_shadow_quality` | `ultra` | 714 |
| `graphics.local_shadow_quality` | `ultra` | 715 |
| `graphics.soft_shadows` | `ultra` | 716 |
| `raw_block.directional_screen_space_shadow_quality` | `3` | 717 |

### `best_picture`

Built by `best_picture(FULL_SHADOWS_FROM)` (`presets.rs:93`, `presets.rs:97-133`). Its size is chosen from card memory by `Preset::for_card`:
- Card class from `Tier::of(vram_mb)` (`adaptive.rs:42-56`, `adaptive.rs:61-66`; 8 GB cards are `Balanced`, test vectors at `adaptive.rs:375-395`). Memory unknown (`0`) picks the least size (`presets.rs:31-36`).
- Base `Balanced` (8 GB; also the fallback): `BEST_PICTURE_8GB` (`presets.rs:127`).
- `BalancedPlus` (10 GB, and 12 GB / `Quality` tier): `BEST_PICTURE_8GB` + `FROM_10GB` (`presets.rs:129`).
- `HighQuality` (16 GB and up): `BEST_PICTURE_8GB` + `FROM_10GB` + `FROM_16GB` (`presets.rs:130`).
- Effectively: below 9.2 GB reported → 8 GB table; 9.2 GB up to < 14.72 GB → 10/12 GB overlay; 14.72 GB+ → 16 GB+ overlay (thresholds are `gb >= tier_gb * 0.92`, `adaptive.rs:54-56`, `adaptive.rs:63-66`).
- Override the card lookup with `SUSPECT_BEST_PICTURE_GB` (env var or `[overrides]`, integer 1–1024 GB; `presets.rs:146-158`).

All sizes share the matrix above except where a table below overrides it, and all sizes add one key that is not in any table: **`raw_block.rt_local_shadows = high`**, injected by `FULL_SHADOWS_FROM = [None, Some(Tier::Essential)]` and `FULL_SHADOWS = [rt_directional_shadows, rt_local_shadows]` for every tier (`presets.rs:100-124`). The sun's `raw_block.rt_directional_shadows` stays `low` (first slot is `None`; set `low` in the tables at `presets.rs:816`).

#### `best_picture` size 1 — 8 GB base (`BEST_PICTURE_8GB`, lines 776-826)

| Key (graphics / raw_block) | Value | presets.rs line |
|---|---|---|
| `graphics.rt_ultra` | `crisp` | 777 |
| `graphics.fg_multiplier` | `off` | 779 |
| `raw_block.lighting_quality` | `high` | 780 |
| `raw_block.ambient_lighting_quality` | `high` | 781 |
| `raw_block.particle_quality` | `high` | 782 |
| `raw_block.particle_lighting_quality` | `medium` | 783 |
| `raw_block.subsurface_scatter_quality` | `high` | 784 |
| `raw_block.tessellation` | `high` | 785 |
| `raw_block.damage_models_enabled` | `on` | 786 |
| `raw_block.decal_quality` | `high` | 787 |
| `raw_block.decoration_resolution_shift` | `0` | 788 |
| `raw_block.deepsurface_quality` | `high` | 789 |
| `raw_block.fur_display_quality` | `high` | 790 |
| `raw_block.hair_gpu_memory_budget` | `high` | 791 |
| `raw_block.hair_simulation_quality` | `high` | 792 |
| `raw_block.max_tex_upgrades_per_frame` | `20` | 793 |
| `raw_block.texture_streaming_quality` | `high` | 794 |
| `raw_block.ped_prop_max_texture_quality` | `ultra` | 795 |
| `raw_block.vehicle_max_texture_quality` | `ultra` | 796 |
| `raw_block.weapon_max_texture_quality` | `high` | 797 |
| `raw_block.vehicle_hd_count` | `2` | 798 |
| `raw_block.tree_quality` | `high` | 799 |
| `raw_block.imposter_quality` | `high` | 800 |
| `raw_block.shadow_alpha_shadow_quality` | `high` | 801 |
| `raw_block.shadow_alpha_tinted_shadows` | `on` | 802 |
| `raw_block.shadow_grass_shadows` | `high` | 803 |
| `raw_block.shadow_particle_shadows` | `on` | 804 |
| `raw_block.volumetrics_lighting_quality` | `high` | 806 |
| `raw_block.volumetrics_raymarch_quality` | `high` | 807 |
| `raw_block.volumetrics_raymarch_resolution_unclamped` | `off` | 808 |
| `raw_block.water_lighting_quality` | `high` | 809 |
| `raw_block.water_simulation_quality` | `high` | 810 |
| `raw_block.water_surface_wave_sim_quality` | `high` | 811 |
| `raw_block.water_tessellation_quality` | `high` | 812 |
| `raw_block.vrs_enabled` | `off` | 813 |
| `raw_block.timecycle_quality` | `high` | 814 |
| `raw_block.bvh_quality` | `high` | 815 |
| `raw_block.rt_directional_shadows` | `low` | 816 |
| `raw_block.rt_lod_light_shadows` | `on` | 817 |
| `raw_block.rt_dynamic_shadows` | `on` | 818 |
| `raw_block.global_illumination_quality` | `high` | 819 |
| `graphics.reflection_quality` | `high` | 820 |
| `raw_block.mirror_quality` | `high` | 821 |
| `graphics.directional_shadow_quality` | `high` | 822 |
| `graphics.local_shadow_quality` | `medium` | 823 |
| `graphics.soft_shadows` | `high` | 824 |
| `raw_block.directional_screen_space_shadow_quality` | `2` | 825 |

#### `best_picture` size 2 — 10–12 GB overlay (`FROM_10GB`, lines 829-879; applied over the 8 GB base)

| Key (graphics / raw_block) | Value | presets.rs line |
|---|---|---|
| `graphics.rr_raw` | `on` | 830 |
| `graphics.fg_multiplier` | `2x` | 831 |
| `graphics.view_distance` | `1.25` | 832 |
| `raw_block.lighting_quality` | `ultra` | 833 |
| `raw_block.ambient_lighting_quality` | `ultra` | 834 |
| `raw_block.particle_quality` | `ultra` | 835 |
| `raw_block.particle_lighting_quality` | `high` | 836 |
| `raw_block.subsurface_scatter_quality` | `ultra` | 837 |
| `raw_block.tessellation` | `ultra` | 838 |
| `raw_block.decal_quality` | `ultra` | 839 |
| `raw_block.fur_display_quality` | `ultra` | 840 |
| `raw_block.hair_gpu_memory_budget` | `ultra` | 841 |
| `raw_block.hair_simulation_quality` | `ultra` | 842 |
| `raw_block.max_tex_upgrades_per_frame` | `40` | 843 |
| `raw_block.texture_streaming_quality` | `ultra` | 844 |
| `raw_block.weapon_max_texture_quality` | `ultra` | 845 |
| `raw_block.tex_lod_scale_mat_high` | `0.5` | 847 |
| `raw_block.tex_lod_scale_mat_med` | `1` | 848 |
| `raw_block.tex_lod_scale_mat_low` | `2` | 849 |
| `raw_block.tex_lod_scale_buildings` | `2` | 850 |
| `raw_block.tex_lod_scale_objects` | `2` | 851 |
| `raw_block.tex_lod_scale_hd` | `2` | 852 |
| `raw_block.tex_lod_scale_orphan_hd` | `2` | 853 |
| `raw_block.tex_lod_scale_lod` | `4` | 854 |
| `raw_block.tex_lod_scale_slod1` | `8` | 855 |
| `raw_block.tex_lod_scale_slod2` | `16` | 856 |
| `raw_block.tex_lod_scale_slod3` | `32` | 857 |
| `raw_block.tex_lod_scale_slod4` | `64` | 858 |
| `raw_block.vehicle_hd_count` | `4` | 859 |
| `raw_block.vehicle_lod_bias` | `-0.5` | 860 |
| `raw_block.tree_quality` | `ultra` | 861 |
| `raw_block.imposter_quality` | `ultra` | 862 |
| `raw_block.shadow_grass_shadows` | `ultra` | 863 |
| `raw_block.volumetrics_lighting_quality` | `ultra` | 864 |
| `raw_block.volumetrics_raymarch_quality` | `ultra` | 865 |
| `raw_block.volumetrics_raymarch_resolution_unclamped` | `on` | 866 |
| `raw_block.water_lighting_quality` | `ultra` | 867 |
| `raw_block.water_simulation_quality` | `ultra` | 868 |
| `raw_block.water_surface_wave_sim_quality` | `ultra` | 869 |
| `raw_block.water_tessellation_quality` | `ultra` | 870 |
| `raw_block.timecycle_quality` | `ultra` | 871 |
| `raw_block.bvh_quality` | `ultra` | 872 |
| `graphics.reflection_quality` | `ultra` | 873 |
| `raw_block.mirror_quality` | `ultra` | 874 |
| `graphics.directional_shadow_quality` | `ultra` | 875 |
| `graphics.local_shadow_quality` | `ultra` | 876 |
| `graphics.soft_shadows` | `ultra` | 877 |
| `raw_block.directional_screen_space_shadow_quality` | `3` | 878 |

#### `best_picture` size 3 — 16 GB+ overlay (`FROM_16GB`, lines 882-903; applied over size 1 + size 2)

| Key (graphics / raw_block) | Value | presets.rs line |
|---|---|---|
| `graphics.view_distance` | `1.5` | 883 |
| `graphics.rt_gi_ultra` | `on` | 885 |
| `raw_block.global_illumination_quality` | `ultra` | 886 |
| `raw_block.particle_lighting_quality` | `ultra` | 887 |
| `raw_block.bvh_quality` | `ultra+` | 888 |
| `raw_block.vehicle_hd_count` | `8` | 889 |
| `raw_block.tex_lod_scale_mat_high` | `1` | 891 |
| `raw_block.tex_lod_scale_mat_med` | `2` | 892 |
| `raw_block.tex_lod_scale_mat_low` | `4` | 893 |
| `raw_block.tex_lod_scale_buildings` | `4` | 894 |
| `raw_block.tex_lod_scale_objects` | `4` | 895 |
| `raw_block.tex_lod_scale_hd` | `4` | 896 |
| `raw_block.tex_lod_scale_orphan_hd` | `4` | 897 |
| `raw_block.tex_lod_scale_lod` | `8` | 898 |
| `raw_block.tex_lod_scale_slod1` | `16` | 899 |
| `raw_block.tex_lod_scale_slod2` | `32` | 900 |
| `raw_block.tex_lod_scale_slod3` | `64` | 901 |
| `raw_block.tex_lod_scale_slod4` | `128` | 902 |

Game-table keys are written to `[graphics]` when a `graphics` registry option of that name exists, otherwise to `[raw_block]` (`presets.rs:450-463`); the table entry `shadow_soft_shadows` is mapped to `graphics.soft_shadows` (`presets.rs:451-452`). Line numbers in the three tables above are the entry's line in `presets.rs`.

## Picture modes

Picture modes are the engine's own named sets selected by the `suspect.picture_mode` option (`own.rs:383-399`; option word list `own.rs:389-398`; labels `en.json:747-754`, `i18n.js` labels at `options.js:450-455`). They are **separate** from the six launcher presets: applying a picture mode writes `meta.profile = custom` and `suspect.picture_mode = <key>` (`presets.rs:371-373`).

**Apply a picture mode (same CLI):**

```powershell
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option suspect.picture_mode=<mode-key>
```

Valid mode keys: `series-s-upscaled`, `series-s`, `1080p-to-1440p`, `1080p-upscaled`, `native-1440p`, `series-x`, `ps5-pro`, `custom` (`own.rs:389-398`). `suspect.picture_mode` is routed through `Def::set` to `presets::apply_picture_mode` (`settings.rs:264-269`; `presets.rs:335-375`).

| Mode key | UI label (en.json) | What it sets (effective) | Output resolution | presets.rs lines |
|---|---|---|---|---|
| `series-s-upscaled` | Series S, upscaled | `meta.console = series-s`; `graphics.upscaler = dlss` (skipped if the file already has `fsr` or `xess`); `graphics.upscaler_mode = quality`; `graphics.scaling_mode = default`; `display.resolution = match_monitor`. Frame generation is left alone; Ray Reconstruction stays when the effective upscaler is DLSS and is turned off if the file keeps FSR/XeSS. | keeps a player-chosen size; otherwise monitor size | 256-265 |
| `series-s` | Series S | `meta.console = series-s`; `graphics.upscaler = off`; `graphics.scaling_mode = default`; `graphics.fg_multiplier = off`; `display.resolution = match_monitor`. Because DLSS is off, Ray Reconstruction is set `false` if present and `rr_raw` removed. | keeps a player-chosen size; otherwise monitor size | 266-275 |
| `1080p-to-1440p` | Series X, 1080p to 1440p | `meta.console = series-x`; `graphics.upscaler = off`; `graphics.scaling_mode = 3/4` (1920×1080 internal, per comment line 276); `graphics.fg_multiplier = off`; `display.resolution = 2560x1440`. Ray Reconstruction `false` if present; `rr_raw` removed. | writes `2560x1440` | 276-286 |
| `1080p-upscaled` | Series X, upscaled to 1440p | `meta.console = series-x`; `graphics.upscaler = dlss` (skipped if `fsr`/`xess`); `graphics.upscaler_mode = ultra-quality` (0.77 into 2560×1440, comment line 287); `graphics.scaling_mode = default`; `display.resolution = 2560x1440`. Frame generation left alone; Ray Reconstruction stays when the effective upscaler is DLSS and is turned off if the file keeps FSR/XeSS. | writes `2560x1440` | 287-297 |
| `native-1440p` | Series X, native 1440p | `meta.console = series-x`; `graphics.upscaler = off`; `graphics.scaling_mode = 1/1`; `graphics.fg_multiplier = off`; `display.resolution = 2560x1440`. Ray Reconstruction `false` if present; `rr_raw` removed. | writes `2560x1440` | 298-307 |
| `series-x` | Series X, game’s own | `meta.console = series-x`; `graphics.upscaler = off`; `graphics.scaling_mode = default`; `graphics.fg_multiplier = off`; `display.resolution = match_monitor`. Ray Reconstruction `false` if present; `rr_raw` removed. | keeps a player-chosen size; otherwise monitor size | 308-317 |
| `ps5-pro` | PS5 Pro (RT) | `meta.console = series-x`; `suspect.ray_tracing = full`; `suspect.host_ray_tracing = hardware`; `raw_block.bvh_quality = ultra`; `raw_block.rt_directional_shadows = high`; `raw_block.rt_local_shadows = high`; `raw_block.rt_lod_light_shadows = on`; `raw_block.global_illumination_quality = high`; `raw_block.shadow_alpha_shadow_quality = high`. Output, upscaler, textures and frame generation stay the player's (comment line 318). | unchanged | 318-332 |
| `custom` | Custom | Removes `suspect.picture_mode` only; changes no other option. | unchanged | 353-356 |

Mode rules:

- A key whose word equals the option's default is **removed** from the file instead of written (`presets.rs:363-369`, `default_word` at `presets.rs:443-448`). Defaults come from the registry/own definitions (for example `graphics.upscaler` default `dlss` at `registry.rs:211`, `display.resolution` default `match_monitor` at `registry.rs:252`, `meta.console` default `series-x` at `registry.rs:317`, `graphics.upscaler_mode` default `quality` at `registry.rs:212`). So a mode on a blank file writes only its non-default values plus `meta.profile=custom` and `suspect.picture_mode=<key>`.
- Upscaler protection: a mode's `graphics.upscaler = dlss` is skipped when the file already has `fsr` or `xess` (`presets.rs:339-346`, `presets.rs:359-362`), so non-DLSS cards keep an upscaler.
- Resolution protection: modes that name `match_monitor` do not overwrite a size the player chose; the check is `size::stays` (`size.rs:31-42`). The 1440p modes write `2560x1440` explicitly.
- Frame generation: modes without an engine upscaler (`series-s`, `1080p-to-1440p`, `native-1440p`, `series-x`) set `graphics.fg_multiplier = off` (which is the default word, so the key is removed) — comment at `presets.rs:253-254`.
- Ray Reconstruction cleanup: after a mode's set, if `graphics.upscaler` is not `dlss`, `graphics.ray_reconstruction` is set `false` when that key exists and `graphics.rr_raw` is removed (`presets.rs:377-388`).
- A picture mode reads back as `custom` once any key in its set no longer holds (`presets.rs:390-404`). Changing individual options afterwards keeps them; the mode simply stops matching unless it is re-applied.

## Fit for RTX 5060 8GB / 16GB RAM / 1080p240

**Recommended built-in preset: `low_spec_8gb`.** Fallback for maximum built-in frame rate: `series_s`.

```powershell
& "<repo>\port\bin\Suspect-Launcher.exe" --settings --option meta.profile=low_spec_8gb
```

Why it fits:

- **8 GB VRAM.** The adaptive tier table puts 8 GB cards in `Balanced` (`adaptive.rs:42-52`; `Tier::of` at `adaptive.rs:61-66`; 8 GB test points `adaptive.rs:375-395`). The 8 GB tier (`Balanced`) is rated at 1080 lines while 10 GB+ tiers move to 1440 (`adaptive.rs:42-52`), and `best_picture` would use only its 8 GB table on this card (`presets.rs:31-36`, `presets.rs:117-133`).
- **16 GB system RAM.** `low_spec_8gb` is described as "Series S using less graphics memory. Also for cards with less than 8 GB." (`i18n.js:526`) and is the only preset that sets `graphics.low_memory = on` (`presets.rs:197`), plus `vram_limit = 85` (`presets.rs:199`) and `stream_budget = 3600` MB (`presets.rs:218-222`). Memory mode is the engine feature "for PCs with 16 GB of RAM or less" (`CHANGELOG.md:328`).
- **Avoid the Series X-based presets on 16 GB RAM at 1080p.** The 3.2.0 notes warn: "Series X takes a lot of memory. On our PC with 16 GB, the seven-pass test with Classic left Windows with almost no free memory: close other programs." and "Series X is not validated without a 4K screen." (`docs/v3.2.0/release/README.txt:532-534`). `series_x`, `ps5_pro`, `high_end_pc` and `best_picture` all use `meta.console = series-x` (`presets.rs:81-93`). `ps5_pro` and `high_end_pc` also turn on Ray Reconstruction, `rr_raw`, `rt_ultra = crisp` and the heavier `PS5_PRO_GAME` / `HIGH_END_GAME` tables.
- **No built-in preset targets 240 fps.** The presets are quality/console picture sets, not frame-rate profiles. The preset descriptions for the heavy ones are "For strong cards" / "For the strongest cards"; `best_picture` is documented as costing frame rate: on the reference RTX 3070 8 GB at 1080p, 25–30 FPS down to about 20 (`docs/v2.2.1/release/notes.md:15`; `docs/v2.2.1/release/README.txt:12-14`; also `TEST_RESULTS.md:195-202`, `TEST_RESULTS.md:295-303`). The clone has no RTX 5060 or 240 fps measurement. Treat `low_spec_8gb` as the hardware fit, not a 240 fps guarantee.
- **If the 240 fps target is the priority, drop to `series_s`** — the same shared block but `upscaler_mode = balanced` instead of `quality`, with no `low_memory` / `vram_limit` / `stream_budget` limits (`presets.rs:83-84`, `presets.rs:188-199`, `presets.rs:218-222`). `series_s` and `low_spec_8gb` both keep `ray_reconstruction = false` and `latency_mode = reflex`. Then tune for the frame-rate goal in-game: the FAQ's 8 GB advice is to start from a graphics starting point, check memory use in F9, and use F10's "Optimize for my PC" for the FPS you want; it notes "Best picture also fits in 8 GB, but it costs frame rate" (`docs/FAQ.md:262-264`).
- **Adaptive planner cross-check (not a preset).** For an 8 GB `Balanced` card at 1080p the adaptive planner's ray-tracing room is 0, so it recommends `suspect.ray_tracing = off` (`adaptive.rs:311-322`); its `Competitive` preference turns frame generation off, motion blur off and `latency_mode = reflex_boost` (`adaptive.rs:326-329`). An RTX 5060 non-Ti maps to speed 2 (`adaptive.rs:123`, `(5, 60) => 2`), which at 1080p with the `Competitive` step gives `q = 0`: `upscaler_mode = perf`, `draw_scale = 40%`, `fps_mode = on` (`adaptive.rs:282-325`, `adaptive.rs:158-165`). Use those as follow-up tweaks after `low_spec_8gb` if 240 fps matters more than the preset's picture quality.

## Source index

| Fact | Source under `references/Suspect/` |
|---|---|
| Six built-in ids and arguments | `presets.rs:79-95` |
| Shared construction and ownership | `presets.rs:160-243`, `presets.rs:465-491` |
| `PS5_PRO_GAME`, `HIGH_END_GAME` | `presets.rs:653-768` (`PS5_PRO_GAME` 720-768; `HIGH_END_GAME` 654-718) |
| `best_picture` size tables and full-shadow rule | `presets.rs:97-133`, `presets.rs:653-903` (`BEST_PICTURE_8GB` 776-826, `FROM_10GB` 829-879, `FROM_16GB` 882-903) |
| Picture modes definitions | `presets.rs:245-333` |
| Picture mode apply/default/resolution rules | `presets.rs:335-404`, `size.rs:1-58` |
| Preset apply in launcher | `settings.rs:746-758`, `settings.rs:1185-1209` |
| CLI `--settings --option` | `cli.rs:2-14`, `cli.rs:80-84`, `cli.rs:137-139` |
| Memory class thresholds | `adaptive.rs:24-66`, `adaptive.rs:98-165`, `adaptive.rs:254-337` |
| Option registry (profile, upscaler, console, resolution, memory) | `registry.rs:210-213`, `registry.rs:246`, `registry.rs:252`, `registry.rs:317-325` |
| Fit notes and FPS measurements | `docs/FAQ.md:262-264`, `docs/v2.2.1/release/notes.md:15`, `docs/v2.2.1/release/README.txt:12-14`, `docs/v3.2.0/release/README.txt:532-534`, `CHANGELOG.md:328`, `TEST_RESULTS.md:195-202`, `TEST_RESULTS.md:273-305` |
