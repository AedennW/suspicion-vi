<p align="center">
  <img src="port/suspicion/docs/media/banner.png" alt="Suspicion VI — Built to run like it should." width="100%">
</p>

<p align="center">
  <a href="releases/latest"><img src="https://img.shields.io/badge/release-v3.2.0-3FE7FF?style=for-the-badge&labelColor=0F1624" alt="Release v3.2.0"></a>
  <a href="releases/latest"><img src="https://img.shields.io/badge/download-SuspicionVI--3.2.0--win--x64.zip-6E8BFF?style=for-the-badge&labelColor=0F1624" alt="Download the release zip"></a>
  <img src="https://img.shields.io/badge/engine-Native%20%2B%20Classic-B28CFF?style=for-the-badge&labelColor=0F1624" alt="Native + Classic">
  <img src="https://img.shields.io/badge/target-30%20fps%20%C2%B7%20frame%20gen%20off-4CF0AE?style=for-the-badge&labelColor=0F1624" alt="Fidelity 30">
  <img src="https://img.shields.io/badge/platform-Windows%2011%20x64-FFC96E?style=for-the-badge&labelColor=0F1624" alt="Windows 11 x64">
  <img src="https://img.shields.io/badge/license-GPL--3.0--or--later-FF6E90?style=for-the-badge&labelColor=0F1624" alt="GPL-3.0-or-later">
</p>

<h1 align="center">SUSPICION VI</h1>
<p align="center"><i>Built to run like it should.</i></p>

**Suspicion VI 3.2.0** is a one-download GTA VI PC port for Windows 11 x64: its own midnight-glass launcher, its
own Native host, and its own branded engine build. Download one zip, extract it, double-click the launcher, press
**PLAY**. No installer, no separate runtime hunt, no frame generation required for the 30 fps target.

Fidelity 30 keeps the good graphics — **DLSS Quality + Ray Reconstruction + high/ultra title settings with medium
shadows, trees and LOD** — locks the cap at **30 fps** and leaves **frame generation off** by default. Want frame
generation? Click the **FRAME GEN** chip on Home or the **Frame generation 2x** toggle in Graphics → NVIDIA and
launch Native — the game log confirms `Streamline: frame generation on, 2x (ok)` (30 real fps, 60 shown). Want fewer
polygons on cars and foliage? The Models page has sliders for that too.

> **No game files are shipped or included.** The launcher and engines run against your own GTA VI PC installation
> (default `C:\Games\GTA6`, strictly read-only). The release zip contains our launcher, our engines and the runtime
> DLLs they need — nothing from the game.

---

## Download & run in 60 seconds

**Grab the latest release:** [**SuspicionVI-3.2.0-win-x64.zip**](releases/latest)
(`1,024,274,816` bytes · SHA-256 `8f50665b79e15f7f548d4cbb3d23d4802360c2b04aeb3e11d970cebc8fdd0956`)

