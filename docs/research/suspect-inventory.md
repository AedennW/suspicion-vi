# Suspect repository inventory and architecture notes

Reference clone: `references/Suspect` (read-only; version 3.2.0 per `README.md:3`, HEAD `25ca103d50972ad54d207c3a1b63c377ba34d807`, tag `v3.2.0`).
Purpose: component inventory with file/symbol/line evidence, licensing obligations, test methodology, and a reuse classification table.

## 1. Repository map

| Path | Role | Evidence |
| --- | --- | --- |
| `launcher/src-tauri/` | Rust + Tauri launcher (single binary): PC probing, settings, engines, saves, mods, updates, diagnostics | `launcher/src-tauri/src/lib.rs` (84 KB), `Cargo.toml`, 55+ source files |
| `engine/` | Suspect Classic engine workspace (Rust, edition 2024, 17 crates + `apps/suspect`) | `engine/Cargo.toml:1-30` |
| `native/` | Suspect Native patches/names over Darner; `native/*.patch`, `switches.py`, `names.py` | `launcher/NOTICE.md:78-81` |
| `launcher-linux/` | Experimental Linux launcher + Proton helper | `launcher/linux/README.md`, `proton.py`, `test_proton.py` |
| `legacy/` | 1.x menu/source notes kept for reference | `README.md:382-384` |
| `mantenimiento/` | Maintenance/import scripts (e.g. `importar_motor.py`) | `engine/NOTICE.md:17-18` |
| `scripts/` | Build/release helpers (`build-native.ps1`, `check-shader-reuse.ps1`, `measure-engine.py`) | `TEST_RESULTS.md:162,168`; `launcher/NOTICE.md:81` |
| `site/`, `.github/` | Website and CI workflows | `README.md:318-325` |
| `TEST_RESULTS.md`, `CHANGELOG.md` | Measured results and release history | `TEST_RESULTS.md:1-230` |

Engine workspace profile: version `3.1.0`, license `GPL-3.0-or-later`, workspace lints `unsafe_op_in_unsafe_fn = "deny"`, `unused_must_use = "deny"` (`engine/Cargo.toml:5-10,59-61`). Release profile: thin LTO, line-tables-only debug (`engine/Cargo.toml:93-97`); extra `diag`, `tracy`, `dist` (fat LTO), `release-znver5` profiles (`:99-121`).

## 2. Launcher modules (`launcher/src-tauri/src/`)

All files below carry `SPDX-License-Identifier: GPL-3.0-or-later` and a module-level doc comment.

