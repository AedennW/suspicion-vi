<p align="center">
  <img src="docs/media/banner.png" alt="Suspicion VI — Built to run like it should." width="100%">
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/release-v3.2.0-3FE7FF?style=for-the-badge&labelColor=0F1624" alt="Release v3.2.0"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/download-one--zip%20%C2%B7%20extract%20%C2%B7%20play-6E8BFF?style=for-the-badge&labelColor=0F1624" alt="Download one zip"></a>
  <img src="https://img.shields.io/badge/engine-Native%20%2B%20Classic-B28CFF?style=for-the-badge&labelColor=0F1624" alt="Native + Classic">
  <img src="https://img.shields.io/badge/platform-Windows%2011%20x64-4CF0AE?style=for-the-badge&labelColor=0F1624" alt="Windows 11 x64">
  <img src="https://img.shields.io/badge/license-GPL--3.0--or--later-FFC96E?style=for-the-badge&labelColor=0F1624" alt="GPL-3.0-or-later">
</p>

# Suspicion VI — own launcher + own engine build

**Suspicion VI 3.2.0** is a one-download GTA VI PC compatibility port for Windows 11 x64: its own midnight-glass
launcher, its own Native host, and its own branded engine build, tuned around a **Fidelity 30** profile — a locked,
smooth 30 fps target with **frame generation off** and **DLSS Quality + Ray Reconstruction** still on. It runs
against your own copy of the game files (`C:\Games\GTA6`, read-only) and ships nothing from the game.

Two own executables are built from `port\suspicion\` (the compiled `.exe` files and NVIDIA runtime DLLs are
gitignored and never part of the public source repository):

| File | What it is |
|---|---|
| `SuspicionLauncher.exe` | Our launcher. Own C# WinForms/WPF hybrid app (namespace `Suspicion.Launcher`, version 3.2.0, single-file, self-contained win-x64, .NET 10). Does not use, wrap, or call `Suspect-Launcher.exe`. |
| `SuspicionNative.exe` | Our Native host: launches the bundled Suspect Native starter, seeds the cache, tees logs and turns Native's fps lines into the launcher's live frame readout. |
| `SuspicionVI.exe` | Our engine build. Fork of the Suspect engine 3.1.0 (GPL-3.0-or-later, upstream commit `25ca103d`) rebranded **Suspicion VI** (product `SUSPICION`) with our S-mark icon, window title/version resource and bare-launch defaults. Runs the game files in `C:\Games\GTA6`. |

Reference machine: **RTX 5060 8 GB + Intel Core Ultra 5 225F + 16 GB RAM + Windows 11** (the launcher runs on other hardware too and shows this as a neutral reference-build note, not a match gate); game files at `C:\Games\GTA6` (read-only — nothing here writes to it).
Profile: **Fidelity 30** — the engine's Best picture (8 GB class) settings tuned for 30 fps, frame generation OFF.

<p align="center">
  <img src="docs/media/shot-home.png" alt="Suspicion VI launcher — Play page" width="880">
</p>

## Brand — Suspicion VI

- **Name**: product `SUSPICION`, edition `VI`, window title `Suspicion VI`, slogan "Built to run like it should."
- **Palette**: midnight glass — void `#05060B`, base `#080C15`, raised `#0F1624`, overlay `#162033`, line `#1D2940`, text `#F7F9FF`; aurora accents cyan `#3FE7FF` → azure `#6E8BFF` → lavender `#B28CFF`, with hot `#FF5FD2`, green `#4CF0AE`, amber `#FFC96E`, rose `#FF6E90` for state.
- **S mark**: a rounded midnight tile (`#192338` → `#060912`) with an aurora rim and a thick geometric **S band** in a cyan-to-cold-white-to-lavender gradient, soft cut terminals and point symmetry about (21, 23). The same mark is painted in-app (`Brand.DrawAppMark` / `Brand.DrawMark`), embedded as the launcher/exe icon (`Assets\suspicion.ico`), and used for the engine resource (`engine-src\crates\suspect-gpu\assets\suspicion.ico`). The old C-mark art is gone.
- **Type**: Pixelify Sans (OFL-1.1, embedded at `Assets\Fonts\PixelifySans.ttf`) for every surface: body, display/eyebrows, logs and code, plus child controls (TOML editor, option search, music start field). Line-icon set (home, graphics, performance, mods, library, diagnostics, news, settings, play/stop/folder/check/spark/music…).
- **Assets**: `brand\suspicion.ico`, `brand\suspicion-icon-256.png`, `brand\suspicion-icon-512.png`; launcher `Assets\suspicion.ico`, `suspicion-mark-256.png`, `suspicion-mark-512.png`; engine `assets\suspicion.ico`, `suspicion-mark-256.png`. Regenerate with `tools\make-brand-assets.ps1`; provenance in `brand\README.md`.

### Launcher UI — midnight glass

The launcher is a frameless, per-monitor-DPI-aware window (`FormBorderStyle.None`, `PerMonitorV2`) with a custom title bar (drag region, minimise / maximise / restore / close) and a full custom-drawn shell:

