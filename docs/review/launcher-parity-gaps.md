# CompatLab Launcher — Suspect Launcher Parity Gap Audit

**Task:** `32578e59` (read-only audit). **Date:** 2026-12-30.
**Compared:** CompatLab launcher (`<repo>\port\suspicion\launcher-src\SuspicionLauncher\*.cs`) vs the Suspect parity spec (`<repo>\docs\review\suspect-launcher-parity.md`, 130 KB).
**Method:** Read `LauncherSettings.cs`, `MainForm.cs`, `ShellView.cs`, `PagesCore.cs`, `PagesVisual.cs`, `PagesData.cs`, `PagesLibrary.cs`, `PagesSettingsExtra.cs`, `Cli.cs`, `PresetCatalog.cs`, `EngineLauncher.cs`, `HardwareProbe.cs`, `LauncherPaths.cs`, `TomlEditor.cs`, `Brand.cs`, `CustomToml.cs`, and every gap section of the spec (§2, §3.1–3.21). No source modified, no build, no game run.

## What CompatLab is, for the parity comparison

- C# WinForms single-surface launcher, custom-drawn chrome (`ShellView.cs`), 7 sidebar groups / 21 pages (`LauncherSettings.Groups`: Play, Graphics[Graphics, Display, NVIDIA], Performance[Performance, Boost, Bench], Mods, Library[Saves, Achievements, Storage, Versions], Diagnostics[Diagnostics, PC, News, Community], Settings[Settings, Controls, Overlay, Options, Presets]).
- One engine: `SuspicionVI.exe` 3.1.0, an engine fork of Suspect engine 3.1.0 (`EngineLauncher.cs:71-72`, `Brand.cs:13`).
- One effective TOML = built-in `fidelity30.toml` preset, overlaid by `%LOCALAPPDATA%\SuspicionVI\config\custom.toml` when the user edits a control (`EditSetting(section,key,value)`, `CustomToml`). Two built-in presets only: `fidelity30` (default) and `fidelity30-nocap` (`PresetCatalog.cs:20-34`).
- Store `%LOCALAPPDATA%\SuspicionVI` (`LauncherPaths.cs:6`): `config\suspect.toml`, `config\custom.toml`, `config\launcher.json`, `cache\`, `data\`, `logs\`, `mods\`.
- Launch = write effective TOML → seed shader cache if empty → run `SuspicionVI.exe run <gameDir>` with `SUSPECT_*` / `SUSPICION_*` env → watch only the process it spawned (`EngineLauncher.cs:118-…`, `MainForm.cs:30-31, 470-…`).
- No remote backend, no accounts, no updater, no multi-engine manager, no telemetry. CLI exists (`Cli.cs:58-72`): `--help --version --gpu --list-presets --write-config --plan --play --json --detach --no-seed-cache --no-mods --preset --game-dir --engine --store`.

## Labels

- **(a) Implementable locally now** — launcher UI/logic/local filesystem/TOML key the engine fork already accepts; no remote service needed.
- **(b) Not applicable** — Suspect-only concept (multi-engine/Native switch, remote update hub, manifest news, share-to-X/TikTok/Fluxer, legacy 1.x key migration, rename-exe). No CompatLab equivalent and none needed for a single-engine offline launcher.
- **(c) Blocked by backend/engine** — needs something the bundled engine 3.1.0 fork does not emit or expose (structured session telemetry/prepare events, engine PROFILES/EXPERIMENTS view, VIrage/PortWatch harness, benchmark route automation, DLSS model/DLL maintenance, MFG unlocker hook, exact option registry list).

## Priority

- **P0** — core parity hole that blocks a documented Suspect capability the user can reach in CompatLab today; fix first.
- **P1** — meaningful feature gap in a page that already exists; next.
- **P2** — polish, secondary rows, or static/informational parity.

**Excluded from this audit (per ticket, in progress on `7d1eaec5`):** music player, mod add/drop/remove controls. Rows that touch those are omitted and listed only in §6.

---

## 1. Summary

| Area | Gaps | (a) | (b) | (c) | P0 | P1 | P2 |
|---|---|---|---|---|---|---|---|
| Global chrome & mechanics | 20 | 13 | 5 | 2 | 0 | 5 | 15 |
| `play` (Home) | 11 | 7 | 2 | 2 | 0 | 2 | 9 |
| `graphics` | 13 | 11 | 0 | 2 | 0 | 5 | 8 |
| `display` | 6 | 6 | 0 | 0 | 0 | 4 | 2 |
| `nvidia` | 10 | 6 | 1 | 3 | 0 | 3 | 7 |
| `performance` | 8 | 5 | 0 | 3 | 0 | 3 | 5 |
| `boost` | 9 | 8 | 1 | 0 | 0 | 6 | 3 |
| `mods` | 8 | 2 | 4 | 2 | 0 | 1 | 7 |
| `bench` | 5 | 0 | 0 | 5 | 0 | 0 | 5 |
| `pc` | 6 | 6 | 0 | 0 | 0 | 0 | 6 |
| `saves` | 8 | 7 | 1 | 0 | 0 | 6 | 2 |
| `achievements` | 10 | 9 | 0 | 1 | 0 | 1 | 9 |
| `storage` | 9 | 8 | 1 | 0 | 0 | 3 | 6 |
| `versions` | 7 | 0 | 7 | 0 | 0 | 0 | 7 |
| `diag` | 9 | 2 | 0 | 7 | 0 | 2 | 7 |
| `news` | 4 | 0 | 4 | 0 | 0 | 0 | 4 |
| `settings` | 15 | 11 | 2 | 2 | 0 | 2 | 13 |
| `controls` | 8 | 6 | 2 | 0 | 0 | 4 | 4 |
| `overlay` | 8 | 8 | 0 | 0 | 0 | 5 | 3 |
| `options` | 10 | 9 | 0 | 1 | 2 | 4 | 4 |
| `presets` | 8 | 7 | 1 | 0 | 0 | 3 | 5 |
| `community` | 4 | 2 | 2 | 0 | 0 | 0 | 4 |
| **Total** | **196** | **133** | **33** | **30** | **2** | **59** | **135** |

**Headline:** 196 gaps across 22 areas (global chrome + 21 pages). 133 are implementable locally now (2 P0, 57 P1, 74 P2); 33 are Suspect-only (not applicable to a single-engine offline launcher, all P2); 30 are blocked by engine/backend data the bundled engine 3.1.0 fork does not expose (2 P1, 28 P2). The P0 is the Options page hole (only ~10 of the engine's option rows exposed, no search/filter). All P0/P1 local work is listed in §4.

---

## 2. Global chrome and cross-page mechanics (spec §2)

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| GL-1 | Title bar has no brand-mark button returning to Home | §2.1 `.vs-mark` → `go('play')` | `ShellView.cs:570-…` `DrawTopBar`: page title + subtitle + min/max/close only; no logo button | (a) | P2 |
| GL-2 | Title bar has no version button linking to Versions | §2.1 `#tb-version` → `go('versions')` | Version shown only in sidebar footer card (`ShellView.cs:565-567`) and Settings About (`PagesData.cs:594`); not clickable | (a) | P2 |
| GL-3 | No support/donate button in title bar | §2.1 `#btn-kofi` → `open_link` | Absent | (b) | P2 |
| GL-4 | Sidebar has no status dots (busy on Play, update on Versions/More, unseen news on News) | §2.2 rail dots | Sidebar is static 7-group list; no per-page badge/state. Busy state only visible inside Home/Performance | (a) | P1 |
| GL-5 | No "More sections" flyout / Library+Tools grouping chrome | §2.2 `.vs-menu` | CompatLab puts Library and Diagnostics groups permanently in the sidebar (flat 7 groups). Structurally different, not a missing feature | (b) | P2 |
| GL-6 | No social channel buttons (X, TikTok, Fluxer) in nav footer | §2.2 `#btn-x/#btn-tiktok/#btn-fluxer` | Absent; Community page has its own offline channel buttons (`PagesLibrary.cs:842-…`) | (b) | P2 |
| GL-7 | Notification system is a single transient line only; no queued/typed toasts, no error auto-toast routing | §2.4 `#toasts` (info 3.2 s, bad 9 s) | `MainForm.cs:197` `Notify(msg, 3.5s)` draws one line in status bar area; errors open a modal `MessageBox.Show` (`MainForm.cs:190-193`) | (a) | P1 |
| GL-8 | No styled confirm/input modal (Escape cancels, Enter accepts, focus restore) | §2.4 `#modal` `dialog()`/`ask()` | Only `MessageBox` for errors; no confirmation or text-prompt helper exists (`MainForm.cs:190` only) | (a) | P1 |
| GL-9 | No drag-and-drop surface (DLSS model file drop, mod drop) | §2.4 `tauri://drag-enter/leave` | None; `ShellView` has no drag handlers | (c) | P2 |
| GL-10 | No staged engine-event feedback (preparing/running/compiling with percent/stage/ETA) | §2.4/§2.8 engine events | Launch shows a text status only (`StatusText`, "Launching…"/"Engine pid…"), no progress bar, no stage/ETA; engine fork does not emit prepare events | (c) | P2 |
| GL-11 | No launcher boot splash or one-time intro overlay; no reduced-motion handling | §2.1 `/§2.5 intro, reduced_motion` | Window appears immediately; page fade is always on (`_animTimer`, ShellView) with no reduced-motion opt-out | (a) | P2 |
| GL-12 | No external-game detection polling (game started outside launcher) | §2.4 game polling 3 s | `MainForm.cs:30-31` watches only `_process` spawned by `LaunchAsync`/`StartBenchmark`; nothing scans for an externally started `game_scarlett_master.exe` | (a) | P1 |
| GL-13 | Launch flow has no one-shot "clean" (play once without mods) and no safe-mode start | §2.8 `doPlay(false,false,true)` / `play {safe:true,clean:true}` | Launch always applies `Settings.ModsEnabled`; no one-shot clean launch (`MainForm.cs:470-486`). Clean is implementable locally; safe-mode minimal-options flow is Suspect-backend-specific (c) | (a) | P1 |
| GL-14 | No startup `--play` quick-start reason surface (why not started, prepare-first state) | §2.4/§2.7 `--play` + `quick_reason` | CLI has `--play` (`Cli.cs:64`) but it writes config/seeds cache/launches and waits synchronously; no UI start path for `--play` from a running launcher or reason display | (a) | P2 |
| GL-15 | No update check on start / silent manifest fetch / update notice | §2.4 update check, §2.8 update hub | Absent by design (no update backend) | (b) | P2 |
| GL-16 | Config model is launcher-local JSON only; no forward-compatible unknown-key preservation or migration round | §2.6 Config schema | `LauncherSettings.Load/Save` (`LauncherSettings.cs`) serialises fixed properties; no round counter, no `selected/channel/picture/engine/vram.*` config keys, no unknown-key map | (b) | P2 |
| GL-17 | No `--play`/Steam quick-launch path from a shortcut that skips the UI | §2.7 `--play` CLI | CLI `--play` launches and waits but still shares the console path; no "start minimised / skip UI" semantics | (a) | P2 |
| GL-18 | No in-app "Play once without mods" or "last bad start → safe mode" guard | §3.1 last-bad / safe mode | Absent; clean launch is local (a), safe-mode option set is engine-side (c) | (a) | P2 |
| GL-19 | No keyboard Escape to close editors/menus, no hotkey help overlay | §2.2 Escape closes flyout/modal | TOML editor is a real `TextBox` (`TomlEditor.cs`), Escape not wired; shortcuts only shown as static text on Settings | (a) | P2 |
| GL-20 | Running-engine edit lock: Suspect disables option editing while the engine runs; CompatLab allows editing `custom.toml` while running | §4 standard row behaviour `S.view.running` | `EditSetting` (`MainForm.cs`) has no running guard; edits made during a session only apply next launch (no callout saying so) | (a) | P2 |