| Module | Lines | What it does (with evidence) |
| --- | ---: | --- |
| `gpu.rs` | 970 | Reads PC facts read-only via Windows APIs. Vendor IDs NVIDIA/AMD/Intel (`:24-26`), `Arch` (`:65`), `Card` (`:157`), `Features` (`:209`), `Pc` (`:240`). Per-engine verdicts: `classic_verdict` (`:307`), `native_verdict` (`:331`), `features` (`:405`), `verdicts` (`:411`); driver floor (`:456`), Intel 13/14 microcode warning `MICROCODE_FIXED = 0x12B` (`:516`, `old_microcode` `:534`), `cards(deep)` (`:611`), `read()` (`:710`). |
| `engine.rs` | 1950 | Starts Classic: installed-version discovery (`Installed` `:33`, `installed` `:91`, `named` `:119`), required runtime files `NEEDED` (`:50`), `version_key` (`:83`), env/args construction, preparation progress, run and session end. Header notes post-2.0.0-beta settings live in `toml_start.rs`; `dialect.rs` tells variants apart (`:8-12`). |
| `settings.rs` | 2062 | Unified `suspect.toml` editor for engine + F10 + launcher: `TITLE = "graphics.game"` (`:33`), `KEYS = "controls.bindings"` (`:35`), `PRESET` (`:36`), `PC_KEYS` (`:40`), `set_pc_keys` (`:42`), `path(home)` (`:48`), `seen_file`/`undo` workflow per header. Submodules `fit`, `picture`, `share` (`:24-26`). |
| `options.rs` | 384 | Rows of the legacy F10/settings.ini menu the launcher can preset for a run: `Need` (`:16`), `Row` (`:31`), `ROWS` (`:79`), `PICTURES` profiles (`:54`), `profile_rows` (`:68`). Chosen values passed as `VICTORY_F10_START`; resolution as `SUSPECT_RESOLUTION` (header). |
| `bench.rs` | 363 | Repeatable A/B plans: `Variant` (`:18`), `Run` (`:33`), `Plan` (`:47`), `order(kind, rounds)` AB or ABBA (`:70`), `make` (`:75`), `pin` (`:100`), `save/load/list/remove` (`:121-142`), `extra` (`:152`), `cold_cache` (`:165`). Result rule: "difference" only if every run of one side beats every run of the other and gap exceeds spread (header). |
| `frametimes.rs` | 168 | Parses `SUSPECT_FRAME_TIMES`: `Stats` (`:13`), `Block` (`:34`), `parse` (`:43`), `stretch` skips startup blocks (`:71`), `stats` (`:82`), `of_file` (`:115`), `curve` (`:121`). Computes real-FPS averages and 1%/0.1% lows by frame count (header); unit tests `:130-168`. |
| `sessions.rs` | 237 | Local session history: `MOST = 300` (`:11`), `Session` (`:20`), `load/add/save/forget` (`:44-81`), `record` from `engine::Start`/`Ended` + Pc (`:88`), `compare` (`:137`), `Line`/`Comparison` (`:118-128`). Also tags old launcher menu sessions `MENU` / `NO_MENU` (`:15-16`). |
| `saves.rs` | 865 | Saved-game library: title `7952987A` (`:25`), automatic copies `auto-` kept `AUTOMATIC_KEPT = 10` (`:27-28`), named copies `copy-`, per-play `play-` (`:29-30`); `Slot`/`Copy`/`Saves`/`Places` (`:33-66`), `places` (`:71`), `plain_dir` (`:84`). Header: every change copies the whole `saves` folder to the launcher library first; never while the game runs. Submodules `harm`, `played`, `safe`. |
| `storage.rs` | 636 | Storage page: `Place` (`:28`), `StorageState` (`:42`), `measure` (`:62`), `cache_dirs` (`:81`), `title_dir` (`:89`), `state` (`:139`), `delete_cache` (`:152`); backup manifest `victory-suspect-backup.json` (`:23`), backed-up dirs `saves`, `storage` (`:25`). Header documents `suspect-cache`, `suspect-cache-2`, `data\7952987A` and env overrides. |
| `mods.rs` | 756 | User mods folder shared by both engines: `State` (`:26`), `Also` (`:48`), `Unlocker` (`:56`), `state` (`:82`), `files/there/winmm/beside` (`:61-111`), host `ViceHook.dll` (`:21`), marker `victory-suspect.txt` (`:19`). Submodule `add` (`:15`) handles ZIP/7z/rar/folder/dll/asi; legacy `retire`/`turn_old_menu` per header. |
| `report.rs` | 472 | Diagnostics ZIP: `RUN_LOGS` (`:11`), newest `RUNS = 3` runs (`:13`), preparations (`:16`), size cap `MOST_BYTES = 2 MiB` (`:17`), `BESIDE` files (`.stdout.log`, `.launch.json`, `.exit.json`, `:19`), `CRASH_MARKS` (`:21`), `CRASH_LINES` (`:22`), `DUMP_MAX = 24 MiB` (`:38`), `DUMP_ENTRY` (`:40`), `DumpState` (`:44`), `holds_private` privacy gate for dumps (`:70`). Header: never game files/saves; all text through `redact::sanitize`. |
| `logscan.rs` | 389 | Post-run log parser: `Summary` (`:16`), thresholds `LOADING_DRAWS = 50` / `LIGHT_DRAWS = 2500` classify loading/cutscene/open-world windows (header, `:10-12`), `hitch` (`:53`), `Window` (`:63`), `seconds_of` (`:74`), card memory (`:99`), Streamline errors (`:111`), `plain` sanitizer (`:121`), `level_of` (`:142`), `median` (`:148`). Handles both pre-2.0.0-beta and later log dialects. |
| `update.rs` | 1431 | Signed updates and installs: `BASE`/`PROJECT`/`RELEASES` (`:27-30`), embedded `engine-release.json`/`native-release.json`/`update-keys.txt` (`:32-36`), caps `MANIFEST_MOST = 1 MiB` (`:37`), `DOWNLOAD_MOST = 4 GiB` (`:38`), `Release`/`News`/`Manifest` (`:41-71`), `keys` (`:97`), `verify` signature/expiry/anti-rollback (`:243`), `current` (`:233`), `cancel` (`:364`), `sha256_file` (`:368`), `install_engine` (`:493`), `install_local` (`:608`), `install_build` (`:613`), `copy_tree` (`:665`), `remove_engine` (`:727`). Header: pinned components only, resumable downloads checked by signed size/SHA-256, side-by-side unpack, redirect allow-list. Submodule `runtime`. |
| `selfupdate.rs` | 519 | Launcher self-replace: `old_of`/`new_of` (`:11-16`), `swap` two renames (`:29`), `clean` (`:43`), started/failed markers `launcher-started.txt` / `launcher-update-failed.txt` (`:60-62`), `mark_started`/`mark_elsewhere` (`:64-73`), `failed_version` (`:84`), `revert` (`:90`), `start_and_watch` (`:112`). Header: old binary restored and that version not auto-offered again if new one fails. |
| `checks.rs` | 287 | Pre-PLAY blocking facts only: `LOW_FREE_RAM_MB = 6 GiB` (`:12`), `GAME_COMMIT_MB = 18 GiB` (`:18`), `LOW_DISK_GB = 10` (`:19`), expected file `TTPF_BYTES` (`:21`), `GAME_FILES` (`:24`), `Check` (`:28`), `Facts` (`:37`), `checks` (`:54`), `checks_for(f, native)` (`:65`), unit tests `:148-`. Header: stop only for what cannot work; the rest is advisory. |
| `vram.rs` | 291 | VRAM planning: `tier`/`effective_tier` (`:15-21`), tuning ranges `KEPT_MIPS`, `STREAM_BUDGET`, `CARD_BUDGET`, `INFLATE_CACHE`, `TARGET_PCT` (`:25-29`), `Plan` (`:33`), `within` (`:38`), `plan(choice)` (`:47`), `Suggestion` (`:77`), `former` migration (`:87`), `suggestion(pc, output)` (`:101`), `state` (`:131`). Header: profile only changes caches/protection; picture-affecting changes are suggestions only. |
| `screen.rs` | 208 | Monitor shape/ultrawide decisions: `TITLE_SIZES` (`:16`), `size_of` (`:19`), `wider_than_16_9` (`:25`), `aspect` (`:31`), `outcome(wish, size, picked, monitor)` (`:57`), `monitor` (`:70`), `Screen` (`:75`), `screen(...)` (`:93`), tests `:111-`. Mirrors engine's Off/Auto/On ultrawide rules (header). |
| `native.rs` | 1531 | Suspect Native lifecycle: constants `NATIVE`/`CLASSIC` (`:29-30`), `STARTER = "suspect-native.exe"` (`:32`), legacy names (`:35,39`), note file `suspect-native.json` (`:40`), `dir`/`native_home` (`:45-59`), `Note` (`:66`), `installed` (`:77`), `too_old` (`:86`), `no_later_than` (`:93`), `offer` (`:101`), `install` (`:118`), `Info`/`Engines` (`:162-176`), `verdict` (`:183`), `engines` (`:187`), `active` (`:211`), `lend` DLSS files from Classic (`:235`), `addons_on` (`:264`), `discord_on` (`:284`), `plan` (`:303`), `first_start` (`:388`), `play_now` (`:511`), `running` (`:614`), `compiling` (`:625`), `stop_later` (`:633`), `Files`/`files`/`fetch` (`:649-672`), `saves` (`:711`), `play` (`:723`), `run` (`:927`). |
| `nvfiles.rs` | 573 | NVIDIA runtime file verification and openNR build: `Pinned` (`:20`), `pin` (`:29`), `SDK_PAGE` Streamline v2.14.16 (`:35`), `FILES` pinned list (`:38`), `EXTRA` (`:56`), `State` (`:62`), `there` (`:70`), `state` (`:75`), `NEURAL_MODEL = "nvngx_dlssnr.dll"` (`:84`), `MODEL_FOLDERS` (`:87`), `OPENNR_FOLDER` (`:90`), pinned `OPENNR`/`OPENNR_DELTA` sizes+SHA-256 (`:95-98`). Submodule `find`. Header: only pinned files by size+SHA-256, nothing downloaded, openNR delta applied locally. |
| `boost.rs` | 853 | Suspect Boost frees RAM/VRAM before launch: `MB` (`:30`), `WORTH_RAM_MB = 50`, `WORTH_VRAM_MB = 30` (`:32-33`), timeouts `TO_CLOSE` 5 s, `TO_PLAY` 8 s, `TO_LEAVE` 1.5 s, `TO_SETTLE` 400 ms (`:35-40`), modes `OFF`/`SMART`/`CUSTOM` (`:42-44`), `Settings` (`:52`), `file` (`:68`). Header: closes only named programs like their own X, reports Windows' before/after numbers capped at what closed programs held, omits unsafe tricks. Submodule `pc` + tests. |

