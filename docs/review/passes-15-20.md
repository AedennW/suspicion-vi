# Engineering Review — Passes 15–20

Date: 2026-12-30. Reviewer: Milo (team task `99da4cd1`). Scope: passes 15–20 only. Review was read-only;
the single write was this file (`docs\review\passes-15-20.md`). No source, test, port script, upstream file,
`C:\Games\GTA6`, or `%LOCALAPPDATA%\Suspect` file was modified and the game was not launched.

Machine: Windows 11 Home 10.0.26300.10253 x64; Intel Core Ultra 5 225F (10C/10T); 15.5 GiB RAM;
NVIDIA GeForce RTX 5060 8 GB (driver 621.47); 1920x1080 @ 240 Hz; .NET 10 SDK; PowerShell 7.7.1; RTX-only host.

Environment limits (apply to every limitation noted below): only an NVIDIA GPU is present (AMD/Intel vendor
paths unexercised); the Native engine was never launched; Suspect Classic only reached the title/loading
pipeline-compile screen (`port\docs\RUNTIME-SMOKE.md:61,67-71`); no online updater or plugin runtime exists;
in-game frame rate and actual frame-generation generation were not observed (`RUNTIME-SMOKE.md:71`).

Rubric: the fixed 20 standard checks per pass from `docs\ENGINEERING-REVIEW-PASSES.md`. `PASS` = satisfied and
backed by file:line, a named test, or observed command output; `FAIL` = real gap, limitation, or unverified claim;
`N/A` = check cannot be exercised in this environment. Total: **120 checks — 103 PASS, 16 FAIL, 1 N/A.**

Commands run (non-destructive) and observed output:

- `pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1` → `Total: 70 Passed: 70 Failed: 0 Skipped: 0`; CLI selftest `7/7`, exit 0.
- `pwsh -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1` → Release, 4 projects, `0 Warning(s)`, `0 Error(s)` each, `Build OK (Release): 4 projects.`
- `pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\Launch-Port.ps1 --version` → `{"launcher":"3.2.0"}`, exit 0.
- `pwsh -NoProfile -ExecutionPolicy Bypass -File .\port\Apply-Preset.ps1 -Preset list` → six presets listed, exit 0.
- Independent SHA-256 over `port\bin\*`: 4/4 `SHA256SUMS.txt` entries match; both `build-info.json` hashes match the DLL/EXE binaries.
- `references\Suspect`: HEAD `25ca103d50972ad54d207c3a1b63c377ba34d807`, tag `v3.2.0`, git status clean, `LICENSE` GPL v3 present upstream.
- TODO/stub scan over CLI, tests, and port text: no TODO/FIXME/NotImplemented in source or scripts; only `PORT-STATUS.md:572` mentions a sandbox placeholder Native binary.

---

## PASS 15 — CLI framework and core commands