1. **Download** the zip and **extract** it (for example `D:\SuspicionVI\`). One top-level `SuspicionVI\` folder
   comes out — 66 files, ~1.54 GB, everything included (65 payload files plus the `VERSION` installer marker).
2. **Double-click `SuspicionLauncher.exe`.** No installer. Unsigned build → SmartScreen: **More info → Run anyway**.
3. **Point it at your game** if it is not at `C:\Games\GTA6` (Home shows `Preflight: ready` when the game exe is found).
4. **Pick Native or Classic** under **Play Options** on Home. Native is the default for a fresh store (NVIDIA / AMD /
   Intel); Classic is our `SuspicionVI.exe` fork (NVIDIA only). Optional on Classic: **Prepare Shaders** warms the
   pipeline cache first.
5. **Press PLAY.** First Native launch takes a little longer while it builds its render cache; after that it is
   straight in.

**What you need:** Windows 11 x64 · your own GTA VI PC game files · the zip. That is the whole list — no .NET
runtime, no Visual C++ redistributable, no Streamline / DLSS / FSR / XeSS SDKs to install.

Full walkthrough, troubleshooting table, CLI, store layout and every setting: **[port/suspicion/README.md](port/suspicion/README.md)**.

---

## Updating

Release installs (a folder extracted from the zip, carrying the `VERSION` marker) update themselves in-app:

- **`Check updates`** sits in the top-right of the launcher on every page; **Home** shows an update banner when a
  newer release exists (`Download` → progress → `Restart & update`).
- One quiet check per launch, cached for **6 hours** (`SUSPICION_UPDATE_AUTOCHECK=0` disables it; the button always
  forces a fresh check).
- The new zip (~1.0 GB) downloads to `%LOCALAPPDATA%\SuspicionVI\updates\` — the store is separate from the install
  folder. It is verified before anything is replaced: SHA-256 against the release API `digest` **and** the
  `.sha256` sidecar asset, then every extracted file against `SHA256SUMS.txt`. Hash lines in the release notes are
  never trusted. There is no Authenticode signing on these builds — verification is TLS plus those SHA-256 hashes.
- **`Restart & update`** starts a small helper, closes the launcher, swaps the install folder (keeping its name,
  rolling back on failure), relaunches, and logs to `%LOCALAPPDATA%\SuspicionVI\logs\update.log`. The store
  (`%LOCALAPPDATA%\SuspicionVI`, with saves/config/mods/cache) and `C:\Games\GTA6` are never touched.
- Needs ~4 GB free on the install drive. Disabled while the game or Prepare Shaders is running; a read-only or
  `Program Files` folder falls back to downloading the zip from the [latest release](releases/latest) manually.
- CLI: `SuspicionLauncher.exe --check-updates [--json]` (exit `10` = update available, `0` = up to date, `1` = failed).

---

## Screenshots

<p align="center">
  <img src="port/suspicion/docs/media/shot-home.png" alt="Suspicion VI launcher — Play page" width="820">
</p>

| Native Play Options (fresh-store default) | Models — polygon detail sliders |
|---|---|
| ![Native selected](port/suspicion/docs/media/shot-native.png) | ![Models page](port/suspicion/docs/media/shot-models.png) |
| **Prepare Shaders** — warm the Classic pipeline cache | **Mods** — drag-and-drop install, toggles, backups |
| ![Prepare Shaders](port/suspicion/docs/media/shot-prepare-shaders.png) | ![Mods page](port/suspicion/docs/media/shot-mods.png) |

---

## Why Suspicion VI

| | |
|---|---|
| **One zip, zero setup** | Launcher, Native host, Classic engine, NVIDIA Classic runtimes and the full 43-file Native payload (NVIDIA + AMD + Intel vendor sets, licences) all ride in the release zip. |
| **Native by default** | Fresh stores start on Native — works on NVIDIA, AMD and Intel cards. Classic (RTX 20+ DLSS Ray Reconstruction path) is one click away. |
| **Fidelity 30** | 30 fps cap, frame generation **off**, DLSS Quality + Ray Reconstruction on RTX, medium shadows/trees/imposters/fur, LOD 0.75, view distance 1.0. Good picture without chasing 60. |
| **Native host** | Own `SuspicionNative.exe` seeds the cache, tees logs, tracks the runtime and turns Native's fps lines into the launcher's live frame readout. |
| **22-page midnight-glass launcher** | Frameless custom-drawn UI — Play, Graphics, Display, NVIDIA, Performance, Boost, Mods, Benchmark, This PC, Saves, Achievements, Storage, Versions, Diagnostics, News, Community, Settings, Controls, Overlay, Options, Presets, plus our **Models** page. |
| **Models sliders** | Ten real engine keys for car, foliage and surface polygon detail, with 30 fps safe / Showcase / Max polygons blends written to `config\custom.toml`. Lower detail without touching the preset. |
| **Prepare Shaders** | Classic-only pre-warm of the shader pipeline cache with in-button progress and click-to-cancel. Native prepares shaders automatically during Play. |
| **In-app updates** | Top-right `Check updates` button and Home banner: checks the latest GitHub release, downloads to the store, verifies SHA-256 + per-file `SHA256SUMS.txt`, then swaps the install folder on restart. Store and game files untouched. |
| **Play Options** | Native | Classic switch with per-engine Fidelity 30 writes, backups and a fail-closed missing-engine path. No silent fallbacks. |
| **Music box** | Local files, SoundCloud and Spotify (one-click Connect with bundled public Client ID, or your own dashboard Client ID), mini visualiser, media keys, auto-hush while the game runs. |
| **Mods, saves, diagnostics** | Drag-and-drop mod install with enable/disable and backups; read-only Saves scanner; read-only Kerosene-compatible host naming; launch preflight; session history; log digest; mod conflict scanner; settings backup/restore. |
| **Extras with personality** | Seasonal snow/petals/rain/leaves + a draggable pixel slime pet that eats particles, grows, gets launched and splats — toggleable, saved, harmless. |
| **F10 overlay QoL** | Modified-tab count pills, search match count, per-tab focus memory, pending-restart Review navigator, `R` reset-to-default row, `H` controls reference. |

---

## Engines & requirements

| | **Native** (fresh-store default) | **Classic** |
|---|---|---|
| What it is | Upstream **Suspect Native** starter driven by our `SuspicionNative.exe` host | Our `SuspicionVI.exe` fork of Suspect Classic 3.1.0 (GPL-3.0-or-later) |
| GPU | **NVIDIA / AMD / Intel**, DX12 FL 12_0 / SM 6.6 | **NVIDIA RTX 20-series or newer** (GTX 16 / RTX 20+, AVX2) |
| Upscaling | DLSS Quality on RTX; FSR on AMD / Intel (XeSS kept as Intel frame-gen backend only) | DLSS Quality + Ray Reconstruction |
| Fidelity 30 target | 30 fps cap, frame generation `off` | 30 fps cap, frame generation `off`, `fidelity30.toml` |
| In-game menu | `F1` Native menu | `F9` monitor · `F10` engine settings overlay |
| Rendering cache | Builds on first launch (can take a while once) | Seeded from an existing Suspect cache when present; **Prepare Shaders** pre-warms it |

- **OS:** Windows 11 x64 (engine compiled for `x86-64-v3` / AVX2).
- **Reference machine:** RTX 5060 8 GB · Intel Core Ultra 5 225F · 16 GB RAM · 1920×1080 @ 240 Hz · Windows 11 (driver 32.0.16.2147).
  Other hardware runs too; the launcher shows this as a neutral reference note, not a gate.
- **Game files:** your own GTA VI PC install with `game\game_scarlett_master.exe`. `C:\Games\GTA6` is never written to.
- **Launcher store:** `%LOCALAPPDATA%\SuspicionVI\` (auto-migrates a previous `%LOCALAPPDATA%\CompatLabVI` store once).

### Fidelity 30 — what was measured

Classic engine, 5-minute in-play run on the reference machine (`run-fidelity30-test.ps1 -Seconds 300`):

| Window | Avg fps | Avg ms | p99 ms |
|---|---:|---:|---:|
| Whole play session (5 min) | **27.23** | 36.73 | 82.8 |
| Settled (t ≥ 134.5 s) | **28.88** | 34.62 | 45.2 |
| Last minute (t ≥ 246.6 s) | **29.76** | 33.60 | 42.2 |

Steady-state blocks sit on the 30 fps cap (29.2–30.0 fps) with `card_busy_ms` 19.8–27.0 (73–81 % busy at cap).
The overall average is pulled down by the first visit of a dense area (VRAM/commit pressure, texture thinning,
one transition hitch) before the scene settles.

Native on the same card: **30.0 fps steady** (~33.3 ms), 1080p, DLSS Quality, RT hardware, ~1.6 GB VRAM in the
measured session. Frame generation off; the cap is the binding limit. Hitches shrink as caches warm — they are not
eliminated. Full numbers and honest caveats: [Limitations and honest notes](port/suspicion/README.md#limitations-and-honest-notes).

---

## What is in this repository

The repo holds **source, docs and original brand art only** — no game files, no compiled binaries, no runtime DLLs,
no zips. Release binaries live as GitHub release assets.

| Path | What it is |
|---|---|
| `port\suspicion\` | **Suspicion VI** — launcher source, Native host source, engine fork source, brand assets, presets, tooling and docs. Start with [`port\suspicion\README.md`](port/suspicion/README.md). |
| `port\suspicion\docs\media\` | README banner and launcher screenshots. |
| `src\Compat.Core\`, `src\Compat.Platform\`, `src\Compat.Cli\` | **CompatLab VI 0.1.0** — independent compatibility research framework (`net10.0`): capability matrix, advice engine, diagnostics, reporting, JSON diff, log summarizer, plugin/update validators, benchmarks, Windows/D3D12 hardware probe. |
| `tests\Compat.Tests\` | CompatLab console test runner: 102 tests. |
| `scripts\` | Build (warnings as errors), test, and the public-repository hygiene gate `check-public.ps1`. |
| `port\` | Earlier port scripts, presets and verification docs (see `port\README.md`); compiled binaries are not committed. |
| `docs\` | Engineering review passes, research notes and the publication guide. |
| `.github\workflows\ci.yml` | CI: builds/tests CompatLab and builds the Suspicion launcher on `windows-latest`. |

### Build from source

```powershell
# Suspicion VI — launcher only (no Rust toolchain needed)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1 -SkipEngine

# Suspicion VI — launcher + engine fork (Rust 1.98.1, x86_64-pc-windows-msvc, MSVC tools)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1

# Suspicion VI — release ship folder + SHA256SUMS.txt + one-download zip
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\stage-ship.ps1

# Suspicion VI — publish the release zip + checksums to GitHub via REST (needs GITHUB_TOKEN in env)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\update-zip.ps1

# CompatLab VI — build (Release, warnings as errors) and test (102 tests + 10 selftest)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
```

Launcher UI click-test harness (PostMessage input, PrintWindow screenshots, isolated temp store):

```powershell
pwsh -File .\port\suspicion\tools\ui-click-test.ps1 -Scenario all
```

Build outputs land as `port\suspicion\SuspicionLauncher.exe`, `SuspicionNative.exe` and `SuspicionVI.exe` (all
gitignored). Classic runtime DLL folders and the `native\` payload are staged locally from the machine's Suspect
runtime; they are never committed. Full build details: [port/suspicion/README.md](port/suspicion/README.md).

### CompatLab VI (research toolkit)

CompatLab is the independent compatibility research side of the repo — no game files, Windows/D3D12 probing only:

```powershell
$cli = '.\src\Compat.Cli\bin\Release\net10.0-windows\CompatLab.Cli.exe'
& $cli env            # hardware/OS/display/D3D12 snapshot (read-only)
& $cli capabilities   # capability matrix with evidence
& $cli advisor        # deterministic tuning recommendation (fidelity30 / conservative / lite)
& $cli doctor         # workspace health check (8 checks, exit 1 on failure)
& $cli report         # sanitised hardware + advice + workspace report (markdown/json/html)
& $cli selftest       # 10 deterministic core checks
```

Also: `bootstrap`, `audit`, `diff`, `target`, `settings`, `diagnose`, `bench`, `plugin validate`, `update verify`,
`logs tail|summary`, `testbed`, `version`. See `docs\PUBLISHING.md` and `--help` for the full surface. CompatLab does
not execute plugins, run an online updater, enumerate Vulkan devices or ship a D3D12 testbed binary by default.

---

## Public repository safety

- `.gitignore` blocks local stores, logs, backups, temp files, the upstream clone (`references\`), compiled
  binaries, archives, runtime DLLs, reference art and secrets.
- `scripts\check-public.ps1` scans every file git would publish: personal paths/names, secret-shaped tokens,
  private keys, forbidden binary types, oversized files and forbidden folders. CI runs it on every push and PR.
- `C:\Games\GTA6` is **read-only** for every tool here.

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-public.ps1
```

---

## Licensing & credits

- **Suspicion VI engine fork (`port\suspicion\engine-src`, `SuspicionVI.exe` built from it):** **GPL-3.0-or-later** —
  see [`LICENSE`](LICENSE), `port\suspicion\LICENSE`, `port\suspicion\NOTICE.md` and `port\suspicion\NOTICE-SUSPICION.md`.
- **Original CompatLab VI code (`src\`, `tests\`, `scripts\`) and the Suspicion launcher / Native host
  (`port\suspicion\launcher-src`):** **MIT** — see [`LICENSE-MIT`](LICENSE-MIT).
- **Suspect upstream:** [DKSus17/Suspect](https://github.com/DKSus17/Suspect), commit `25ca103d50972ad54d207c3a1b63c377ba34d807`,
  GPL-3.0-or-later. Upstream notices are retained in `port\suspicion\NOTICE.md`.
- **Pixelify Sans** (launcher, SIL OFL 1.1) and **Inter** (engine UI, SIL OFL 1.1) ship with their licence texts.
- **NVIDIA DLSS / Streamline, AMD FSR, Intel XeSS, Microsoft D3D12 Agility SDK, SDL3** runtime files are third-party
  redistributables bundled unmodified in the release zip under their own licences (texts ship beside them); they
  are not part of the source repository.
- **GTA VI** and all Rockstar Games assets belong to their respective owners. Nothing from the game is included.

<p align="center"><sub>Suspicion VI 3.2.0 · one zip · extract · play · built to run like it should</sub></p>