Supporting launcher modules not detailed here: `lib.rs` (Tauri commands), `cli.rs`, `home.rs`, `toml_start.rs`, `carry.rs`, `agree.rs`, `component*.rs`, `elsewhere.rs` (import from other launchers), `redact.rs`, `rate.rs`, `discord.rs`, `music.rs`, `shortcut.rs`, `startup.rs`, `fsr4xyz.rs`, `optiscaler.rs`, `unlocker.rs`, `poweroff.rs`, `virage*.rs`, `tools/*` (achievements, elevate, large_pages, mfg, pagefile, shader_cache, notices).

## 3. Engine workspace crates (`engine/crates/`)

Versions inherit workspace (`3.1.0`, GPL-3.0-or-later); all Windows x64 native. LOC counts are rough `*.rs` line counts in this clone.

| Crate | LOC / files | Description (Cargo.toml) | Key symbols (`src/lib.rs`) |
| --- | ---: | --- | --- |
| `suspect-core` | ~7.8k / 14 | Shared plumbing: paths, game-data guard, logging | `config`, `i18n`, `logging`, `pad`, `flight`, `phase`, `policy`, `large_pages`, `ram_hooks`, `shortcuts`, `switch`, `thread_policy` (`lib.rs:9-20`) |
| `suspect-settings-core` | ~8.2k / 16 | Settings registry, presets, TOML, sharing, tuning (shared by launcher + engine) | `adaptive`, `autotune`, `lock`, `offered`, `own`, `pipeline`, `presets`, `registry`, `share`, `toml` (`lib.rs:5-14`) |
| `suspect-pe` | ~0.5k / 4 | Read-only PE32+ / COFF import-library analysis | `image`, `implib`, `layout`, `PeError` (`lib.rs:8-19`) |
| `suspect-deflate` | ~0.1k / 1 | libdeflate whole-buffer zlib decompression FFI for storage emulation | `Decompressor`, `zlib`, `zlib_uninit` (`lib.rs:24-45`) |
| `suspect-formats` | ~12k / 10 | Platform data formats: texture layouts, compressed textures, audio codecs | `abc`, `bcpack`, `gfx`, `texture`, `xma` (`lib.rs:8-12`) |
| `suspect-loader` | ~16k / 29 | Runs the original Xbox x86-64 image natively in-process | `prepare` (`lib.rs:34`), `detour`, `hooks`, `fixup_miss`, `minidump`, `parachute_guard`, `pool_wait`, `rea_prof` (`lib.rs:24-35`) |
| `suspect-hle` | ~110k / 157 | High-level emulation of the Xbox system API surface the title imports | `achievements`, `benchmark`, `crashguard`, `discord`, `first_speed`, `firstperson`, `rtultra`, `mousehook`, `joinwake` (`lib.rs:31-42`) |
| `suspect-gpu` | ~369k / 302 | "D3D12.X command streams and GPU memory, translated onto host D3D12." (`Cargo.toml`) | Header `lib.rs:1-15`: title inlines command packets; lists keep limit 0 so every command arrives as a call. Modules: `device`, `dxgi`, `resource`, `fence`, `queue`, `list`, `descriptor`, `root`, `pipeline`, `frame`, `slotfree`, `mips`, `dlss`, `dlssfg`, `gbuffer`, `rrdecode`, `rrhit`, `rrraw`, `present_queue`; extras `framewarp`, `framewaits`, `nr`, `cardmem`, `vramzones`, `pager`, `heapfeed`, `aftermath` (feature-gated) (`lib.rs:19-80`). |
| `suspect-shader` | ~170k / 240 | Xbox shader containers (DXBC/DXIL + precompiled GFX10) to host shaders | `bvh`, `dxbc`, `det`, `dxil`, `emit`, `gfx10`, `io`, `ir`, `native`, `resource`, `spill`, `structure` (`lib.rs:9-20`); build scripts `build.rs`, `build_normalize.rs`, tune table `shader_tune_table_w4.json` |
| `suspect-game` | ~9.5k / 18 | Title-specific containers, identities, patches | `addon_records`, `cull_area`, `hooks`, `mips`, `phone_exposure`, `population`, `prompts`, `seed_pipelines`, `settings`, `sgd5`, `spatial_audio`, `subrender` (`lib.rs:5-16`) |
| `suspect-pipeline` | ~6.8k / 6 | Offline conversion of user game data to host formats with content-addressed cache | `Converter` trait (`id`, `version`, `convert`) `lib.rs:24-29`; `cache`, `catalog`, `cert`, `packfile` (`lib.rs:12-18`) |
| `suspect-recomp` | ~26.5k / 23 | Rust recompilation of hot title functions (descriptor tables, constant ring, memory, sync, render, culling, streaming) | `alloc`, `bridge`, `check`, `core_rt`, `jobs`, `lod`, `lookup`, `mem`, `occlusion`, `render`, `ring`, `sga_device_tap` (`lib.rs:41-58`) |
| `suspect-ui` | ~6.6k / 14 | CPU-side UI model/rasterizer | `backdrop`, `blur`, `contrast`, `hits`, `motion`, `primitives`, `raster`, `resolve`, `shade`, `text`, `theme`, `views` (`lib.rs:1-12`) |
| `suspect-ui-d3d12` | ~5.5k / 11 | D3D12 UI renderer backend | `constants`, `frame`, `pass`, `retain`, `ring`, `shaders`, `upload`, `device`, `probe`, `renderer` (`lib.rs:1-14`); `hlsl/`, `dxil/`, `scripts/` |
| `suspect-ingame-ui` | ~14.7k / 17 | In-game overlay UI (F1 menus, HUD helpers) | `achievements`, `anim`, `bundle`, `host`, `input`, `line`, `logo`, `paint`, `prewarm`, `restart`, `settings` (`lib.rs:3-14`) |
| `suspect-weather` | ~3.6k / 5 | Varied weather ported from Beer 0.13.0 (Foxhound) GPL-3.0-or-later; `UPSTREAM_VERSION = "0.1.1"` (`lib.rs:38`), `Settings`, `Dev`, `parse`, `brain`, `game`, `hook` (`lib.rs:28-33,42-107`) |
| `suspect-tracy` | ~0.5k / 1 | Optional Tracy profiler instrumentation; inert without `tracy` feature (`lib.rs:29-37`, `ON`) |