- midnight-glass surfaces over a soft aurora wash (cyan behind the rail, iris under the lower content, a magenta kiss top-right), hairline borders, rounded cards and gradient hero buttons with hover sheen;
- fluid motion pass: ~120 Hz animation timer, critically damped hover/press glows, travelling specular sheen and aurora rims on wide buttons, click ripples, and directional sliding page transitions (eased, clipped seam with a soft light edge, no ghosted double exposure); labels centre on glyph-outline metrics so pixel-font text sits optically inside buttons;
- a 7-group sidebar rail (Play; Graphics; Performance; Mods; Library; Diagnostics; Settings) holding **22 pages** — the 21 pages viewed by Suspect (Play/Home, Graphics, Display, NVIDIA, Performance, Boost, Mods, Benchmark, This PC, Saves, Achievements, Storage, Versions, Diagnostics, News, Community, Settings, Controls, Overlay, Options, Presets) plus our own **Models** page under Graphics;
- custom-drawn hit-testing with hover states, keyboard/CLI parity, tabbed option editor over the generated option catalog, presets and custom TOML editing (effective config = built-in preset + `config\custom.toml` overlay), toasts and modal dialogs;
- a **music player** in the rail: music key opens the music box with three **source chips** — **Local**, **SoundCloud** and **Spotify** — plus a link field, status row, preview/transport/volume/auto-start controls, a **Spotify Connect account card** (always shown on the Spotify chip: one-click Connect / Disconnect, account state pill, expandable custom Client ID editor) and Clear link; media keys via `WM_APPCOMMAND`; auto-hush while the game runs. Local files live under `<store>\music\` with `start.txt` / `fixed.txt`; online links play through one hidden, lazy Microsoft Edge WebView2 host (`<store>\music\webview2`, page assets copied to `<store>\music\web`). Volume, auto-start, source, links and Spotify account fields live in `config\launcher.json` — see [Music](#music--local-files-soundcloud-and-spotify);
- **mods workflow**: Add mod file / Add folder pickers plus window-wide drag-and-drop with overlay, a look-first pending card (Put/Replace & put in, Cancel, base-folder choice, copied/replaced/skipped/kept summary), installed mod list with enable toggle (`.dll`/`.asi` → `.disabled`), Remove to `backups\mods-<stamp>`, untracked single-file mods, and read-only shared `%LOCALAPPDATA%\Suspect\mods`;
- **Saves page scanner** (`SavesScanner.cs`, read-only): Quick scan caps at 5,000 entries / depth 8 and reports save/backup rows, counts and byte totals; Full scan walks the whole store (50,000 entries / depth 16), and the summary notes `cap hit` when a cap stops the walk. Files are classified by path — 16-hex slot folders under `saves\` become save rows, `saves-backup*`/`save-backups` become backup rows, manifests/archives recognized by name (no file-content inspection). Also lists launcher backups and scans a `.zip` archive (Open zip; entry listing only, never extracted) or a folder (Open folder) via `SUSPICION_SCAN_DIALOG_PATH` for tests. Cancel aborts between files, Clear returns to idle; the store data is never modified;
- **Kerosene compatible**: the engine keeps its main module named `suspect-classic.exe` for the whole run (`SUSPECT_HOST_NAME` + `SUSPECT_HOST_NAME_HOLD=1`), and `suspect-classic.exe` ships beside `SuspicionVI.exe` as a hardlink. Under `SuspicionVI.exe`/`suspect-classic.exe`, Kerosene 0.15.5-alpha detects Suspect Classic and its F4 mod menu opens; the launcher sets the env vars when launching the engine. Install `ViceHook.dll` and `Kerosene.asi` together into `%LOCALAPPDATA%\SuspicionVI\mods`. Side effect: ViceHook's automatic save-backup skips `suspect-classic.exe` (it only backs up known runner names) — add `[saves]` `folder=` in `ViceHook.ini` if you rely on it;
- live hardware readout (GPU / VRAM / driver, CPU, RAM, OS, displays) with a neutral "Main reference build" note (built and tuned mainly around RTX 5060 8 GB, Core Ultra 5 225F, 16 GB RAM and Windows 11 — no target-match gate), game-folder picker and live `game_scarlett_master.exe` check, engine log tail and live session state;
- **Models** page (Graphics group) with ten custom `RowSlider` controls for car, foliage and surface polygon detail plus three one-click blends — see [Models page](#models-page--polygon-detail-sliders);
- **extras** rendered over the window: seasonal particles and edge trim (winter snow and frost, spring petals and blossoms, summer rain and surf, autumn leaves) and a draggable pixel-art slime pet that eats particles, grows and explodes — see [Extras](#extras--seasonal-effects-and-slime-pet).

## Requirements

- Windows 11 x64. Engine is compiled for `x86-64-v3` (AVX2).
- NVIDIA RTX 20-series or newer for DLSS Ray Reconstruction (tested on RTX 5060 8 GB, driver 32.0.16.2147).
- GTA VI PC game files at `C:\Games\GTA6` with `game\game_scarlett_master.exe`.
- NVIDIA shader heap profile for `SuspicionVI.exe`: 2048 MiB (NVIDIA DRS). The launcher checks it
  (`SuspicionVI.exe nvprofile --check`, exit 0 = OK). If missing it asks for elevation once and runs
  `SuspicionVI.exe nv-profile --mb 2048 --heap-only --elevated` (UAC prompt), then re-checks.
  The engine's own startup guard shows the same requirement if it is launched directly without the profile.
- Runtime DLL folders beside the exe: Classic uses `dlss\`, `dlssnr\fp8\`, `streamline\`; Native uses the bundled `native\` payload (starter, NVIDIA / AMD / Intel vendor sets, licences). Both are staged locally for builds and are not part of the public source repository.
- **Microsoft Edge WebView2 Runtime** for online music only (SoundCloud / Spotify). It ships with Windows 11 and current Windows 10; the launcher needs nothing else installed (`WebView2Loader.dll` is bundled in the single-file exe). Local music never touches WebView2.
- `C:\Games\GTA6` is only read. Everything we write lives under `%LOCALAPPDATA%\SuspicionVI\` (override with `--store` or `SUSPICION_STORE`).

## Quick start — how to run it (step by step)

**What you need:** Windows 11 x64, your own GTA VI PC game files (default `C:\Games\GTA6` with
`game\game_scarlett_master.exe`), and the release zip. Nothing else — no .NET runtime, no Streamline / DLSS / FSR /
XeSS SDKs, no Visual C++ redistributable, no installer.

1. **Download** `SuspicionVI-3.2.0-win-x64.zip` from the [latest release](../../releases/latest)
   (and optionally `SuspicionVI-3.2.0-win-x64.zip.sha256` or `SHA256SUMS.txt` to verify it).
2. **Extract** the whole zip somewhere you own, for example `D:\SuspicionVI\`. It contains one top-level
   `SuspicionVI\` folder with the launcher, the Native host, the Classic engine and every runtime DLL they need —
   **no GTA VI game files**.
3. **Double-click `SuspicionLauncher.exe`.** No install step. Windows SmartScreen may show "Windows protected your
   PC" because the build is unsigned — click **More info → Run anyway**.
4. **Check the game folder.** The launcher defaults to `C:\Games\GTA6` and shows `Preflight: ready` when it finds
   `game\game_scarlett_master.exe`. If your copy lives elsewhere, click **Configure graphics** / the game-folder
   picker and point it at your GTA VI folder (or pass `--game-dir <path>`).
5. **Pick the engine** in **Play Options** on the Home page: **Native** (default for a fresh store — NVIDIA / AMD /
   Intel) or **Classic** (our `SuspicionVI.exe` fork, NVIDIA only). Both run Fidelity 30 at a 30 fps cap with frame
   generation off.
6. **Press PLAY.** On the first Native run the launcher provisions `%LOCALAPPDATA%\Suspect\native` from the bundled
   `native\` folder (hardlinked when the zip and `%LOCALAPPDATA%` share a volume, copied otherwise; an existing
   install is never overwritten). Native builds its own render cache on first launch, so the very first start can
   take a while before the menu appears — later starts are much faster.
7. **In game:** `F1` opens the Native menu; with the Classic engine `F9` is the performance monitor and `F10` the
   engine settings overlay. Quitting the game returns you to the launcher, which records the session in history.

Classic only — optional: press **Prepare Shaders** before **PLAY** to warm the Classic pipeline cache ahead of time
(in-button progress, click to cancel). Native prepares shaders automatically while the game loads.

### Troubleshooting

| Symptom | Fix |
|---|---|
| SmartScreen "Windows protected your PC" | Unsigned build: **More info → Run anyway**. |
| `Preflight: blocked` / game exe missing | Point the game folder at your own install (`game\game_scarlett_master.exe`). The launcher never bundles game files. |
| UAC prompt on launch | Expected once: the launcher registers the 2048 MiB NVIDIA shader-heap profile for `SuspicionVI.exe` if it is missing. |
| First Native launch sits on a black/loading window | Normal once: Native compiles its render cache on first start. Wait it out; the next launch is faster. |
| Very low FPS | Check **Play Options** shows Fidelity 30 and frame generation is OFF; close background downloads; let the first area finish streaming. See [Limitations and honest notes](#limitations-and-honest-notes). |
| Where is my config / logs? | `%LOCALAPPDATA%\SuspicionVI\` (`config\`, `logs\`, `cache\`, `saves\`). Override with `--store` or `SUSPICION_STORE`. |

### Gallery

| Home — Play, Play Options, Fidelity 30 and live hardware | Models — polygon detail sliders for lower-fidelity cars and foliage |
|---|---|
| ![Home page](docs/media/shot-home.png) | ![Models page](docs/media/shot-models.png) |
| **Native selected** — the default engine for a fresh store | **Prepare Shaders** — warm the Classic shader pipeline before Play |
| ![Native Play Options](docs/media/shot-native.png) | ![Prepare Shaders](docs/media/shot-prepare-shaders.png) |
| **Mods** — drag-and-drop install, enable/disable, backups | **Settings** — launcher, store and appearance |
| ![Mods page](docs/media/shot-mods.png) | ![Settings page](docs/media/shot-settings.png) |

Nothing else needs installing, and you still need your own copy of the GTA VI PC game files — they are not in the
zip. The archive is ~977 MB; the extracted `SuspicionVI\` folder is 66 files / ~1.54 GB (launcher, Native host,
Classic engine, NVIDIA Classic runtime DLLs, the 43-file Native payload covering NVIDIA / AMD / Intel, and the
`VERSION` installer marker the updater reads).

## Store and migration from CompatLab VI

The store folder is **`%LOCALAPPDATA%\SuspicionVI`**. On first run the launcher migrates the previous
`%LOCALAPPDATA%\CompatLabVI` store once, so saves, config, shader cache, mods and logs carry over:

- takes a named mutex (`Local\SuspicionVI.StoreMigration`) so a GUI launch and a CLI call starting together cannot race;
- same volume: a single `Directory.Move` (instant, keeps the multi-GB shader cache intact);
- cross-volume or a locked file: copies into `<store>.migrating` and promotes it to `SuspicionVI` only when the copy is complete, so a half-migrated store never shadows the intact legacy one; a failed copy leaves the legacy folder in place for the next run;
- only runs when `SuspicionVI` does not exist and `CompatLabVI` does; an explicit `--store` or `SUSPICION_STORE` bypasses migration.

Store layout:

```
config\suspect.toml        materialised profile
config\custom.toml         user overrides on top of the preset (when used)
config\launcher.json       last game dir, preset, music/mods prefs
cache\                     shader / pipeline cache (seeded once from the Suspect cache)
data\                      game-persistent data (saves, settings)
logs\                      per-run engine logs + .frames.txt frame-time files
mods\  music\  backups\  screenshots\  reports\
music\web\music.html, music.js         online-music page assets, copied from the exe on first WebView2 use
music\webview2\                        persistent WebView2 profile (embed cookies + Spotify session)
music\spotify-token.dat                DPAPI-protected Spotify tokens (CurrentUser; never in tracked files)
state\progress.json, state\session.json
state\update-check.json                last update check result + ETag cache (6 h TTL)
updates\<version>\                     staged update zip + .sha256 + SHA256SUMS.txt + ready.json
logs\update.log                        update apply log (helper writes here)
```

Cache seeding only happens on an empty cache and writes the marker `cache\.Suspicion-seeded.json`. Source
defaults to `%LOCALAPPDATA%\Suspect\suspect-cache-2`, overridable with `SUSPICION_SEED_CACHE_FROM`; the source is
read-only and `*.lock` files are skipped.

### Environment variables

Launcher: `SUSPICION_STORE` (store root), `SUSPICION_ENGINE` (engine exe override), `SUSPICION_START_PAGE`
(initial page id), `SUSPICION_SEED_CACHE_FROM` (seed source dir), `SUSPICION_PRECOMPILE_STUB=skip|done|fail|hang`
(test-only deterministic Prepare Shaders result, no engine process; `hang` exercises click-to-cancel),
`SUSPICION_PRECOMPILE_TIMEOUT_S` (Prepare Shaders child timeout in seconds, integer 1–86400, default 1800),
`SUSPICION_PAINT_LOG` (paint diagnostics),
`SUSPICION_FX_LOG` (slime event log for the harness), `SUSPICION_MUSIC_HOST=off` (disable the WebView2 music
host for tests), `SUSPICION_SPOTIFY_CLIENT_ID` (own Spotify dashboard app ID: valid 1–64 letters/digits overrides
saved settings and uses loopback redirect `http://127.0.0.1:8000/callback`; `off`/`none`/`0` disables the built-in
one-click ID so the effective ID falls back to a saved custom ID, else none; empty/invalid values are ignored),
`SUSPICION_SPOTIFY_AUTH_STUB=premium|free|denied|fail|network|timeout|invalid_client|rate-limited|limited` (replace
the browser Spotify sign-in with a deterministic 250 ms stub for tests; `rate-limited`/`limited` return a connected
but API/SDK-limited account), `SUSPICION_SCAN_DIALOG_PATH` (folder/zip picker seam for the
Saves scanner).
Updater: `SUSPICION_UPDATE_DISABLE=1` (disable the updater: button hidden, no startup check; `true`/`yes`/`on`
also accepted), `SUSPICION_UPDATE_FEED=<http(s) URL | JSON path | off>` (override the release feed for tests;
`off`/`none`/`0`/`disabled` disables updates like `DISABLE`), `SUSPICION_UPDATE_AUTOCHECK=0` (skip the once-per-launch
check; `false`/`off` also accepted), `SUSPICION_UPDATE_CHECK_TTL_MIN=<minutes>` (auto-check cache TTL, integer
0–525600, default 360 = 6 h), `SUSPICION_UPDATE_DIR=<path>` (staging root override, default `<store>\updates`),
`SUSPICION_UPDATE_NO_RELAUNCH=1` (apply helper does not relaunch the launcher; harness/tests).
Engine bare launch: `SUSPICION_GAME_DIR`, `SUSPICION_CONFIG`, `SUSPICION_PROGRESS`, `SUSPICION_CONSOLE`.
Build: `SUSPICION_SOURCE_COMMIT` (embedded source commit string in the engine binary).

## Updating

Release installs update themselves in-app. The updater only activates for a release install — a folder that holds
`SuspicionLauncher.exe`, `SuspicionVI.exe` and the `VERSION` marker from the release zip; a local
`build\publish` copy hides the updater completely.

- **Top-right `Check updates` button** (all pages, left of the preset pill). States: `Check updates` → `Checking…`
  → `Up to date` (briefly, then back to `Check updates`) / `Update <ver>` / `Downloading <pct>%` / `Verifying…` /
  `Restart to update` / `Restarting…` / `Update failed`. Hidden when the updater is disabled.
- **Home banner** appears only when there is something to act on: `Update <ver> is available — download <size> GB`
  (Download / dismiss), live download progress with MB/s and Cancel, `Verifying update <ver>…`,
  `Update <ver> is ready — restart to install` (Restart & update / dismiss), and `Update failed — <reason>`
  (Retry / dismiss). The banner pushes the Home content down instead of overlapping it.