Scope: `src\Compat.Cli\Program.cs`, `CliApp.cs`, `Commands.cs` (bootstrap, env, capabilities, audit, target, selftest).

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | `Program.cs:1-19` calls `CliApp.Run`; core dispatch at `CliApp.cs:151-159`; implementations in `Commands.cs:23-503`. |
| 02 | Public surface complete | PASS | `bootstrap`, `env`, `capabilities`, `audit`, `target`, `selftest`, `version`, help all dispatched (`CliApp.cs:149-165`) and listed in usage (`CliApp.cs:206-233`); no stubs/TODOs. |
| 03 | Boundary input validation | PASS | Missing `--workspace` value returns 2 (`CliApp.cs:86-93`); unknown command returns 2 (`CliApp.cs:179-183`); `target` arity/path checks return 2 (`Commands.cs:140-152`). |
| 04 | Explicit fail-closed | PASS | Workspace bootstrap failure returns 1 before command runs (`CliApp.cs:135-140`); invalid workspace path returns 2 (`CliApp.cs:128-131`); unhandled exceptions logged + return 1 (`CliApp.cs:167-171`). |
| 05 | Side effects bounded | PASS | `bootstrap` validates dirs via `PathGuard.ValidateUnderRoot` and creates only standard dirs under workspace (`Commands.cs:23-50`); `target inspect` reads metadata only (`CliApp.cs:219-220`). |
| 06 | Deterministic resource handling | PASS | Logger disposed via `using` and flushed in `finally` (`CliApp.cs:142,173-176`); `--json` serializes once (`CliApp.cs:41`); no process/pipe handles in core commands. |
| 07 | Concurrency/state assumptions | PASS | One command per process, sequential dispatch (`CliApp.cs:149-165`); logger context scoped to invocation; no shared concurrent state. |
| 08 | Feature supported by environment | PASS | `env`/`capabilities` probe live Windows/D3D12 hardware (`Commands.cs:57-119`); unsupported testbed reported instead of claimed (`Commands.cs:105`, `PlatformTests.cs:99-102`); selftest 7/7 on host. |
| 09 | Reproducible | PASS | Deterministic selftest; workspace selectable via `--workspace`/env/marker (`CliApp.cs:187-204`); help/version output stable. |
| 10 | Tests validate behavior | FAIL | No CLI-level tests in `tests\Compat.Tests`; `selftest` exercises Core checks only (`Commands.cs:403+`), leaving argument parsing, exit codes, and output shapes untested. |
| 11 | Edge cases covered | PASS | Unknown command/arity/not-found paths return documented nonzero codes (`CliApp.cs:179-183`, `Commands.cs:140-152,208-243`); help accepts `help`, `--help`, `-h`, `/?` (`CliApp.cs:185`). |
| 12 | No personal paths/sensitive leaks | FAIL | `bootstrap` prints raw workspace root (`Commands.cs:49`) and JSON `workspace = ctx.Paths.Root` (`Commands.cs:41`) unredacted while sibling fields use `Guard.RedactPath` (`Commands.cs:43`); error lines echo raw messages (`CliApp.cs:130,138`). |
| 13 | Compatibility assumptions | PASS | `net10.0-windows` TFM; Windows-only probes stated in usage/README; no non-Windows claims; runs on Windows 11 x64 host. |
| 14 | Performance bounded | PASS | Core commands bounded to workspace inventory/hardware probe; no unbounded loops over external input; selftest completes promptly. |
| 15 | Docs/comments accurate | PASS | Usage text matches dispatched core commands (`CliApp.cs:206-233`); root `README.md` command list matches; no stale core-file claims (testbed message defect recorded in Pass 16 #15). |
| 16 | Tests exist and pass | FAIL | Full suite passes 70/70 and selftest 7/7, but no named automated test exercises `CliApp.Run` or the core CLI commands; gap recorded. |
| 17 | Failure modes/limitations honest | PASS | Missing/unsupported features return explicit errors and nonzero codes; capabilities report `[Unsupported]` (`Commands.cs:105`, root `README.md:72-83`); no fabricated probe values. |
| 18 | Integration builds clean | PASS | `scripts\build.ps1`: all 4 projects Release, `0 Warning(s)`, `0 Error(s)` with warnings-as-errors (`scripts\build.ps1:4-6`); `test.ps1` passed 70/70 + 7/7. |
| 19 | Regression risk minimal | PASS | Review made no edits; dispatch table matches neighbours (`CliApp.cs:149-165`); no dead code/TODOs; `Program.cs` is a minimal entry point. |
| 20 | Commands + output recorded | PASS | Header records `test.ps1` (70/70 + selftest 7/7), `build.ps1` (0 warnings/0 errors), TODO scan; usage documented at `CliApp.cs:206-233`. |

Verdict: 17 PASS / 3 FAIL / 0 N/A. The CLI framework is small, clean, and builds without warnings; gaps are no CLI-layer tests and unredacted workspace/error paths in bootstrap output.

---

## PASS 16 — CLI data commands

Scope: diagnose/logs/testbed live in `Commands.cs:208-401`; settings/bench/plugin/update live in `Commands.Data.cs:16-488`.

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | Routes at `CliApp.cs:155-163`; implementations `Commands.cs:208-401` (diagnose/logs/testbed/selftest) and `Commands.Data.cs:16-488` (settings/bench/plugin/update). |
| 02 | Public surface complete | PASS | Every advertised subcommand implemented; `settings path` implemented at `Commands.Data.cs:28-36` (usage omission flagged at #15); no stubs/TODOs. |
| 03 | Boundary input validation | PASS | Caps before parse: settings 1 MiB (`Commands.Data.cs:73`), plugin 1 MiB (`Commands.Data.cs:376-380`), update manifest cap, bench load cap; missing args return 2 (`Commands.Data.cs:67,321,342,361-365`). |
| 04 | Explicit fail-closed | FAIL | `bench compare` returns exit 0 when `result.IsComparable` is false (`Commands.Data.cs:336-338`); only text says deltas are withheld, so exit-code callers see success for non-comparable records. |
| 05 | Side effects bounded | PASS | Writes confined to workspace settings/backups/bench library under `ctx.Paths`; `reset`/`update stage` require `--yes` (`Commands.Data.cs:20`, `CliApp.cs:226`); diagnose `--output`/format parsed (`Commands.cs:221-243`); logs tail read-only (`Commands.cs:342`). |
| 06 | Deterministic resource handling | FAIL | `testbed run` starts async stdout/stderr reads then blocks in `WaitForExit(180_000)` before awaiting them (`Commands.cs:385-394`); output above the OS pipe buffer deadlocks until timeout, the process tree is killed, and output is lost. |
| 07 | Concurrency/state assumptions | PASS | Commands execute sequentially; each opens files cap-then-read; settings store owns its state; no shared mutable static state across commands. |
| 08 | Feature supported by environment | PASS | Settings/bench/plugin/update/logs/diagnose work without GPU, plugins, or network; claims limited to manifest validation/hash verification/staging (no download client/plugin runtime, root `README.md:80-81`). |
| 09 | Reproducible | PASS | Commands take explicit files, `--workspace`, and `--json`; parsing/validation deterministic; Core tests use a fixed clock. |
| 10 | Tests validate behavior | PASS | Named Core tests exercise the same data logic: BenchmarkTests 11, SettingsTests 12, PluginTests 4, UpdateTests 5, DiagnosticsTests 5, LoggingTests 6; all 70/70 pass. CLI glue gap recorded in Pass 15 #16. |
| 11 | Edge cases covered | PASS | Absent file returns 1 (`Commands.Data.cs:68-70,367-371`); invalid JSON caught (`Commands.Data.cs:76,383-387`); oversized input rejected; unreadable bench files preserved untouched and counted (`Commands.Data.cs:302,314-315`). |
| 12 | No leaks/personal paths | PASS | `settings path` and store output route through `Guard.RedactPath` (`Commands.Data.cs:31,34-35`); diagnostics sanitized (`DiagnosticsTests.Report_BuildsAllSectionsAndSanitizesSensitiveData` passes); logs already redacted. |
| 13 | Compatibility assumptions | PASS | `net10.0-windows`; no extra native calls beyond Core probes; JSON codec tolerance covered by tests. |
| 14 | Performance bounded | FAIL | `testbed run` pipe-drain defect (`Commands.cs:385-394`): legitimate output above pipe capacity cannot finish inside 180 s and is discarded; other commands enforce 1 MiB settings/plugin/update caps and 64 MiB benchmark cap. |
| 15 | Docs/comments accurate | FAIL | `settings` usage omits implemented `path` (`Commands.Data.cs:20` vs `28-36`); missing-testbed error says "Build it with scripts/build.ps1" (`Commands.cs:365`), but `scripts\build.ps1:22-27` builds only Platform/Core/Cli/Tests, not the testbed. |
| 16 | Tests exist and pass | PASS | 70/70 tests pass (`scripts\test.ps1` output recorded); named Settings/Benchmark/Plugin/Update/Diagnostics/Logging tests validate data behavior; CLI shell untested (Pass 15 #10/#16). |
| 17 | Failure modes/limitations honest | PASS | Missing/oversized/unreadable inputs give explicit errors/exit 1; non-comparable comparisons print blocking/advisory differences and withhold deltas (`Commands.Data.cs:334-336`); root README states no plugin runtime/updater (`README.md:80-81`). |
| 18 | Integration builds clean | PASS | `scripts\build.ps1`: 4 projects Release, 0 warnings/0 errors; `test.ps1`: 70/70 tests + 7/7 selftest. |
| 19 | Regression risk minimal | PASS | Review read-only; `Commands.Data.cs` follows existing guard/cap/usage patterns; no dead code or placeholders in scoped files. |
| 20 | Commands + output recorded | PASS | Header records test/build runs; caps, subcommands, and line references verified in source; `Apply-Preset.ps1 -Preset list` run recorded. |

Verdict: 16 PASS / 4 FAIL / 0 N/A. Data commands have solid read caps and Core-level test coverage; real defects are the testbed pipe deadlock with stale build hint, `bench compare` exit code 0 on non-comparable records, and two doc mismatches.

---

## PASS 17 — Test suite and build scripts

Scope: `tests\Compat.Tests\*` (custom console runner, 70 tests), `scripts\build.ps1`, `scripts\test.ps1`.

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | Runner `TestFramework.cs` (237 lines), support `TestSupport.cs` (142), `PlatformTests.cs` (148), compat test classes; `scripts\build.ps1:22-27` (4 projects); `scripts\test.ps1:30-58`. |
| 02 | Public surface complete | PASS | Runner supports filter, `--list`, `--json <file>`, `[Fact(Skip=...)]` (`TestFramework.cs:139-186`); `test.ps1` supports `-Configuration`, `-SkipSelfTest` (`test.ps1:15-19`); build script exposes `-Configuration` (`build.ps1:16`). |
| 03 | Boundary input validation | PASS | `test.ps1` requires `dotnet` (`test.ps1:26-28`), `ValidateSet` on Configuration (`15-18`), requires parsed `Total:` summary containing `Failed: 0` (`35-39`); `build.ps1` checks project paths (`36-38`). |
| 04 | Explicit fail-closed | FAIL | Missing CLI binary makes `test.ps1` print a skip message and exit 0 (`test.ps1:42-56,58`); it also executes any stale pre-built `CompatLab.Cli.exe` rather than rebuilding, so selftest can validate old bits. |
| 05 | Side effects bounded | PASS | Tests create temp roots and delete them in `TestSupport.Dispose` (normalize attributes, recursive delete, `TestSupport.cs:44-54`); build outputs stay in repo `bin/obj`. |
| 06 | Deterministic resource handling | PASS | Fixed clock `2026-12-29T12:00Z` (`TestSupport.cs:31`); sequential execution with per-test timing (`TestFramework.cs:180+`); no parallel interference. |
| 07 | Concurrency/state assumptions | PASS | Single-threaded runner; deterministic discovery order by type name + MetadataToken (`TestFramework.cs:160-167`); isolated temp workspace per test. |
| 08 | Feature supported by environment | PASS | Suite targets the declared research machine; 70/70 passed on this Windows 11 x64 / RTX 5060 host. |
| 09 | Reproducible | FAIL | `PlatformTests.TargetMachine_MatchesDeclaredResearchHardware` hard-codes Windows 11, "Ultra 5 225F", 10 physical/logical cores, 12–20 GiB RAM, RTX 5060, 1920x1080@240 Hz (`PlatformTests.cs:70-92`); `WindowsProbe_CollectsCompleteHardwareSnapshot` asserts live D3D12 device creation and a non-software GPU (`PlatformTests.cs:28-46`); suite fails on any other machine. |
| 10 | Tests validate behavior | PASS | 70/70 pass with invariant/error assertions, e.g. `PlatformTests.cs:18-67`, Plugin validator structural error classes, Settings invalid field type, Diagnostics sanitization/export confinement, unreadable bench files. |
| 11 | Edge cases covered | PASS | e.g. `ProcessSampler_HandlesDisposedProcessGracefully` (`PlatformTests.cs:131-142`), null attach (`144-150`); profile/validation edge cases across Settings, Plugin, Update, Workspace test classes. |
| 12 | No secrets/personal paths | PASS | No credentials/tokens in test code; temp roots cleaned; machine-specific hardware expectations are test fixtures and are flagged under #09. |
| 13 | Compatibility assumptions | PASS | `net10.0-windows` test project; custom console runner means `dotnet test` does not apply, documented (`test.ps1:6-7`); warnings-as-errors stated (`build.ps1:4-6`). |
| 14 | Performance bounded | FAIL | Custom runner has no per-test timeout or process isolation (`TestFramework.cs:139-254`); a hung hardware probe/process test blocks the entire suite indefinitely. |
| 15 | Docs/comments accurate | PASS | `test.ps1` header matches behavior; summary parser matches runner output (`test.ps1:35`); root README build/test commands match observed results. |
| 16 | Tests exist and pass | PASS | `scripts\test.ps1` → `Total: 70 Passed: 70 Failed: 0 Skipped: 0`; selftest 7/7. Classes: BenchmarkTests 11, CapabilityAndCompatibilityTests 4, DiagnosticsTests 5, LoggingTests 6, NavigationTests 3, PlatformTests 7, PluginTests 4, SettingsTests 12, TargetTests 5, UpdateTests 5, WorkspaceTests 7. |
| 17 | Failure modes/limitations honest | PASS | Skip message printed when CLI missing (exit-0 behavior flagged at #04); hardware-bound tests fail loudly elsewhere rather than silently skipping; README notes testbed binary absence (`README.md:78-79`). |
| 18 | Integration builds clean | PASS | `scripts\build.ps1`: 4/4 projects Release, `0 Warning(s)`, `0 Error(s)`, `Build OK (Release): 4 projects.`; warnings-as-errors confirmed. |
| 19 | Regression risk minimal | PASS | Review read-only; scripts match repo layout; runner discovers all 70 tests, no orphaned tests; green baseline recorded. |
| 20 | Commands + output recorded | PASS | Exact `scripts\build.ps1` and `scripts\test.ps1` commands plus outputs embedded in this report; test classes enumerated above. |

Verdict: 17 PASS / 3 FAIL / 0 N/A. The suite is green and thorough for Core behavior; non-portable machine assertions, missing runner timeout/isolation, and the skip/stale-binary selftest path are real weaknesses.

---

## PASS 18 — Port build, provenance and binaries

Scope: `port\bin\*`, `port\docs\BINARY-VERIFICATION.md`, `references\Suspect` pin.

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | `port\bin` holds `Suspect-Launcher.exe` (3.2.0), `suspect-classic.exe` (3.1.0), `SHA256SUMS.txt`, `engine-build-info.json`, `build-info.json`, `launcher-build-info.json`; provenance in `port\docs\BINARY-VERIFICATION.md`; upstream clone pinned HEAD `25ca103d…`, tag `v3.2.0`. |
| 02 | Public surface complete | PASS | Staged artifact set matches the port README contract (launcher + Classic engine + manifests); no stubs; Native runtime is installed separately and not staged in `port\bin`. |
| 03 | Boundary input validation | PASS | Manifest check reports `FAIL ... MISSING` for absent files (`BINARY-VERIFICATION.md:513-520`); `build-info.json` `sha256` compared against actual binary (`BINARY-VERIFICATION.md:550-564`). |
| 04 | Explicit fail-closed | PASS | Manifest mismatches print `FAIL`; observed output is all `PASS` and both build-info matches `True` (`BINARY-VERIFICATION.md:561-566`). |
| 05 | Side effects bounded | PASS | Verification is read-only; follow-up explicitly did not re-execute binaries (`BINARY-VERIFICATION.md:571-572`: "pure hash/manifest verification"); game untouched. |
| 06 | Deterministic resource handling | PASS | Deterministic SHA-256 via PowerShell cmdlets; fixed file reads; no leftover temp artifacts. |
| 07 | Concurrency/state assumptions | PASS | Static artifacts on disk, hashes stable; no concurrent writers; single verification process. |
| 08 | Feature supported by environment | PASS | Windows x64 PE binaries; launcher `--version` → `{"launcher":"3.2.0"}` verified; Classic boot previously logged on RTX 5060 host (`RUNTIME-SMOKE.md:17-40`), not re-launched. |
| 09 | Reproducible | PASS | Pinned commit `25ca103d50972ad54d207c3a1b63c377ba34d807`, tag `v3.2.0`, local build path `...\build\engine\3.1.0-25ca103d-20261229-232132`, `build-info.json` + `SHA256SUMS.txt`; independent review re-hash matched 4/4 manifest entries + 2/2 build-info hashes. |
| 10 | Tests validate behavior | PASS | `BINARY-VERIFICATION.md` performs real hash, PE-header, version-resource, and manifest cross-checks (17 PASS / 0 FAIL recorded); independent verification reproduced key results. |
| 11 | Edge cases covered | PASS | Missing-file and mismatch handling in manifest loop (`BINARY-VERIFICATION.md:513-520`); dirty flag checked false; build timestamp note (`BINARY-VERIFICATION.md:365`); engine and launcher manifests both verified. |
| 12 | No secrets/personal paths | PASS | `BINARY-VERIFICATION.md` uses `A:\...` and `references\Suspect` paths with no credentials/tokens; raw user-profile paths elsewhere in port docs are recorded in Pass 19 #12. |
| 13 | Compatibility assumptions | PASS | `build-info.json` records CPU target `x86-64-v3`; PE machine/x64 checked; licensed under GPL-3.0-or-later and attributed (`port\README.md:6,145,150-151`). |
| 14 | Performance bounded | PASS | Fixed artifact sizes (launcher 22,471,680 B; engine 49,006,592 B); hashing completes in seconds; no runtime performance claims. |
| 15 | Docs/comments accurate | FAIL | `port\README.md:145-151` attributes GPL-3.0-or-later and points to upstream `LICENSE`/`NOTICE.md`, but no `LICENSE`/`NOTICE` copy is staged under `port\` (port tree has 23 files, none is a license); redistributed `port\bin` is not self-contained for license/notice, and `BINARY-VERIFICATION.md` does not address it. |
| 16 | Tests exist and pass | PASS | `BINARY-VERIFICATION.md` reports all checks PASS (17 PASS / 0 FAIL); independent re-hash 4/4 entries match `SHA256SUMS.txt`, both build-info hashes match executables; `references\Suspect` git status clean. |
| 17 | Failure modes/limitations honest | PASS | `BINARY-VERIFICATION.md:571-572` states all checks pass and no binaries were re-executed; `RUNTIME-SMOKE.md:67-71` limits runtime claims; no unrun claims found. |
| 18 | Integration builds clean | PASS | Upstream clone clean; staged binaries verified against manifests and build-info; workspace solution builds 0 warnings/0 errors (Pass 17); launcher version 3.2.0 confirmed. |
| 19 | Regression risk minimal | PASS | Read-only verification; pinned clean reference clone; no dead files in `port\bin`; artifacts dated 2026-12-29 with build log present in upstream build dir. |
| 20 | Commands + output recorded | PASS | `Get-FileHash -Algorithm SHA256`, manifest checks, `git rev-parse/status`, `Launch-Port.ps1 --version` run and outputs recorded; `BINARY-VERIFICATION.md:513-566` embeds scripts and outputs. |

Verdict: 19 PASS / 1 FAIL / 0 N/A. The hash and provenance chain is sound and independently reproduced; the gap is missing `LICENSE`/`NOTICE` copy under `port\` for the redistributed binaries.

---

## PASS 19 — Port presets and vendor tooling

Scope: `port\Set-VendorProfile.ps1`, `port\Apply-Preset.ps1`, `port\presets\*`, `port\docs\VENDOR-MATRIX.md`, `port\docs\PRESETS.md`, `port\docs\PORT-STATUS.md`.

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | `Set-VendorProfile.ps1` (591 lines), `Apply-Preset.ps1` (70), six preset JSON captures + `preset-summary.json` (92), `PRESETS.md` (398), `VENDOR-MATRIX.md` (178), `PORT-STATUS.md` (593). |
| 02 | Public surface complete | PASS | Vendor table nvidia/amd/intel (`Set-VendorProfile.ps1:72-98`); parameters Vendor auto/nvidia/amd/intel, FgMultiplier keep/off/2x–6x, DlssNr, Preset incl. `list` (`Apply-Preset.ps1:25-38`, `Set-VendorProfile.ps1:60-63`); `-WhatIf` (`Apply-Preset.ps1:25,68`; `Set-VendorProfile.ps1:68`); no stubs/TODOs. |
| 03 | Boundary input validation | PASS | GPU query exit code checked (`Set-VendorProfile.ps1:352-354`); undetected/unknown vendor throws (`362-365`); missing launcher throws (`336-338`, `Apply-Preset.ps1:63-65`); FgMultiplier parsed and bounded (`Set-VendorProfile.ps1:399`). |
| 04 | Explicit fail-closed | PASS | `Set-StrictMode -Version Latest`, `$ErrorActionPreference = 'Stop'` (`Set-VendorProfile.ps1:65-66`); Native preflight throws before any backup/write with "nothing was changed" (`373-391`); refuses with game running (`326-332,349`). |
| 05 | Side effects bounded | PASS | Backups under project `backups\launcher` with collision avoidance before writes (`Set-VendorProfile.ps1:303-324,346-347`); `-WhatIf` prints would-be actions only (`303-309`); writes target launcher config, `suspect.toml`, and Native settings via launcher/engine paths. |
| 06 | Deterministic resource handling | PASS | Timestamped backup names (`Set-VendorProfile.ps1:69`) plus collision loop (`314-320`); UTF-8 no-BOM writer (`285-289`); Stop preference halts on failure. |
| 07 | Concurrency/state assumptions | PASS | Single-operator tool; refuses while game/engine running (`326-332`); backups never overwrite existing names (`314-320`); no cross-process file lock between simultaneous script runs (minor, unobserved). |
| 08 | Feature supported by detected environment | N/A | Research host is NVIDIA-only; AMD/Intel vendor profiles and Native engine paths cannot be exercised on real hardware/store; evidence is sandbox/`-WhatIf` only (`PORT-STATUS.md`, 18/18 after fixes); Native never launched. |
| 09 | Reproducible | PASS | `Apply-Preset.ps1 -Preset list` deterministic output verified (six presets, exit 0); preset JSON captures + option counts recorded (`port\presets\preset-summary.json`); sandbox commands recorded (`PORT-STATUS.md:34-51,227-228`); full real-store apply not re-run in review. |
| 10 | Tests validate behavior | FAIL | No automated tests (Pester or equivalent) for `Set-VendorProfile.ps1`/`Apply-Preset.ps1`; validation is manual sandbox run in `PORT-STATUS.md` (18/18 after fixes) plus `-Preset list` smoke. |
| 11 | Edge cases covered | PASS | Native missing/mismatch preflight (`Set-VendorProfile.ps1:373-391`), missing launcher (`336-338`), invalid vendor (`362-365`), running-game guard (`326-332`), backup collision (`314-320`); `best_picture` VRAM sizing documented (`PRESETS.md:54,64,258-264`). |
| 12 | No personal paths | FAIL | `port\docs\VENDOR-MATRIX.md:10` embeds raw `%LOCALAPPDATA%\\Suspect\native\suspect-native.json`; `port\docs\PORT-STATUS.md:34,50-51,227-228` embeds `%USERPROFILE%\...`; convention elsewhere uses `%LOCALAPPDATA%` (`PORT-STATUS.md:19`). |
| 13 | Compatibility assumptions | PASS | Vendor table mirrors launcher `gpu.rs` + engine settings (`Set-VendorProfile.ps1:71-98`); scripts depend on launcher `--gpu` JSON shape (`Set-VendorProfile.ps1:71`, `Launch-Port.ps1:51-60`); PowerShell 5.1-compatible syntax run on pwsh 7.7.1. |
| 14 | Performance bounded | PASS | Bounded file reads/writes, single launcher call, no unbounded enumeration; `-Preset list` returns immediately; backup loops bounded by collision count. |
| 15 | Docs accurate | PASS | `PRESETS.md` documents all six presets incl. `best_picture` card-VRAM sizing and `SUSPECT_BEST_PICTURE_GB` override (`PRESETS.md:54,64,79,258-264`); `VENDOR-MATRIX.md` covers engines/upscalers/FG/latency; `PORT-STATUS.md` records sandbox results and hardware gaps. README wording tension recorded Pass 20 #15. |
| 16 | Tests exist and pass | FAIL | No automated test exists for vendor/preset scripts; gap recorded; only manual evidence (`PORT-STATUS.md`) and verified `-Preset list` exit 0. |
| 17 | Failure modes/limitations honest | PASS | `PORT-STATUS.md` separates sandbox evidence from real AMD/Intel hardware; preflight error explains install/start step (`Set-VendorProfile.ps1:384-389`); `best_picture` limitation documented (`PRESETS.md:64`). |
| 18 | Integration builds clean | PASS | `Apply-Preset.ps1 -Preset list` ran clean exit 0; `Set-VendorProfile.ps1` previously exercised in sandbox (`PORT-STATUS.md`, 18/18 after fixes); workspace build 0 warnings/0 errors; wrapper references existing files. |
| 19 | Regression risk minimal | PASS | Review read-only; wrapper thin; vendor defaults mirror existing scripts/docs; backups precede writes; no dead code/TODOs in scoped scripts. |
| 20 | Commands + output recorded | PASS | `pwsh -NoProfile -ExecutionPolicy Bypass -File port\Apply-Preset.ps1 -Preset list` output recorded (six presets + usage line, exit 0); sandbox evidence commands in `PORT-STATUS.md:34-51`. |

Verdict: 16 PASS / 3 FAIL / 1 N/A. Vendor/preset tooling is careful about preflight, backups, and dry-run; gaps are zero automated tests, raw user-profile paths in port docs, and AMD/Intel/Native paths unexercised on this NVIDIA host.

---

## PASS 20 — Port launch wrappers, runtime smoke and documentation

Scope: `port\Launch-Port.ps1`, `port\Launch-Port.cmd`, `port\docs\RUNTIME-SMOKE.md`, `port\README.md`, `logs\port-smoke-*`; root `README.md` (149 lines) and `docs\ENGINEERING-REVIEW-PASSES.md` (93 lines).

| # | Check | Result | Evidence |
|---|---|---|---|
| 01 | Scope traceable | PASS | `Launch-Port.ps1` (107 lines), `Launch-Port.cmd` (10), `port\README.md` (160 lines), `RUNTIME-SMOKE.md` (71); evidence files `logs\port-play-smoke.log`, `port-smoke-classic-{runtime.log,frames.txt,launch.json}`, `port-smoke-first-build.json`, `port-smoke-focused-*`; root `README.md` + `docs\ENGINEERING-REVIEW-PASSES.md` present. |
| 02 | Public surface complete | PASS | `Launch-Port.cmd` forwards `%*` via pwsh/powershell (`Launch-Port.cmd:6-10`); `Launch-Port.ps1` forwards args to `Suspect-Launcher.exe` or starts GUI (`Launch-Port.ps1:99-107`); no TODO/stub in wrappers. |
| 03 | Boundary input validation | PASS | Launcher existence check (`Launch-Port.ps1:45-49`); null-safe GPU JSON parse (`55-60`); duplicate `--set SUSPECT_ANTILAG=` detection (`84-93`); user flags passed through intact. |
| 04 | Explicit fail-closed | PASS | Missing launcher writes error and exits 1 (`Launch-Port.ps1:46-49`); launcher exit code propagated (`100-103`); GPU probe failure caught and falls through to launcher's own vendor detection (`53-62`) without crashing. |
| 05 | Side effects bounded | PASS | NVIDIA branch only reads `--gpu` and appends `--set SUSPECT_ANTILAG=1` to `--play/--plan/--prepare` (`Launch-Port.ps1:78-97`); AMD/Intel branch calls launcher `--engine native` (`65-75`), mutating real `%LOCALAPPDATA%\Suspect\launcher\config.json` via the launcher by design; review did not execute mutating branches. |
| 06 | Deterministic resource handling | PASS | No temp files; synchronous launcher call propagates exit code (`Launch-Port.ps1:99-104`); GUI path uses `Start-Process` then exits 0 (`106-107`); smoke close left zero game/engine processes (`RUNTIME-SMOKE.md:44`). |
| 07 | Concurrency/state assumptions | PASS | Single wrapper invocation; vendor read per launch; launcher owns config writes; no temp/lock races; force-close documented as operator action (`RUNTIME-SMOKE.md:44`). |
| 08 | Feature supported by detected environment | PASS | NVIDIA detected on this host, engine kept as Classic; `Launch-Port.ps1 --version` → `{"launcher":"3.2.0"}` exit 0; Classic boot smoke logged (`RUNTIME-SMOKE.md:17-40`); AMD/Intel branch and Native launch unexercised (no hardware; Native not launched). |
| 09 | Reproducible | PASS | Smoke command recorded verbatim (`RUNTIME-SMOKE.md:9-11`); date, machine, config keys, GPU/API lines, evidence files listed (`3,13-15,46-54`); focus-injection helper described (`58`) but not archived as a script. |
| 10 | Tests validate behavior | PASS | Runtime smoke validates real behavior: `window_ready` (`RUNTIME-SMOKE.md:20-24`), D3D12 adapter RTX 5060 (`25-29`), DLSS upscaler active (`30`), Streamline FG/Reflex loaded (`31`), `SUSPECT_ANTILAG=1` in launch settings (`32`), unfocused/focused caps (`33-39,60`). |
| 11 | Edge cases covered | PASS | Unfocused 30 fps cap vs focused 120 fps cap (`RUNTIME-SMOKE.md:39,60`); FG `paused_no_inputs` distinguished from generation (`38,62`); first-run pipeline compile (~93,631 queued) recorded (`61,65`); force-close/session-record absence explained (`44`). |
| 12 | No secrets/personal paths | PASS | Scoped wrapper/docs use `A:\...`, `C:\Games\GTA6`, `%LOCALAPPDATA%`; no credentials/tokens in `RUNTIME-SMOKE.md` or README; raw user-profile paths are in port docs covered by Pass 19 #12. |
| 13 | Compatibility assumptions | PASS | Windows-only wrapper (`Launch-Port.cmd:6-9` selects pwsh else powershell with `-NoProfile -ExecutionPolicy Bypass`); `RUNTIME-SMOKE.md:3` states Windows 11 / RTX 5060 / D3D12 environment; D3D12 SDK version 616 logged (`25`). |
| 14 | Performance bounded | PASS | Wrapper arg loop bounded by argument count (`Launch-Port.ps1:84-93`); smoke records GPU busy 6.0 ms / 0.6 ms, 11 draws/frame, caps honoured (`RUNTIME-SMOKE.md:33-39,60`); no unbounded polling in wrapper. |
| 15 | Docs accurate | FAIL | `port\README.md:118-120` wording tension recorded in `PORT-STATUS.md:497`: "neither switch can be turned on through the stock launcher" conflicts with lines 119-120 and `VENDOR-MATRIX.md` describing the Classic `--set SUSPECT_ANTILAG=1` route; behaviour matches source/tests but the sentence misleads. |
| 16 | Tests exist and pass | FAIL | No automated test covers `Launch-Port.ps1`/`Launch-Port.cmd` or the runtime smoke path; only manual smoke evidence in `logs\` plus `--version` invocation (`RUNTIME-SMOKE.md:17-71`); gap recorded. |
| 17 | Failure modes/limitations honest | PASS | `RUNTIME-SMOKE.md:67-71` lists proven vs not-proven (no in-game FPS, FG never generated — `eff_mult=1`, no AMD/Intel, no Native, no long-session stability); force-close and launcher exit 1 explained (`44`). |
| 18 | Integration builds clean | PASS | Wrapper invoked launcher 3.2.0 (`--version`); workspace solution builds 0 warnings/0 errors (Pass 17); root `README.md` and `docs\ENGINEERING-REVIEW-PASSES.md` present and consistent with port docs list. |
| 19 | Regression risk minimal | PASS | Review read-only; wrapper thin (107 + 10 lines) and delegates to stock launcher; env injection guarded against duplicates; no dead code/TODOs in scoped files. |
| 20 | Commands + output recorded | PASS | `pwsh -NoProfile -ExecutionPolicy Bypass -File port\Launch-Port.ps1 --version` → `{"launcher":"3.2.0"}` exit 0; smoke command and archived outputs (`RUNTIME-SMOKE.md:9-13,46-54`); evidence files exist in `logs\`. |

Verdict: 18 PASS / 2 FAIL / 0 N/A. Wrapper behaviour and runtime evidence are scoped honestly to the title screen; gaps are no automated wrapper/smoke test and a misleading Anti-Lag sentence in `port\README.md`.

---

## Totals

| Pass | Topic | PASS | FAIL | N/A |
|---|---|---|---|---|
| 15 | CLI framework + core commands | 17 | 3 | 0 |
| 16 | CLI data commands | 16 | 4 | 0 |
| 17 | Test suite + build scripts | 17 | 3 | 0 |
| 18 | Port build, provenance, binaries | 19 | 1 | 0 |
| 19 | Port presets + vendor tooling | 16 | 3 | 1 |
| 20 | Port wrappers, runtime smoke, docs | 18 | 2 | 0 |
| **Total** | | **103** | **16** | **1** |

Top gaps: no CLI-layer or port-script automated tests; hardware-bound `PlatformTests` prevent portability; `test.ps1` exits 0 when CLI selftest is skipped/stale; `testbed run` pipe-drain deadlock and stale build hint; unredacted workspace root in bootstrap output; raw `%USERPROFILE%\...` paths in port docs; no `LICENSE`/`NOTICE` copy staged under `port\`; misleading Anti-Lag sentence in `port\README.md`; `bench compare` exit 0 on non-comparable records; AMD/Intel and Native paths unexercised on this NVIDIA-only host.