## 4. `engine/apps/suspect` survey

- Binary `victory-suspect` (`Cargo.toml` `[[bin]]`), described as "Command-line front end: inspect, census, convert, run." (`Cargo.toml:3`). Header: reads user's own files, writes only stdout or user cache outside repo (`src/main.rs:1-4`).
- ~95 source files, large modules: `subrender.rs` (~261 KB), `hooks.rs` (~325 KB), `mips.rs` (~124 KB), `title_opt.rs` (~103 KB), `run.rs` (~94 KB), `nvprofile.rs` (~77 KB), `weather.rs` (~78 KB), `precompile.rs` (~76 KB), `mods.rs` (~62 KB), `vehfree.rs` (~60 KB), `heap_events.rs` (~98 KB), `bench_route.rs` (~85 KB). `build.rs` exports Agility SDK data symbols and compiles replacement HLSL→DXIL under `shaders/replace/` (`build.rs:1-20`).
- CLI (`src/main.rs:305-346+`): `Inspect`, `Census`, `LibExports`, `ShaderInfo`, `Translate`, `Sites`, `Run`, `Catalog`, `NvProfile` (plus internal/build helpers such as `bench_module`, `shader_cert`, `ziplogs`).
- Cargo features (`apps/suspect/Cargo.toml`): `diagnostics` (debug logs, frame capture, stack dumps, host debug layer, scripted keys; off in release), `tracy` (profiler client; off), `aftermath` (NVIDIA Aftermath), PGO counter flush feature; default allocator `mimalloc` v3 without CRT `malloc` override (`main.rs:70-72`).
- Workspace deps of note: `iced-x86` (MIT, x86-64 decoding), `zlib-rs` (Zlib), `opus-pure` (BSD-3-Clause), `mimalloc` (MIT), `fontdue`, `png`, `sha2`, `blake3`, `windows-sys`/`windows` 0.61/0.62 (`engine/Cargo.toml:32-57`).