- **Startup check:** one quiet check per launch, cached for 6 hours in `<store>\state\update-check.json`
  (`SUSPICION_UPDATE_AUTOCHECK=0` disables it; a manual click always queries the feed again). Feed =
  the GitHub API `releases/latest` feed for the public `suspicion-vi` repository; unauthenticated GitHub allows 60 requests/hour
  per IP, so an exhausted limit shows `GitHub rate limit reached — try again after <time>.` instead of failing blind.
- **Download:** the release zip (~1.0 GB, `SuspicionVI-<ver>-win-x64.zip`) streams to
  `<store>\updates\<version>\` with live progress and Cancel (partial `.part` deleted). Requires ~4 GB free on the
  install drive; the store needs headroom for the staged zip. `SUSPICION_UPDATE_DIR` overrides the staging root.
- **Verification before anything is installed:** the zip SHA-256 must match both the release API asset `digest`
  and the `.sha256` sidecar asset (hash lines in the release notes are never parsed), then the archive is opened
  safely (single `SuspicionVI\` root, no `..`/rooted/link/extra entries) and every file is compared against
  `SHA256SUMS.txt`. Any mismatch discards the download and leaves the current install untouched. There is **no
  Authenticode signing** on these builds — trust is TLS plus these SHA-256 hashes.
- **Restart & update:** the launcher starts the update helper (`--update-apply`), exits, and the helper waits for
  it, swaps the install folder (old folder renamed aside, verified folder moved into the same path and folder name,
  rollback on failure, cleanup on the next start), relaunches the launcher, and removes the staged files. The store
  (`%LOCALAPPDATA%\SuspicionVI` — saves, config, mods, cache) and `C:\Games\GTA6` are never touched. Log:
  `%LOCALAPPDATA%\SuspicionVI\logs\update.log`.
- **Blocked states:** installing is refused while the game, Native session or Prepare Shaders is running
  (`Close the game first to install the update.`); another launcher or engine running from the install folder must
  be closed; a read-only install folder shows `This folder is read-only — download the update manually from the
  release page.` Use the [latest release](../../releases/latest) zip as the manual fallback; extracting it over the
  existing folder keeps the store.
- **CLI:** `--check-updates [--json]` is read-only (no store reads/writes, no cache) and exits `0` up to date,
  `10` update available, `1` check failed/disabled, `2` bad arguments. `--update-download [--json]` stages and
  verifies the latest release into `<store>\updates\<version>\` and writes `ready.json`; `--update-apply` is the
  helper entry point the launcher invokes (see below).

## Using the launcher

Double-click `SuspicionLauncher.exe` (no arguments opens the GUI). See the UI section above for the
midnight-glass shell, 22 pages (including Models), music player, mod workflow and extras.

### Health, history and backup tools

- **Launch preflight** — Home shows `Preflight: ready` or `Preflight: N warnings — see Diagnostics`; the same
  checks (game exe present, custom TOML parse, `mods.json` integrity, ≥ 1 GiB free disk, writable store) run
  before every launch/benchmark and blocking checks stop the launch with a status message instead of a dialog.
  CLI: `--preflight [--json]` (exit 1 when blocked).
- **Session and playtime history** — each completed run appends a line to `state\sessions.jsonl`
  (`startedUtc`, `endedUtc`, `seconds`, `preset`, `kind` = `play`|`benchmark`, `exit`); Home shows
  `Played 2h 14m · 9 sessions`. The file rotates to its newest 500 entries past 500 lines / 128 KiB and write
  failures never block a launch. CLI: `--sessions [--json]`.
- **Log triage digest** — the Diagnostics log card shows `Log: N errors · M warnings · K shader/pipeline · L mod
  lines — top: <first finding>` computed from the newest engine log (256 KiB tail, 20 000 lines max, top 3
  findings). CLI: `--log-digest [--json]`.
- **Mod conflict scanner** — the Mods hero counts game-relative files claimed by two or more installed mods,
  and each affected row shows an amber `CONFLICT` pill; matching is case-insensitive and separator-normalised.
  CLI: `--mods-conflicts [--json]`.
- **Settings backup and rollback** — Settings → Launcher behaviour has `Back up settings` (writes the current
  `config\launcher.json` to `config\backups\launcher-<timestamp>.json`, newest 10 kept) and `Restore last
  backup` (two-click arm within 5 s; walks newest→oldest for the first valid backup, then re-applies season,
  mods and music settings). Restoring never touches `state\music` or logs.

### Play Options — Classic and Native engines

Home / Play has a left-gutter **PLAY OPTIONS** block above the hero chips: an engine switch **Native | Classic**
and one larger hint for the selected engine (`Classic: NVIDIA only` or `Native: NVIDIA / AMD / Intel`). The
engine persists in `config\launcher.json` as `EngineMode` (`"native"` default on a fresh store with no
`launcher.json`; a legacy store keeps `"classic"`, and `"classic"` is the property fallback); the switch is
disabled while a session is starting or running, and switching engine never writes any engine file — only
PLAY / `--play` / `--write-config` does. The gutter has **no frame-generation row**. `FrameGenEnabled` (off by
default, persisted in `config\launcher.json`) has a GUI writer: the **Frame generation 2x** master toggle at the top
of the Graphics → NVIDIA **Frame generation** card (`tg:graphics.frame_generation`) and the clickable Home hero
**FRAME GEN ON / OFF** chip (`home:frame-gen-toggle`); CLI `--frame-gen on|off` still overrides it for one run. The
rest of that card (`seg:graphics.fg_backend`, `seg:graphics.fg_multiplier`, `tg:nv.frame_warp_with_fg`,
`seg:graphics.fg_camera`) edits Classic profile keys in `config\custom.toml` only.

- **Classic** — our `SuspicionVI.exe` fork of Suspect Classic 3.1.0: **NVIDIA only** (GTX 16 / RTX 20+,
  AVX2), runs `fidelity30.toml` with the F10 overlay. Benchmark is Classic-only.
- **Native** — the upstream **Suspect Native** starter at `%LOCALAPPDATA%\Suspect\native\suspect-native.exe`
  (**NVIDIA / AMD / Intel**, DX12 FL 12_0 / SM 6.6, own F1 menu). The release zip bundles the starter, its
  `suspect-native.json`, `SDL3.dll`, the NVIDIA (`nvidia\`, `dlss\`, `streamline\`), AMD (`fsr\`), Intel (`xess\`)
  vendor sets, `mfg\`, `D3D12\` and all licences under `native\`; on first use the launcher seeds the default
  root from that folder (hardlink or copy, never overwriting existing files, skipped when `SUSPICION_NATIVE_ROOT`
  is set) and creates a default profile `home\data\7952987A\` when none exists. The launcher starts `suspect-native.exe run
  <game exe> --console series-x` from the native root with `SUSPECT_NATIVE_HOME=<root>\home`,
  `SUSPECT_NATIVE_GAME_DIR`, `SUSPECT_NATIVE_CACHE_DIR=<store>\native-cache`, `SUSPECT_NATIVE_UPDATE_CHECK=0`,
  `SUSPECT_NATIVE_PRELOAD_WINDOW=0` (plus `SUSPECT_NATIVE_MODS_DIR` / `SUSPECT_NATIVE_NO_MODS=1` honouring
  `--no-mods`), strips inherited `SUSPECT_*` / `VISE_*` / `VICTORY_*` / `SUSPICION_*`, and follows the generated
  runtime `<root>\native\suspect-native.exe` (parent/helper-filtered like upstream `native.rs game_among`, so
  first-start pipeline-compile helpers are never mistaken for the game). Missing starter or profile fails closed
  with `Native engine not found: …` / `Native profile not initialised under …`; there is no silent Classic
  fallback. Stop, or closing the launcher, kills the runtime tree and the starter tree while it is still alive.
- **Fidelity 30 on both engines** — 30 fps cap, high-fidelity graphics, frame generation off. On Native the
  launcher writes Fidelity 30 to the resolved profile `<root>\home\data\<8-hex>\settings.ini` (`[picture]`:
  `frame_rate=30`, `frame_generation=off`, `upscaler=dlss` on RTX else `fsr` (Intel uses FSR for upscaling
  because Native frame generation rejects XeSS as the upscaler, and keeps `xess` only as the `frame_generator`
  backend), `upscaler_mode=quality`, `ray_tracing=hardware`
  on RTX else `off`, `ray_reconstruction=on` on RTX only, `reflex=boost` on NVIDIA only, `motion_blur` /
  `vignette` / `aim_vignette=off`, `dlss_preset` / `rr_preset=default`, `neural_rendering=off`; `[untested]`:
  38 non-vehicle quality keys from the research map) and `menu_style.ini` (`console=series-x`, `tearing=0`,
  `aniso=16`). No `vehicle_*` key is ever written. Writes take a named mutex, back up each changed file to
  `<store>\backups\native-<profile>-settings-<stamp>.ini` / `native-<profile>-menu-style-<stamp>.ini`,
  replace atomically (temp + move), preserve BOM/CRLF,
  comments and unrelated keys/sections, skip byte-identical rewrites, and refuse while the game or
  `suspect-native.exe` is running. `--plan` never writes Native files. The offline key map lives in
  `logs\native-classic-research.md`; the contract in `logs\play-options-design.md`.
- **Frame generation (2x)** — off by default on both engines and never needed for the 30 fps cap (the real cap
  stays 30; displayed frames double to 60). Turn it on with the **Frame generation 2x** toggle in Graphics →
  NVIDIA (Frame generation card) or click the Home hero **FRAME GEN** chip; both write `FrameGenEnabled` to
  `config\launcher.json`, which is the single source of truth for the next PLAY (CLI `--frame-gen on|off` is a
  run-only override). On **Native**, Play writes `frame_generation=2x` plus `frame_generator=dlss` (RTX) / `fsr`
  (AMD/other) / `xess` (Intel) to the profile's `settings.ini` and also exports `SUSPECT_NATIVE_FRAME_GENERATION=2x`
  and `SUSPECT_NATIVE_FRAME_GENERATOR=<backend>` at launch so a stale INI value cannot turn it off; the game log
  confirms with `Streamline: frame generation on, 2x (ok)` (the runtime idles FG in menus and when another window
  is in front, and resumes it in world). On **Classic**, `FrameGenEnabled` applies as an in-memory effective-TOML
  override for that run (`fg_backend="dlss_ngx"`, `fg_multiplier="2x"`; `suspect.toml` on disk is unchanged), while
  the card's `fg_backend` / `fg_multiplier` rows remain the Classic-only `custom.toml` profile keys.
- Test hook: `SUSPICION_NATIVE_ROOT` overrides the Native root for harness/CLI tests only (provisioning is
  skipped while it is set); `SUSPICION_NATIVE_DEFAULT_ROOT` redirects only the default root path for
  provisioning tests; `--engine-mode classic|native` and `--frame-gen on|off` override the saved Play Options for
  one run and are never persisted.
  `--native-runtime-selftest` runs the Native parent/helper matching self-test (26 upstream tuples).
- **Prepare Shaders** — Classic-only button in the Play gutter (`home:prepare-shaders`, `(276, 344, 168, 28)` at
  both 1360×880 and 1240×850) under the engine hint; disabled in Native (caption `Native prepares shaders
  automatically — Play shows progress.`), while busy, running, or preparing. It warms the Classic pipeline cache
  by seeding the cache if empty, then running `SuspicionVI.exe precompile --cache-dir <store>\cache
  --skip-missing-catalog` (plus `--settings <store>\data\7952987A\settings.ini` when present), mirroring Classic
  Play's environment and mods/overrides. A progress bar with percent lives inside the button; hovering swaps the
  label to `Cancel` and clicking (`home:prepare-shaders-cancel`) kills the precompile process tree (next run
  resumes from warm records). The result caption sits underneath (progress with `— click to cancel`, done,
  already warm, cancelled, skipped no catalog, failed); no modal dialogs. Closing the launcher kills the
  precompile tree. No pipeline catalog yet → run Classic once first.

### Music — local files, SoundCloud and Spotify

The rail's music key opens the music box. Three **source chips** at the top switch the player between
**Local**, **SoundCloud** and **Spotify** (only one source plays at a time; the choice persists as
`MusicSource` in `config\launcher.json`). Local files behave exactly as before; the two online sources
share one link field, one status row and one hidden audio engine.

**Local** — *Choose song* copies an audio file into `<store>\music\`, with Remove, start-at (`m:ss` or
seconds) and Auto-start. Media keys work, and the launcher fades local music out while the game runs.
Tracks live under `<store>\music\` with `start.txt` / `fixed.txt`.

**SoundCloud** — pick the SoundCloud chip, paste a track or playlist link and press **Load** (or Enter):

- accepted: `https://soundcloud.com/<artist>/<track>` (up to three path segments, optional `?si=` or
  `utm_*` tracking parameters, `www.`/`m.` hosts), and short share links `https://on.soundcloud.com/<id>`
  (the launcher follows the redirect — max 5 hops, 8 s — and stores the resolved canonical `soundcloud.com`
  path, because the SoundCloud widget 404s on unresolved short links; a failed resolve shows a status asking
  for the full link and keeps the short link in the field for editing);
