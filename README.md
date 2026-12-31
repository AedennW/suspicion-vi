# CompatLab VI + Suspicion VI (Suspect port)

Independent GTA VI compatibility research framework (**CompatLab VI 0.1.0**, C# / .NET 10) and **Suspicion VI** —
its own C# WinForms launcher plus a branded fork of the GPL-3.0-or-later **Suspect** engine
(`DKSus17/Suspect`, upstream commit `25ca103d50972ad54d207c3a1b63c377ba34d807`) that runs against your own game files
(default `C:\Games\GTA6`, treated as read-only).

This repository contains source code, documentation and original brand assets only. It does **not** contain game
files, game archives, leaked builds, DRM/anti-cheat circumvention, NVIDIA runtime DLLs, compiled binaries, personal
data or local logs. The engine only runs against a game installation you already own.

---

## 1. What is in this repository

| Path | What it is |
|---|---|
| `src\Compat.Core\` | CompatLab core library (`net10.0`): capabilities, compatibility rules, advice engine, diagnostics, reporting, JSON diff, log summarizer, plugin scanner, workspace doctor, logging, errors, settings, plugin manifest validator, update verifier/stager, targets, workspace bootstrap, benchmarks. |
| `src\Compat.Platform\` | Windows platform probe (`net10.0-windows`): OS/CPU/memory/GPU/display/power via Win32, DXGI adapter enumeration, D3D12 device probe, file metadata inspector. |
| `src\Compat.Cli\` | `CompatLab.Cli` (`net10.0-windows`): command-line surface over Core + Platform. |
| `tests\Compat.Tests\` | Custom console test runner: 102 tests covering Core, Platform, Settings, Plugins, Updates, Targets, Diagnostics, Workspace, Benchmarks, Advice, Diff, Reporting. |
| `scripts\build.ps1`, `scripts\test.ps1` | Build (Release, warnings as errors) and test (102 tests + CLI selftest, 10 checks) entry points. |
| `scripts\check-public.ps1` | Public-repository hygiene gate (personal paths, secrets, prohibited binaries, oversized files). |
| `port\suspicion\` | Suspicion VI: launcher source, engine fork source, brand assets, presets, tooling and docs. Start with `port\suspicion\README.md`. |
| `port\` | Earlier Suspect port scripts, presets and verification docs (start with `port\README.md`); compiled binaries are not committed. |
| `docs\` | Engineering review (`docs\ENGINEERING-REVIEW-PASSES.md`), per-pass source parts (`docs\review\`), research notes (`docs\research\`) and [publication guide](docs\PUBLISHING.md). |
| `references\Suspect\` | Not in git: local read-only upstream clone at commit `25ca103d` (ignored by `.gitignore`). |

Runtime/build folders such as `logs\`, `backups\`, `cache\`, `temp\`, `reports\`, `artifacts\`, `bin\`, `obj\` and
`port\suspicion\build\` are local-only and gitignored.

---

## 2. Requirements

- **Windows 11 x64** (the engine is compiled for `x86-64-v3` / AVX2).
- **.NET 10 SDK** for CompatLab and the Suspicion launcher.
- **PowerShell 7** (`pwsh`) recommended for the scripts (Windows PowerShell 5.1 also works for most).
- **Rust 1.98.1** with the `x86_64-pc-windows-msvc` target and MSVC build tools — only needed to build the engine
  (`port\suspicion\engine-src\rust-toolchain.toml` pins the toolchain).
- **Your own GTA VI PC game files** (default `C:\Games\GTA6` with `game\game_scarlett_master.exe`).
- **NVIDIA RTX 20-series or newer** for the full DLSS Ray Reconstruction path. Reference build the defaults and
  Fidelity 30 profile are tuned around: **RTX 5060 8 GB, Intel Core Ultra 5 225F, 16 GB RAM, Windows 11**
  (the launcher shows this as a neutral note and runs on other hardware too, without frame-rate guarantees).
- **NVIDIA DLSS / Streamline runtime folders** `dlss\`, `dlssnr\fp8\`, `streamline\` beside `SuspicionVI.exe`:
  these are NVIDIA redistributables and are deliberately **not** in this repository. The build script stages them
  locally from `%LOCALAPPDATA%\Suspect\versions\v3.1.0-local-61431c76` when that runtime exists on your machine; copy
  them from your own Suspect/game runtime otherwise.

No third-party NuGet packages are used by CompatLab. The Suspicion launcher references
`Microsoft.Web.WebView2` 1.0.4443.33 (BSD-3-Clause, Microsoft) for its embedded online-music host.

---

## 3. Build, test, run — CompatLab VI

```powershell
# from the repository root
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1     # Release, warnings as errors
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1      # 102 tests + CLI selftest
```

Run the CLI directly (Release build):

```powershell
$cli = '.\src\Compat.Cli\bin\Release\net10.0-windows\CompatLab.Cli.exe'
& $cli --help
& $cli version
& $cli env            # hardware/OS/display/D3D12/Vulkan snapshot (read-only)
& $cli capabilities   # capability matrix with evidence
& $cli advisor        # deterministic tuning recommendation (fidelity30 / conservative / lite)
& $cli doctor         # workspace health check (8 checks, exit 1 on failure)
& $cli report         # combined sanitised hardware + advice + workspace report (markdown/json/html)
& $cli audit          # non-destructive workspace inventory
& $cli selftest       # 10 deterministic core checks
```

Command surface (from `--help`):

- `bootstrap` — create/verify workspace directories and write probe
- `env`, `capabilities`, `advisor [--json]`, `audit`, `version`, `selftest`
- `doctor [--json]` — read-only workspace health check; exit 1 when any check fails
- `report [--format markdown|json|html] [--output <file>] [--yes]` — sanitised combined compatibility report (fails closed if the sanitiser flags anything); `--output` is PathGuard-validated inside the workspace and refuses to overwrite an existing file without `--yes`
- `diff <left.json> <right.json>` — bounded recursive JSON diff (added/removed/changed paths + summary)
- `target validate <path> [--authorized]`, `target inspect <path> --authorized` (read-only metadata, never opens file content)
- `settings show | validate <file> | backup | list-backups | restore <name> | reset --yes`
- `diagnose [--output <file>] [--exclude <key,key>] [--format text|json]` (sanitised report; export stays inside the workspace)
- `bench analyze <file> | import <file> | list | compare <a> <b> | csv <file> | summary-csv`
- `plugin validate <manifest.json>`, `plugin list [--dir <path>]` (per-manifest validity + summary, exit 1 on any invalid)
- `update verify <manifest.json> [--artifact <file>]`, `update stage <manifest.json> --artifact <file> --yes`
- `logs tail [count]`, `logs summary [--limit N] [--json]` (bounded counts by level/component/event, redacted error list)
- `testbed path | run [args...]`

Anything that writes uses the workspace (`--workspace <dir>` or the current directory) and never writes to a target
folder. For experiments use `--workspace` with a scratch directory under `%TEMP%`.

### What CompatLab does not do

- No Vulkan renderer or device discovery: the Vulkan loader is detected, no Vulkan device enumeration is implemented
  (`capabilities` reports `[Unsupported]`).
- No upscaling/frame-generation SDK in CompatLab itself: its graphics testbed is native-resolution only; the
  `framegen-policy` rule never counts generated frames as native frames and does not expose 4x.
- No D3D12 testbed binary is built by default: `capabilities` reports `graphics.d3d12.testbed` as `[Unsupported]`
  until that binary is built.
- No plugin execution or online updater: plugin and update features validate manifests, verify hashes, and stage
  artifacts locally; there is no download client and no plugin runtime.
- Hardware probing is Windows/D3D12 only.

---

## 4. Suspicion VI — build, run, test

Suspicion VI lives under `port\suspicion\`. Full launcher/engine details, features (Play Options — Native/Classic
engine switch on Home, experimental 2x frame generation (`FrameGenEnabled` via `--frame-gen on|off`; the Graphics
card edits `custom.toml` `fg_backend` / `fg_multiplier`), one-click Spotify Connect (bundled
public Client ID sign-in plus an optional own dashboard Client ID), Models polygon sliders, slime pet, seasonal
effects, music box with SoundCloud + Spotify online sources via WebView2, mods, saves, achievements reload, launch
preflight checks, playtime session history, log triage digest, mod conflict scanner, settings backup/rollback, and
the F10 overlay quality-of-life pack — modified-tab count pills, search match count, per-tab focus memory,
pending-restart Review navigator, `R` reset-to-default and the `H` controls reference), store layout, CLI,
reference Fidelity 30 profile and limitations are in **`port\suspicion\README.md`**.

```powershell
# launcher only (no Rust toolchain needed)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1 -SkipEngine

# launcher + engine (requires Rust 1.98.1 + x86_64-pc-windows-msvc)
pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\suspicion\tools\build-suspicion.ps1

# outputs land in port\suspicion\SuspicionLauncher.exe and port\suspicion\SuspicionVI.exe (both gitignored)
```

Launcher UI click-test harness (PostMessage input, PrintWindow screenshots, isolated temp store):

```powershell
pwsh -File .\port\suspicion\tools\ui-click-test.ps1 -Scenario all
```

- **SuspicionLauncher.exe** — own C# WinForms/WPF hybrid app (namespace `Suspicion.Launcher`, version 3.0.0,
  single-file, self-contained win-x64, .NET 10). Does not use or wrap `Suspect-Launcher.exe`.
- **SuspicionVI.exe** — fork of the Suspect engine 3.1.0 rebranded Suspicion VI, built from `engine-src\`
  (GPL-3.0-or-later; complete source and upstream notices included under `port\suspicion\`).
- The engine is **not a native port**: it runs the game's own x64 code against your installed game files.
- The **Fidelity 30** preset targets 30 fps on the reference 8 GB build with frame generation off; the launcher
  exposes a Models page for polygon-detail sliders, a draggable killable slime pet, seasonal effects and more.
- **Play Options** on Home switches between **Classic** (`SuspicionVI.exe`, NVIDIA only, `fidelity30.toml`, F10
  overlay, default) and **Native** (installed Suspect Native at `%LOCALAPPDATA%\Suspect\native` — starter
  `suspect-native.exe`, NVIDIA/AMD/Intel, Fidelity 30 written to its `settings.ini`/`menu_style.ini` with backups,
  F1 menu). Both run 30 fps Fidelity 30; experimental 2x frame generation is controlled by `FrameGenEnabled`
  (CLI `--frame-gen on|off` or seeded `launcher.json`, shown read-only as the Home hero chip), while the
  Graphics-page frame-generation card edits `custom.toml` `fg_backend` / `fg_multiplier` only.
  `EngineMode` and `FrameGenEnabled` persist in `config\launcher.json`; CLI flags `--engine-mode
  classic|native` and `--frame-gen on|off` override per run (`--plan`, `--play`, `--preflight`), and
  `--write-config [--engine-mode native]` selects which engine's settings it writes. A **Prepare Shaders**
  button in the same Play gutter is Classic-only — it warms the shader pipeline cache ahead of time with
  in-button progress and click-to-cancel, and stays disabled in Native (which prepares shaders automatically
  during Play).
- Other port tooling and verification notes live in `port\README.md` and `port\docs\`.
- Runtime, saves and shader caches stay under `%LOCALAPPDATA%\SuspicionVI\` (override with `--store` or
  `SUSPICION_STORE`); `C:\Games\GTA6` is only ever read.

---

## 5. Public repository safety

This workspace was prepared for a public GitHub push:

- `.gitignore` blocks local stores, logs, backups, temp files, the upstream clone (`references\`), compiled binaries,
  archives, NVIDIA runtime DLLs, local reference art and secrets.
- `scripts/check-public.ps1` scans every file git would publish: personal names/profile paths, secret-shaped tokens,
  private keys, prohibited binary types, oversized files and forbidden folders. CI runs it on every push and PR.
- `docs/PUBLISHING.md` has the exact, safe sequence for creating the GitHub repository and pushing without exposing
  personal data. Read it before the first push.
- `.github/workflows/ci.yml` builds and tests CompatLab and builds the Suspicion launcher on `windows-latest`
  (the Rust engine build is manual and needs the local NVIDIA runtime folders).

Check before every commit:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-public.ps1
```

---

## 6. Engineering review

`docs\ENGINEERING-REVIEW-PASSES.md` holds 20 review passes (work packages) with 20 standard checks each, recorded as
PASS / FAIL / N/A with evidence. The per-pass source parts are in `docs\review\`. Local temp paths and user names in
those historical records have been replaced with generic placeholders; the reviews describe the development machine's
state at the time, not a guarantee about every machine.

---

## 7. Licensing and credits

- **Repository as a whole / engine fork (`port\suspicion\engine-src`, `port\suspicion\SuspicionVI.exe` built from it)**:
  **GPL-3.0-or-later** — see [`LICENSE`](LICENSE), `port\suspicion\LICENSE` and `port\suspicion\NOTICE.md`
  (upstream Suspect `NOTICE.md`, third-party licences in `port\suspicion\engine-src\packaging\licenses` and
  `port\suspicion\engine-src\third-party`).
- **Original CompatLab VI code (`src\`, `tests\`, `scripts\`) and the Suspicion launcher (`port\suspicion\launcher-src`)**:
  **MIT** — see [`LICENSE-MIT`](LICENSE-MIT) and the copyright line in `Directory.Build.props`.
- **Suspect upstream**: <https://github.com/DKSus17/Suspect>, commit
  `25ca103d50972ad54d207c3a1b63c377ba34d807`, GPL-3.0-or-later. All upstream notices are retained in
  `port\suspicion\NOTICE.md` and `port\suspicion\NOTICE-SUSPICION.md`.
- **Pixelify Sans** font: SIL Open Font License 1.1 — `port\suspicion\launcher-src\SuspicionLauncher\Assets\Fonts\OFL.txt`.
- **Inter** font (engine UI, `suspect-ui`): SIL Open Font License 1.1 — `port\suspicion\engine-src\crates\suspect-ui\assets\fonts\Inter-LICENSE.txt`.
- **NVIDIA DLSS / Streamline** runtime DLLs are not included in this repository; they remain subject to NVIDIA's own
  licence terms when staged locally from a legitimate runtime.
- **GTA VI** and all Rockstar Games assets are the property of their respective owners. No game assets are included.