## 5. Licensing and release integrity

| Item | Finding | Evidence |
| --- | --- | --- |
| Project license | GPL-3.0-or-later; full GPLv3 text at repo root and `engine/LICENSE` | `LICENSE:1-4`; `README.md:378`; `engine/Cargo.toml:9`; `launcher/NOTICE.md:10-11` |
| Suspect Classic (`engine/`) | Modified **larp-more-better v0.8.1** (commit `82a3657a`, engine `ec5b73a`, GPL-3.0-or-later), based on **larp-frontier** (CuddlyBlanket, GPL-3.0-or-later). Upstream credits kept verbatim in `engine/docs/upstream/CREDITS.md`. `engine/NOTICE.md:14-467` lists every change since 2026-12-22. | `engine/NOTICE.md:5-18` |
| Launcher | Modified from **VIctory Bogdy V2.5.0** launcher (GPL-3.0-or-later); credits kept in `launcher/NOTICE.md`. | `launcher/NOTICE.md:1-11` |
| Suspect Native | Separate GPL-3.0-or-later program: modified **Darner Native v2026.12.28.01** (TrustNo1, commit `738fa445…`), itself built on **Hustler** (CoinTosser) + **larp**/**LarpCity**. Changes by Suspect since 2026-12-26 are the `native/*.patch`, `native/switches.py`, `native/names.py`; complete corresponding source ships as `Suspect-Native-<ver>-source.zip`; not an official Darner release; authors do not endorse. | `README.md:342-346`; `launcher/NOTICE.md:53-85` |
| Darner/Native third-party notices | `worldsmith by worldsmithh` GPL-3.0-or-later with GPLv3 §7(b) additional term: attribution text must be preserved visibly in docs and about/credits text. TrueKeys is GPL-3.0-**only** (combined work is GPLv3, not "or later"). Kenney Input Prompts CC0; DejaVu/Bitstream Vera font licence. MIT components: Menyoo DX12, Meritline, BCPack BC2, NVIDIA Image Scaling SDK, D3D12MA, libdeflate; Opus BSD-3-Clause. | `launcher/NOTICE.md:83-132`; `README.md:347-357` |
| Non-GPL vendor binaries | Not part of launcher source; not under GPL. Classic package ships NVIDIA Streamline/DLSS/Reflex signed files (NVIDIA licence), AMD FidelityFX (AMD licence), Intel XeSS (Intel Simplified Software License), Microsoft Agility SDK `D3D12Core.dll` (Microsoft licence), SDL3 (zlib); each checked by pinned SHA-256 at package build. Native carries only Agility SDK inside the exe; DLSS/FSR/XeSS files are fetched from vendor GitHub on request or lent from installed Classic. | `README.md:77,357-359`; `launcher/NOTICE.md:23-41,134-146` |
| Engine runtime deps | `engine/NOTICE.md:469+` lists libraries/runtime files (e.g. mimalloc, iced-x86, zlib-rs, opus-pure). | `engine/NOTICE.md:469` |
| Update signing | One pinned ed25519 public key in `launcher/src-tauri/update-keys.txt` (comment: no private material). Manifest verifies against built-in key, expiry, anti-rollback (`update.rs:243-363`); pinned engine/native release JSON with SHA-256 + sizes. | `update-keys.txt:1-2`; `engine-release.json`; `native-release.json`; `update.rs:32-38` |
| Engine release manifest | Classic v3.1.0 ZIP: size 398,858,693; zip SHA-256 `d73799c3…5e13`; exe SHA-256 `82791191…c768`; shaders hash `18e94879…ca8a`. | `launcher/src-tauri/engine-release.json` |
| Native release manifest | Native v3.2.0 exe: size 40,722,944; SHA-256 `3b566c05…faf6`; `min_launcher = "3.0.1"`. | `launcher/src-tauri/native-release.json` |
| Game files | Not included; user must own a copy (`README.md:25,37,45`). | `README.md:25` |
| Legacy 1.x | Based on VIctory Bogdy; optional FSR4 INT8 mod by fsr4xyz under its own licences. | `README.md:382-384` |

## 6. `TEST_RESULTS.md` methodology

- **Single-machine, single-configuration empirical log**: "One PC: Windows 11, a Ryzen 5 5600X and an RTX 3070 with 8 GB", 16 GB RAM, 16:9 screen, sometimes a 1080p screen; all FPS/behaviour claims are tagged with version and run count (`TEST_RESULTS.md:5,25,45,71`).
- **Per-version tables** with explicit "What / Result" rows, separating measured, automatic-test, and "not tried" entries (e.g. 3.2.0 table `:7-21`).
- **Run-count honesty**: many rows say "one run of each" and caveats that one run cannot show a gain or that results vary; frame-rate comparisons use alternating sessions and report average + 1% low + 0.1% low (`:10,33,69-81,149-154`).
- **Validation benchmarks**: VIrage (third-party GPL benchmark) quick/reference tests, "validated" only when VIrage's own validation passes; Classic 3.1.0 reference marked NON-COMPLIANT only because frame-gen could not be checked (`:49-56`).
- **Automatic tests tracked per component** with pass/fail/not-run counts for launcher, Classic, Native (`:15-16,36-37,59-61,107,126,145,191`). Engine suite warnings acknowledge parallel-test interference where tests pass alone (`:126`).
- **Explicit non-confirmation sections**: `docs/v3.2.0/release/notes.md:72-103` lists shipped changes not yet seen in-game and hardware not owned (RTX 40/50, AMD, Intel, real ultrawide, Linux), plus "We promise no performance gain."
- **Known limits**: earlier results not rerun on later versions (`README.md:273`); "not tried" throughout; v3.2.0 launcher mods/Steam flows only covered by automatic tests (`TEST_RESULTS.md:13-14`).
- **Caveat for reuse**: this is not a formal benchmark harness protocol; scripts exist (`scripts/measure-engine.py`, `check-shader-reuse.ps1` referenced at `:162,168`) but results are one-machine snapshots.

## 7. Known issues (as stated by upstream)

From `README.md:179-203` and `docs/v3.2.0/release/notes.md:105-119`:

- Native untested on RTX 40/50; first Native session may stutter while work happens in play; XeSS upscaler absent in Native; MVFG blurs/flickers edges/thin objects; Intel Arc Native may close on world load (not fixed in 3.2.0); RTX 50 windshield may look odd; Native 3840x2160 HUD flicker/double when enabling frame gen mid-session (restart once); FSR frame gen at 4K on 8 GB cards lowers FPS badly; VIrage with Native's own settings can report lower than gameplay; Native with 21:9/32:9 map-tab strip does not reach sides.
- Classic: fast driving stutters; Series X high memory (almost no free RAM on 16 GB); Series X not validated without 4K; VIrage Classic fails to start if data folder sits inside `mods`, `plugins` or `mfg`; pink squares/flicker at night may remain; frame-gen shadows double/icons jump; Best picture only tried on 8 GB; unknown whether all minigames finish with KB/M; Beer RR on 8/10 GB can look wrong or stutter.
- v3.2.0 notes add: Native shader compiling can pause first-time displays; with new mod some effects missing until restart; Steam shows game running until launcher closes; RX 9070 XT tester saw glass flicker and vanishing car shadows; v3.0.1 known save skin-render issue (`TEST_RESULTS.md:115`).
- Nothing in 3.2.0 tried on Linux; real ultrawide not tried (`README.md:203`, `TEST_RESULTS.md:38`).

## 8. Reuse classification

Classification assumes a downstream project that can adopt GPL-3.0-or-later (or is already GPL-compatible). "Reuse" requires shipping license text, copyright notices, corresponding source, and modification notices.

### Reuse under GPL-3.0-or-later with attribution (with compliance)

| Component | Why / obligations |
| --- | --- |
| Launcher Rust modules (`gpu.rs`, `engine.rs`, `settings.rs`, `options.rs`, `bench.rs`, `frametimes.rs`, `sessions.rs`, `saves.rs`, `storage.rs`, `mods.rs`, `report.rs`, `logscan.rs`, `update.rs`, `selfupdate.rs`, `checks.rs`, `vram.rs`, `screen.rs`, `native.rs`, `nvfiles.rs`, `boost.rs`) | GPL-3.0-or-later headers; derived from VIctory Bogdy launcher. Keep `launcher/NOTICE.md` credits and source availability. |
| Engine workspace crates (`suspect-*`, `apps/suspect`) | GPL-3.0-or-later (`engine/Cargo.toml:9`); Classic is modified larp-more-better/larp-frontier. Keep `engine/NOTICE.md`, `engine/docs/upstream/CREDITS.md`, and the stated modifications. |
| Suspect Native patches/scripts (`native/*.patch`, `switches.py`, `names.py`) | GPL-3.0-or-later modifications of Darner. Combined binary is GPLv3-or-later; preserve Darner `LICENSE`, `NOTICE.md`, `CREDITS.md`, `THIRD-PARTY-NOTICES.md`, TrueKeys GPL-3.0-only terms; do not imply Darner endorsement. |
| `worldsmith` trainer code / methods | GPL-3.0-or-later with §7(b) attribution term: preserve exact notice and visibly credit "worldsmith by worldsmithh" (and Cavs where art used) in docs and about/credits; no art used per Darner notice. |
| `suspect-weather` (Beer 0.13.0 port) | GPL-3.0-or-later; credit Beer / Foxhound upstream. |
| Launcher Linux scripts (`launcher/linux/*`) | Part of launcher source; GPL-3.0-or-later terms apply. |
| Benchmark/analysis logic (`bench.rs`, `frametimes.rs`, `logscan.rs`, `sessions.rs`) | GPL-3.0-or-later; attribution required if copied. |

### Reimplement independently (ideas, interfaces, or permissive pieces)

| Item | Why independent reimplementation |
| --- | --- |
| Hardware probing / capability matrix / verdict texts from `gpu.rs`, `checks.rs`, `vram.rs`, `screen.rs` | Facts come from public Windows/D3D12 APIs and vendor specs; independent code avoids copying GPL implementation while keeping behaviour. Reimplement from docs/API. |
| Settings schema/preset UX concepts, setting codes, migration rules | Functional ideas not protected; write fresh code unless the whole project is GPL. `suspect-settings-core` itself is GPL. |
| Benchmark methodology (A/B/ABBA, real-frame-only stats, skipping startup blocks) | General statistics/experiment design; reimplement independently (or reuse under GPL if compatible). |
| UI layouts, flows, screenshots, branding-free concepts | Reimplement original layouts; do not copy Suspect branding/assets (icon, banner, names are project identity). |
| MIT-licensed components referenced: openNR delta concept, `reflex2-framewarp-reshade`, Menyoo DX12, Meritline, BCPack BC2 constants, NVIDIA Image Scaling SDK, D3D12MA, libdeflate, KetcappDev Universal Rain Fix | MIT permits reuse with copyright + permission notice; can be reimplemented or vendored under MIT terms. |
| Public API/protocol boundaries (D3D12, XInput, DXGI, GitHub Releases API, SHA-256/Ed25519 verification) | Reimplement using public specs/libraries. |
| Third-party tools invoked externally (VIrage benchmark, 7z/rar extraction, Proton/DXVK on Linux) | Integrate via documented interfaces; do not copy their internals unless their licence allows. |

### Incompatible / do not copy into GPL-3.0-or-later-only or non-GPL code

| Item | Reason |
| --- | --- |
| NVIDIA Streamline/DLSS/Reflex binaries and DLSS 5 model (`launcher/NOTICE.md:23-40`, `:134-146`) | Proprietary NVIDIA licence; not GPL, redistributable only unmodified under NVIDIA terms; no endorsement claim. |
| AMD FidelityFX binaries, Intel XeSS binaries (`libxess*.dll`, `libxell.dll`) | Proprietary vendor licences; redistribution limited to binary form with notice (AMD) or Intel Simplified Software License. |
| Microsoft Direct3D 12 Agility SDK (`D3D12Core.dll`) | Microsoft licence; can be carried only with its licence text and terms (`launcher/NOTICE.md:136-137`). |
| Game executable/data files (`game_scarlett_master.exe` etc.) and any bypassed title content | Not included; user-supplied. Redistribution or reverse-engineering may violate game EULA / DMCA-like restrictions and is outside project licence. |
| TrueKeys GPL-3.0-only if downstream requires "or later" | Copyleft-version mismatch: combined work must be distributed as GPLv3, not GPLv3-or-later; otherwise keep as separate aggregate or reimplement. |
| `MFG Unlocker` by dashdogy | Not included/downloaded; user-supplied under MIT (`launcher/NOTICE.md:157-159`); verify before bundling. |
| `Suspect` name, logos, icons, icons in `launcher/branding/**`, website assets | Brand identity; check trademark/usage policy before reuse; not covered by code licence. |
| Third-party vendor SDKs not in repo (SDL3 is zlib fine; Streamline/FSR/XeSS are not) | Different licences; do not vendor without their notices and permission. |

### Practical reuse rule

Reuse the GPL launcher/engine code only in a GPL-3.0-or-later (or GPLv3-compatible) project with full notice/source/credits retention. For any non-GPL or permissively licensed target, reimplement launcher logic and format handling independently, vendor only MIT/zlib/BSD pieces with their notices, and keep vendor SDK binaries out of the tree. Always preserve the `worldsmith` §7(b) credit if any of its code, addresses, signatures, methods, or texts are used.