- rejected (status line, current link untouched): anything not `https://`, other hosts, `http://`,
  `javascript:`, whitespace, links over 512 characters, unknown query parameters;
- playback runs the SoundCloud widget inside a hidden WebView2 page; no SoundCloud account or API key is
  used. *Clear link* forgets the saved link (`MusicExternalUrlSoundCloud`).

**Spotify** — pick the Spotify chip, paste a link and press **Load**:

- accepted: `https://open.spotify.com/<track|album|playlist|episode>/<22-char id>` (also
  `play.spotify.com`, `/intl-xx/` prefixes, optional `?si=`) and `spotify:<kind>:<id>` URIs
  (`show` links are not accepted yet because the embed/SDK form is unverified);
- without a connected account the link plays the **30-second embed preview** (`open.spotify.com/embed/`);
- the **SPOTIFY ACCOUNT** card is always drawn under the link row on the Spotify chip, with a state pill
  (**NO CLIENT ID** amber no dot, **READY** cyan no dot, **CONNECTING** cyan dot, **CONNECTED** green dot,
  **LIMITED** amber dot) and one actionable button: **Connect Spotify** (Ready), `Connecting...` (disabled),
  `Connected · <name>  —  Disconnect` (Connected) or `Limited  —  Disconnect` (Limited); the No Client ID
  button is a disabled **Connect Spotify**. The built-in one-click view is collapsed (no Client ID box):
  1. **One-click built-in sign-in.** By default **Connect Spotify** uses the shared public desktop Client ID
     (`65b708073fc0480ea92a077233ca87bd`, the shared librespot/keymaster id) with Authorization Code + PKCE
     (S256, no client secret) on a `127.0.0.1` loopback listener, path **`/login`** (preferred port 8898, any
     free loopback port if busy), and opens the Spotify sign-in page in the default browser. Tokens are stored
     DPAPI-protected for the current Windows user in `<store>\music\spotify-token.dat` (never in tracked
     files), tagged with the `ClientId` that minted them.
  2. **Optional own Client ID.** Click **Use your own Client ID** on the card to expand the editor; paste your
     dashboard app's Client ID (1–64 letters/digits) and press **Save** (or Enter; Esc cancels). In the
     Spotify developer dashboard add the redirect URI **`http://127.0.0.1:8000/callback`** exactly (explicit
     port, no trailing slash, `127.0.0.1` — `localhost` is rejected by Spotify). Custom IDs use loopback path
     **`/callback`** (preferred port 8000; any free port if busy) and the same PKCE flow; the app also needs
     your account added under its User Management list (dashboard Development Mode user limit applies — check
     the dashboard counter). The saved ID persists as `SpotifyClientId` in `config\launcher.json`;
     **Hide Client ID** collapses the editor and **Use built-in one-click ID** clears the custom ID, collapses
     the card and returns to the built-in ID. Invalid non-empty input shows
     `Client ID should be 1-64 letters or digits.`; saving an effective change shows
     `Client ID saved — press Connect Spotify.` (and cancels any pending sign-in, deletes the token and clears
     cached name/Premium); clearing shows `Client ID cleared — using built-in one-click sign-in.`, or with the
     built-in disabled `Client ID cleared — paste a Client ID to connect.`
  3. **Precedence and `SUSPICION_SPOTIFY_CLIENT_ID`.** Effective ID = valid env override > valid saved custom ID
     > built-in. A valid 1–64 letter/digit env value pins that ID (`/callback`, preferred port 8000; the custom
     field and toggle are hidden). **`off` / `none` / `0`** disables the built-in one-click ID: the effective ID
     is a saved custom ID if present, else there is none — the card shows **NO CLIENT ID** in its expanded
     layout, Connect stays disabled, and the custom field + Save stay visible so an ID can be saved (card moves
     to Ready) or cleared (back to No Client ID). With env-off the toggle is hidden. Empty or invalid env values
     are ignored; any ID equal to the built-in ID is treated as built-in.
  4. **Connected / Limited.** After sign-in the launcher calls `/me` (and probes it on startup when a token is
     restored). HTTP 200 → **CONNECTED**: a **Premium** account gets full playback through the Spotify Web
     Playback SDK (`streaming` + playback scopes); a **Free** account, or an app without Premium, keeps the
     30-second embed preview and the status line `Full Spotify playback needs Premium — playing preview.`
     HTTP 429, or an SDK registration/play failure while connected → **LIMITED**: connected for embed previews
     but Web API/SDK playback is rate-limited; the launcher skips priming the SDK and keeps the embed. Built-in
     ID shows `Spotify limited the built-in Client ID — paste your own Client ID for in-app playback.`; custom
     ID shows `Spotify is rate-limiting this Client ID — wait a moment or paste your own Client ID.`
  5. **Disconnect** cancels any pending sign-in, deletes the token, clears name/Premium/limited flags and
     returns the card to **Ready** (or **No Client ID**); the effective Client ID is unchanged.
     `SpotifyPremium` / `SpotifyDisplayName` persist in `config\launcher.json`; an expired in-session token
     shows `Spotify session expired — reconnect.` and drops back to embed mode; a corrupt or missing token file
     found at startup is discarded silently (stale name/Premium cleared) and the account card returns to
     **Ready** / **No Client ID**; *Clear link* forgets `MusicExternalUrlSpotify`.
  6. Status copy for sign-in failures: cancelled `Spotify sign-in was cancelled.`; timeout
     `Spotify sign-in timed out — if Spotify showed an error page, paste your own Client ID and try again.`;
     rejected app id `Spotify rejected the Client ID — use your own Client ID.`; network
     `Can't reach Spotify — check your connection.`; permissions `Spotify refused the requested permissions.`;
     expired grant `Spotify sign-in expired — press Connect Spotify again.`; browser launch failure
     `Could not open the browser for Spotify sign-in.`; rate limit
     `Spotify is rate-limiting this Client ID — wait a moment or paste your own Client ID.`; other failures
     `Spotify sign-in failed. Try Connect again.`; refusals `Spotify sign-in was refused.`
- **Legacy `SpotifyClientId` + token binding:** older builds stored a manual Client ID in
  `config\launcher.json`. On startup a saved value equal to the built-in ID normalizes to `null`; any other
  valid saved value is preserved as the active custom ID. Token reconciliation compares the token's `ClientId`
  with the effective ID: a mismatch (or a legacy token with empty `ClientId` when the saved custom ID differs
  from the effective ID) deletes the token and clears cached name/Premium; a legacy empty-`ClientId` token is
  kept only when the saved custom ID equals the effective ID.