---

## 3. Page-by-page gaps (spec §3, Suspect page order)

### 3.1 `play` (Home) — `PagesCore.cs:11-255`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| PL-1 | No engine selector (`Classic` / `Native`) | §3.1 `vs-engines`, `set_engine` | Single engine; absent | (b) | P2 |
| PL-2 | No "Play without mods" (clean) button | §3.1 Play once (clean) | Home has PLAY, STOP GAME, Benchmark only (`PagesCore.cs:40-46`) | (a) | P1 |
| PL-3 | No Safe mode button after a failed start | §3.1 Safe mode / `boot.last_bad` | Absent; only `LastExitCode` stored in settings, never surfaced as safe-start offer | (c) | P2 |
| PL-4 | No warnings stack (home notices, update notice, import offer, keys offer, Native notice, prepare notice, quick failure) | §3.1 `.vs-warnings`, `homeNotices` | None; Home shows a single status line. Local notices (missing game dir, missing engine, failed last exit) are implementable; update/import/Native ones are (b)/(c) | (a) | P2 |
| PL-5 | No collapsible info sheet with checks list and hardware facts | §3.1 `#vs-info`, `get_checks` | Home has static status line + separate profile/hardware cards; no checks list, no expand/collapse | (a) | P2 |
| PL-6 | Status pill not a toggle and has no LED state machine | §3.1 `#vs-status` | Status line is plain text; PLAY button drives state (`PagesCore.cs:50-51`) | (a) | P2 |
| PL-7 | No last-session 4-stat panel (Real FPS, 1% low, p95 ms, VRAM peak) with link to Diagnostics | §3.1 `lastPanel` | Live session panel shows avg/1% low/frame ms/spark only while running (`PagesCore.cs:60-100`); settings persist only LastAvgFps/LastLow1PctFps/LastRunSeconds (no p95, no VRAM, no diagnostics link) | (a) | P1 |
| PL-8 | Hardware card has no "See this PC" link and no budget/tier bar | §3.1 `pcPanel` | Home hardware card (`PagesCore.cs:185-…)` shows summary + Refresh hardware; no link to PC page; tier shown only as TARGET MATCH/OTHER | (a) | P2 |
| PL-9 | No GPU-name / latest-FPS small facts row beside title | §3.1 `.vs-gpu`, latest FPS | GPU shown only in hardware card; latest FPS only in live panel | (a) | P2 |
| PL-10 | No home-place line / data-folder change prompt | §3.1 `homePlace`, `home_choose` | Store root fixed at `%LOCALAPPDATA%\SuspicionVI`; data folder shown read-only on Storage | (b) | P2 |
| PL-11 | No preparing progress bar / CANCEL prepare | §3.1 preparing progress, `cancel_prepare` | `Busy` disables PLAY; STOP GAME stops the launched process; no prepare stage/progress | (c) | P2 |

### 3.2 `graphics` — `PagesCore.cs:257-383`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| GX-1 | No "Suggested for \<tier\>" panel with diff + Apply | §3.2 `suggestedPanel()` | Absent; page has only static "Why these settings" card (`PagesCore.cs:351`) | (a) | P1 |
| GX-2 | No picture-mode card grid (`custom`, `series-s-upscaled`, `series-s`, `1080p-to-1440p`, `1080p-upscaled`, `native-1440p`, `series-x`, `ps5-pro`) writing `suspect.picture_mode` | §3.2 `picturePanel()` | Absent; baseline is fixed Fidelity 30 with Series X console | (a) | P1 |
| GX-3 | No FSR provider seg (`Official` vs `FSR 4 INT8 · Experimental`, `config.fsr4xyz_enabled`) | §3.2 `fsrProviderPanel()` | Upscaler seg includes `fsr` choice (`PagesCore.cs:273`) but no provider/config toggle | (c) | P2 |
| GX-4 | No OptiScaler install/change/remove panel | §3.2 `optiScalerPanel()` | Absent | (c) | P2 |
| GX-5 | Missing picture-section rows: `meta.console`, `suspect.ultrawide`, `graphics.scaling_mode` (on Display), `graphics.taa`, `display.exposure` (EV on Display), `display.gamma` | §3.2 `optionPanels('graphics')` picture | Graphics shows only Upscaler, Upscaling quality, DLSS preset, RR, Latency mode, RT quality + toggles below; console/ultrawide/taa/gamma not exposed anywhere (`PagesCore.cs:257-383`) | (a) | P1 |
| GX-6 | Missing detail rows: `graphics.view_distance`, `graphics.lod_scale`, `graphics.water_quality`, `graphics.reflection_quality`, `graphics.volumetrics_quality`, `suspect.anisotropy` | §3.2 detail | `texture_detail`, `texture_bias`, `aniso_16` live on Display/NVIDIA/Boost; the six above are absent from every page | (a) | P1 |
| GX-7 | Missing shadow rows: `graphics.directional_shadow_quality`, `graphics.local_shadow_quality`, `graphics.soft_shadows` | §3.2 shadows | Local shadow and clear-coat/local toggles partially present (`sun_shadow_quality`/`local_shadow_quality` referenced in summary); directional + soft shadows absent; page has no shadows card | (a) | P2 |
| GX-8 | Missing RT rows: `suspect.ray_tracing`, `suspect.host_ray_tracing`, `graphics.rt_ultra` (RT quality row maps), `graphics.rt_gi_ultra` (present) | §3.2 rt | RT quality seg exists; `suspect.ray_tracing` / `host_ray_tracing` toggles absent | (a) | P2 |
| GX-9 | Missing effects rows: `graphics.motion_blur` (on Performance/Boost), `graphics.depth_of_field` (Display), `suspect.dark_edges`, `graphics.heatwave` | §3.2 effects | `vignette`, `aim_vignette`, DOF/motion blur exist on other pages; `dark_edges`, `heatwave` absent everywhere | (a) | P2 |
| GX-10 | Fixes rows split across pages; `water_disturber_order` only on Options | §3.2 fixes | weather_fix/rain_fix on Graphics; water_disturber_order on Options (`PagesSettingsExtra.cs:318`) — present but not grouped | (a) | P2 |
| GX-11 | No Show-raw-fields toggle / `raw_block.*` rows on Graphics | §3.2 `raw` section | Raw switches duplicated on Options only; no raw visibility toggle | (a) | P2 |
| GX-12 | Page Reset resets the entire custom profile to the preset, not only this page's options | §3.2 `settings_reset {ids: page ids, every:false}` | `gfx:reset` calls `ResetCustom()` (`PagesCore.cs:379`) which drops all custom edits | (a) | P1 |
| GX-13 | No per-row default/override/in-game notes or feasibility labels | §3.2 per-option row hint | Row hints are static descriptions; no "as in game"/"default"/"override" tags | (a) | P2 |

### 3.3 `display` — `PagesVisual.cs:26-179`

_CompatLab additions on this page (not Suspect gaps, keep): exposure EV, startup movies, ui_half, DOF, vignettes, scaling mode, texture detail/bias, sharpening/sharpen mode._

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| DS-1 | No monitor selector (`display.monitor` with `\\.\DISPLAYn (WxH)`) | §3.3 `screen` | Resolution seg includes `match_monitor` plus fixed sizes (`PagesVisual.cs:42-44`), but no detected-monitor list select; Active output card only shows first display (`PagesVisual.cs:140-143`) | (a) | P1 |
| DS-2 | Missing `display.background_fps` (background frame limit) | §3.3 `limits` | Absent from all pages | (a) | P1 |
| DS-3 | Missing `display.sync_interval` | §3.3 `limits` | Absent from all pages | (a) | P2 |
| DS-4 | Missing HDR sub-options (`suspect.hdr_with_windows`, `display.hdr_*` tone map/peak/auto lookup, `suspect.game_hdr_*`) | §3.3 `hdr` | Page has only `display.hdr` toggle and `display.hdr_tonemap` choice (`PagesVisual.cs:61,66`); peak/auto-lookup/game-HDR rows absent | (a) | P1 |
| DS-5 | No `<above monitor>` `pro_driver` note when resolution exceeds detected display | §3.3 | No validation note; resolution seg allows any fixed size | (a) | P2 |
| DS-6 | Page reset scope is whole-profile only | §3.3 page reset | No per-page reset on Display; only global `ResetCustom` via other pages | (a) | P1 |

### 3.4 `nvidia` — `PagesVisual.cs:181-327`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| NV-1 | No "What this gives" table (effective state per pipeline feature: upscaler, FG, RR, DLSS NR) | §3.4 `givesPanel()` | Static "Driver & device" and "The 8 GB path" cards (`PagesVisual.cs:289-327`); no per-feature state/description table | (a) | P1 |
| NV-2 | No GPU capability grid (DLSS/FG tiers/RT/neural/nvngx files ok-warn-no) | §3.4 `capsPanel()` | Absent; PC page capability checklist covers OS/CPU/RAM/GPU basics only (`PagesLibrary.cs:152`) | (a) | P1 |
| NV-3 | No NVIDIA model/DLL files panel (present/total, missing list, add zip/folder, get-link, help) | §3.4 `filesPanel()`, `nvidia_files_add` | Absent; engine handles its own DLLs, launcher never inspects them | (c) | P2 |
| NV-4 | No DLSS 5 / Neural model "Find the model" search/placement panel | §3.4 `nvidia_model_find` | Absent | (c) | P2 |
| NV-5 | No MFG Unlocker row under frame generation | §3.4 `unlockerRow(mfg_state)` | FG backend/multiplier segs only (`PagesVisual.cs:235-241`); no unlocker install/remove/status | (c) | P2 |
| NV-6 | Missing latency/neural rows: `suspect.frame_warp_reach`, `suspect.neural_rendering_*` | §3.4 `latency`, `neural` | `frame_warp_with_fg` and `dlss_nr`/`rr_raw` toggles exist (`PagesVisual.cs:244,277,281`); `frame_warp_reach` and `neural_rendering_*` absent | (a) | P2 |
| NV-7 | Driver shader-heap profile panel not on NVIDIA page | §3.4 `driverPanel()` | Exists on Diagnostics only (`PagesData.cs:353-359`); Driver card on NVIDIA shows read-only "Shader heap profile" row (`PagesVisual.cs:301`) without Apply | (a) | P2 |
| NV-8 | No XeSS panel showing where the engine expects XeSS files with Open folder | §3.4 `xessPanel()` | Upscaler seg has `xess`; no XeSS folder/info panel. Path in Suspect is `<home>\versions\<chosen>\xess` — no versions tree in CompatLab | (b) | P2 |
| NV-9 | Page reset scope is whole-profile only | §3.4 page reset | No per-page reset on NVIDIA | (a) | P1 |
| NV-10 | No FG tier hint / blocked-reason / "cap is not real" notes beyond one card | §3.4 per-row hints | One dynamic header ("ENABLED - CAP IS NOT REAL", `PagesVisual.cs:231`); no per-row tier/blocked notes | (a) | P2 |

### 3.5 `performance` — `PagesCore.cs:386-520`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| PF-1 | Missing world rows: `suspect.fps_mode`, `suspect.draw_scale`, `suspect.crowd_density`, `suspect.traffic_density` | §3.5 `world` | Absent from every page; Performance has frame pacing + benchmark only | (a) | P1 |
| PF-2 | Missing memory rows: `suspect.texture_thinning`, `suspect.vram_zones`, `graphics.card_budget`, `suspect.kept_textures_mb`, `suspect.inflate_cache_mb`, `graphics.low_memory`, `graphics.nvapi_cvv` | §3.5 `memory` | Only `graphics.vram_limit` and `graphics.stream_budget` (NVIDIA/Boost) exist; the other seven absent everywhere | (a) | P1 |
| PF-3 | Missing shader row: `graphics.prewarm_tier` | §3.5 `shaders` | Absent | (a) | P2 |
| PF-4 | No performance-profiles panel (`engine::PROFILES` select writing `config.experiments`) | §3.5 `profilePanel()` | Absent; engine view does not return a profile list | (c) | P2 |
| PF-5 | No VRAM profile seg (`auto`/`engine`/`custom`) with guard switch and five numeric budget rows | §3.5 `vramPanel()` (`config.vram.*`) | Uses flat TOML keys `vram_limit`/`stream_budget` instead (`PagesCore.cs:416-419`); no profile presets, guard, target %, kept mips, inflate cache | (a) | P1 |
| PF-6 | No experiments panel (`boot.experiments` switches/choices → `config.experiments`) | §3.5 Experiments panel | Absent | (c) | P2 |
| PF-7 | Benchmark duration only 30/60/120 s; no rounds/route/A-B | §3.5 / §3.8 | `RowSegmented` 30/60/120 + one capture (`PagesCore.cs:486-501`); no form fields | (c) | P2 |
| PF-8 | Page has no reset or TOML shortcut | §3.5 (page-level reset exists in Suspect) | Frame pacing/motion blur edits apply to `custom.toml`; reset only via Home/Graphics | (a) | P2 |

### 3.6 `boost` — `PagesVisual.cs:329-493`

_CompatLab addition (not a Suspect gap, keep): "Low-latency tuning" is a static nav button to Performance (PagesVisual.cs:402).

_CompatLab note: Boost page is read-only toggles + static cards, so the dynamic Boost features below are all absent._


| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| BO-1 | No live RAM gauge (free/total, marked sum) | §3.6 RAM gauge, `boost_look` | Static "Frame-time pulse" and "30 fps checklist" only (`PagesVisual.cs:417-…`); RAM appears only as text on hardware cards | (a) | P1 |
| BO-2 | No live VRAM gauge | §3.6 VRAM gauge | Absent; VRAM shown as read-only number on NVIDIA/hardware cards | (a) | P1 |
| BO-3 | No reclaimable/processes/marked summary stats | §3.6 Summary figures | Absent | (a) | P1 |
| BO-4 | No process list with per-process checkbox, memory size, closable/protected state | §3.6 short/processes list | Page is purely static TOML switches; no process enumeration anywhere | (a) | P1 |
| BO-5 | No protected/kept list | §3.6 Protected/kept list | Absent | (a) | P1 |
| BO-6 | No "Close selected" (Boost) button / `boost_free` flow | §3.6 primary button | Absent; no feature in CompatLab closes other processes | (a) | P1 |
| BO-7 | No 3 s poll while page visible / 3 s idle refresh / error-or-empty state | §3.6 `boost_look {set}` poll | Page redraws only on timer/animation invalidation; no sampling | (a) | P2 |
| BO-8 | No post-close result toast (reclaimed RAM/VRAM, late/enough/nothing) | §3.6 Post-close toast | Absent (depends on BO-6) | (a) | P2 |
| BO-9 | No Boost settings object (mode/thresholds) persisted | §3.6 `boost_look {set}` | Absent | (b) | P2 |

### 3.7 `mods` — `PagesData.cs:9-164` (add/drop/remove excluded)

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| MD-1 | No one-shot "Start without mods" (`clean_do`) | §3.7 `cleanPanel` | Page has only persistent Mods-enabled toggle (`PagesData.cs:22`); no one-shot clean launch | (a) | P1 |
| MD-2 | No collapsible mod guide | §3.7 `mo_guide` | Static "What the launcher passes" and "Mod scope & limits" cards (`PagesData.cs:88-110`); not collapsible/step guide | (a) | P2 |
| MD-3 | No mods-from-other-engine-version bring row | §3.7 `elsewhere` / `mods_bring` | Absent; single engine | (b) | P2 |
| MD-4 | No "mods also in the other engine" info row | §3.7 `also` | Absent; single engine | (b) | P2 |
| MD-5 | No MFG Unlocker status row | §3.7 `unlocker` | Absent | (c) | P2 |
| MD-6 | No old-menu panel for a previous launcher's menu injection | §3.7 `oldMenuPanel` / `old_menu` | Absent; Suspect 1.x artifact | (b) | P2 |
| MD-7 | No Native-keys panel | §3.7 `nativeKeysPanel` | Absent; Native engine not present | (b) | P2 |
| MD-8 | No mod result/enable state hints (last run loaded/failed/off) on inventory rows | §3.7 Mod list row hints | Inventory is a count + read-only list (`PagesData.cs:49-81`); no last-run status | (c) | P2 |

### 3.8 `bench` — `PagesVisual.cs:495-…`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| BN-1 | No VIrage panel (engine/console/kind/size/level form, run status, results, export, remove, history) | §3.8 `virageParts`, `virage_start/status/report/export/remove/list` | Absent; no PortWatch harness in this engine | (c) | P2 |
| BN-2 | No bench plan builder (option/profile A/B, engine A/B, order ABBA/ABAB, cache warm/cold, rounds, skip, length, route, name) | §3.8 bench plan builder | Only duration 30/60/120 + run/stop (`PagesVisual.cs:508-522`) | (c) | P2 |
| BN-3 | No save-plan / run-plan / list-plans / remove-plan | §3.8 `bench_save/bench_run/bench_remove/bench_list` | Saved captures are `.frames.txt` files only (`PagesVisual.cs:584-622`) | (c) | P2 |
| BN-4 | No last-result panel per plan or report facts | §3.8 | "Reading the numbers" card shows basic frame-file parse (`PagesVisual.cs:541`); no plan result history | (c) | P2 |
| BN-5 | No form fixture name field | §3.8 | Absent | (c) | P2 |

### 3.9 `pc` — `PagesLibrary.cs:94-197`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| PC-1 | No Windows-settings notices panel (list with level dots, optional Open Windows page) | §3.9 Notices panel, `pc_notices`, `open_windows_page` | PC page shows hardware card, capability checklist, tuning hints, Open Presets/Open Diagnostics (`PagesLibrary.cs:94-197`); no notices | (a) | P2 |
| PC-2 | No pagefile panel (state ok/low, drive/commit MB/wanted, full-volume warning, Fix/Open) | §3.9 Pagefile panel, `pagefile_state`, `pagefile_fix` | Absent; hardware report includes RAM only (`HardwareProbe.cs:8-21`) | (a) | P2 |
| PC-3 | No large-pages panel (state, Allow button running elevation flow) | §3.9 Large pages panel, `large_pages_state`, `large_pages_allow` | Absent; launcher already has UAC elevation flow for the shader heap (`ShaderHeap`/DIAG) that could be reused | (a) | P2 |
| PC-4 | No driver shader-heap profile panel on PC | §3.9 Driver profile panel, `driver_profile` | Lives on Diagnostics only (`PagesData.cs:353-359`) | (a) | P2 |
| PC-5 | No empty state when hardware query fails | §3.9 Empty state | Hardware card shows "NO DATA"/"OTHER HARDWARE"; checklist falls back gracefully — partial only | (a) | P2 |
| PC-6 | No hybrid-GPU / Windows-setting notes on summary | §3.9 PC summary hybrid note | `HardwareReport` has no hybrid field (`HardwareProbe.cs:8-21`) | (a) | P2 |

### 3.10 `saves` — `PagesLibrary.cs:199-356`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| SV-1 | No "Start over" (delete all current slots) | §3.10 Current saves panel, `saves_do {what:'start_over'}` | Saves page lists slots and backups (`PagesLibrary.cs:199-356`) with Open buttons only; read-only view ("How saves work here — READ-ONLY VIEW", `PagesLibrary.cs:337`) | (a) | P1 |
| SV-2 | No per-slot Delete | §3.10 slot row Delete | Slots shown with read-only rows; no delete action | (a) | P1 |
| SV-3 | No "Keep copy" with name prompt | §3.10 `saves_do {what:'keep', id:name}` | Backups card lists existing backups only; no create/copy action | (a) | P1 |
| SV-4 | No Restore / Use copy (with confirm) | §3.10 `saves_do {what:'restore'}` | Backups rows only have "Open" (`PagesLibrary.cs:325`) | (a) | P1 |
| SV-5 | No Delete copy | §3.10 `saves_do {what:'delete_copy'}` | Absent | (a) | P1 |
| SV-6 | No Import ZIP / Import folder | §3.10 `saves_do {what:'import'}` | Absent | (a) | P1 |
| SV-7 | No "Bring saves from other engine" row | §3.10 `other`, `saves_do {what:'bring'}` | Absent; single engine | (b) | P2 |
| SV-8 | No copy-failure line / save metadata beyond count+size (slot modified date shown? rows show name/count/bytes/when in memory only) | §3.10 copy failure line | Backups list shows name/count; failure paths have no surface because no write actions exist | (a) | P2 |

### 3.11 `achievements` — `PagesLibrary.cs:358-519`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| AC-1 | No unlocked/total + Gamerscore summary with progress bar | §3.11 Summary, `achievements_list` | Completion card shows average % and unlocked counts (`PagesLibrary.cs:422-…`); no gamerscore total, no progress bar | (a) | P1 |
| AC-2 | No All / Unlocked / Remaining filter | §3.11 Filter seg | All-entry list only (`PagesLibrary.cs:472`); no filter state | (a) | P2 |
| AC-3 | No secret-achievement hiding (`hide_secrets`) | §3.11 Hidden check | Entries render title/description unconditionally from `achievements.json` | (a) | P2 |
| AC-4 | No tier / imported tags or per-entry progress count/max | §3.11 rows | Row shows `#id`, percent, unlocked state (`PagesLibrary.cs:367-…`); no tier/imported tags | (a) | P2 |
| AC-5 | No notifier / own-catalog notes paragraph | §3.11 Notifier / own catalog notes | Absent | (c) | P2 |
| AC-6 | No achievements option panel (`achievements.position`, `achievements.sound`, `achievements.volume`, `achievements.hide_secrets`) | §3.11 options | Absent from all pages | (a) | P2 |
| AC-7 | No Import (Find automatically / Choose file / Choose folder) | §3.11 Import, `achievements_import` | Absent | (a) | P2 |
| AC-8 | No Reset achievements | §3.11 Reset, `achievements_reset` | Absent | (a) | P2 |
| AC-9 | No broken-store callout | §3.11 Broken store `a.broken` | Missing-file state only shows "MISSING" header (`PagesLibrary.cs:508`) | (a) | P2 |
| AC-10 | No empty state distinct from read error | §3.11 Empty state | Shows "EMPTY"/"No progress entries." with no error detail | (a) | P2 |

### 3.12 `storage` — `PagesLibrary.cs:521-645`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| ST-1 | No per-part shader cache breakdown (engine pipeline caches, driver shaders, orphaned "left" part) | §3.12 Shader cache panel | One aggregate "Clear shader cache" action (`PagesLibrary.cs:605-610`); no per-part list/sizes | (a) | P1 |
| ST-2 | No Move cache to folder / Move beside engine / Reset to default | §3.12 `shader_cache_move` | Cache dir fixed at `%LOCALAPPDATA%\SuspicionVI\cache`; no move/reset controls | (a) | P2 |
| ST-3 | No total cache size + free disk note / Measuring… state / error line | §3.12 Cache measuring | Store card shows total bytes/files (`PagesLibrary.cs:555`); no free-disk, no measuring state | (a) | P2 |
| ST-4 | No VIrage folder row + purge | §3.12 VIrage folder, `storage_do {what:'purge_virage'}` | No VIrage in CompatLab; not applicable | (b) | P2 |
| ST-5 | No saves-folder row with size | §3.12 Saves folder row | Saves folder appears only as a quick-open button (`PagesLibrary.cs:634`); no size | (a) | P2 |
| ST-6 | No settings-file row with size | §3.12 Settings file row | `config\suspect.toml` not listed; only store total | (a) | P2 |
| ST-7 | No Backups panel (path row, Move/backups_dir override, Open folder, Backup now, Restore from ZIP) | §3.12 Backups panel, `storage_do {what:'backup'}` / `{what:'restore'}`, `config.backups_dir` | Absent | (a) | P1 |
| ST-8 | No driver-cache row + Clear (`purge_driver`) | §3.12 Driver cache | Absent; "Clear shader cache" only empties CompatLab `cache\` | (a) | P1 |
| ST-9 | No result toast "freed \<bytes\>" | §3.12 Toast results | `ClearShaderCache` reports via status text/Notify only after action; no per-operation freed-bytes toast | (a) | P2 |

### 3.13 `versions` — `PagesLibrary.cs:647-778`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| VR-1 | No update hub (repo, channel seg stable/experimental, Check now, error/checking line) | §3.13 update hub, `checkUpdates`, `config.channel` | Page shows components, presets in build, runtime DLL folders, version notes (`PagesLibrary.cs:647-778`); no update surface | (b) | P2 |
| VR-2 | No Launcher update card (current/latest/size/Install-Update-Restart) | §3.13 Launcher card, `launcher_update` | Absent | (b) | P2 |
| VR-3 | No Engine update/install card or download progress (bytes/rate/ETA) | §3.13 Engine card, `engine_install/engine_update/download` | Absent | (b) | P2 |
| VR-4 | No Local engine add (archive/folder picker) | §3.13 `engine_add_local` | Engine path fixed beside launcher or `--engine`/`SUSPICION_ENGINE` override (`EngineLauncher.cs:94-99`); no UI picker | (b) | P2 |
| VR-5 | No installed engine versions list (Use/Remove, tags sorted) | §3.13 Installed versions list | Only one engine component row | (b) | P2 |
| VR-6 | No Native version section / older-engine note | §3.13 Native section | Native engine not present | (b) | P2 |
| VR-7 | Update notice close-tag persistence (`update_closed`) | §2.8 | Absent | (b) | P2 |

### 3.14 `diag` (Diagnostics) — `PagesData.cs:308-416`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| DG-1 | No session history table (When, Engine, Real FPS, 1% low, Minutes, end state) | §3.14 Sessions table, `session_list` | Hardware report, heap profile, launch plan, engine log tail only (`PagesData.cs:308-416`); no session list | (c) | P1 |
| DG-2 | No session compare (pick 2, metric table, settings diff) | §3.14 Compare, `session_compare` | Absent | (c) | P2 |
| DG-3 | No Forget selected sessions | §3.14 `session_forget` | Absent | (c) | P2 |
| DG-4 | No session detail panel (headline stats, VRAM meter, advice list, facts list, curve chart, report text, Copy report, Save report ZIP / with dump) | §3.14 Session detail, `session_curve`, `report_text`, `report_make` | No structured session data generated by engine fork or launcher | (c) | P1 |
| DG-5 | No `measure` switch (per-frame timing capture config) | §3.14 Measure | Absent; benchmark always uses its own frame-file capture | (c) | P2 |
| DG-6 | No `dred` switch (force DRED every start) | §3.14 Dred | Absent | (c) | P2 |
| DG-7 | No "Stable — Go back" restore row | §3.14 Stable, `stable_restore` | Absent; Suspect Classic stable-config flow | (c) | P2 |
| DG-8 | No "Read problems" log scan (parsed problems list from log) | §3.14 Log, `log_problems` | Engine log panel shows last lines only ("Load latest log", "Open logs folder", `PagesData.cs:382-412`); no problem extraction | (a) | P2 |
| DG-9 | No empty state when no hardware/session data | §3.14 Empty state | Hardware/report cards show "NO DATA"/placeholders; log shows "No engine log loaded." — partial | (a) | P2 |

### 3.15 `news` — `PagesData.cs:418-488`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| NW-1 | No manifest/news entries (title, date, body per item) | §3.15 News entries | Three static release cards (baseline stats, known limits, etc., `PagesData.cs:418-488`); no dynamic news feed | (b) | P2 |
| NW-2 | No `news_seen` tracking / unseen-news nav dot | §3.15 on open sets `config.news_seen`, nav dot | Absent | (b) | P2 |
| NW-3 | No "What's here now" / "On this PC" static checklists with matching copy | §3.15 static panels | CompatLab's release/known-limits cards serve the same role; wording differs intentionally (own build) | (b) | P2 |
| NW-4 | No manifest empty-state fallback distinction | §3.15 Empty | Always static cards | (b) | P2 |

### 3.16 `settings` — `PagesData.cs:490-598`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| SE-1 | No language selector (Auto + 13 languages, RTL for Arabic) | §2.5/§3.16 Language `#launcher-language`, `config.lang` | English-only hard-coded strings | (a) | P2 |
| SE-2 | No "Minimise when game starts" switch (`close_to_game`) | §2.5 `config.close_to_game` | Launch leaves the window open (`MainForm.cs:470-…`); absent | (a) | P1 |
| SE-3 | No "Launcher intro" switch (`intro`) | §2.5 `config.intro` | No intro exists; absent | (a) | P2 |
| SE-4 | No "Reduced motion" switch (`reduced_motion`) | §2.5 `config.reduced_motion` | Page fade/hover animations always on (`ShellView` `_animTimer`); absent | (a) | P1 |
| SE-5 | No "Window quality" Auto/Full/Light chooser (`ui_quality`) | §2.5 `config.ui_quality` | Fixed dark theme, no quality tiers; absent | (a) | P2 |
| SE-6 | No "Desktop shortcut" create/remove row with detection state | §2.5 shortcut, `shortcut_look/make/remove` | Absent | (a) | P2 |
| SE-7 | No "Steam launch option" row with Copy (`--play`) | §2.5 Steam row | CLI has `--play` (`Cli.cs:64`); no Settings row or clipboard copy | (a) | P2 |
| SE-8 | No "Import from other launchers" panel (scan Tequila/VODKA/etc., preview, apply, `import_seen`) | §3.16 Import panel, `import_find/import_look/import_use` | Absent | (a) | P2 |
| SE-9 | No add-ons panel list showing detected/undetected folders + licence note | §3.16 Add-ons section, `addons.*` | Only the two add-on toggles on Options (`PagesSettingsExtra.cs:301-307`); no detection info | (a) | P2 |
| SE-10 | No Folders panel (Home, Logs, Reports, Screenshots + Open folder) | §2.5 Folders panel, `open_folder {which}` | Settings lists only Store path + Open store folder (`PagesData.cs:554,583`); Storage has quick-open buttons | (a) | P2 |
| SE-11 | No "Rename launcher" button | §2.5 `launcher_rename` | Suspect-specific exe rename; not applicable | (b) | P2 |
| SE-12 | No "Check for updates on start" switch | §2.5 `config.check_updates` | Absent; no updater | (b) | P2 |
| SE-13 | No sound output device option (`suspect.audio_output`) / option-news callouts on Settings | §3.16 Sound section, optionNews | Absent; both depend on engine view payload | (c) | P2 |
| SE-14 | No "Skip intro movies" switch on Settings | §2.5 `skip_intro` | Equivalent `startup movies` control lives on Display (`PagesVisual.cs:79-…`); global toggle absent | (a) | P2 |
| SE-15 | No option-news callouts (`S.view.news`) | §3.16 Option news | Absent | (c) | P2 |

### 3.17 `controls` — `PagesSettingsExtra.cs:17-130`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| CT-1 | Missing camera rows: `controls.first_person_fov`, `controls.pad_first_person` | §3.17 `camera` | Only `controls.first_person` toggle (`PagesSettingsExtra.cs:78`); FOV and pad-first-person absent | (a) | P1 |
| CT-2 | Missing sticks rows: `suspect.left_stick_*`, `suspect.right_stick_*` | §3.17 `sticks` | No sticks section or rows | (a) | P1 |
| CT-3 | Missing pad rows: `suspect.pad_*` | §3.17 `pad` | Only `ds_haptics` and `ds_triggers` toggles (`PagesSettingsExtra.cs:82-86`); no pad section | (a) | P1 |
| CT-4 | Key bindings panel is read-only ("edit in the TOML editor"); no inline binding editor, no Default keys reset, no Undo key changes | §3.17 `keysPanel()` | Lists `[controls.bindings]` actions as text (`PagesSettingsExtra.cs:94-125`) with TOML/Reset buttons | (a) | P1 |
| CT-5 | No "Bring old keys" (1.x layout) button | §3.17 Old keys row, `old_keys_bring` | Absent; Suspect 1.x legacy | (b) | P2 |
| CT-6 | No Native `suspect.native_*` rows on keyboard section | §3.17 `keyboard` | Absent; Native engine not present | (b) | P2 |
| CT-7 | Missing keyboard-section rows beyond preset/prompts: `controls.mode`-related split, `native_controls` auto/keys/pad from Home | §3.17 `keyboard` | Has `controls.preset`, `prompts`, `sensitivity`, `kbm_enabled`, `mixed_input`, `keyboard_driving`; no Auto/Keys/Gamepad mode selector | (a) | P2 |
| CT-8 | Page reset scope is whole-profile only | §3.17 | Reset button calls global `ResetCustom` | (a) | P2 |

### 3.18 `overlay` — `PagesSettingsExtra.cs:132-285`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| OV-1 | F9 monitor mode is a reduced pair (perf_overlay) instead of `off/compact/advanced/developer` (`suspect.monitor`) | §3.18 F9 monitor mode | `perf_overlay` choice + `style`/`corner` controls (`PagesSettingsExtra.cs:144-…`); no full four-mode scale and no `suspect.monitor` key row | (a) | P1 |
| OV-2 | No monitor background opacity choice (50–100%) | §3.18 `suspect.monitor_opacity` | Absent | (a) | P1 |
| OV-3 | No monitor size choice (75–200%) | §3.18 `suspect.monitor_scale` | Absent | (a) | P1 |
| OV-4 | No per-component show/hide switches (GPU/CPU/etc. `suspect.monitor_*`) | §3.18 Show GPU/CPU switches | Layout preview is drawn statically (`PagesSettingsExtra.cs:214-…`); no component toggles | (a) | P1 |
| OV-5 | No menu key (`suspect.menu_key`) and compare key (`suspect.compare_key`) choice rows | §3.18 Menu key, Compare key | Absent | (a) | P1 |
| OV-6 | No `ui.language` full choice list (only an A/B language picker on Overlay page) | §3.18 UI language | Overlay has a two-option language toggle (`PagesSettingsExtra.cs:186-…`); no full list | (a) | P2 |
| OV-7 | No `ui.pad_chord` option list beyond a boolean toggle ("Controller overlay shortcut") | §3.18 Pad chord | `ui.pad_chord` is a boolean toggle (`PagesSettingsExtra.cs:178`); no chord choices | (a) | P2 |
| OV-8 | No page-level reset | §3.18 page Reset | Reset via TOML/display buttons only | (a) | P2 |

### 3.19 `options` — `PagesSettingsExtra.cs:287-400`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| OP-1 | No full option registry list: page shows only 5 add-on/world switches + a fixed raw-block subset | §3.19 Section panels, "every engine option" | `DrawOptions` (`PagesSettingsExtra.cs:287-400`): addons + two raw-switch cards; hundreds of engine options unreachable unless typed into the TOML editor | (a) | P0 |
| OP-2 | No live search field (`#o-find`, accent/case/underscore-insensitive, AND terms) | §3.19 Search | Absent | (a) | P0 |
| OP-3 | No All / Changed-only filter and option count line | §3.19 Filter seg, Count | Absent | (a) | P1 |
| OP-4 | No Undo last change (label naming the change / preset / import) | §3.19 Undo | Absent; edits are immediate and unrecoverable except ResetCustom | (a) | P1 |
| OP-5 | No Reset all (confirm) | §3.19 Reset all, `settings_reset {every:true}` | `opt:reset` calls `ResetCustom()` (`PagesSettingsExtra.cs:396`) without confirmation | (a) | P1 |
| OP-6 | No Open file button (reveal `suspect.toml` in Explorer) | §3.19 Open file, `settings_file_show` | Only Open TOML editor; no reveal-active-config in Explorer | (a) | P2 |
| OP-7 | No Show raw fields toggle (raw rows hidden unless set) | §3.19 Show raw fields | Raw switches always visible on Options; no toggle and no automatic reveal of set raw keys | (a) | P2 |
| OP-8 | No variables panel (list env overrides with Remove; name/value add; `settings_variable`) | §3.19 Variables panel | No env-var editing; engine env is fixed by `EngineLauncher` (`SUSPECT_*`/`SUSPICION_*` derived from plan only) | (a) | P1 |
| OP-9 | No option-news callouts | §3.19 Option news | Absent | (c) | P2 |
| OP-10 | Raw switches duplicated across pages (vignette, aim_vignette, weather_fix, rain_fix on Graphics/Display/Options) | §3.19 single source | Same `EditSetting` keys appear on two pages (`PagesCore.cs:341-345`, `PagesVisual.cs:96-100`, `PagesSettingsExtra.cs:310-318`); harmless sync but a drift risk if labels/picks diverge | (a) | P2 |

### 3.20 `presets` — `PagesSettingsExtra.cs:402-520`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| PR-1 | Built-in list is only 2 presets (`fidelity30`, `fidelity30-nocap`); missing Suspect built-ins `ps5_pro`, `series_x`, `series_s`, `low_spec_8gb`, `high_end_pc`, `low-end`, `performance`, `best_picture` | §3.20 Built-in presets, `preset_apply`; §3 Appendix B | `PresetCatalog.All` = 2 entries (`PresetCatalog.cs:20-34`) | (a) | P1 |
| PR-2 | No user-saved presets (Save preset / Apply / Delete with confirm) | §3.20 Own presets, `preset_save/preset_forget/preset_apply` | Only the two built-ins + custom.toml overlay | (a) | P1 |
| PR-3 | No Import TOML / Export TOML (file pickers) | §3.20 `preset_import`, `preset_export` | Users can only paste into the TOML editor; no file import/export dialogs | (a) | P1 |
| PR-4 | No share code panel (make code to clipboard, paste code, look diff, Apply with confirm) | §3.20 Share code panel, `share_make/share_look` | Absent | (a) | P2 |
| PR-5 | No copies/snapshots panel (Make a copy, diff list, Restore, Delete) | §3.20 Copies, `snapshot_make/restore/remove`, `snapshots_list` | Absent; only Reset to preset | (a) | P2 |
| PR-6 | No "More built-in rows" (`meta.profile` / extra `sectionsOf('presets')`) | §3.20 More built-in rows | No `meta.profile` control or `suspect.picture_mode` control anywhere | (a) | P2 |
| PR-7 | No "Brought" panel (what came from earlier engines' settings) | §3.20 Brought panel, `S.view.brought` | Absent; Suspect migration artifact | (b) | P2 |
| PR-8 | Active-profile card is read-only values + TOML/Reset; effective-value list is partial | §3.20 (built-in compare) | `PagesSettingsExtra.cs:450-514` shows active profile values and effective graphics values; no per-option diff vs current | (a) | P2 |

### 3.21 `community` — `PagesLibrary.cs:780-…`

| # | Gap | Suspect ref | CompatLab today | Label | Pri |
|---|---|---|---|---|---|
| CM-1 | No "Copy report text" button | §3.21 Share report, `report_text {id:null}` | Page has project documents, credits, support channels, "What is not bundled" (`PagesLibrary.cs:780-…`); no report copy | (a) | P2 |
| CM-2 | No report preview `<pre>` block | §3.21 Report preview | Absent; Diagnostics has launch-plan copy only | (a) | P2 |
| CM-3 | No Fluxer "Join community" button | §3.21 Join community, `open_link {which:'fluxer'}` | Own channels listed (offline buttons, `PagesLibrary.cs:842-855`); Suspect community link not applicable | (b) | P2 |
| CM-4 | No Discord/Fluxer/X/TikTok links | §2.8 Community tools | CompatLab has its own channels only; not applicable by design | (b) | P2 |

---

## 4. Prioritized gap list (all (a) items, in fix order)

### P0 — do first

1. **Options page has no full option surface** (`OP-1`). Only ~5 toggles + a raw subset; every other engine option requires hand-editing TOML. Fix: embed the engine 3.1.0 option registry (group/section/key/type/choices/default/range) in the launcher, render rows on Options, write via existing `EditSetting(section,key,value)`. This is the single largest parity hole and unlocks most page rows below.
2. **Options search + filter + count** (`OP-2`, `OP-3`). Filter the registry live (accent/case/underscore-insensitive, AND terms); All / Changed-only seg; `<n> options` count. Pure UI in `PagesSettingsExtra.cs`.

### P1 — next

3. **Global dialogs + toast system** (`GL-7`, `GL-8`). Replace `MessageBox`-only error path with a drawn/scrim modal helper (`Confirm`, `Prompt`, `Info`) supporting Escape/Enter/focus return; upgrade `Notify` to queued typed toasts (info 3.2 s, error 9 s). Every destructive action below depends on this.
4. **Undo stack + scoped Reset** (`OP-4`, `OP-5`, `GX-12`, `DS-6`, `NV-9`, `CT-8`). Store last N changed keys (id, previous value, source preset) in `MainForm`; undo restores previous value or clears custom key; page Reset resets only that page's keys to the active preset; Reset all/EVERY asks confirm.
5. **Page option coverage via TOML keys** (`GX-5`–`GX-8`, `DS-2`, `DS-4`, `PF-1`, `PF-2`, `PF-5`, `CT-1`–`CT-3`, `OV-1`–`OV-5`, `SE-4`, `SE-2`). Once the registry is embedded (P0), add missing rows on their proper pages: Graphics picture/detail/shadows/rt/effects; Display background_fps/sync_interval/HDR sub-keys/monitor picker; Performance world/memory/shaders + VRAM profile; Controls camera/sticks/pad + inline bindings editor; Overlay monitor mode/opacity/scale/components/menu_key/compare_key/ui.language/pad_chord; Settings reduced motion + minimise-when-game-starts.
6. **Graphics picture modes + suggested panel** (`GX-1`, `GX-2`). Picture cards write `suspect.picture_mode` via `EditSetting`; suggested panel diffs current vs the Fidelity 30 baseline and offers Apply in one change batch.
7. **Presets: more built-ins, user presets, TOML import/export** (`PR-1`–`PR-3`). Ship the eight Suspect built-in TOMLs (or map to engine `meta.profile`/`suspect.picture_mode` where the fork honours them), store user presets as `%LOCALAPPDATA%\SuspicionVI\presets\<name>.toml`, wire file dialogs; keep the two current presets as defaults.
8. **NVIDIA gives/caps panels + driver profile shortcut** (`NV-1`, `NV-2`, `NV-7`). Compute "what this gives" from active TOML + hardware; add capability grid (DLSS/FG/RT/neural/NVNGX state) from `HardwareReport` + DLL presence; surface the existing shader-heap apply/check from Diagnostics on the NVIDIA driver card.
9. **Boost: process list + gauges + close selected** (`BO-1`–`BO-6`). Enumerate processes (`Process.GetProcesses`), classify closable/protected (session processes, system, the game, launcher, engine, steam), show RAM/VRAM gauges (`GlobalMemoryStatusEx` + existing GPU probe), confirm-close selected with `process.Kill()`, report freed MB in a toast. All local Win32, no backend.
10. **Saves: backup/restore/delete/import** (`SV-1`–`SV-6`). Local file ops on the saves dir: keep copy (zip/folder copy under backups dir with name prompt), restore (confirm, atomic swap), delete copy/slot, start over (confirm), import zip/folder. Reuse `ExtraTitleDir` in `PagesLibrary.cs`.
11. **Storage: per-part cache + backups + driver cache** (`ST-1`, `ST-7`, `ST-8`). List engine cache dirs separately with sizes, clear per part, move/reset cache dir via settings; backups dir with Backup now / Restore ZIP; driver shader cache clear (`%LOCALAPPDATA%\NVIDIA\DXCache` / `%PROGRAMDATA%` paths) with confirm. Keep one aggregate "Clear shader cache" for compatibility.
12. **Bench: honest scope** (`BN-1`–`BN-4`). VIrage and A/B plan runs are engine-blocked (label c). What is local: keep saved `.frames.txt` captures, add plan metadata (name/notes saved beside capture) if useful — do not fake VIrage.
13. **Achievements** (`AC-1`, `AC-2`, `AC-4`, `AC-6`–`AC-9`). Add unlocked/total + progress bar, tiers if present in `achievements.json`, filter seg, option rows (`achievements.*` keys via EditSetting), import (copy JSON from file/folder after confirm), reset (move to `.bak`, confirm), broken-store callout.
14. **Home parity** (`PL-2`, `PL-7`, `PL-8`). Add one-shot "Play without mods" button beside PLAY, persist last session 4-stat panel (avg/1% low/p95/VRAM if engine reports) with link to Diagnostics, link hardware card to PC page.
15. **Global chrome** (`GL-4`, `GL-12`, `GL-13`, `GL-14`). Sidebar busy dot on Play; detect externally started game process every 2–3 s (name `game_scarlett_master.exe`) to show running state; expose `--play` quick path (reuse CLI plan); title brand mark + clickable version → Versions.

### P2 — polish / secondary

16. **Settings extras** (`SE-1` language scaffolding, `SE-3`, `SE-5`–`SE-10`, `SE-14`): desktop shortcut via WScript.Shell COM, Steam option copy, folders panel, add-on detection rows, launcher intro + window quality tiers.
17. **Presets share code + snapshots** (`PR-4`, `PR-5`): local diff codec against baseline (base64/JSON compact or TOML diff), snapshot store under `presets\snapshots`.
18. **PC page panels** (`PC-1`–`PC-4`): pagefile state/fix via `Get-CimInstance Win32_PageFileUsage`/WMI + UAC, large-pages state via `SeLockMemoryPrivilege`/`GetLargePageMinimum` + elevation, Windows notices.
19. **Diagnostics log problems** (`DG-8`): regex-scan latest log for error/warn lines and render list with line numbers.
20. **Community report copy/preview** (`CM-1`, `CM-2`): compose local report from hardware + active config + launcher/engine versions + last exit code; Copy button.
21. **Chrome polish** (`GL-1`, `GL-2`, `GL-9` partial, `GL-11`, `GL-19`, `GL-20`): brand-mark/version buttons, reduced-motion switch wired to `_animTimer`, Escape handling, running-engine edit warning banner.
22. **Mods non-excluded leftovers** (`MD-1`, `MD-2`): one-shot clean launch, collapsible guide.
23. **Graphics/Display/NVIDIA leftovers** (`GX-3`–`GX-4`, `GX-6`, `GX-9`–`GX-11`, `GX-13`, `DS-1`, `DS-3`, `DS-5`, `NV-5`–`NV-6`, `NV-10`, `NV-8`, `PF-3`, `PF-6`–`PF-8`, `OP-6`–`OP-10`, `PR-6`–`PR-8`, `AC-3`, `AC-5`, `AC-10`, `ST-2`–`ST-6`, `ST-9`, `PL-4`–`PL-6`, `PL-9`).

---

## 5. Not applicable (b) and backend-blocked (c) register

### (b) Not applicable — single engine, offline, own build

| Ref | Item | Why |
|---|---|---|
| GL-3 | Ko-fi support button | Suspect's own support channel; CompatLab has no external donation surface in scope |
| GL-5 | "More" flyout grouping | CompatLab's flat 7-group sidebar already exposes every page |
| GL-6, CM-3, CM-4 | Fluxer/X/TikTok social buttons | Suspect community channels; CompatLab lists its own channels |
| GL-15 | Update check on start / update hub | No remote update service by design |
| GL-16 | Suspect config schema | Own `launcher.json`; no multi-engine/channel/picture/engine keys needed |
| PL-1, PL-10, MD-3, MD-4, MD-6, MD-7, SV-7, VR-1–VR-7, CT-5, CT-6, PR-7 | Engine selector, Native engine, old menu, other-engine saves/mods, update cards, engine versions, 1.x keys/brought | Single bundled engine; no second engine tree, no legacy 1.x settings to migrate |
| BO-9 | Boost backend settings object | Suspect backend concept |
| NV-8 | XeSS versions folder panel | No `versions\<chosen>` tree |
| SE-11, SE-12 | Rename launcher, check-updates toggle | Suspect exe/update-specific |
| ST-4 | VIrage purge | No VIrage folder in CompatLab |
| NW-1–NW-4 | Manifest news feed, news_seen, static checklist copy | No remote manifest |
| DS-7, BO-10, DG-10 | CompatLab extras (exposure/startup movies/sharpening on Display, low-latency nav button, launch-plan copy) | Intentional differences; keep |

### (c) Blocked by engine/backend — engine 3.1.0 fork does not emit/expose

| Ref | Item | What is missing |
|---|---|---|
| GL-9 | Drag-and-drop DLSS5 file handler | No DLSS model file pipeline in launcher/engine |
| GL-10 | Staged prepare progress / percent / ETA / cancel_prepare | Engine run is opaque; no structured prepare events |
| GL-18 / PL-3 | Safe mode minimal-options start | Suspect backend safe-option set semantics |
| PL-11 | Preparing progress bar/CANCEL | Same as GL-10 |
| GX-3, GX-4 | FSR4XYZ provider config; OptiScaler install/change/remove | External provider/upscaler stack not in this engine build |
| PF-4, PF-6 | Engine PROFILES panel, EXPERIMENTS panel | Engine view does not return profile/experiment lists |
| NV-3–NV-5 | NVIDIA DLL/model panels, neural model search, MFG Unlocker | Engine model/DLL maintenance and MFG hook not exposed |
| BN-1–BN-5 | VIrage, bench plan A/B builder, route, plan save/run/list | No VIrage/PortWatch harness or route automation in engine |
| DG-1–DG-7 | Session history/compare/forget/detail/curve/report ZIP, measure, dred, stable restore | Engine fork writes no structured session telemetry; Suspect backend commands absent |
| PL-4 (part), PL-5, SE-13, SE-15, OP-9 | Engine checks list, option news | Engine view/checks/news payload absent |
| MD-5, MD-8 | MFG Unlocker status row, mod run-state hints | Engine does not report them |
| AC-5 | Achievement notifier/catalog notes | Achievements JSON has no notifier/catalog fields in this build |
| SE-13 | Sound output device selection / option news on Settings | Engine view option-news not exposed |
| GL-17 | `--play` quick-start UI path | Minor; can be done local with CLI — grouped here only because it needs a running-instance handoff |

---

## 6. Excluded from this audit (in progress on `7d1eaec5`)

- **Music player** — whole §2.3 (rail toggle, song title, play/pause, volume −/+, 0–100 slider, start-at offset, auto-start, choose/change/remove song, format-error toast, fade-out on game running).
- **Mods add/drop/remove** — §3.7 drop zone, pending mod card, result list, per-mod enable switch/remove, refresh inventory, drag/drop add flow, `mods_add_look`/`mods_add`/`mods_replace`/`mods_set`/`mods_remove`/`mods_bring`.
  CompatLab's current Mods page (`PagesData.cs:9-164`) has: enable toggle, two Open-folder buttons, package inventory count, "What the launcher passes", "Mod scope & limits". The excluded gaps were not audited here.

---

## 7. Evidence index (CompatLab source anchors used)

| Area | File / lines |
|---|---|
| Settings model, Pages, Groups, Meta | `LauncherSettings.cs` (`Groups` at ~101-109, `Meta` ~113-…, defaults `GameDir`, `Preset=fidelity30`, `SeedCache`, `ModsEnabled`, `DiscordPresence`, `BenchmarkSeconds=60`, last-run fields) |
| State, hotkeys, launch, benchmark, cache, heap, log | `MainForm.cs` (`ProcessCmdKey` 152-180, `LaunchAsync` 470-…, `Notify` 197, `ReportError` 190, `_logicTimer` 15) |
| Chrome/sidebar/status bar | `ShellView.cs` (`DrawSidebar` ~500-568, `DrawTopBar` 570-…, status bar ~560, footer card 561-567) |
| TOML editor / callsign textbox | `TomlEditor.cs` |
| Home/Graphics/Performance | `PagesCore.cs` (Home 11-255, Graphics 257-383, Performance 386-520) |
| Display/NVIDIA/Boost/Bench | `PagesVisual.cs` (Display 26-179, NVIDIA 181-327, Boost 329-493, Bench 495-…, display summary 134-177) |
| Mods/Diagnostics/News/Settings | `PagesData.cs` (Mods 9-164, Library 166-306, Diagnostics 308-416, News 418-488, Settings 490-598) |
| PC/Saves/Achievements/Storage/Versions/Community | `PagesLibrary.cs` (PC 94-197, Saves 199-356, Achievements 358-519, Storage 521-645, Versions 647-778, Community 780-…) |
| Controls/Overlay/Options/Presets | `PagesSettingsExtra.cs` (Controls 17-130, Overlay 132-285, Options 287-400, Presets 402-520) |
| Presets, launch plan, paths, hardware, CLI, brand | `PresetCatalog.cs`, `EngineLauncher.cs`, `LauncherPaths.cs`, `HardwareProbe.cs`, `Cli.cs`, `Brand.cs` |

---

## 8. Caveats

- `SuspicionVI.exe` is described as a fork of Suspect engine 3.1.0 (`Brand.cs:13`, `EngineLauncher.cs:72`, Settings About text). The audit assumes its TOML option keys match Suspect engine 3.1.0 registry (Appendix A of the spec) unless a gap row is labelled (c). Where a key is not accepted by the fork, the row degrades from (a) to (c); verify per key with `--write-config` + engine log when implementing.
- No builds or runs were performed per the ticket; "CompatLab today" is read from source only.
- `PagesData.DrawLibrary` (166-306) exists but is not dispatched by `ShellView` page routing and no page id maps to it (`Pages.All` has no `library` page); leftover from an earlier sidebar layout, not a user-visible parity gap.
- Row line numbers are from the current tree; small drift is possible after concurrent work on `7d1eaec5` (music/mods).