- The 30-second embed preview reports no track/author metadata (Spotify's embed API exposes none), so the box
  keeps the default `Spotify` label for previews; SoundCloud and the Premium Web Playback SDK report real titles.

**Online engine** — one hidden 1×1 Microsoft Edge WebView2 control (never shown over the UI) is created
**only** when an online source is selected or the box is opened on one; cold start on Local never
creates `<store>\music\webview2`, copies the page assets (`<store>\music\web\music.html` + `music.js`,
embedded in the exe) or spawns `msedgewebview2.exe`. The page lives on the virtual host
`https://music.local` and injects only three external scripts from code: SoundCloud's widget API, Spotify's
embed iFrame API and the Spotify Web Playback SDK (the page also exposes a `window.__suspicionMusic` debug
hook on that host-only origin). The control denies all permission requests, blocks top-level navigation to
anything but `music.local`, and cancels new-window requests. Closing the music box leaves online audio
playing; the host is disposed on launcher exit. Online music pauses while the game runs and resumes only
if it was playing. Local files never require WebView2; the online sources need the **Microsoft Edge
WebView2 Runtime** (present on Windows 11; the launcher shows `Online sources need the Microsoft Edge
WebView2 Runtime.` if it is missing or the host fails). A crashed host can be recreated once by reopening
the box. The WebView2 profile (embed cookies, Spotify session) persists under `<store>\music\webview2\`.

**Offline / test seams** (inert unless set): `SUSPICION_MUSIC_HOST=off` suppresses the WebView2 host
entirely (the account card and one-click stub Connect still work; online playback shows the runtime-missing
status), `SUSPICION_SPOTIFY_CLIENT_ID` overrides the built-in/saved Client ID (valid custom ID → `/callback`,
preferred port 8000; `off|none|0` disables the built-in ID), and
`SUSPICION_SPOTIFY_AUTH_STUB=premium|free|denied|fail|network|timeout|invalid_client|rate-limited|limited`
replaces the browser sign-in with a deterministic 250 ms stub so the account state machine can be exercised
without network (`rate-limited`/`limited` save a token and report a connected-but-limited account).

### Models page — polygon detail sliders

Graphics → **Models** (`models` page id, under Graphics alongside Graphics, Display and NVIDIA) is our own
polygon-detail page for people who would rather spend frames on looks. Ten custom-drawn sliders sit in three
cards — Vehicles, Surface detail, and World / foliage / distance — plus an estimated-load gauge and three
one-click blends. Every slider snaps to engine-valid tokens and writes its real key into `config\custom.toml`
through the launcher's custom-config overlay (nine keys in `[raw_block]`, one in `[graphics]`); the Fidelity 30
preset file stays untouched and `UseCustomConfig` is switched on. Dragging writes and persists each snapped value
live; the page refreshes on the change. The 30 fps cap, upscaler and frame-generation keys are never touched.
The hero carries a **restart required** badge: geometry keys apply on the next engine start.

| Card | Key | Section | Tokens (labels) |
|---|---|---|---|
| Vehicles | `vehicle_lod_bias` | `raw_block` | `-1`, `-0.5`, `0`, `0.5`, `1` (Lowest … Maximum) |
| Vehicles | `vehicle_hd_count` | `raw_block` | `0`, `1`, `2`, `3`, `4`, `6`, `8` (Off, 1 car … 8 cars) |
| Vehicles | `small_cull_threshold` | `raw_block` | `4`, `2`, `1`, `0.5`, `0` (Cull most … Keep all) |
| Surface detail | `tessellation` | `raw_block` | `low`, `medium`, `high`, `ultra` |
| Surface detail | `fur_display_quality` | `raw_block` | `low`, `medium`, `high`, `ultra` |
| Surface detail | `water_tessellation_quality` | `raw_block` | `low`, `medium`, `high`, `ultra` |
| World, foliage & distance | `tree_quality` | `raw_block` | `low`, `medium`, `high`, `ultra` |
| World, foliage & distance | `imposter_quality` | `raw_block` | `low`, `medium`, `high`, `ultra` |
| World, foliage & distance | `lod_scale` | `graphics` | `0.25`, `0.5`, `0.75`, `1`, `1.5`, `2`, `4` (0.25× … 4×) |
| World, foliage & distance | `grass_lod` | `raw_block` | `0.25`, `0.5`, `0.75`, `1`, `1.5`, `2`, `4` (0.25× … 4×) |

- **Estimated model load** — a relative 0–100 heuristic from weighted slider positions (LIGHT / BALANCED /
  HEAVY / EXTREME). Scene, resolution and VRAM still decide the real frame cost.
- **Quick blends** write all ten keys at once through one batch custom-profile edit:
  - **30 FPS safe** — Fidelity 30 baseline (`-1, 2, 1, medium, medium, 0.75, 0.75, high, medium, high`). Matches
    the preset, so `config\custom.toml` is removed and `UseCustomConfig` returns to false.
  - **Showcase** — `0.5, 6, 0.5, high, high, 1, 1, high, high, high`.
  - **Max polygons** — `1, 8, 0, ultra, ultra, 2, 2, ultra, ultra, ultra`.
  (Order is the slider order in the table above.)
- **Open TOML editor** opens the full custom-config editor for everything else.

### Extras — seasonal effects and slime pet

Two optional ambiences drawn above page content and below the music box / drop overlay. Both are **on by
default** and persist in `config\launcher.json` as `SeasonalFx` and `SlimePet`. **Settings → Extras** has the two
toggles (`tg:extras.seasonal`, `tg:extras.slime`) and four slime tint swatches (`extras:slime-color:0..3` →
`SlimeColor`). When a toggle is off its overlay, hit box and animation stop; with both off `AnimateExtras` returns
false and the idle window is static (the harness asserts identical idle screenshots). Extras are not drawn while
the TOML editor is open or the mod drop overlay is active, and particle pops / slime hit-testing are disabled
while the callsign name editor is open; hover overlays skip `slider:` and `fx:` hits.

**Seasonal effects** pick the season from the local clock's month; **Settings → Extras** also has a five-way
season selector (`extras:season:0..4` → `auto|winter|spring|summer|autumn`, persisted as `SeasonMode` in
`config\launcher.json`). A pinned season overrides the clock for the launcher chrome/background/accent tint and is
passed to the engine as `SUSPICION_SEASON` + `SUSPICION_SEASONAL_FX=1` on the next launch (`auto` uses the local
month; env `SUSPICION_SEASON` still overrides for testing: `winter`/`spring`/`summer`/`autumn`, aliases
`dec`/`snow`, `mar`/`petals`, `jun`/`rain`, `sep`/`leaves`):

| Season | Months | Particles (area-scaled cap) | Window edge | Slime accessory |
|---|---|---|---|---|
| Winter | Dec–Feb | drifting snowflakes (up to 168) | frost rim and icicles on top, snow bank along the bottom, frost on both sides, pinpoint sparkles | red/cream scarf + stepped Christmas hat with white brim and pompom |
| Spring | Mar–May | drifting blossom petals (up to 110) | grass along the bottom, flowering vines climbing both sides, blossoms along the bottom and top corners | pixel sunglasses (pink glints) |
| Summer | Jun–Aug | rain streaks (up to 150) | gold rim on top, animated surf/wave bank along the bottom, water drops on both sides | pixel sunglasses (gold glints) |
| Autumn | Sep–Nov | tumbling leaves (up to 100) | warm rim on top, layered amber/rust/brown brush along the bottom, leaves down both sides | amber/gold striped scarf with fringe |

Particles live in fixed-size arrays in logical (DPI-independent) coordinates. When a particle touches the mouse
pointer it **pops** — a small spark burst (5 sparks for snow, 4 otherwise) and the particle restarts at the top.
Cursor hit radius is 9 px for rain and `8 + size` px for the other kinds. The edge trim is cached per
size/season/DPI, non-interactive, and changes with the season. Particles that drift into a living slime are
eaten instead of popped (slime check runs first).

**Slime pet** is a crisp pixel-art blue slime (nearest-neighbour, 16×8 sprite at 4 px cells, up to ~4.6 px when
grown): stepped head, wide lower band with a longer middle foot, square dark eyes with white glints, and a white
highlight above the eyes (body rows draw one cell below the anchor so the winter hat, scarf and glasses stay
aligned). It is drawn above page content with a soft squash-stretch breathing idle, a springy settle after a
drop or respawn, periodic blink and a pixel shadow. Its only interactive region is the `fx:pet` hit rect
(88×98 logical px around the slime, covering the sprite and seasonal gear); everything else passes through to
the page. The slime's home is a pixel-art tray drawn behind it at the bottom-left of the client content
(10 px right of the sidebar, 10 px above the status bar; 124×104 px, re-anchored on resize). Persisted
`SlimeX` / `SlimeY` are ignored — the slime always starts and respawns inside the tray, and is clamped inside
the content area while dragged.

- **Box**: the tray is a crisp pixel-art frame — drop shadow, steel rim, dark floor, lit top lip and corner
  rivets — drawn behind the slime and its splat, and moves with the window on resize.
- **Drag** with the left mouse button: follows the cursor clamped inside the window. While held it runs a jelly
  warp driven by pointer speed (up to ±26% width / ∓18% height squash-stretch plus a small rock) and wobbles
  while shaken.
- **Release always falls**: there is no in-place soft placement. A drag release that is not a flick drops
  straight down under gravity 1500 px/s², passes through the tray and hits the client floor (or wall), splats
  and respawns in the tray. A plain click with no drag arms a 0.38 s drop timer so double-click can still pop
  it in place first. A capture steal/focus loss also drops it immediately from its current spot.
- **Throw**: releasing while moving above 260 logical px/s (at least 12 px of travel, released within 0.22 s of
  the last move) launches the slime along the release direction at the pointer velocity ×1.2, or at a minimum
  launch speed of 420 px/s when the flick is softer, capped at 1500 px/s per axis. Gravity 1500 px/s²,
  a velocity-aligned stretch and pixel droplets peel off its trail. It flies until it reaches
  the outer window edge (wall, ceiling or floor of the full client window; the sidebar/top/status bars are not
  walls). A modest 40–80 px flick throws.
- **Wall splat**: wall contact logs `wall:<side>`, explodes the slime at the contact point and paints a
  pixel-splatter decal over that surface — a wet stacked core plus 96 palette-tinted drops around the impact
  (98×172 px spread on vertical walls, 190×84 px on floor/ceiling, clamped to the full client window so
  edge/corner impacts splat right into the corner), with thin gravity drips and glints. The splat stays visible
  for 3.8 s, fading over the last 0.9 s, while the burst sparks and seasonal flash play once. The slime then
  regenerates **back in the tray**, landing with a spark burst and a squash-stretch settle.
- **Shake**: while dragging, every horizontal direction reversal with at least 14 logical px accumulated in the
  prior direction adds to the shake meter (up to 9). Reaching 9 **explodes** it from where it was shaken in a
  full-window **slime burst**: 120 pixel droplets spray out in every direction under gravity, 96 tinted splat
  blobs fly from the pet out to the window edges (dense near it, most with downward drips), and a much larger
  wet core pops around the pet. The decal lingers for 3.8 s (fading over the last 0.9 s) before the slime
  respawns. The shake meter decays after 1.4 s without shaking; short or weak shakes leave it alive.
- **Double-click**: pops it in place (`e.Clicks >= 2`, plus a 0.38 s two-click fallback that cancels the 0.38 s
  click-drop timer).
- **Right-click**: explodes it immediately. Clicks on the respawn puddle or a mid-flight slime are swallowed.
- **Explosion (the twist)**: 48 pixels of palette and seasonal sparks, 12 seasonal particles burst from the top
  edge, and a full-window tinted flash ripple — the slime spends its season's colour across the window. A shake
  burst splats the whole area around the pet (above) and respawns in the tray; a plain pop
  (double-click/right-click) leaves a collapsing puddle for 4 s (reforming from 3.2 s) and respawns in the tray;
  a throw or drop splats at the wall/floor (above) and also respawns in the tray. `SlimeExplosions` increments
  once per pop (capped at 9999).
- **Eating**: a seasonal particle touching a living slime is eaten — spark pair, `SlimeEaten` +1 (saved on a 3 s
  debounce), growth +0.14 capped at 1.0 (decays 0.04/s). Growth enlarges the pixel cells, so a well-fed slime
  is noticeably bigger.
- **Seasonal accessories**: warm seasons (Spring/Summer) get pixel sunglasses with tinted reflection glints;
  Winter gets a red/cream striped scarf with hanging fringed tail plus a stepped red Christmas hat with white
  brim and pompom; Autumn gets an amber/gold striped scarf with fringe.
- **Tints** (`SlimeColor` 0..3): blue (default), pink, cyan, gold. Each palette has nine tiers (body, shade, top
  light, ink, mid, deep, feet, shine, pale) used for the body, puddle, burst and sparks.
- Saved state in `config\launcher.json`: `SeasonalFx`, `SlimePet`, `SlimeColor`, `SlimeExplosions`,
  `SlimeEaten`. Legacy `SlimeX` / `SlimeY` values are ignored and never written.
- Optional test hook: set `SUSPICION_FX_LOG` to a file path to append `pop:<kind>`, `eat`, `shake:<n>`, `throw`,
  `drop` (release fall), `wall:<side>`, `explode`, `burst` (heavy shake) and `respawn` events (used by the UI
  click-test harness; silent when unset).

### Command line (same exe)

```
SuspicionLauncher.exe                          Open the launcher window
SuspicionLauncher.exe --play [options]         Write config, seed cache if empty, check shader heap, start SuspicionVI.exe, wait for exit
SuspicionLauncher.exe --plan [options]         Print what --play would run, without launching
SuspicionLauncher.exe --gpu [--json]           Print live hardware facts
SuspicionLauncher.exe --preflight [--json]     Run launch health checks; exit 1 when a blocking check fails
SuspicionLauncher.exe --native-runtime-selftest Check Native runtime parent/helper matching (upstream tuples)
SuspicionLauncher.exe --sessions [--json]      Print playtime totals and up to the last 10 recorded runs
SuspicionLauncher.exe --log-digest [--json]    Print counts + top findings for the newest engine log
SuspicionLauncher.exe --mods-conflicts [--json] List game files claimed by two or more installed mods
SuspicionLauncher.exe --check-updates [--json] Check GitHub for a newer release (exit 10 = update available)
SuspicionLauncher.exe --update-download [--json] Download, verify and stage the latest update in the store
SuspicionLauncher.exe --update-apply --target <dir> [options] Apply a staged update (update helper)
SuspicionLauncher.exe --list-presets           List built-in presets
SuspicionLauncher.exe --write-config           Write the selected preset to the store's config\suspect.toml
SuspicionLauncher.exe --version                Print launcher version (SuspicionLauncher 3.2.0 (Suspicion VI))
SuspicionLauncher.exe --help                   Print usage

Options:
  --preset <id>        fidelity30 (default) or fidelity30-nocap
  --game-dir <path>    GTA6 folder or its game\ subfolder (default C:\Games\GTA6)
  --engine <path>      Override SuspicionVI.exe (default: beside the launcher, then SUSPICION_ENGINE, then parent dir)
  --store <path>       Override store root (default %LOCALAPPDATA%\SuspicionVI)
  --no-seed-cache      Do not copy the existing reference shader cache on first run
  --no-mods            Start with SUSPECT_NO_MODS=1 and no mods folder
  --detach             With --play: return right after starting the engine
  --engine-mode <mode> classic (SuspicionVI.exe, NVIDIA only) or native (Suspect Native, NVIDIA/AMD/Intel); run-only
  --frame-gen <on|off> Frame generation 2x (experimental); default off, run-only
  --json               With --plan / --gpu / --preflight / --sessions / --log-digest / --mods-conflicts / --check-updates / --update-download / --update-apply: machine-readable output
  --target <dir>       With --update-apply: install folder to swap
  --staged <zip>       With --update-apply: staged update zip (default newest under the store's updates folder)
  --sums <file>        With --update-apply: SHA256SUMS.txt path (default beside the staged zip)
  --sha256 <hex>       With --update-apply: expected zip SHA-256 (default sibling ready.json or .sha256)
  --wait-pid <pid>     With --update-apply: wait for this launcher pid to exit before swapping
  --relaunch           With --update-apply: start the updated launcher after a successful swap
  --log <file>         With --update-apply: update.log path (default logs\update.log under the store)
```

Example: `.\SuspicionLauncher.exe --play --preset fidelity30`

`--plan`, `--play` and `--preflight` follow the saved Play Options (`EngineMode`, `FrameGenEnabled`) unless
`--engine-mode` / `--frame-gen` are passed explicitly (never persisted). `--write-config` with no `--engine-mode`
always writes the Classic `suspect.toml` (`fg_backend="off"`, no Native writes); add `--engine-mode native` to run
the Native Fidelity 30 writer (`--frame-gen on` adds 2x). `--plan` never writes Native files.

Read-only queries (`--gpu`, `--list-presets`, `--version`, `--help`) never create the store or run migration.
`--check-updates` is read-only too: it never touches the store or cache, honors `SUSPICION_UPDATE_FEED`, and exits
`0` up to date / `10` update available / `1` check failed or disabled / `2` bad arguments. `--update-download`
stages the latest release into the store's `updates\<version>\` folder (`ready` JSON `state`, exit `0` ready or up to
date, `1` failed); `--update-apply --target <installDir> [--staged <zip>] [--sums <file>] [--sha256 <hex>]
[--wait-pid <pid>] [--relaunch] [--log <file>] [--json]` is the helper mode the launcher runs — it swaps a staged,
verified update into `--target` and never calls the feed.

### What `--play` / Launch does

1. Materialises the selected preset as `<store>\config\suspect.toml` and saves `config\launcher.json`.
2. On an empty cache, copies `%LOCALAPPDATA%\Suspect\suspect-cache-2` into `<store>\cache` once
   (skips `*.lock`, read-only on the source, marker `<store>\cache\.Suspicion-seeded.json`).
3. Deletes a stale `<store>\state\progress.json`.
4. Checks the NVIDIA shader heap profile (`nvprofile --check`); applies it elevated if missing.
5. Starts `SuspicionVI.exe` with:
   `run C:\Games\GTA6\game\game_scarlett_master.exe --execute --console <console> --config <store>\config\suspect.toml --progress-file <store>\state\progress.json [--stream-budget N] [--card-budget N] --`
6. Strips inherited `SUSPECT_*`, `VICTORY_*`, `VISE_*` variables and sets our own store paths
   (`SUSPECT_CACHE_DIR`, `SUSPECT_DATA_DIR`, `SUSPECT_SCREENSHOTS`, `SUSPECT_BUG_REPORTS`, `SUSPECT_MODS_DIR`,
   `SUSPECT_FRAME_TIMES`), plus `MIMALLOC_ALLOW_LARGE_OS_PAGES=1` (unless low memory) and any `[overrides]`.

With Play Options → Native the launch follows the Native contract above instead: the launcher validates the
starter and profile, applies Fidelity 30 to the Native INIs (backup + atomic replace), then starts
`<root>\suspect-native.exe run <game exe> --console series-x` and follows the generated runtime; it never runs the
Classic steps or writes `suspect.toml` for that run.

`SuspicionVI.exe` can also be started bare (no arguments): it resolves the game exe under
`SUSPICION_GAME_DIR` (default `C:\Games\GTA6`) and uses `SUSPICION_CONFIG` / `SUSPICION_PROGRESS` /
`SUSPICION_CONSOLE` or the `%LOCALAPPDATA%\SuspicionVI` store defaults. Any explicit argument takes the
upstream CLI unchanged.

### In-game keys (engine defaults)

`F9` performance monitor, `F10` engine settings overlay. Overlay headers and the settings menu now read
**SUSPICION VI** (product `SUSPICION`, edition `VI`), the window title is `Suspicion VI 3.2.0`, and the exe icon
is the S mark. Controls in `fidelity30.toml` use the engine's `vodka` keyboard+mouse preset. Game files in
`C:\Games\GTA6` are never modified.

Overlay quality-of-life inside the F10 settings sheet:

- **Modified-tab badges** — a count pill appears beside each tab whose settings differ from catalog defaults
  (Achievements excluded).
- **Search match count** — the header shows `N matches` or `No matches` while typing a query.
- **Per-tab focus memory** — returning to a tab lands on the row you left; Esc from a search restores the
  pre-search row.
- **Pending-restart Review** — when settings are waiting on a game restart, the banner's `Review` button cycles
  through each pending row (switching tab/mode and flashing the row as needed).
- **Reset focused row** — `R` or the `Reset to default` footer button reverts the focused row to its catalog
  default through the normal edit path (single-step `X` undo, locked/disabled rows skipped).
- **Controls reference** — `H` or the `H Controls` footer button opens a season-themed key/pad cheat sheet;
  Esc, Enter or a click closes it without closing the sheet.

## The Fidelity 30 profile

`fidelity30.toml` is the engine's own `best_picture` preset for the 8 GB card class, tuned for a stable 30 fps
cap (medium shadows, trees, imposters and fur; LOD scale 0.75; view distance 1.0; vehicle LOD bias -1) so the
uncapped load leaves headroom. Nothing outside the engine's setting registry is invented.

- `[meta]` `console = "series-x"`, `profile = "best_picture"`
- `[display]` `frame_rate = 30`, `no_tearing = true`
- `[graphics]` `upscaler = "dlss"`, `upscaler_mode = "quality"`, `ray_reconstruction = true`, `rt_ultra = "crisp"`,
  `reflection_quality = "high"`, `latency_mode = "reflex_boost"`, `aniso_16 = true`, `low_memory = "auto"`,
  `fg_backend = "off"`, `fg_multiplier = "off"`, `vram_limit = "off"`, `stream_budget = 0`
- `[raw_block]` high/ultra title settings with the medium tuning above, `bvh_quality = "high"`,
  `rt_local_shadows = "high"`, `vrs_enabled = false`, …
- `[controls]` `preset = "vodka"`, `[addons]` `ultimate_edition = true`, `vice_city_pack = true`

Frame generation is verified off from the run's own frame-times header (`SUSPECT_FRAME_GENERATION=off`, no
`SUSPECT_FG_BACKEND`/`SUSPECT_FG_MULTIPLIER`, no `fg_state` lines in the log) and the 30 fps cap from
`applied startup SUSPECT_FRAME_RATE setting fps=30 interval=33.333ms` and `presented_fps=30.0` blocks.

Second preset `fidelity30-nocap` is the same picture with `frame_rate = 0` (no cap) — diagnostic only, to see real
headroom; not for normal play.

## Test results (measured on this machine)

Run: `tools\run-fidelity30-test.ps1 -Seconds 300` on 2026-12-30 — RTX 5060 8 GB (driver 32.0.16.2147),
Core Ultra 5 225F (10 cores / 10 threads), 16 GB RAM, 1920×1080 @ 240 Hz, Windows 11, via
`--play --preset fidelity30` (store `%LOCALAPPDATA%\SuspicionVI`, cache warm). These numbers were recorded
on the same engine fork before the Suspicion VI rebrand (window title then `CompatLab VI 3.1.0`); the profile,
engine code and measured behaviour are unchanged.

- **Boot to window** 12 s. Startup pipeline hold: 94,222 queued, 7,238 loaded from blob, 86,984 skipped with
  blob, 0 created without blob.
- **30 fps cap applied**: `applied startup SUSPECT_FRAME_RATE setting fps=30 interval=33.333ms`.
  `settings_audit.json`: `frame_rate_effective_us = 33333`, `upscaler dlss / quality`,
  `ray_reconstruction on`, `latency reflex_boost`, `raw_block 42 keys / 0 refused`.
- **Frame generation OFF**: frames header `SUSPECT_FRAME_GENERATION=off` (no `SUSPECT_FG_BACKEND` /
  `SUSPECT_FG_MULTIPLIER`), no `fg_state` lines in the log, `fg_actual = {active:false, backend:"off",
  effective_multiplier:1}`.
- **Output**: 1920×1080 borderless, render 1280×720 → DLSS Quality upscale to 1920×1080.
- **No crash, no Device Lost, no ERROR lines** — only the known Agility SDK and SDL3 warnings.

In-play frame times (frame blocks with `startup=0`, `made_in_play>0`):

| Window | Blocks | Frames | Avg fps | Avg ms | p99 ms | Frames >65 ms |
|---|---:|---:|---:|---:|---:|---:|
| Whole play session (5 min) | 49 | 6,850 | **27.23** | 36.73 | 82.8 | 133 |
| First in-play phase (t < 134.5 s) | 15 | 1,845 | 23.56 | 42.44 | 180.5 | 116 |
| Settled (t ≥ 134.5 s) | 34 | 5,005 | **28.88** | 34.62 | 45.2 | 17 |
| Last minute (t ≥ 246.6 s) | 12 | 1,820 | **29.76** | 33.60 | 42.2 | 4 |

- Steady-state blocks sit on the cap: last five blocks 29.2–30.0 fps; engine frame meter `presented_fps=29.2–30.0`,
  `card_busy_ms=19.8–27.0` (73–81 % busy at the 30 cap), 2,238–9,498 draws/frame.
- **What pulls the average below 30**: the first in-play phase (t≈58–135 s, first visit of a dense area) — 59k–70k
  textures made, VRAM hit the layer budget (`WDDM VRAM budget exceeded used 6451 / budget 6335 MB`), the engine
  thinned far streamed textures to pressure level 4/4, Windows commit headroom fell to 352 MB (`used 35838 /
  limit 36191 MB`) so pipeline retention paused, one 1.92 s transition hitch plus 116 frames >65 ms. After that the
  game settles (28.88 avg, with a 26.8–27.8 dip around t=205–242 s) and the last minute runs 29.76 avg.
- GPU-bound settled blocks show `card_busy_ms≈35` (~28.5 fps raw); the 30 fps cap is mostly binding.
- Close: the harness's `CloseMainWindow` did not close the engine window within 12 s, so it force-stopped the
  engine tree; the launcher printed `exit code: -1` (our `--play` exit-code path works).
- Earlier 180 s run (before the branding rebuild, cold first-visit pipelines): avg 25.87 fps, p99 120 ms — the warm
  300 s run above is the representative measurement.

## Build from source

Run from the repository root. Requirements: **.NET 10 SDK** for the launcher; **Rust 1.98.1** with the
`x86_64-pc-windows-msvc` target (pinned by `engine-src\rust-toolchain.toml`) plus MSVC build tools for the engine.
The build script finds `cargo` on `PATH` or at `%USERPROFILE%\.cargo\bin\cargo.exe` (override with `-Cargo <path>`).

```powershell
# launcher only — no Rust toolchain needed
powershell -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1 -SkipEngine

# both launcher and engine
powershell -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1
```

- Engine: `cargo build --profile release --locked --target x86_64-pc-windows-msvc -p suspect` inside
  `engine-src\`, `CARGO_TARGET_DIR=build\target`, `CARGO_ENCODED_RUSTFLAGS` =
  `-C target-cpu=x86-64-v3`, `-C link-arg=/PDBALTPATH:SuspicionVI.pdb`, `--remap-path-prefix` for
  `engine-src=/source/suspicion-engine`, cargo and rustup, `SUSPICION_SOURCE_COMMIT=suspicion-engine-25ca103d`.
  Output copied to `SuspicionVI.exe`.
- Launcher: `dotnet publish launcher-src\SuspicionLauncher\SuspicionLauncher.csproj -c Release -r win-x64
  --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o build\publish`.
  Output copied to `SuspicionLauncher.exe`.
- Runtime DLL folders (`dlss\`, `dlssnr\`, `streamline\`) are NVIDIA redistributables and are not in git. If
  `%LOCALAPPDATA%\Suspect\versions\v3.1.0-local-61431c76` exists on your machine the build script stages them from
  there; otherwise supply your own legitimate copies beside `SuspicionVI.exe`.
- `-SkipEngine` / `-SkipLauncher` rebuild one side only.

Sources: `engine-src\` (GPL-3.0-or-later fork, see `NOTICE-SUSPICION.md` and `LICENSE`),
`launcher-src\SuspicionLauncher\` (own code, namespace `Suspicion.Launcher`). `references\Suspect` is local-only
and untouched.

## Brand asset generation

```powershell
pwsh -NoProfile -File .\port\suspicion\tools\make-brand-assets.ps1
```

Regenerates the S-mark tile icon and transparent mark PNGs into `brand\`, `launcher-src\SuspicionLauncher\Assets\`
and `engine-src\crates\suspect-gpu\assets\` (see `brand\README.md`). The `brand\source-*` reference images are
local working art and are gitignored.

## Test harness

```powershell
pwsh -File .\port\suspicion\tools\run-fidelity30-test.ps1 -Seconds 300
```

Runs `SuspicionLauncher.exe --play --preset fidelity30` against `%LOCALAPPDATA%\SuspicionVI`, foregrounds the
engine window, drives input, samples the engine log and frame-times file every 15 s, copies `<preset>-runtime.log`,
`<preset>-frames.txt`, `<preset>-stdout.log`, `<preset>-samples.json` into `port\suspicion\logs\`, prints the frame summary and
closes the game gracefully. Options: `-Preset`, `-Store`, `-GameDir`, `-OutDir`, `-Launcher`, `-NoSeed`, `-Seconds`.

Launcher UI click-test harness (PostMessage input, PrintWindow screenshots, isolated temp store):

```powershell
pwsh -File .\port\suspicion\tools\ui-click-test.ps1 -Scenario all
```

Scenarios: `mods-remove`, `nav` (all 22 pages), `controls`, `models` (sliders, blends, `custom.toml`, preset
untouched), `extras` (cursor snow pops via `SUSPICION_FX_LOG`, seasonal toggle + edge luma, tint swatch, slime
tray, drag, 6-reversal partial shake tolerated, 10-reversal shake explosion, flick throw → wall collision + splat +
respawn in the tray, release always falls, double-click, right-click, disabled inert + idle-static checks,
1240×850 layout, restart persistence), `seasons` (all four `SUSPICION_SEASON` overrides vs a seasonal-off baseline),
`season-selector` (Settings > Extras season segments, persistence and `--plan --json` env propagation),
`scanner` (Quick/Full/folder/zip/cancel/clear on a seeded store, store left byte-identical), `music`
(cold-start lazy WebView2 host, source chips, Local/SoundCloud/Spotify flows, link validation, Clear link,
Escape/outside-click, layout at 1240×850), `music-account` (Spotify account card states Ready/Connecting/
Connected/Limited/No Client ID, one-click Connect/Disconnect with
`SUSPICION_SPOTIFY_AUTH_STUB` (`premium|free|denied|fail|network|timeout|invalid_client|rate-limited|limited`),
collapsed built-in card, expandable custom Client ID editor + Save/toggle, invalid input copy, legacy
`SpotifyClientId` normalization, token `ClientId` binding/reconcile, corrupt token, `SUSPICION_SPOTIFY_CLIENT_ID`
custom/`off|none|0` behavior), `preflight` (valid/broken/warnings stores, exit codes, Home preflight lines), `sessions` (seeded
`sessions.jsonl` aggregation, corrupt lines, recent cap, Home playtime line), `log-digest` (fixture log counts,
priority findings, empty/missing cases), `mods-conflicts` (shared-file detection, amber `CONFLICT` pills),
`settings-backup` (backup file writes, prune to 10, two-click restore arming, invalid-backup fallback, re-sync) and
`prepare-shaders` (Play gutter button/caption geometry at 1360×880 and 1240×850, stub `skip|done|fail|hang` flows,
progress button + hover `Cancel`, click-to-cancel and process-tree kill, Native disabled caption, real
`SuspicionVI.exe` skip path, fake-engine arg/env/teardown contract, no modal dialogs).
Default `-Scenario all` runs every scenario; screenshots land in `-OutDir` (default
`%TEMP%\suspicion-ui-test\shots`), with the isolated test store under `%TEMP%\suspicion-ui-test\store`.
Music scenarios set `SUSPICION_MUSIC_HOST=off` and the auth stub so they run offline; pass
`-Exe <root>\SuspicionLauncher.exe` (engine beside it) for the full run — `--plan --json` needs
`SuspicionVI.exe` next to the launcher.

## Hashes

Built for Suspicion VI 3.2.0. `tools\stage-ship.ps1` copies the runtime allowlist into `port\suspicion\dist\suspicion\`
(66 files — the 65 payload files plus the generated `VERSION` installer marker — ~1.54 GB; no README, brand art,
tools, logs, sources, build output or game files), fails on any missing or extra file, writes `VERSION` and
`dist\SHA256SUMS.txt` beside the ship folder, and packs the one-download release zip
`dist\SuspicionVI-3.2.0-win-x64.zip` (top-level `SuspicionVI\` folder, 66 entries) with its `.sha256` sidecar.
The zip is reproducible: fixed entry timestamp (`2027-01-01T00:00:00Z`, overridden by `SOURCE_DATE_EPOCH`) and
sorted entry order, so staging twice yields the same hash. `tools\update-zip.ps1` regenerates the release body from
the actual hashes/sizes and uploads the zip, `.sha256` and `SHA256SUMS.txt` via GitHub REST (`GITHUB_TOKEN` from the
environment only; `-SkipUpload` for a local dry run). Verify the staged files with:

```powershell
Get-FileHash -Algorithm SHA256 .\port\suspicion\SuspicionLauncher.exe,
    .\port\suspicion\SuspicionNative.exe, .\port\suspicion\SuspicionVI.exe,
    .\port\suspicion\dist\SuspicionVI-3.2.0-win-x64.zip
```

| File | Bytes | Built (UTC) | SHA-256 |
|---|---|---|---|
| `SuspicionLauncher.exe` | 70,481,976 | 2027-01-01 20:32:48 | `c4eb35b3f8c1add310310856129712f402fc2c1660437fec440f3a25165ed85e` |
| `SuspicionNative.exe` (Native host) | 37,612,899 | 2027-01-01 20:16:53 | `a2e1e23ff15454897f684157bcacb7e43d44bb01dc715009cc991737babf1940` |
| `SuspicionVI.exe` | 49,100,800 | 2026-12-31 06:11:12 | `bbd6b088fc90782ee1e8cf9bdeaf396c1d846a69972d60e4ce7efc258db749a2` |
| `suspect-classic.exe` (hardlink alias of `SuspicionVI.exe`) | 49,100,800 | 2026-12-31 06:11:12 | `bbd6b088fc90782ee1e8cf9bdeaf396c1d846a69972d60e4ce7efc258db749a2` |
| `SuspicionVI-3.2.0-win-x64.zip` (release asset) | 1,024,274,816 | 2027-01-01 20:38:19 | `8f50665b79e15f7f548d4cbb3d23d4802360c2b04aeb3e11d970cebc8fdd0956` |

The 43 bundled `native\` payload files (starter, vendor DLLs, licences) plus every top-level exe, runtime DLL and
`VERSION` are hashed individually in `dist\SHA256SUMS.txt` (66 lines) — the updater verifies every one of them before
swapping an install.

Automated suites on the 3.2.0 build: updater CLI integration `tools\test-updater.ps1` **PASS=210, FAIL=0**
(local fixture feeds and file assets, fake install dir, no live GitHub); launcher UI click-test harness `updater`
scenario on the 3.2.0 `SuspicionLauncher.exe` **PASS=67, FAIL=0** (hidden desktop, 17 shots in `logs\updater-shots\`);
CompatLab `scripts\test.ps1` **102/102 tests + 10/10
selftest**; engine UI `cargo test -p suspect-ingame-ui` **239 passed, 0 failed, 1 ignored** (the ignored test is the
helper spawned by `forced_season_environment_overrides_the_calendar`); launcher UI click-test harness `play-options`
scenario on the 3.1.0 `SuspicionLauncher.exe` **PASS=113, FAIL=0** (updated for the Prepare Shaders button in the
Play gutter); fresh-zip extraction was verified end to end (extract → `--plan` on a fresh store defaults to
Native and provisions an isolated Native root → `--write-config` writes Fidelity 30 → `--preflight` 0 blockers,
0 warnings). The full `-Scenario all` run is not fully green on this desktop: `controls`, `models`, `extras`,
`music-account` and `prepare-shaders` have stale geometry / hidden-desktop hover failures unrelated to the
shipping changes (the `prepare-shaders` hover-only checks need an interactive cursor); the shipping-focused
`play-options` scenario and fresh-zip provisioning pass. Engine release build carries 5 pre-existing warnings
(suspect-gpu dead code / suspect-hle libopus and extern declaration); all other builds are warning-clean.

## Limitations and honest notes

- **Not a native port.** `SuspicionVI.exe` is a fork of the Suspect engine (compatibility layer + engine) running
  the game's own x64 code; GPL-3.0-or-later source is in `engine-src\`, licence and upstream NOTICE are shipped.
- **"100% graphical fidelity"** here means the engine's highest-fidelity preset for this card class — Best picture
  (`best_picture`): DLSS Quality + Ray Reconstruction + RT crisp + high/ultra raw-block settings with the Fidelity 30
  medium tuning. It is not every setting maxed to raw/ultra: the engine's own 8 GB preset does not choose that, and
  we did not invent settings outside the registry.
- **Average 30 fps** — measured 27.23 fps average over the full 5-minute play session, 28.88 fps after the first
  in-play phase (t≥134.5 s), 29.76 fps in the last minute. The 30 fps cap holds in steady-state blocks; the overall
  average is pulled down by the first visit of a dense area (VRAM/commit pressure, texture thinning to level 4/4,
  transition hitch) and GPU-bound heavy scenes (~28.5 fps raw on the 8 GB card). Hitches shrink as the pipeline blob
  cache warms; they are not eliminated.
- **First-run cache seeding** copies the existing Suspect shader cache when present; without it the first start
  compiles everything itself. The Suspicion VI store is separate from `%LOCALAPPDATA%\Suspect`.
- **Agility SDK / SDL3 (Classic)** are not bundled beside `SuspicionVI.exe` (no `D3D12\D3D12Core.dll`, no
  `SDL3.dll`); Classic runs on the OS D3D12 runtime (feature level 12_1) and pads fall back to XInput / PS HID.
  The bundled Native payload under `native\` does include `D3D12\D3D12Core.dll` and `SDL3.dll`.
- **Unsigned binaries** — SmartScreen may warn on another PC.
- **Online music depends on third parties.** SoundCloud playback uses the public SoundCloud widget and Spotify
  playback uses the Spotify embed (30-second preview) or the Spotify Web Playback SDK (Premium account, active
  Spotify session); both load their own pages/scripts inside the hidden WebView2 control and can be changed or
  blocked by SoundCloud/Spotify or by your network at any time. The launcher's offline tests cover the host
  lifecycle, link handling and account state machine with the host disabled and a stubbed sign-in; live
  playback needs a browser sign-in, the WebView2 Runtime and Spotify's servers, and was not exercised on this
  machine. One-click uses the shared public desktop ("keymaster") Client ID on `/login` (preferred port 8898);
  whether Spotify's 2026 Web API still accepts it for `/login`, `/me` and the Web Playback SDK is a live-verify
  item — if Spotify rejects or rate-limits the keymaster ID the card falls back to **LIMITED** (embed previews
  still work) and shows the copy to paste an own Client ID. Expand **Use your own Client ID** on the card (or set
  `SUSPICION_SPOTIFY_CLIENT_ID`) with a dashboard app (Development Mode, account added under User Management;
  `/callback` on port 8000). A Spotify Free account stays on the 30-second embed preview. **Live-verify caveat:** the Premium SDK path calls Spotify's Web API (`api.spotify.com`)
  from the `https://music.local` origin; whether Spotify returns CORS headers for that custom origin has not
  been confirmed on a live Premium run (the launcher's C# Spotify transport helpers are the fallback if the
  browser blocks it).
- Only tested on RTX 5060 8 GB / Core Ultra 5 225F / 16 GB / 1920×1080@240 Hz, Windows 11. AMD/Intel GPUs, HDR,
  ultrawide, and other resolutions are untested on hardware; the AMD and Intel vendor DLLs ship in the payload,
  and the launcher picks FSR for AMD/Intel upscaling (XeSS only as the Intel frame-generation backend).
- **Native (Suspect Native) release path.** The launcher's Native plan, INI writer, Fidelity 30 key set,
  frame-gen CLI (`--frame-gen on|off`), missing-starter/profile errors, parent/helper runtime matcher,
  close-stops-session behaviour and first-use provisioning from the bundled `native\` payload are covered
  against fake `SUSPICION_NATIVE_ROOT` trees, an isolated default-root test and a 26-case matcher self-test.
  A live Native game start was verified on the RTX 5060 reference machine against the installed
  `%LOCALAPPDATA%\Suspect\native` (30.0 fps steady, 1080p DLSS Quality, RT hardware); a fresh machine with an
  empty `%LOCALAPPDATA%\Suspect` was verified through extraction, provisioning, `--plan`, `--write-config` and
  `--preflight` (0 blockers), not through a live game launch. Native writes its render cache on first use; that
  first start can take noticeably longer. Native's own F1 menu controls its settings while playing; the launcher
  writes Fidelity 30 before each Native start and backs up each changed INI first.

## Files

```
port\suspicion\
  SuspicionLauncher.exe      our launcher (local build output, gitignored, version 3.2.0)
  SuspicionVI.exe            our engine (local build output, gitignored)
  fidelity30.toml            profile source (embedded into the launcher as a resource)
  LICENSE  NOTICE.md         engine licence + upstream credits (in git)
  NOTICE-SUSPICION.md        provenance and our changes (in git)
  README.md                  this file (in git)
  docs\media\                README banner and launcher screenshots (in git)
  brand\                     suspicion.ico, suspicion-icon-256.png, suspicion-icon-512.png, README.md (in git;
                             source-* reference art is local-only and gitignored)
  dlss\  dlssnr\  streamline\   NVIDIA runtime DLLs for Classic (local staging only, gitignored)
  native\                    bundled Native payload for the release zip (local staging only, gitignored;
                             43 files listed in tools\native-payload.txt)
  launcher-src\SuspicionLauncher\   C# source (in git; bin\ and obj\ gitignored)
  engine-src\                engine source fork (in git; target\ gitignored)
  tools\build-suspicion.ps1  rebuild both exes
  tools\stage-ship.ps1       clean PC-port-only ship copy (dist\suspicion) + VERSION + SHA256SUMS.txt + release zip
  tools\update-zip.ps1       regenerate the release body from real hashes and upload zip/.sha256/SHA256SUMS (GITHUB_TOKEN)
  tools\test-updater.ps1     offline updater unit/integration tests (local feed + zip fixtures, no network)
  tools\native-payload.txt   exact list of bundled Native payload files (allowlist + build staging manifest)
  tools\run-fidelity30-test.ps1   gameplay test harness
  tools\ui-click-test.ps1    launcher UI click-test harness (incl. models, extras, seasons, scanner, music, preflight, sessions, log-digest, mods-conflicts, settings-backup)
  tools\make-brand-assets.ps1     regenerate S-mark icons and PNGs
  build\                     cargo target, launcher publish, build logs (gitignored)
  dist\suspicion\            clean PC-port-only ship folder from tools\stage-ship.ps1 (gitignored)
  dist\SHA256SUMS.txt        ship-folder SHA-256 table (gitignored)
  logs\                      test evidence (gitignored)
```
