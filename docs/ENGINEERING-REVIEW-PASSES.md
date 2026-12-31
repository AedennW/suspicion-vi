# CompatLab VI + Suspect Port — Engineering Review Passes

Date: 2026-12-30. Reviewer split: three independent workers (Reviewer, Milo, My PC Bug Fixer and Helper) each
reviewed a slice of the workspace read-only and recorded 20 checks per pass. Builder merged the three parts verbatim
into this document. No source, test, port script, or upstream file was changed by the reviewers; the only writes were
the three part files under `docs\review\`.

## How to read this

- 20 passes (work packages), 20 standard checks each = 400 concrete results (`PASS`, `FAIL`, or `N/A` with a reason).
- A `PASS` means the check is satisfied for the scope of that pass and backed by a file:line, a test name, or a
  command output recorded in the row. A `FAIL` is a real gap, limitation, or unverified claim. An `N/A` is a check
  that cannot apply or cannot be exercised in this environment (for example hardware-dependent checks where only one
  GPU vendor is present, or features the stock launcher makes unreachable).
- The original 200,000-character master prompt text is not stored in this workspace (only its opening header and a
  truncated tail survive in the conversation record). Check 08–10 wording is taken from that tail ("supported by the
  detected device", "reproducible", "test validates behavior rather than merely code execution"); the remaining checks
  are CompatLab's own standing review rubric, listed below. They are not represented as verbatim prompt text.

## Standard 20 checks used in every pass

| # | Check |
|---|---|
| 01 | Scope/requirement stated and traceable to a source file or doc |
| 02 | Public surface complete — no stubs, TODOs, or placeholder returns in scope |
| 03 | Input validation rejects malformed or hostile input at the boundary |
| 04 | Error paths explicit and fail closed (no swallowed exceptions, no partial state) |
| 05 | Side effects bounded and confined to the workspace or a documented target |
| 06 | Resource handling deterministic (disposal on every path, ordered teardown) |
| 07 | Concurrency/state assumptions documented or avoided |
| 08 | Feature is actually supported by the detected device/environment (PASS if exercised here, N/A with reason if hardware-dependent, FAIL if claimed but unsupported) |
| 09 | Result is reproducible (command, inputs, environment stated; deterministic given the same inputs) |
| 10 | Test validates behavior, not merely code execution (asserts on outputs/side effects) |
| 11 | Edge cases covered (empty, missing, oversized, duplicate, unicode/traversal, boundary counts) |
| 12 | No secrets, personal paths, or sensitive data leak into outputs, logs, or errors |
| 13 | Compatibility assumptions (TFM, Windows APIs) correct and stated |
| 14 | Performance bounded (loops, buffers, allocation over untrusted data; no unbounded growth) |
| 15 | Documentation and comments accurate (no stale or misleading claims) |
| 16 | Tests exist and pass for the behavior (named) or the gap is recorded as FAIL/N/A |
| 17 | Failure modes and limitations reported honestly (nothing unrun is claimed) |
| 18 | Integration: callers use the package correctly; the whole solution builds clean (warnings as errors) |
| 19 | Regression risk: matches neighbours, minimal surface, no dead code introduced |
| 20 | Evidence recorded: exact command and observed output for this pass |

## Environment at review time

- Windows 11 Home 10.0.26300.10253 (26H2) x64; Intel Core Ultra 5 225F (10 cores / 10 logical); 15.5 GiB RAM.
- NVIDIA GeForce RTX 5060 8 GB (7.7 GiB dedicated, driver 32.0.16.2147 / 621.47); display 1920x1080 @ 240 Hz, DPI 96;
  D3D12 feature level 12_1 device created. No AMD or Intel GPU present.
- .NET 10 SDK (`net10.0` / `net10.0-windows`), pwsh 7.7.1 and Windows PowerShell 5.1 available.
- CompatLab test suite: 70 tests, 70 passed; CLI selftest 7/7 passed (`scripts\test.ps1`, `logs\compatlab-test-release.log`).
- Suspect port: launcher 3.2.0, Classic engine local build v3.1.0 (commit 25ca103d, GPL-3.0-or-later), Native v3.2.0
  present; game at `C:\Games\GTA6\game\game_scarlett_master.exe` treated read-only.

## Pass index

| Pass | Work package | Part file |
|---|---|---|
| 01 | Platform hardware/OS probe | `passes-01-07.md` |
| 02 | D3D12 / DXGI probe | `passes-01-07.md` |
| 03 | Capabilities matrix | `passes-01-07.md` |
| 04 | Compatibility & navigation | `passes-01-07.md` |
| 05 | Diagnostics report + export | `passes-01-07.md` |
| 06 | Logging | `passes-01-07.md` |
| 07 | Error handling + status/hardware models + AppInfo | `passes-01-07.md` |
| 08 | Settings codec/validator/migrator | `passes-08-14.md` |
| 09 | Plugins manifest validator | `passes-08-14.md` |
| 10 | Updates manifest verifier + staging | `passes-08-14.md` |
| 11 | Targets validation/inspection | `passes-08-14.md` |
| 12 | Workspace paths / path guard / redaction | `passes-08-14.md` |
| 13 | Workspace bootstrap, temp workspace, repository auditor | `passes-08-14.md` |
| 14 | Benchmarks | `passes-08-14.md` |
| 15 | CLI framework + core commands | `passes-15-20.md` |
| 16 | CLI data commands | `passes-15-20.md` |
| 17 | Test suite and build scripts | `passes-15-20.md` |
| 18 | Port build, provenance and binaries | `passes-15-20.md` |
| 19 | Port presets & vendor tooling | `passes-15-20.md` |
| 20 | Port launch wrappers, runtime smoke and documentation | `passes-15-20.md` |

## Totals (400 checks)

| Part | Passes | PASS | FAIL | N/A | Total |
|---|---|---|---:|---:|---:|---:|
| `passes-01-07.md` | 01–07 (Platform/Core) | 124 | 13 | 3 | 140 |
| `passes-08-14.md` | 08–14 (Settings/Plugins/Updates/Targets/Workspace/Benchmarks) | 114 | 26 | 0 | 140 |
| `passes-15-20.md` | 15–20 (CLI/tests/scripts/port/docs) | 103 | 16 | 1 | 120 |
| **Total** | **20 passes** | **341** | **55** | **4** | **400** |

The 55 FAILs are real findings recorded by the reviewers (not environment blockers): broad exception swallowing in platform
probes, incomplete DXGI/Vulkan COM cleanup, `StructuredLogger.UpdateOptions(Func)` no-op, no CLI-layer or port-script
automated tests, `test.ps1` skipping selftest when the binary is missing, hardware-bound `PlatformTests`, `bench compare`
exit code 0 on non-comparable records, duplicate-key JSON crash in benchmark import, no plugin/update runtime, etc.
Each pass row carries file:line, test name, or command evidence. None of the reviewers changed source, tests, port
scripts, or upstream files.

---

<!-- BEGIN passes-01-07 -->

# Engineering Review — Passes 01–07

Date: 2026-12-30. Scope: passes 01–07 (Platform probe, DXGI probe, capabilities matrix, compatibility and navigation,
diagnostics report/export, logging, error handling/status and hardware models/AppInfo). Verified against the source
snapshot in `<repo>`; only this review file was written. No `src\`, `tests\`, `port\`, or
`references\Suspect` file was modified.

## Review totals

| Pass | PASS | FAIL | N/A | Total |
|---|---:|---:|---:|---:|
| 01 Platform hardware/OS probe | 18 | 2 | 0 | 20 |
| 02 D3D12 / DXGI probe | 19 | 1 | 0 | 20 |
| 03 Capabilities matrix | 19 | 1 | 0 | 20 |
| 04 Compatibility & navigation | 18 | 2 | 0 | 20 |
| 05 Diagnostics report + export | 20 | 0 | 0 | 20 |
| 06 Logging | 16 | 3 | 1 | 20 |
| 07 Error handling + status/hardware models + AppInfo | 14 | 4 | 2 | 20 |
| **Total** | **124** | **13** | **3** | **140** |

## Verification commands run

```
cd <repo>
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1
```

Observed: `Build succeeded. 0 Warning(s) 0 Error(s)` for all four projects; final line `Build OK (Release): 4 projects.`

```
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1
```

Observed: `Total: 70  Passed: 70  Failed: 0  Skipped: 0  Elapsed: 15.08 s`; CLI selftest `7/7 checks passed.`

```
& <repo>\src\Compat.Cli\bin\Release\net10.0-windows\CompatLab.Cli.exe env
& <repo>\src\Compat.Cli\bin\Release\net10.0-windows\CompatLab.Cli.exe capabilities
```

Observed for `env`: Windows 11 Home 10.0.26300.10253 (26H2) X64; Intel Core Ultra 5 225F, 10 cores / 10 logical;
15.5 GiB RAM; NVIDIA GeForce RTX 5060 (vendor 0x10DE, device 0x2D05, driver 32.0.16.2147, 7.7 GiB dedicated) plus
Microsoft Basic Render Driver; display `\\.\DISPLAY1` 1920x1080 @ 240 Hz DPI 96; D3D12 feature level 12_1 device
created (HRESULT 0x00000000); Vulkan loader present, no Vulkan device enumeration; AC power; `gpu.temperature`
explicitly `unavailable` (`Unavailable`).

Observed for `capabilities`: 13 base capabilities plus `graphics.adapter_enumeration`; D3D12 Implemented; testbed
Unsupported (`binary present=False`); Vulkan/framegen/upscaling/game launch/plugin runtime/online updates
Unsupported; `graphics.debuglayer` Experimental with evidence `testbed not built`.

## Global findings (all are real gaps, not environment blockers)

| ID | Pass | Finding | Evidence | Severity |
|---|---|---|---|---|
| F-01 | 01 | Best-effort probes swallow broad exceptions and return default-looking values (`0` cores, empty displays, `OnAcPower=false`) with no unavailable/error flag. | `WindowsSystemProbe.cs:114-147`, `224-303` | Medium |
| F-02 | 01 | Unused P/Invoke declarations and constants remain in `NativeMethods.cs` (`GetSystemTimes`, `PowerReadFriendlyName`, `D3D12GetDebugInterface`, console APIs, `GetSystemMetrics`, error constants). | `NativeMethods.cs:11-12`, `37-42`, `63-64`, `145-146`, `155-171` | Low |
| F-03 | 02 | COM/DXGI resource cleanup is incomplete: the `IDXGIFactory1` RCW created from `factoryPtr` is never released with `ReleaseComObject`; an adapter RCW leaks if an exception occurs before line 97; `NativeLibrary.TryLoad("vulkan-1.dll", out _)` discards the loaded handle. | `DxgiProbe.cs:78-98`, `109-112`, `174-178` | Medium |
| F-04 | 03 | `graphics.debuglayer` is always `Experimental`, even when `testbedBinaryPresent` is `false` and evidence says `testbed not built`. It also does not probe Graphics Tools availability. | `Capabilities.cs:80-82`; CLI `capabilities` output above | Low |
| F-05 | 04 | Overall compatibility status is incoherent for invalid/unsupported targets: redundant ternary always returns `Experimental` when there are no config errors, while the headline says the environment needs attention. | `CompatibilityAndNavigation.cs:60-63`, `65-69`; test only asserts headline (`PluginUpdateCapabilityTests.cs:416-419`) | High |
| F-06 | 04 | `CompatibilityEvaluator` and `NavigationModel` have no production caller; they are exercised only by tests (CLI has no compatibility/navigation command and there is no UI project). | grep of `src` and `tests`; `CliApp.cs:149-165` | Medium |
| F-07 | 06 | `StructuredLogger.UpdateOptions(Func<LogRotationOptions> update)` invokes `update()` and discards the returned options; options never change through the public delegate overload. | `Logging.cs:103-109`; CLI uses the direct overload (`CliApp.cs:61-66`) | High |
| F-08 | 06 | `Log` reads `_options.MinimumLevel` outside `_gate` while `UpdateOptions(LogRotationOptions)` replaces `_options` under the lock; threshold updates are a data race and can be observed stale. | `Logging.cs:124-129`, `111-121` | Medium |
| F-09 | 06 | A single record larger than `MaxBytes` is never rejected or split; every subsequent write rotates the oversized record, and `SanitizeFields` has no per-value length cap before serialization. `LogTailReader` also numbers selected tail lines from 1 rather than physical file line numbers. | `Logging.cs:124-143`, `145-158`, `166-183`, `240-265` | Medium |
| F-10 | 07 | `ErrorMapper.FromSettingsLoad` accepts a loose string and silently maps every status other than `Failed`/`RecoveredFromBackup` (including `LoadedWithIssues` and `Migrated`) to success `CFG-000`; `FromTargetValidation` maps every `NeedsAttention` cause (invalid chars, too-long path, reparse point, unreadable metadata, unconfirmed authorization, relative path) to `TGT-002` / `TargetUnauthorized`. | `ErrorHandling.cs:32-54`; `Targets.cs:29-70` | High |
| F-11 | 07 | `ErrorHandling.cs` (`ErrorCodes`, `ErrorMapper`, `UserFacingError`, `SettingsLoadSnapshot`) and `StatusMessage` have no production callers and no tests; the CLI uses inline strings and `StatusLabels` directly. | grep of `src` and `tests`; `CliApp.cs:167-171`, `Commands.cs:155-171` | Medium |

No build failure, test failure, or hardware-dependent blocker was observed on the review host. Cross-vendor
hardware (AMD/Intel GPUs, battery-backed power state) was not present and is not claimed as tested; the one-GPU
review environment is noted under each pass's check 08.

---

## Pass 01 — Platform hardware/OS probe

Scope files: `src\Compat.Platform\WindowsSystemProbe.cs`, `src\Compat.Platform\Native\NativeMethods.cs`,
`src\Compat.Platform\FileMetadataInspector.cs`, `src\Compat.Core\Models\HardwareModels.cs`.
Tests: `PlatformTests` (7 named tests in `tests\Compat.Tests\PlatformTests.cs`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:18` describes Windows probe: OS/CPU/memory/GPU/display/power via Win32, DXGI, D3D12) and `WindowsSystemProbe.cs:11-71`. |
| 02 | PASS | `WindowsSystemProbe.Collect` builds the complete snapshot and capability list; `ReadOs`, `ReadCpuName`, `ReadPhysicalCoreCount`, `ReadMemoryBytes`, `ReadGpus`, `DisplayProbe`, `PowerProbe`, `ProcessSampler` all implemented (`WindowsSystemProbe.cs:28-335`). No TODO/stub returns. |
| 03 | PASS | Registry names are trimmed/collapsed (`WindowsSystemProbe.cs:102-111`); hex tokens are bounded to 4 hex digits (`197-205`); display enumeration callbacks check API returns (`226-269`); invalid/null attach handled (`305-335`). No user path enters the probe. |
| 04 | FAIL | Broad empty catches hide failures and yield plausible defaults: `ReadPhysicalCoreCount` returns 0 (`114-141`), `DisplayProbe` returns empty list (`226-269`), `PowerProbe` leaves `OnAcPower=false` (`272-303`), `ReadMemoryValue` catches all (`207-221`). `power.ac` is marked `DataSourceKind.Detected` even if `GetSystemPowerStatus` failed (`39-43`, `274-286`). This is F-01. |
| 05 | PASS | Probes are read-only (registry `OpenSubKey`, Win32 queries); the only process side effect is DPI awareness initialization (`21-25`), documented and idempotent via `Interlocked.Exchange`. No workspace/target writes. |
| 06 | PASS | `ReadPhysicalCoreCount` frees `Marshal.AllocHGlobal` in `finally` (`121-138`); `PowerProbe` frees `Guid` buffer with `LocalFree` (`291-295`); `Process` ownership belongs to caller and `ProcessSampler` only reads. |
| 07 | PASS | DPI init guarded by `Interlocked.Exchange` (`16`, `21-25`); otherwise `Collect` is per-call local state. `ProcessSampler` is mutable and not thread-safe; single-caller use is assumed (tested sequentially in `PlatformTests.cs:105-150`). |
| 08 | PASS | Exercised on actual host: `WindowsProbe_CollectsCompleteHardwareSnapshot` passed against RTX 5060, D3D12 12_1, 10 cores/10 logical, 1920x1080@240; `env` output matches. AMD/Intel adapters and battery status were not available on this host (not claimed). |
| 09 | PASS | Given the same machine, values are derived from OS/registry/DXGI state; timestamps are intentionally `UtcNow` (`WindowsSystemProbe.cs:45-46`). Tests use bounded time tolerance and invariant checks (`PlatformTests.cs:14-19`). |
| 10 | PASS | `WindowsProbe_CollectsCompleteHardwareSnapshot` asserts architecture, OS version, CPU, core counts, memory, GPU vendor, primary display, D3D12 result, Vulkan detail, unavailable GPU temp and capability evidence (`PlatformTests.cs:10-68`); `TargetMachine_MatchesDeclaredResearchHardware` asserts exact host values (`70-92`). |
| 11 | PASS | Edge cases tested: injected testbed presence (`PlatformTests.cs:94-103`), null/disposed process sampler (`131-150`), display fallback using monitor rect when mode query fails (`WindowsSystemProbe.cs:252-256`), memory fallback 0 only if API fails, and explicit unavailable sensor output (`39-43`). |
| 12 | PASS | Snapshot carries OS caption/version, CPU name, GPU name/driver/vendor, display device name, power state; no user profile, account name, or personal file path is collected or emitted. CLI `env` output verified. |
| 13 | PASS | `Compat.Platform.csproj:3-6` targets `net10.0-windows`, enables unsafe only for fixed buffers; P/Invoke signatures match Win32/data layouts (`NativeMethods.cs:15-158`; `DEVMODEW`, `MONITORINFOEXW`, `MEMORYSTATUSEX`). |
| 14 | PASS | Bounded work: processor-relationship loop bounded by returned buffer length and checks size (`WindowsSystemProbe.cs:128-135`); display enumeration is OS-callback bounded; registry enumeration filters 4-digit subkeys (`177`); process sample clamped to 0–100 (`331`). |
| 15 | PASS | Class and method comments match behavior (`WindowsSystemProbe.cs:11`, `318`; `NativeMethods.cs:5-7`); GPU temperature note accurately says no documented OS API (`42`, `300-301`). |
| 16 | PASS | All 7 `PlatformTests` pass in the `70/70` run; names: `WindowsProbe_CollectsCompleteHardwareSnapshot`, `TargetMachine_MatchesDeclaredResearchHardware`, `WindowsProbe_UsesInjectedTestbedPresenceForCapabilityGate`, `DisplayPowerAndProcessSamplers_ReturnBoundedValues`, `ProcessSampler_HandlesDisposedProcessGracefully`, `ProcessSampler_HandlesNullAttach`, `TestbedLocator_PointsAtArtifactsBin`. |
| 17 | PASS | No fabricated GPU temperature: explicitly `unavailable` with `DataSourceKind.Unavailable` and note (`WindowsSystemProbe.cs:39-43`, `300-301`); thermal/power limitation stated honestly. Failure paths that default silently are recorded as F-01 under check 04. |
| 18 | PASS | Callers integrate correctly: `Commands.ProbeHardware` constructs `WindowsSystemProbe` with `TestbedLocator.Exists` (`Commands.cs:103-108`), diagnostics/capabilities consume snapshot; solution builds with 0 warnings/0 errors. |
| 19 | FAIL | `NativeMethods.cs` contains unreferenced declarations (`GetSystemTimes`, `FILETIME`, `PowerReadFriendlyName`, `D3D12GetDebugInterface`, `AttachConsole`, `AllocConsole`, `FreeConsole`, `GetSystemMetrics`, `ERROR_INSUFFICIENT_BUFFER`, `ERROR_SUCCESS`). These are dead surface (F-02); `IID_ID3D12Device` is used by `DxgiProbe`. Neighbouring style in `DisplayProbe`/`PowerProbe` matches the file. |
| 20 | PASS | Evidence: `scripts\build.ps1` → `Build OK (Release): 4 projects`; `scripts\test.ps1` → `70/70`; CLI `env` output shows the observed host snapshot (listed above). |

---

## Pass 02 — D3D12 / DXGI probe

Scope files: `src\Compat.Platform\DxgiProbe.cs`, `src\Compat.Platform\Native\NativeMethods.cs` (D3D12/DXGI imports),
`src\Compat.Core\Models\HardwareModels.cs` (`GraphicsApiInfo`), `src\Compat.Platform\WindowsSystemProbe.cs`
(`ReadGpus`, `GraphicsRuntimeProbe` call).
Tests: `PlatformTests` DXGI/D3D12 assertions (`tests\Compat.Tests\PlatformTests.cs:10-68`, `94-103`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:18`) and `DxgiProbe.cs:5-8`, `116-123`: read-only DXGI 1.1 adapter enumeration, D3D12 device creation probe, Vulkan loader presence. |
| 02 | PASS | All interfaces/methods implemented: `IDXGIFactory1`, `IDXGIAdapter1`, `TryEnumerate`, `GraphicsRuntimeProbe.Probe`, `VulkanLoaderPresent`, `VulkanDetail`, `DescribeHr` (`DxgiProbe.cs:28-192`). No stubs/TODOs. |
| 03 | PASS | Handles missing factory pointer/HRESULT (`DxgiProbe.cs:71-77`), `EnumAdapters1` error vs not-found (`82-85`), failed `GetDesc1` (`85`), missing `d3d12.dll` (`125-128`), missing entry point (`142-146`), and non-`DXGI_ERROR_UNSUPPORTED` device HRESULT (`154-158`). |
| 04 | PASS | Failures returned as `false`/`detail` and `GraphicsApiInfo` detail strings rather than throwing (`DxgiProbe.cs:103-108`, `163-171`); `TryEnumerate` catches COM/loader failures; `D3D12CreateDevice` probe breaks on non-unsupported error instead of guessing. Resource leak in cleanup is checked separately at #06. |
| 05 | PASS | Read-only COM/D3D12 calls only; `D3D12CreateDevice` device handle is released (`DxgiProbe.cs:147-152`); no registry writes, files, or target access. |
| 06 | FAIL | Resource cleanup incomplete (F-03): `factory` RCW from `Marshal.GetObjectForIUnknown(factoryPtr)` (`DxgiProbe.cs:78`) is never `ReleaseComObject`'d; `adapter` release (`97`) is skipped if `GetDesc1` or list construction throws; `NativeLibrary.TryLoad("vulkan-1.dll", out _)` (`176`) drops the handle without `Free`. The raw `factoryPtr` is released in `finally` (`109-112`) and the device on success (`149`). |
| 07 | PASS | Probe uses local state only; no static mutable state; COM objects are per-call; thread safety of the probe is not claimed and callers construct a fresh probe/snapshot (`WindowsSystemProbe.cs:28-71`). |
| 08 | PASS | Actual host exercised: DXGI enumerated 2 adapters (RTX 5060 + Basic Render Driver); D3D12 device created at feature level 12_1 with HRESULT `0x00000000`; `WindowsProbe_CollectsCompleteHardwareSnapshot` asserts these (`PlatformTests.cs:41-49`). AMD/Intel adapters and Vulkan devices are not present; Vulkan device enumeration is correctly not claimed. |
| 09 | PASS | Deterministic given adapter/driver state: feature levels tried in fixed order 12_1→12_0→11_0 (`DxgiProbe.cs:133-160`), detail includes HRESULT and feature level; adapter loop order is DXGI index order (cap 32). Test asserts detail contains HRESULT/feature level (`PlatformTests.cs:42-45`). |
| 10 | PASS | Tests assert actual adapter count/primary GPU (vendor `0x10DE`, memory, driver version), D3D12 runtime/device/detail, DXGI/D3D11 presence, Vulkan detail (`PlatformTests.cs:28-49`, `78-86`); not merely no-throw. |
| 11 | PASS | Edge cases handled: no adapters → `DXGI returned no adapters` (`DxgiProbe.cs:99`), adapter cap 32 (`79`), `DXGI_ERROR_NOT_FOUND` termination (`83`), software adapter flag from `DXGI_ADAPTER_FLAG_SOFTWARE` (`95`), missing D3D12 runtime (`125-128`), feature-level fallback (`133-160`). |
| 12 | PASS | Outputs only OS/API detail strings and GPU identifiers; no user/personal paths; error text from exceptions is API-level. CLI `env` verified no sensitive fields. |
| 13 | PASS | COM vtable ordering for `IDXGIFactory1` (4 object methods + 5 factory + 2 factory1 methods) and `IDXGIAdapter1` (4 object + 3 adapter + GetDesc1) matches documented DXGI interfaces (`DxgiProbe.cs:28-61`); `DXGI_ADAPTER_DESC1` layout uses Unicode 128-char description, `UIntPtr` sizes, LUID (`12-26`). `net10.0-windows` target. |
| 14 | PASS | Adapter enumeration capped at 32 (`DxgiProbe.cs:79`); no unbounded arrays; fixed struct layout; feature-level loop fixed 3 entries (`133`). |
| 15 | PASS | Comments accurately describe read-only DXGI 1.1 enumeration and feature-level probe; `DescribeHr` includes documented SDK-component/unsupported/device-removed names (`DxgiProbe.cs:184-191`). |
| 16 | PASS | DXGI/D3D12 path covered by `WindowsProbe_CollectsCompleteHardwareSnapshot` and `WindowsProbe_UsesInjectedTestbedPresenceForCapabilityGate`; both pass in `70/70`. No COM failure-injection test exists; noted under #10/#16 coverage. |
| 17 | PASS | Honest details: Vulkan says loader present but no device enumeration (`DxgiProbe.cs:180-182`); D3D12 reports exact tested feature level and HRESULT (`151`, `159`); `not tested` remains null when DLL absent (`127-128`, `163-171`). |
| 18 | PASS | `WindowsSystemProbe.ReadGpus` calls `DxgiProbe.TryEnumerate` and merges registry driver metadata (`WindowsSystemProbe.cs:149-167`); `GraphicsRuntimeProbe.Probe` called at line 37; solution builds clean. |
| 19 | PASS | Matches neighbour style (`NativeMethods` P/Invoke declarations, records returned); no duplicate probe; `D3D12GetDebugInterface` unused declaration in NativeMethods recorded under Pass 01 #19, not introduced here. |
| 20 | PASS | Evidence: `scripts\build.ps1` and `scripts\test.ps1` output above; CLI `env` detailed above (`D3D12 feature level 12_1`, `DXGI enumerated 2 adapter(s)`); `PlatformTests.cs:17-49` assertions pass. |

---

## Pass 03 — Capabilities matrix

Scope files: `src\Compat.Core\Capabilities\Capabilities.cs`, `src\Compat.Core\Models\StatusModels.cs`,
`src\Compat.Platform\WindowsSystemProbe.cs:62-70` (adapter capability addition).
Tests: `CapabilityAndCompatibilityTests` (4 named tests in `tests\Compat.Tests\PluginUpdateCapabilityTests.cs:300-366`),
`PlatformTests.WindowsProbe_CollectsCompleteHardwareSnapshot` (`:59-67`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:17`) and `Capabilities.cs:7-99` (truthful framegen/upscale policy and evidence-based evaluator). |
| 02 | PASS | `FrameGenerationPolicy`, `UpscalePolicy`, `CapabilityEvaluator.Evaluate` fully implement all 13 base capabilities plus optional adapter enumeration; no stubs/TODO. |
| 03 | PASS | Evaluator takes typed `HardwareSnapshot` and `bool`; handles `D3D12DeviceCreated` true/false/null, empty displays, absent testbed (`Capabilities.cs:42-99`); nullable `FeatureStatus.Unknown` path tested (`PluginUpdateCapabilityTests.cs:360-365`). |
| 04 | PASS | Pure evaluation; no exceptions thrown by evaluator; absent evidence maps to `Unknown`/`Unsupported` rather than assuming support (`Capabilities.cs:51-82`). |
| 05 | PASS | Pure in-memory computation; no side effects, writes, or resource use. |
| 06 | PASS | No disposable resources; static mode lists initialized once. |
| 07 | PASS | Policy lists are read-only projections (`IReadOnlyList`); evaluator creates a new list per call; no shared mutable state (`Capabilities.cs:13`, `29`, `42-98`). |
| 08 | PASS | Actual host: D3D12 Implemented, testbed Unsupported because binary absent, Vulkan/framegen/upscaling Unsupported, adapter enumeration Implemented; CLI `capabilities` output confirms. AMD/Intel-specific runtime not claimed. |
| 09 | PASS | Deterministic mapping from snapshot/testbed bool; synthetic tests assert exact statuses for true/false/null device and zero displays (`PluginUpdateCapabilityTests.cs:346-365`). |
| 10 | PASS | Tests assert all IDs/titles/summaries/evidence non-empty, 13 distinct IDs, D3D12/testbed/Vulkan/framegen/upscaling statuses, framegen accounting labels never call generated frames native (`PluginUpdateCapabilityTests.cs:300-366`). |
| 11 | PASS | Edge cases: absent testbed → Unsupported (`61-64`), D3D12 null → Unknown (`56-59`), display zero → Unknown (`51-54`), devices flags, framegen 4x not exposed and `FrameAccountingLabel("2x")` says unsupported generated (`23-24`, tests `304-315`). |
| 12 | PASS | Capability result fields contain only OS/API/GPU evidence and policy text; no user paths or secrets. CLI output verified. |
| 13 | PASS | `Compat.Core.csproj:3` targets `net10.0`; enums/records are platform-agnostic; `CapabilityEvaluator` only consumes models. `net10.0-windows` probe calls it correctly. |
| 14 | PASS | Fixed 13 base entries + optional 1; no loops over untrusted data beyond bounded snapshot display list (`Capabilities.cs:54`). |
| 15 | PASS | Comments accurately state no generated frames labelled native, no name-based GPU inference, no licensed SDK integration (`Capabilities.cs:7-10`, `16-24`, `32-35`). |
| 16 | PASS | `FrameGenerationPolicy_ExposesOffOnly...`, `UpscalePolicy_OnlyNativeIsImplemented`, `CapabilityEvaluator_GatesOnEvidenceNotGpuNames`, `CompatibilityEvaluator_IsTruthful...` pass; `PlatformTests.WindowsProbe_...` asserts adapter enumeration capability (`PlatformTests.cs:59-67`). |
| 17 | FAIL | `graphics.debuglayer` returns `FeatureStatus.Experimental` unconditionally (`Capabilities.cs:80-82`) even when `testbedBinaryPresent=false` (CLI output: `[Experimental] ... Evidence: testbed not built`). It also assumes `--debug`/Graphics Tools capability without probing it. This contradicts truthful-evidence policy used by every other capability (F-04). |
| 18 | PASS | Used by `WindowsSystemProbe.Collect` (`WindowsSystemProbe.cs:62-70`), CLI `capabilities`/`diagnose` (`Commands.cs:250-253`, `267-276`), diagnostics builder; solution builds clean. |
| 19 | PASS | Matches neighbour `CapabilityResult` record style (`StatusModels.cs:56-62`) and evidence convention; no duplicate evaluator. |
| 20 | PASS | Evidence: `scripts\test.ps1` 70/70 includes the four capability tests; CLI `capabilities` output above shows the 14 capability rows and statuses. |

---

## Pass 04 — Compatibility and navigation

Scope files: `src\Compat.Core\Compatibility\CompatibilityAndNavigation.cs`,
`src\Compat.Core\Capabilities\Capabilities.cs` (for status policy references), `tests\Compat.Tests\PluginUpdateCapabilityTests.cs:369-478`.
Tests: `CapabilityAndCompatibilityTests.CompatibilityEvaluator_IsTruthfulAboutUnsupportedAndReadyStates`,
`NavigationTests.Pages_CoverAllSettingsPagesWithUniqueIdsAndShortcuts`,
`NavigationTests.State_SelectsByShortcutAndWraps`,
`NavigationTests.State_GuardsEmptyAndOutOfRangeInitialIndex`.

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:17`) and `CompatibilityAndNavigation.cs:9-142` (`CompatibilityEvaluator`, `NavigationModel`, `NavigationState`). |
| 02 | PASS | All 6 compatibility checks and 10 navigation pages implemented; no stubs/TODOs; navigation methods all have bodies (`CompatibilityAndNavigation.cs:27-142`). |
| 03 | PASS | `NavigationState` rejects empty page list (`106`), clamps initial index (`108`), `Select`/`IndexOf` handle null/unknown (`95-96`, `114-125`), `ActivateShortcut` returns false for unknown (`130-141`); tests cover (`PluginUpdateCapabilityTests.cs:428-478`). |
| 04 | FAIL | Overall status logic is broken for target failure paths (F-05): lines `60-63` use `checks.Any(...) && configErrors.Count == 0 && target.Status is Ready or Experimental or Missing ? (target.Status == Missing ? Experimental : Experimental) : configErrors.Count > 0 ? NeedsAttention : Experimental`. Both ternary branches produce `Experimental`; when `target.Status` is `Unsupported`/`NeedsAttention`/`Unknown` and config is clean, overall is still `Experimental` while the headline says "Research environment needs attention" (`65-69`). The test at `PluginUpdateCapabilityTests.cs:416-419` asserts only the headline and target check, not `OverallStatus`, so the gap is uncaught. |
| 05 | PASS | Evaluator and navigation are pure computations/mutable state only; no writes, file, or network side effects. |
| 06 | PASS | No disposable/unmanaged resources; `NavigationState` holds only list/index. |
| 07 | PASS | `CompatibilityEvaluator` is stateless static and depends only on inputs; `NavigationState` is a single-threaded UI state machine (not synchronized; documented as UI-independent state, `CompatibilityAndNavigation.cs:99-101`). |
| 08 | PASS | Compatibility uses `snapshot.GraphicsApis.D3D12DeviceCreated` and testbed flags; synthetic tests cover true/false/null and testbed present/unverified (`PluginUpdateCapabilityTests.cs:369-423`). Host D3D12 probe is Implemented as shown by CLI `capabilities`. |
| 09 | PASS | Pure deterministic mapping; test uses `Synthetic.Hardware()` and fixed settings (`PluginUpdateCapabilityTests.cs:371-423`). No timestamps or external state. |
| 10 | PASS | Tests assert check count, non-empty title/message/detail, D3D12/testbed/target statuses, config errors/warnings, headline for missing/ready/bad target and D3D12 failure (`PluginUpdateCapabilityTests.cs:369-423`); navigation tests assert page IDs/shortcuts/index wrap/clamp (`428-478`). |
| 11 | PASS | Edge cases covered: missing target, ready target, unverified testbed, config error/warning, bad root target `C:\`, D3D12 false; nav empty pages, out-of-range initial indices, unknown page/shortcut. Incoherent overall result is recorded at #04, not repeated here. |
| 12 | PASS | Outputs contain check titles/messages/sanitized target detail and static policy text; no raw target path or user profile. Navigation page metadata is static. |
| 13 | PASS | `Compat.Core.csproj` `net10.0`; no Windows-only API used in these files. |
| 14 | PASS | Fixed 6 checks and 10 pages; loops bounded by list count; no allocations over external data beyond supplied list. |
| 15 | PASS | Comments/records describe evidence checks and honest unsupported launch/upscaling (`CompatibilityAndNavigation.cs:50-58`, `77`); no stale claim except the bug in #04. |
| 16 | PASS | Named tests above are part of `PluginUpdateCapabilityTests` and all pass in `70/70`; the `OverallStatus` gap is recorded as FAIL at #04. |
| 17 | PASS | Per-check messages and static "Unsupported" flags for game launch/upscaling are honest; headline distinguishes "no target selected" and "needs attention" (`65-69`). The contradicting `OverallStatus` is captured under #04. |
| 18 | FAIL | Integration gap (F-06): `CompatibilityEvaluator` and `NavigationModel`/`NavigationState` have no callers under `src` other than their own declarations (grep across `src` returned only the defining file); CLI `CliApp.cs:149-165` has no compatibility or navigation command, and there is no UI project in the workspace. They are exercised only by tests. Solution builds clean. |
| 19 | PASS | Matches `StatusModels` status enums and record style; navigation page IDs match `SettingsValidator.KnownPages` (asserted in test line 434); no duplicate model. |
| 20 | PASS | Evidence: `scripts\test.ps1` 70/70 lists all four `CapabilityAndCompatibilityTests`/`NavigationTests` tests passing; static evidence lines above; build `Build OK (Release): 4 projects`. |

---

## Pass 05 — Diagnostics report + export

Scope files: `src\Compat.Core\Diagnostics\Diagnostics.cs`,
`src\Compat.Cli\Commands.cs:208-309` (CLI diagnose), `src\Compat.Cli\Commands.cs:455-470` (selftest diagnostic).
Tests: `DiagnosticsTests.Report_BuildsAllSectionsAndSanitizesSensitiveData`,
`Report_ExclusionsRemoveFieldsAndEmptySections`, `Report_ExportStaysInsideWorkspace`,
`Report_HandlesMissingHardwareAndEmptyData`, `ReportSanitizer_DetectsProfilePathsAndSecrets`
(`tests\Compat.Tests\TargetAndDiagnosticsTests.cs:220-347`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:17`, `63` CLI diagnose) and `Diagnostics.cs:14-252` (report model, builder, render, exclusions, export, sanitizer). |
| 02 | PASS | All sections (system, capabilities, settings, benchmarks, target, logs) and all rendering/export/sanitizer methods implemented (`Diagnostics.cs:57-225`, `236-252`); no stubs/TODOs. |
| 03 | PASS | Export validates output path through `IPathGuard.ValidateUnderRoot(outputPath, allowRoot:false)` before writing (`209-213`); path traversal/outside-workspace rejected and tested (`TargetAndDiagnosticsTests.cs:302-309`). Inputs are typed records; exclusion keys are a set lookup. |
| 04 | PASS | Export returns `(false, null, error)` for guard rejection and catches `IOException`/`UnauthorizedAccessException` during create/write (`Diagnostics.cs:211-224`); build/render handle null hardware, zero capabilities, null benchmark, null metadata, empty logs (`90-93`, `130-133`, `142-145`, `150`). Note: write is a direct `File.WriteAllText` rather than temp+rename, so a mid-write disk failure could leave a partial report; no exception escapes the declared IO/ACL cases. |
| 05 | PASS | Only writable target is the caller-supplied output path, forced inside workspace by guard (`209-219`); report content is in-memory; no upload/network code; `Export` test verifies outside path and traversal create nothing (`TargetAndDiagnosticsTests.cs:302-309`). |
| 06 | PASS | `File.WriteAllText` and `File.ReadAllText` close their handles; no unmanaged resources in report builder/sanitizer. |
| 07 | PASS | Builder/render are pure over inputs; `Clone` in `ApplyExclusions` uses JSON round-trip and never mutates original (`182-186`, test `TargetAndDiagnosticsTests.cs:276`); static serializer options are read-only after init (`50-55`). No concurrent shared mutable state. |
| 08 | PASS | Report renders actual host probe data via CLI `diagnose` (`Commands.cs:250-308`); hardware-independent fallback tested with null hardware (`TargetAndDiagnosticsTests.cs:313-325`); no device-specific feature is claimed. |
| 09 | PASS | `Build` accepts `ISystemClock` and tests pass `FixedClock` (`Diagnostics.cs:57-63`, `TargetAndDiagnosticsTests.cs:226-228`); JSON property ordering/format deterministic; tests assert exact schema shape/values. |
| 10 | PASS | Tests assert all six sections/fields, exact version/generated time, redaction of `supersecret`/`abc123`, target path sanitization, exclusions not mutating original, JSON schema/sections, export outside/traversal rejection, and sanitizer detections (`TargetAndDiagnosticsTests.cs:221-347`). |
| 11 | PASS | Edge cases tested: missing hardware/empty data (`313-325`); exclusions remove fields and drop empty sections (`265-281`); outside and `..` traversal export (`302-309`); malformed/unredacted inputs detected by sanitizer (`328-347`). |
| 12 | PASS | `Add` applies `LogRedactor.RedactText` to every hardware/capability/target/log value (`Diagnostics.cs:161-162`); log entries redact both key-value rendering and full entry text (`154-155`); target path uses `TargetValidator.SanitizeDisplayPath` (`108`); tests assert no `supersecret`/`abc123`/raw target path (`238-261`). `AddSetting` (`164-168`) does not call `RedactText` on the value, but the current values are validated enums/numbers/booleans or the already-sanitized target path; no reachable secret path found. |
| 13 | PASS | `Compat.Core` `net10.0`; paths handled with workspace guard; no Windows-only API in Diagnostics. CLI target is `net10.0-windows`. |
| 14 | PASS | Fixed six sections; log selection takes last 20 warn/error (`149`); capability/display lists come from bounded probe; no unbounded loops over external data. JSON clone is bounded by report size. |
| 15 | PASS | Comments/notice accurately state local sanitized report and nothing uploaded automatically (`Diagnostics.cs:19`, `57-63`); section titles match content (`65`, `96`, `105`, `124`, `136`, `148`). |
| 16 | PASS | All 5 named `DiagnosticsTests` pass in `70/70`; selftest `diagnostic-report-sanitized` passes (7/7). |
| 17 | PASS | Honest "Unavailable"/"None recorded"/"No metadata inspection result available" states (`90-93`, `130-145`); sanitizer warning surfaces in CLI if findings (`Commands.cs:304-306`). No unrun claim. |
| 18 | PASS | CLI `Diagnose` builds/exports/renders and selftest constructs report (`Commands.cs:267-308`, `455-466`); solution builds clean with 0 warnings/0 errors. |
| 19 | PASS | Matches neighbour style (`DiagnosticReport` mutable section classes, records for input/check); no duplicate redactor (uses `LogRedactor`); no dead helper in file. |
| 20 | PASS | Evidence: `scripts\build.ps1` → `Build OK (Release): 4 projects`; `scripts\test.ps1` → `70/70`, selftest line `PASS diagnostic-report-sanitized — clean text and JSON`; five `DiagnosticsTests` listed PASS. |

---

## Pass 06 — Logging

Scope files: `src\Compat.Core\Logging\Logging.cs`,
`src\Compat.Cli\CliApp.cs:14-142` (CLI logger wiring), `src\Compat.Cli\Commands.cs:311-340` (logs tail).
Tests: `LoggingTests` (6 named tests in `tests\Compat.Tests\LoggingAndBenchmarkTests.cs:8-144`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:17`) and `Logging.cs:5-277` (levels, redactor, structured JSONL logger, rotation, tail reader). |
| 02 | FAIL | `StructuredLogger.UpdateOptions(Func<LogRotationOptions> update)` invokes `update()` and discards its return value (`Logging.cs:103-109`); no assignment to `_options` occurs, so the delegate overload is a silent no-op (F-07). The direct `UpdateOptions(LogRotationOptions)` overload used by `CliApp.ApplyLogOptions` (`CliApp.cs:52-67`) works. |
| 03 | PASS | Boundary handling: `SanitizeToken` strips non-alphanumerics and maps empty to `unknown` (`Logging.cs:160-164`); keys sorted case-insensitively; null fields handled; `LogTailReader` clamps entry count 1..2000 (`220`), checks path exists (`219`), catches malformed JSON (`246-264`) and IO/Unauthorized/Argument (`268-271`). |
| 04 | PASS | File IO failures are caught in `Log` (`138-141`) so logging never crashes the launcher, as documented; `RotateIfNeeded` runs inside lock and exceptions are caught by the outer `Log` catch. `UpdateOptions(Func)` fails silently by design bug recorded at #02. |
| 05 | PASS | Writes only to `CurrentLogFile` under constructor-supplied `logsDirectory` (`91-99`, `134-136`); field paths use injected `pathRedactor` (`145-157`); no writes outside logs directory. |
| 06 | PASS | `IDisposable` sets `_disposed` under lock (`196-199`); `AppendAllText` opens/closes per write, no persistent stream; `LogTailReader` uses `using var stream` (`223-235`); rotation closes via File APIs. |
| 07 | FAIL | `Log` reads `_options.MinimumLevel` before acquiring `_gate` (`124-126`), while `UpdateOptions(LogRotationOptions)` assigns `_options` under `_gate` (`111-121`). A concurrent level change is a data race (no memory barrier on the reader) and the threshold may remain stale or change after the check (F-08). `_disposed` and rotation/writes are correctly under lock. |
| 08 | N/A | Logging has no hardware/device-dependent capability; it is local file I/O only. No GPU/vendor path to exercise. |
| 09 | PASS | JSONL field order is sorted; redaction deterministic; tests assert exact redacted values and raw absence (`LoggingAndBenchmarkTests.cs:10-48`); timestamps use `UtcNow` by design (`Logging.cs:127`), so line timestamps vary between runs. |
| 10 | PASS | Tests assert on-disk raw file has no `hunter2`/`abc.def.ghi`/`D:\Secret`, redacted `[REDACTED]`, `<workspace>/logs/x.txt`, `<external-path:D:/>`, `%USERPROFILE%`; rotation retains configured files; tail reader rejects malformed/truncates long lines; concurrency produces 100 valid lines (`LoggingAndBenchmarkTests.cs:10-143`). |
| 11 | FAIL | Edge cases not fully bounded (F-09): `Log` serializes arbitrary field values with no per-value cap before `RotateIfNeeded(line.Length)` (`124-136`, `145-158`); a single record larger than `MaxBytes` is written anyway (only subsequent writes rotate it, `166-183`). `LogTailReader` numbers selected tail rows starting at 1 (`240-245`) rather than physical line numbers, and truncates `Raw` at 4096 chars before JSON parse (`244`) while parsing untruncated line (`248`). |
| 12 | PASS | Redaction tested for sensitive keys, Bearer tokens, secret assignments, profile paths, workspace/external paths (`LogRedactor` `37-79`; test `LoggingAndBenchmarkTests.cs:30-47`); raw file contains none of the test secrets. Note: `LogTailReader` re-applies only `LogRedactor.RedactText` to values (`257`), not `_pathRedactor` or sensitive-key masking, relying on logs having been written through the redacting logger; `Raw` preserves the written line as designed. |
| 13 | PASS | `Compat.Core.csproj` `net10.0`; uses `System.Text.Json` and regex with `RegexOptions.Compiled`; path regex targets Windows drive/user-profile format (`Logging.cs:44`, `76-78`) consistent with Windows launcher. |
| 14 | PASS | `LogTailReader` hard caps: 512 KiB read (`207`, `225`), 2000 lines (`208`, `220`), 4096-char raw (`209`, `244`), 64 fields and 128/1024-char tokens/values (`253-258`); rotation retains configured files (`166-183`). Logger itself appends per call and lacks entry-value cap, recorded at #11. |
| 15 | PASS | Class/method comments match behavior (`Logging.cs:81`, `204`); `Flush` comment correctly states append closes per write (`188-194`). No claim of async/buffered write. |
| 16 | PASS | Six `LoggingTests` pass in `70/70`: `Logger_WritesRedactedStructuredJsonl`, `Logger_RespectsMinimumLevel`, `Logger_RotatesAndRetainsConfiguredFiles`, `LogTailReader_HandlesMalformedLongLinesAndCaps`, `Logger_ConcurrentWritesProduceValidLines`, `LogRedactor_LeavesNormalTextIntact`. No test covers `UpdateOptions` overloads or oversized single lines; gaps recorded as FAIL at 02/07/11. |
| 17 | PASS | Logging limitations are explicit in code comments/tests: file IO catch says logging must not take down launcher (`140`); `ReadTail` bounded and malformed-safe (`204-209`); no unrun claim. The no-op delegate and race are recorded as real gaps at #02/#07. |
| 18 | PASS | CLI constructs `StructuredLogger` with `guard.RedactPath` (`CliApp.cs:142`), calls `UpdateOptions(LogRotationOptions)` after settings load (`52-67`), logs command and tail path; solution builds clean. Unused delegate overload is recorded at #02. |
| 19 | PASS | Matches neighbour logging style (records, `IAppLogger` abstraction, `NullLogger`); no duplicate log writer; `TestSandbox.CreateLogger` uses same constructor (`TestSupport.cs:34-35`). |
| 20 | PASS | Evidence: `scripts\build.ps1` → `Build OK (Release): 4 projects`; `scripts\test.ps1` → `70/70`, all six `LoggingTests` PASS; specific assertions listed in rows above. |

---

## Pass 07 — Error handling, status/hardware models, AppInfo

Scope files: `src\Compat.Core\Errors\ErrorHandling.cs`,
`src\Compat.Core\Models\StatusModels.cs`, `src\Compat.Core\Models\HardwareModels.cs`, `src\Compat.Core\AppInfo.cs`.
Tests: none directly target `ErrorHandling.cs`; indirect coverage via `DiagnosticsTests`, `PlatformTests`, `TargetTests`,
`SettingsTests`, `PluginUpdateCapabilityTests`, CLI selftest.

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to README (`README.md:17` lists errors/model layer) and files: `ErrorHandling.cs:7-70` (error codes, `UserFacingError`, `ErrorMapper`), `StatusModels.cs:3-69` (status enums/labels, `CapabilityResult`, `StatusMessage`), `HardwareModels.cs:3-74` (hardware/display/API/power/sensor/snapshot/clock), `AppInfo.cs:4-10`. |
| 02 | PASS | Public surface complete: `ErrorCodes` constants, `ErrorMapper` methods for settings/target/benchmark/unexpected, `StatusLabels`, `CapabilityResult`, `StatusMessage`, hardware records, `IPlatformProbe`, `ISystemClock`, `AppInfo` product/version strings; no TODO/stub bodies. |
| 03 | FAIL | `ErrorMapper.FromSettingsLoad` accepts a loose `string Status` and treats every value other than `"Failed"` and `"RecoveredFromBackup"` as normal success (`CFG-000`, `"Configuration loaded normally."`, `ErrorHandling.cs:32-43`); `"LoadedWithIssues"`, `"Migrated"`, or arbitrary typo therefore become success. No conversion from typed `SettingsLoadResult`/`SettingsLoadStatus` exists. |
| 04 | FAIL | `FromTargetValidation` maps every `StatusIndicator.NeedsAttention` result to `ErrorCodes.TargetUnauthorized` (`TGT-002`) with authorization recovery text (`ErrorHandling.cs:45-54`), even though `TargetValidator` uses `NeedsAttention` for invalid characters, too-long path, relative path, reparse point, unreadable metadata, and unconfirmed authorization (`Targets.cs:29-70`); `Unknown`/`Experimental` fall through to accepted `TGT-000`. `FromSettingsLoad` misclassification is F-10. |
| 05 | PASS | Error mapping and model definitions are pure data/transformations; no writes, process, or filesystem side effects. |
| 06 | PASS | Records/static enums/labels hold no unmanaged or disposable resources. |
| 07 | PASS | `ErrorMapper` methods are stateless pure functions; model records are immutable `sealed record` values; `AppInfo` constants; no shared mutable state or concurrency assumption. |
| 08 | N/A | No hardware/device-dependent capability in this scope; status/hardware models are plain data contracts and `ISystemClock` abstraction. Hardware probes are reviewed in Pass 01/02. |
| 09 | PASS | Pure mappings deterministic for given inputs; `StatusLabels.ToDisplay` exhaustive switch with `Unknown` fallback (`StatusModels.cs:31-53`); `AppInfo` constants deterministic. |
| 10 | N/A | No direct test artifact for `ErrorHandling`/`StatusMessage`/`StatusLabels` to evaluate for behavioral assertions; gap recorded as FAIL at #16. Existing tests use `AppInfo.Version` only as input to other components (`TargetAndDiagnosticsTests.cs:217`, `317`). |
| 11 | PASS | Unknown enum values fall back to `"Unknown"` in `StatusLabels` (`StatusModels.cs:40`, `51`); records carry nullable optional fields (`PnpStatus`, `GraphicApis` bool?, `ThermalNote`, etc., `HardwareModels.cs:3-59`); mapping gaps for settings/target status are recorded at #03/#04. |
| 12 | PASS | Models contain hardware/OS identifiers and status text only; `AppInfo` contains product/version/publisher constants (`AppInfo.cs:6-9`); `Unexpected` technical detail uses `ex.GetType().Name + ": " + ex.Message` (`ErrorHandling.cs:63-67`) and is not automatically logged/displayed; callers must avoid putting secrets in exception messages. No secret/personal path leak found in the model definitions. |
| 13 | PASS | `Compat.Core.csproj` targets `net10.0`; `ISystemClock` uses `DateTimeOffset`; models use `uint`/`ulong` for adapter IDs/memory and nullable records; `AppInfo` plain constants. No platform-specific APIs in scope. |
| 14 | PASS | No loops, buffers, or unbounded allocations in ErrorHandling/StatusModels/HardwareModels/AppInfo; only fixed records and switch expressions. |
| 15 | PASS | XML docs/comments accurately describe purpose (`StatusModels.cs:3`, `55`; `HardwareModels.cs` record names; `ErrorHandling.cs:29`). `ErrorMapper` "translates technical failures" claim is overstated for the misclassified cases recorded #03/#04. |
| 16 | FAIL | No tests exist for `ErrorHandling.cs` (`ErrorCodes`, `ErrorMapper`, `UserFacingError`, `SettingsLoadSnapshot`) or `StatusMessage`; grep across `tests` found zero references. `AppInfo.Version` is only used as an input in `TargetAndDiagnosticsTests.cs:217,317`; no test validates AppInfo product title/publisher or status label mappings. |
| 17 | PASS | Model comments and labels are honest about `Unknown`/`Unavailable`; `ErrorMapper` recovery text is concrete where statuses are known, but the misclassification and fallback gaps are recorded as FAIL at #03/#04. No unrun claim in this pass's scope. |
| 18 | FAIL | Integration gap (F-11): grep across `src` finds no callers of `ErrorMapper`, `UserFacingError`, `ErrorCodes`, `SettingsLoadSnapshot`, or `StatusMessage`; CLI error paths use inline `Console.Error.WriteLine` / `Commands` strings (`CliApp.cs:167-171`, `Commands.cs:155-171`, `Commands.Data.cs`), so the centralized error contract is dead code. Whole solution still builds clean (`Build OK (Release): 4 projects`). |
| 19 | PASS | Matches neighbour record/enum conventions (`Models` namespace, sealed records, static labels); no duplicate error type outside `ErrorHandling.cs`; dead/unreferenced API is captured under #18, not duplicated here. |
| 20 | PASS | Evidence: `scripts\build.ps1` → `Build OK (Release): 4 projects`; `scripts\test.ps1` → `Total: 70 Passed: 70 Failed: 0 Skipped: 0`, CLI selftest `7/7 checks passed`; no direct `ErrorHandling` tests exist (grep result); file/line references above. |

---

## Hand-off summary

- PASS: 124
- FAIL: 13 (F-01 through F-11; F-05 and F-07 are highest impact; F-04 and F-10 are truthfulness/misclassification bugs; F-01/F-03/F-06/F-08/F-09/F-11 are resource, concurrency, edge-case, or integration gaps)
- N/A: 3 (Pass 06 #08 and Pass 07 #08/#10 — no hardware-dependent capability or direct test artifact in scope)
- Deliverable path: `<repo>\docs\review\passes-01-07.md`
- Verification: Release build 4 projects, 0 warnings, 0 errors; tests 70/70; CLI selftest 7/7.

<!-- END passes-01-07 -->

---

<!-- BEGIN passes-08-14 -->

# Engineering Review — Passes 08–14

Date: 2026-12-30. Scope: passes 08–14 (Settings, Plugins, Updates, Targets, Workspace paths,
Workspace bootstrap/audit, Benchmarks). Verified against the source snapshot in
`<repo>`; only this review file was written. No `src\`, `tests\`, `port\`, or
`references\Suspect` file was modified by this review.

## Review totals

| Pass | PASS | FAIL | N/A | Total |
|---|---:|---:|---:|---:|
| 08 Settings schema, migration, validation, store and backups | 15 | 5 | 0 | 20 |
| 09 Plugins manifest validator | 19 | 1 | 0 | 20 |
| 10 Updates manifest verifier and staging | 15 | 5 | 0 | 20 |
| 11 Targets validation and read-only metadata inspect | 18 | 2 | 0 | 20 |
| 12 Workspace paths, path guard and redaction | 16 | 4 | 0 | 20 |
| 13 Workspace bootstrap, temp/cleanup and repository audit | 14 | 6 | 0 | 20 |
| 14 Benchmarks statistics, validation, compare, store and export | 17 | 3 | 0 | 20 |
| **Total** | **114** | **26** | **0** | **140** |

No N/A rows: all seven passes are software-only library/CLI behaviour and every check could be
exercised on the Windows review host. No hardware-dependent capability was in scope, and no
behaviour was left untested because of missing hardware.

## Verification commands run

```
cd <repo>
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -NoRestore
```

Observed: `Build succeeded. 0 Warning(s) 0 Error(s)` across the four projects; final line
`Build OK (Release): 4 projects.`

```
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1
```

Observed: `Total: 70  Passed: 70  Failed: 0  Skipped: 0  Elapsed: 13.96 s` and
`Tests OK: Total: 70  Passed: 70  Failed: 0  Skipped: 0`; CLI selftest `7/7 checks passed.`
(Settings, plugin-validator, update-verifier-offline, benchmark, path-guard, diagnostic selftests all PASS).

CLI runtime checks used the Release binary
`src\Compat.Cli\bin\Release\net10.0-windows\CompatLab.Cli.exe` with `--workspace` pointing at a fresh
directory under `%TEMP%\milo-review-*`, so the repository was not dirtied. Outputs were
captured in `%TEMP%\milo-review-checks.out`, `%TEMP%\milo-review-checks2.out`, and
`%TEMP%\milo-review-plugins.ps1`. An API edge-case probe project at
`%TEMP%\milo-probe` produced `%TEMP%\milo-probe\probe.out` (44 cases; line numbers
cited below as "probe:NN").

## Review environment and method

- Read all source files in scope and the related tests: `SettingsCodec.cs`, `SettingsMigrator.cs`,
  `SettingsValidator.cs`, `AppSettings.cs`, `PluginManifestValidator.cs`, `UpdateManifestVerifier.cs`,
  `Targets.cs`, `FileMetadataInspector.cs`, `WorkspacePaths.cs`, `WorkspaceBootstrap.cs`,
  `RepositoryAuditor.cs`, `BenchmarkStore.cs`, `FrameTimeAnalyzer.cs`, `BenchmarkModels.cs`,
  `Commands.Data.cs`, `Commands.cs`, `CliApp.cs`, `README.md`, and the `SettingsTests`, `PluginTests`,
  `UpdateTests`, `TargetTests`, `WorkspaceTests`, and `BenchmarkTests` suites.
- Ran `scripts\test.ps1` on the current snapshot: 70/70 tests pass; CLI selftest 7/7.
- Exercised CLI behaviour in isolated sandboxes: settings v1 migration, malformed/out-of-range
  validation, backup/restore, duplicate-key and null-section edge cases, >1 MiB settings file;
  plugin manifest valid/invalid cases (14 fixtures); update verify/stage cases; target
  validate/inspect including final junction and junction-parent cases; workspace bootstrap/audit and
  junction-root case; benchmark analyze/import/compare/list/csv cases and synthetic JSON edge cases.
- Built and ran a throwaway C# probe against `CompatLab.Core.dll` for API-level edge cases that the
  CLI cannot reach directly (null arguments, duplicate JSON keys, null sections, `StoreRecord`
  without a summary, `Compare` with missing summaries, `PathGuard` edge inputs, `FromRoot("C:\\")`,
  `TempJanitor` unrelated folder, and 520-file audit truncation).

## Global findings (all are real gaps, not environment blockers)

| ID | Pass | Finding | Evidence | Severity |
|---|---|---|---|---|
| F-12 | 08 | Settings parsing crashes instead of returning a result on duplicate JSON keys, null JSON sections, and null input. `settings validate` on duplicate keys exits 1 with `The command failed: An item with the same key has already been added. Key: schemaVersion (Parameter 'key')`; `SettingsStore.Load` on a duplicate-key live file with a valid backup throws the same exception before backup recovery runs. `SettingsMigrator.Migrate` catches only `JsonException`. | `SettingsCodec.cs:19-47`, `SettingsMigrator.cs:15-26`; probe:4-6,11; CLI output line 152 | High |
| F-13 | 08 | Live settings load has no size cap: `SettingsStore.Load` uses `File.ReadAllText` on the live file with no limit. The CLI `settings validate` path caps at 1 MiB, but a 2 MiB live file loaded successfully (`exit=0`, 2,097,923 chars). | `SettingsCodec.cs:114-125`; `Commands.Data.cs:72-74`; CLI checks | Medium |
| F-14 | 08 | `settings show` serializes `AppSettings` without redacting `target.path`; a sandbox settings file with `%USERPROFILE%\Documents\PrivateGame` printed that personal path verbatim in JSON (`exit=0`). | `Commands.Data.cs:39-62`; CLI checks | Medium |
| F-15 | 09 | Plugin manifest validator accepts duplicate JSON keys with last-wins semantics: probe `Plugin ValidateJson(dup keys)` returned `True` (valid). No test covers duplicate JSON keys; the validator never executes plugins so impact is limited to ambiguous metadata. | `PluginManifestValidator.cs:93-99`; probe:13 | Low |
| F-16 | 10 | Update verifier throws on nullable JSON fields instead of returning `InvalidManifest`: `version`/`sha256`/`artifactFileName` null throw `ArgumentNullException`, `releaseNotes: null` throws `NullReferenceException` at `Length`, and `VerifyManifestAndArtifact(null)` throws. CLI surfaces `The command failed: Value cannot be null. (Parameter 'input')` / `Object reference not set to an instance of an object.` | `UpdateManifestVerifier.cs:61-99`; probe:17,20; CLI checks | Medium |
| F-17 | 10 | `Stage` returns `"Update staging failed: " + ex.Message` which includes absolute paths, and if `File.Move(temp, destination)` fails (for example a concurrent stage creates the destination after the existence check) the `.partial-<guid>` copy is left behind. Probe missing-file handcrafted result printed `%USERPROFILE%\...\missing.bin`. | `UpdateManifestVerifier.cs:167-188`; probe:22 | Medium |
| F-18 | 11 | `TargetValidator` checks `ReparsePoint` only on the final selected folder. A subfolder under a junction parent (`<junction>\sub`) returns `Experimental`, `safeForReadOnlyMetadata: true`, `isSelectable: true`; read-only inspection can therefore resolve through the junction parent. Final-folder junctions are rejected correctly. | `Targets.cs:58-62`; `milo-review-checks2.out:381-391` | High |
| F-19 | 12 | `WorkspacePaths.FromRoot("C:\\")` trims the trailing separator to `"C:"`; `Path.GetFullPath("C:")` then resolves to the process current directory, so the drive-root rejection never fires and the probe returned the probe project's own cwd. `CombineRelative` also accepts `""` (returns root), `logs/CON`, and `logs/name. ` (normalizes to `logs/name`). `PathGuard.ValidateUnderRoot` never inspects the workspace root itself for a reparse point: `--workspace <junction> bootstrap --json` exited 0 and created the marker in the real junction target. | `WorkspacePaths.cs:28-33,116-133,163-186`; probe:36-39; junction CLI check | High |
| F-20 | 12 | `RedactPath` returns UNC paths unchanged (`\\server\share\dir\secret.txt`) and relative paths containing a user name unchanged (`Users\user\Documents\secret.txt`). Workspace, home, and other drive-letter absolute paths are redacted correctly. | `WorkspacePaths.cs:191-225`; probe:31-32 | Medium |
| F-21 | 13 | `WorkspaceBootstrap.Ensure` rejects forbidden system directories only by exact path equality, so descendants such as `C:\Windows\Temp\ws` or `C:\Program Files\...` pass the check. It also relies on `PathGuard.ValidateUnderRoot(paths.Root)` which skips root reparse inspection (see F-19). `RepositoryAuditor.Audit(null)` and a path with a NUL char throw `ArgumentNullException`/`ArgumentException`. | `WorkspaceBootstrap.cs:20-35`; probe:29-30; junction CLI check | Medium |
| F-22 | 13 | `TempJanitor.CleanupStale` XML doc says "Cleans only stale scratch directories that match our naming prefix", but code has no prefix check and deletes any stale non-reparse directory in workspace temp. Probe removed both an old prefixed directory and an unrelated old directory (`removed=2 unrelatedExists=False prefixedExists=False`). | `WorkspaceBootstrap.cs:125-148`; probe:43 | Medium |
| F-23 | 13 | `RepositoryAuditor.Audit` silently truncates at 500 top-level entries via `.Take(500)` with no truncated flag or observation; 520 files yielded `entries=500 topLevelFiles=500`, so counts and inventory look complete but are partial. | `RepositoryAuditor.cs:25-54`; probe:44 | Medium |
| F-24 | 13 | CLI `bootstrap` and `audit` print the raw workspace root (including user name) in JSON and human output, unlike commands that use `Guard.RedactPath`. Observed `"workspace": "C:\\Users\\user\\..."`, `"root": "C:\\Users\\user\\..."`, and `Workspace audit: %USERPROFILE%\...`. | `Commands.cs:37-50,124-129`; `milo-review-checks.out:5,22,349-350` | Medium |
| F-25 | 14 | `BenchmarkStore.ImportText` throws `ArgumentException` on duplicate JSON keys and `ArgumentNullException` on null input; `ImportFile` catches only `IOException`/`UnauthorizedAccessException`, so a duplicate-key file escapes as a CLI failure instead of an import error result. `LoadLibrary` handles a duplicate-key file by marking it unreadable, but files without valid hardware fields are also unreadable. | `BenchmarkStore.cs:48-64,131-145,246-249`; probe:23-26 | Medium |
| F-26 | 14 | `BenchmarkComparer.Compare` returns `IsComparable=false` with an empty `BlockingDifferences` list when either `Summary` is null; CLI `bench compare` then prints `Records differ in blocking conditions; deltas are withheld.` despite no blocking conditions, which is misleading. | `FrameTimeAnalyzer.cs:187-190`; `Commands.Data.cs:324-336`; probe:28 | Low |
| F-27 | 14 | `BenchmarkStore.StoreRecord` is public and writes any `BenchmarkRecord` without validation; probe stored a synthetic record with no summary. Such a file is later rejected as unreadable by `LoadLibrary` because validation runs there. | `BenchmarkStore.cs:197-220,237-243`; probe:27 | Low |

---

## Pass 08 — Settings schema, migration, validation, store and backups

Scope files: `src\Compat.Core\Settings\SettingsCodec.cs` (SettingsCodec + SettingsStore),
`src\Compat.Core\Settings\SettingsMigrator.cs`, `src\Compat.Core\Settings\SettingsValidator.cs`,
`src\Compat.Core\Models\AppSettings.cs`; CLI `src\Compat.Cli\Commands.Data.cs:16-170`.
Tests: `SettingsTests` (13 named tests, `tests\Compat.Tests\SettingsAndWorkspaceTests.cs:12-306`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` (settings in Compat.Core) and the source summaries: pure parse/migrate/validate/normalize pipeline (`SettingsCodec.cs:16-17`), migration preserving unknown fields (`SettingsMigrator.cs:9`), store atomic persistence (`SettingsCodec.cs:80-86`). |
| 02 | PASS | Public surface complete: `SettingsCodec.Decode`, `SettingsMigrator.Migrate`, `SettingsValidator.Validate/Normalize`, `SettingsStore.Load/Save/ListBackups/RestoreBackup`, plus `SettingsJson.Options`, `AppSettings.Clone/CreateDefault`; no stubs, TODOs, or placeholder returns. |
| 03 | FAIL | Duplicate JSON keys throw uncaught `ArgumentException` in `Decode` and `SettingsStore.Load`; all sections set to JSON `null` throw `NullReferenceException`; `Decode(null)` throws `ArgumentNullException` (probe:4-6,11; CLI lines 151-152). `SettingsMigrator.Migrate` catches only `JsonException` (`SettingsMigrator.cs:15-26`), so these never become a `SettingsCodecResult`/`SettingsLoadResult`. F-12. |
| 04 | FAIL | `SettingsStore.Load` calls `Decode` without guarding non-`JsonException` failures, so a duplicate-key live file with a valid backup throws instead of recovering the newest valid backup (`SettingsCodec.cs:125-143`; probe:11). Error is fail-closed for invalid JSON/type but not for duplicate keys/null sections. F-12. |
| 05 | PASS | Writes are confined to workspace `config/` and `backups/`: guard checked for live, temp, backup, and restore paths (`SettingsCodec.cs:197-205,249-257,318-321`); backups pruned to `MaxBackups`; CLI backup/restore traversal rejected in sandbox. |
| 06 | PASS | Save writes a unique temp file with `FileMode.CreateNew`/`WriteThrough`, `using` stream+writer, `Flush(flushToDisk: true)`, validates staged JSON, creates a pre-save backup, then `File.Move(overwrite:true)`; `finally` deletes the temp file (`SettingsCodec.cs:202-245`). No handle leaks; `Store_SaveIsAtomicCreatesBackupAndLeavesNoTempFiles` passes. |
| 07 | PASS | `SettingsStore` uses `lock (_gate)` around `Load` and `Save` (`SettingsCodec.cs:90,102,187`); `ListBackups` reads defensively and skips unreadable files. Shared state is limited to store instance fields; no static mutable state. |
| 08 | PASS | Pure software feature, exercised on the review host: v1 migration, field-type rejection, out-of-range normalization warnings, corrupt-live recovery, restore, and backup/restore traversal checks observed in CLI; all tests pass. No hardware dependency. |
| 09 | PASS | Deterministic parse/migrate/normalize for the same input; round-trip and default tests assert stable output (`SettingsAndWorkspaceTests.cs:12-25`); backup filenames use the injected clock and GUID only for naming (`SettingsCodec.cs:254-255`). |
| 10 | PASS | Tests assert behaviour, not just execution: invalid JSON/type rejected without throwing (`:27-41`), out-of-range normalized with warnings (`:44-76`), v1 migration and unknown preservation (`:78-136`), newer-schema preservation (`:137-165`), atomic save/no temp (`:191-220`), invalid save untouched (`:222-234`), corrupt-live fail-safe (`:236-249`), newest-valid-backup recovery (`:251-283`), restore traversal (`:285-306`). |
| 11 | FAIL | Edge cases not handled: duplicate JSON keys, null sections, null input crash (probe:4-6,11); no tests cover these. `{}` and `{ "graphics": { "frameCapFps": 120 } }` correctly report missing `schemaVersion` (probe:7-8); v1 null targetPath is accepted without error (probe:9). F-12. |
| 12 | FAIL | `settings show` emits the raw `AppSettings` object including `target.path` (`Commands.Data.cs:39-62`); sandbox check with `%USERPROFILE%\Documents\PrivateGame` printed it verbatim in JSON with exit 0. Logs were clean, but output leaks a personal path. F-14. |
| 13 | PASS | `Compat.Core` targets `net10.0`; uses System.Text.Json, `Path.GetFullPath`/`Path.IsPathFullyQualified`, and no platform P/Invoke; Windows path validation exercised by tests. |
| 14 | FAIL | `SettingsStore.Load` reads the entire live file unbounded (`SettingsCodec.cs:114-125`); CLI `settings validate` enforces 1 MiB (`Commands.Data.cs:72-74`), but a 2 MiB live settings file loaded successfully via `settings show` (exit 0, 2,097,923 chars). F-13. |
| 15 | PASS | Comments/summaries accurate: pure pipeline, extension data preserves unknown fields (`AppSettings.cs:6-9`), invalid live file never overwritten and backup recovery attempted (`SettingsCodec.cs:141-156`), atomic save (`:219-245`). README describes settings as part of Core. The missing size cap is recorded under #14, not a false doc claim. |
| 16 | PASS | All 13 `SettingsTests` pass in the 70/70 run, including `DefaultRoundTrip_IsValidAndStable`, `InvalidJson_IsRejectedWithoutThrowing`, `InvalidFieldType_IsRejected`, `OutOfRangeValues_AreNormalizedWithWarnings`, `V1Migration_MovesFieldsAndPreservesUnknownData`, `NewerSchema_IsReadForwardCompatibleAndUnknownFieldsSurviveSave`, `ExplicitFields_AreTrackedForProvenance`, `Store_LoadMissingFileReturnsDefaults`, `Store_SaveIsAtomicCreatesBackupAndLeavesNoTempFiles`, `Store_SaveRejectsInvalidSettingsWithoutTouchingDisk`, `Store_CorruptLiveWithoutBackup_FailsSafely`, `Store_CorruptLive_RecoversNewestValidBackup`, `Store_RestoreBackupRejectsTraversalAndRestoresValidBackup`. |
| 17 | PASS | Failure modes stated honestly: invalid JSON returns errors without throwing for `JsonException`; invalid live file preserved with defaults shown in memory; newer schema preserved; no claim that duplicate-key input or arbitrary-size files are handled (gaps recorded #03/#04/#11/#14). |
| 18 | PASS | Callers integrate: CLI `settings show/validate/backup/list-backups/restore/reset` use `SettingsStore`/`SettingsCodec` (`Commands.Data.cs:16-170`); solution builds clean with 0 warnings/errors; CLI selftest `settings-memory-roundtrip — issues=0` passes. |
| 19 | PASS | Matches neighbour style: small static codec/validator/migrator plus store class in one file; no dead code or duplicate parsing path; `SettingsJson` shared between codec and store (`SettingsCodec.cs:33-44`). |
| 20 | PASS | Evidence recorded: `scripts\test.ps1` 70/70; CLI sandbox checks for migration/recovery/normalization/backup/restore, duplicate-key/null failures, >1 MiB live load, and `settings show` path leak; probe:4-11. |

---

## Pass 09 — Plugins manifest validator

Scope files: `src\Compat.Core\Plugins\PluginManifestValidator.cs`; CLI
`src\Compat.Cli\Commands.Data.cs:359-410`. Tests: `PluginTests` (4 tests,
`tests\Compat.Tests\PluginUpdateCapabilityTests.cs:31-118`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` ("plugins manifest validator") and source summary `PluginValidationResult` (`PluginManifestValidator.cs:54-65`) plus permission tables (`:7-40`). Runtime execution is explicitly out of scope and declared unsupported. |
| 02 | PASS | Complete surface: `PluginPermissions` tables and `Describe`, `PluginManifest`, `PluginValidationResult`, `PluginManifestValidator.ValidateJson`; all validation branches implemented; no stubs/TODO. Runtime unsupported is a declared property (`RuntimeSupported => false`, `RuntimeNote`), not a placeholder return. |
| 03 | PASS | Boundary rejects empty/whitespace, non-object JSON, invalid JSON, wrong field types, invalid schema/id/name/version/minLauncherVersion/description, folder or non-`.dll` entryPoint, >64 KiB manifests, forbidden/unknown/duplicate/empty/more-than-16 permissions (`PluginManifestValidator.cs:69-171`; CLI plugin fixtures; probe:12,14-16). Duplicate JSON keys are accepted last-wins and recorded under #11 (F-15). |
| 04 | PASS | Errors accumulated and returned explicitly; invalid result has `Manifest=null`; JSON exceptions caught and returned as `IsValid=false` with error (`:91-106`); no partial state beyond local manifest normalization (null permissions set to empty list at `:130-133`). |
| 05 | PASS | Pure validation: never loads, executes, copies, or opens the declared entry point; `RuntimeSupported` is always false and `RuntimeNote` says so (`:63-64`); CLI logs only `valid` boolean (`Commands.Data.cs:390`); no file/network side effects. |
| 06 | PASS | No disposable resources inside validator; `GeneratedRegex` static methods; CLI reads manifest with bounded file-size check then `File.ReadAllText` (`Commands.Data.cs:369-387`), no retained handles. |
| 07 | PASS | Stateless static pure functions; `Safe`/`Elevated`/`Forbidden` dictionaries are readonly and never mutated; no shared mutable state; safe for concurrent calls. |
| 08 | PASS | Exercised on review host with 14 CLI manifest fixtures and API probes: safe manifest valid; forbidden/elevated/unknown/invalid-field cases behave as specified; runtime execution is not claimed (`runtimeSupported: false`). No hardware dependency. |
| 09 | PASS | Deterministic regex/version comparison and permission classification; repeated CLI fixtures produced stable outputs; selftest `plugin-validator — valid=True forbiddenRejected=True` passes. |
| 10 | PASS | 4 `PluginTests` pass: `Validator_AcceptsSafeManifestButNeverRunsPlugins` (`:31`), `Validator_ElevatedPermissionsNeedApprovalAndWarn` (`:46`), `Validator_RejectsForbiddenAndUnknownPermissions` (`:58`), `Validator_RejectsEachStructuralErrorClass` (`:76`) assert classification buckets, warnings, invalid classes, entryPoint warning, too-big cap, and `RuntimeSupported=false`. CLI 14 fixtures assert actual outputs/exit codes. |
| 11 | FAIL | Duplicate JSON keys silently accepted with last-wins semantics: probe `Plugin ValidateJson(dup keys)` returned `True` (valid) (`probe:13`). No test covers duplicate JSON keys; duplicate permission entries and >16-permission cap are rejected. F-15 (low: validator never executes plugins). |
| 12 | PASS | Output contains only manifest fields, permission names/descriptions, and error/warning text; no personal paths, secrets, or environment data are read or emitted. CLI fixture outputs verified clean. |
| 13 | PASS | `Compat.Core` targets `net10.0`; `[GeneratedRegex(..., CultureInvariant)]`, `Version.TryParse`, System.Text.Json; no Windows-specific APIs. CLI target `net10.0-windows` consumes it. |
| 14 | PASS | Manifest byte count checked against 64 KiB before deserialization (`:69,87-88`); max 16 permissions (`:134-135`); CLI read cap 1 MiB (`Commands.Data.cs:378`) before validator rejects >64 KiB. Bounded loops and allocations. |
| 15 | PASS | Comments/runtime note and README accurate: execution not implemented, validation never loads/runs plugin code (`:63-64`); `entryPoint` produces warning (`:168-169`); permission descriptions match classification tables (`:7-39`). No stale claim. |
| 16 | PASS | 4 `PluginTests` pass in 70/70; 14 CLI fixtures pass (traversal entryPoint, plain dll, >64 KiB, mixed permissions, empty permissions, schema 2, non-semver/prerelease, invalid id, higher minLauncherVersion, subdir entryPoint, duplicate permission, 17 permissions, traversal id). Duplicate JSON-key gap recorded #11. |
| 17 | PASS | Failure modes honest: `RuntimeSupported=false` and `RuntimeNote` state no execution; entryPoint warning says never loaded/executed; forbidden permissions are hard errors with descriptions; unknown permissions error; invalid manifest returns no manifest. |
| 18 | PASS | Build clean; CLI `plugin validate` calls `PluginManifestValidator.ValidateJson` (`Commands.Data.cs:389`) and prints errors/warnings and exit 1 on invalid; selftest `plugin-validator` passes. |
| 19 | PASS | Matches neighbour style: static class with generated regexes, readonly permission dictionaries, result record; no duplicate validation logic; minimal surface. |
| 20 | PASS | Evidence: CLI plugin fixture outputs (14 cases), probe:12-16, `PluginTests` pass in 70/70, selftest. |

---

## Pass 10 — Updates manifest verifier and staging

Scope files: `src\Compat.Core\Updates\UpdateManifestVerifier.cs`; CLI
`src\Compat.Cli\Commands.Data.cs:412-487`. Tests: `UpdateTests` (5 tests,
`tests\Compat.Tests\PluginUpdateCapabilityTests.cs:120-291`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` ("update verifier/stager") and `UpdateManifestVerifier` summaries (`UpdateManifestVerifier.cs:39-59,137`); offline-only, no network client. |
| 02 | PASS | Complete surface: `UpdateManifest`, statuses, `VerifyManifestAndArtifact`, `Stage`; every status path implemented; no stubs/TODO. Automatic installation is explicitly stated unimplemented in the staged message and CLI output (`:183`). |
| 03 | FAIL | Nullable JSON fields are not null-checked: `version`, `sha256`, `artifactFileName` null throw `ArgumentNullException` from regex/check paths; `releaseNotes: null` throws `NullReferenceException` at `.Length`; `VerifyManifestAndArtifact(null, ...)` throws. Probe:17,20; CLI checks showed `The command failed: Value cannot be null. (Parameter 'input')` and `Object reference not set to an instance of an object.` F-16. |
| 04 | FAIL | Malformed JSON with null fields escapes as uncaught exceptions instead of `InvalidManifest` result (F-16); CLI prints generic `The command failed` message. Valid JSON/type/status failures return explicit results. `Stage` catches IO/Unauthorized and returns failure, but can leave an orphan partial (see #06). |
| 05 | PASS | Offline verification: URL is only checked for `https://` and never fetched (`:97-98`); local artifact only read; `Stage` copies only into `artifacts/updates/<version>/` after guard checks (`:144-153`), never overwrites existing different file (`:158-165`), and CLI requires `--yes` (`Commands.Data.cs:448,470-482`); no automatic install. |
| 06 | FAIL | Streams are disposed correctly (`using` at `:122,160,170`) and tampered partial copies are deleted after the handle closes (`:170-181`, fix from task `4cabba82` verified by test), but if `File.Move(temp, destination)` at `:182` throws, the catch at `:185-188` returns failure without deleting the unique `.partial-<guid>` temp file. Cleanup is not deterministic on every path. F-17. |
| 07 | PASS | Verifier is stateless; `Stage` uses a GUID-tagged temp file and `File.Move` without overwrite, so concurrent stages cannot corrupt or overwrite the destination (one fails with caught IOException; orphan tracked #06). No shared mutable static state; per-call local state only. |
| 08 | PASS | Exercised offline on the review host: Verified, ArtifactMissing, SizeMismatch, HashMismatch, NotNewer, UnsupportedSchema, InvalidManifest all observed; stage without `--yes` refused, with `--yes` staged, second stage idempotent, destination collision refused. No hardware dependency. |
| 09 | PASS | Deterministic SHA-256 and semantic-version comparison; uppercase SHA-256 accepted; fixed test bytes yield stable hashes; idempotent stage reports identical existing copy; CLI outputs reproducible. |
| 10 | PASS | 5 `UpdateTests` pass: `Verifier_AcceptsExactlyMatchingOfflineArtifact` (`:149`), `Verifier_ReportsNotNewerAndSchemaAndInvalidManifest` (`:169`), `Verifier_ReportsMissingSizeAndHashMismatch` (`:207`, byte[] compared via `SequenceEqual`), `Stage_CopiesVerifiedArtifactOnceAndRefusesEverythingElse` (`:238`), `Stage_RehashesCopyAndDeletesPartialOnMidFlightTamper` (`:275`) assert real verdicts, hash/size checks, staging refusal, idempotence, tamper removal and error message. |
| 11 | FAIL | Edge cases not handled/tested: null fields crash (F-16); duplicate JSON keys accepted with last-wins semantics (probe:21 returned `ArtifactMissing` for a duplicate-key manifest); `VerifyManifestAndArtifact(null)` throws; no test covers null optional fields or duplicate keys. |
| 12 | FAIL | Catch messages concatenate raw `ex.Message` (`:131-133,185-188`); the probe's handcrafted missing-file `Stage` result printed `Update staging failed: Could not find file '%TEMP%\milo-probe-ws-...\missing.bin'.` CLI prints `staged.Message` without redaction (`Commands.Data.cs:479`), so IO errors can leak absolute paths. Normal verdict/staged-path outputs are clean (`stagedPath` redacted). F-17. |
| 13 | PASS | `Compat.Core` targets `net10.0`; uses `SHA256.HashData`, `FileStream`, `File.Move`, `Version.TryParse`, `Regex` generated; no Windows P/Invoke; file semantics exercised on Windows. |
| 14 | PASS | Artifact >512 MiB rejected before hashing (`:95-96,117-118`); `SHA256.HashData(stream)` streams; manifest read capped 1 MiB in CLI (`Commands.Data.cs:432-434`); `Stage` uses streaming `File.Copy`; manifest string size relies on caller/CLI 1 MiB cap (API takes a string). |
| 15 | PASS | Summaries/comments accurate: offline verification, URL never fetched (`:97-98` message), staged copies without overwriting (`:137`), automatic installation not implemented (`:183`); no stale claim. |
| 16 | PASS | 5 `UpdateTests` pass in 70/70; CLI update checks observed for valid/missing/size/hash/not-newer/schema-2/traversal/https/stage gate/idempotent/collision; gaps under #03/#04/#06/#11/#12 recorded. |
| 17 | PASS | Limitations reported honestly: offline only, no network fetch, no auto-install, previous versions untouched; explicit statuses distinguish InvalidManifest/ArtifactMissing/HashMismatch/SizeMismatch/NotNewer/UnsupportedSchema; stage success message states limits. |
| 18 | PASS | Callers integrate: CLI `update verify` and `update stage` use `UpdateManifestVerifier` and `ctx.Guard` (`Commands.Data.cs:445,473`); solution builds clean 0 warnings/0 errors; selftest `update-verifier-offline — verified=Verified; tampered=HashMismatch` passes. |
| 19 | PASS | Patch history respected (`4cabba82` fix retained: handle closed before delete, hash check inside using block); matches neighbour style; no duplicate verifier logic; guard reuse consistent. |
| 20 | PASS | Evidence: CLI update output block, probe:17-22, `UpdateTests` pass list, selftest. |

---

## Pass 11 — Targets validation and read-only metadata inspect

Scope files: `src\Compat.Core\Targets\Targets.cs`,
`src\Compat.Platform\FileMetadataInspector.cs`; CLI `Commands.cs:138-197`.
Tests: `TargetTests` (5 tests, `tests\Compat.Tests\TargetAndDiagnosticsTests.cs:43-183`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` (targets) and `TargetValidator` summary (`Targets.cs:20`), `TargetService` summary (`:138`), disclaimer (`:141`). |
| 02 | PASS | Complete surface: `TargetValidator.Validate`, `SanitizeDisplayPath`, `TargetMetadataPolicy`, `ITargetMetadataReader`, `TargetService.Validate/InspectReadOnly`, `FileMetadataInspector.ReadMetadata`, metadata records; no stubs/TODO. |
| 03 | FAIL | Parent junction bypass: `TargetValidator` reads attributes only on the final selected folder (`Targets.cs:58-62`), so `<junction>\sub` validated as `Experimental`, `safeForReadOnlyMetadata: true`, `isSelectable: true` (`milo-review-checks2.out:381-391`). Final-component junction is rejected and tested; parent chain is not resolved/checked. F-18. |
| 04 | PASS | Explicit result statuses/messages for null/empty, NUL, too long, relative, drive root, missing, system dir, final junction, unreadable attributes, unauthorized; `InspectReadOnly` catches `IOException`/`UnauthorizedAccessException`/`SecurityException` and returns failure with target unchanged (`Targets.cs:25-80,169-204`). Probe:40-42 confirm empty→Missing, `C:\Windows\Temp\x`→Unsupported, NUL→NeedsAttention. |
| 05 | PASS | Read-only inspection never opens file contents, hashes, executes, or writes the target (`Targets.cs:78`, `FileMetadataInspector.cs:7-10`); cache JSON written only inside workspace `cache/` after guard check (`Targets.cs:178-190`); tests assert target remains byte-identical (`TargetAndDiagnosticsTests.cs:101-166`). Junction-parent validation gap tracked #03. |
| 06 | PASS | No held handles or unmanaged resources: `Directory.EnumerateFileSystemEntries` foreach completes/or throws and is disposed; per-entry attributes/timestamps read; `File.WriteAllText` scoped; JSON serializer local. |
| 07 | PASS | `TargetValidator` is static pure; `TargetService` holds only injected dependencies and writes timestamped cache files; no mutable shared state. Same-millisecond concurrent inspections would collide on the cache filename (`yyyyMMddTHHmmssfffZ`, `Targets.cs:179`) but overwrite only that workspace cache file, not the target. |
| 08 | PASS | Windows-specific behaviour exercised on review host: drive root, Windows directory, relative, unauthorized, missing, final junction, and authorized normal target; `target inspect` succeeded read-only and target hash/fingerprint unchanged; `TargetValidator_SelfTestMarkerIsReadyAndPathIsSanitized` covers Ready/self-test. |
| 09 | PASS | Validation and sanitized display path deterministic for same input/auth; inspection metadata reflects filesystem at inspect time (expected); cache filename uses injected clock and is deterministic in tests (`TargetAndDiagnosticsTests.cs:101-166`). |
| 10 | PASS | 5 `TargetTests` pass: `TargetValidator_RejectsInvalidInputsAndUnsafeLocations` (`:43`), `TargetValidator_SelfTestMarkerIsReadyAndPathIsSanitized` (`:65`), `TargetValidator_RejectsJunctionTarget` (`:82`), `TargetService_InspectReadOnlyNeverModifiesTarget` (`:101`), `TargetService_TruncatesLargeListingAndCopiesNothing` (`:168`) assert statuses/messages/closure fields, sanitized display/cache, target unchanged, truncation flag and 105→100 cap. |
| 11 | FAIL | Junction-parent case is not handled or tested: only the final folder is checked for `ReparsePoint`, and the `<junction>\sub` CLI check passed validation as selectable (`milo-review-checks2.out:381-391`). Other boundaries are covered (empty/missing/oversized path, NUL, drive root, Windows folder, final junction, 100/500/5000 entry caps). F-18. |
| 12 | PASS | `SanitizeDisplayPath` keeps drive + final folder only (`Targets.cs:99-114`); logs/cache/CLI use sanitized target; review cache inspection found no full target path or secret content, and cache metadata `sanitizedTarget` was `C:\…\authorized-target`; CLI target output shows sanitized target. |
| 13 | PASS | Core targets `net10.0`; Platform inspector targets `net10.0-windows`; uses `Environment.SpecialFolder`, `FileAttributes.ReparsePoint`, `Path` APIs; Windows junction/reparse semantics tested on host. |
| 14 | PASS | Listing bounded: `DefaultMaxEntries=100`, `HardMaxEntries=500` (`Targets.cs:142-143`), reader `HardEntryScanCap=5000` (`FileMetadataInspector.cs:13,28-35`); enumeration stops at scan cap and sets `truncatedScan`; 105 entries returns 100 with `Truncated=true` (test). |
| 15 | PASS | Comments/disclaimer accurate: never writes/reads content/hashes/executes target (`Targets.cs:20,78,138-143`); "top level names, sizes, timestamps, attributes" matches reader; `SanitizeDisplayPath` comment matches implementation. Parent-junction gap is behavior gap under #03/#11, not a false disclaimer. |
| 16 | PASS | 5 `TargetTests` pass in 70/70; tests cover main validation/inspection behaviours and truncation; probe/CLI add junction-parent evidence. Gaps recorded #03/#11. |
| 17 | PASS | Limitations honest: metadata does not prove ownership/authenticity/compatibility/permission (`Targets.cs:141,198`); launching/modifying unsupported; failure message says target not modified; no overclaim about parent junction handling (recorded #03/#11). |
| 18 | PASS | CLI `target validate`/`target inspect` integrate `TargetValidator`/`TargetService`/`FileMetadataInspector` (`Commands.cs:138-197`); build clean; target inspect leaves target unchanged; tests pass. |
| 19 | PASS | Matches neighbour style: validation separated from service/reader injection, policy constants in one place, sanitized display reused by cache/log/CLI; no duplicate metadata enumeration. |
| 20 | PASS | Evidence: CLI target checks (relative, drive root, Windows dir, unauthorized, final junction, authorized target, inspect fingerprint, cache sanitized, junction-parent accepted), probe:40-42, 5 tests pass. |

---

## Pass 12 — Workspace paths, path guard and redaction

Scope files: `src\Compat.Core\Workspace\WorkspacePaths.cs` (WorkspacePaths, IPathGuard, PathGuard);
CLI `CliApp.cs`/`Commands.cs` consumers. Tests: `WorkspaceTests` path tests
(`tests\Compat.Tests\SettingsAndWorkspaceTests.cs:312-378`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` (workspace paths) and `WorkspacePaths`/`PathGuard` summaries (`WorkspacePaths.cs:3-4,97-101`), `IPathGuard` contract (`:90-95`). |
| 02 | PASS | Complete surface: `FromRoot`, `Discover`, `ToWorkspaceRelative`, `StandardDirectories`, `PathValidationResult`/`PathIssue`, `IPathGuard`, `PathGuard.ValidateUnderRoot/CombineRelative/RedactPath`; no stubs/TODO. |
| 03 | FAIL | Boundary bugs: `WorkspacePaths.FromRoot("C:\\")` trims to `"C:"`; `Path.GetFullPath("C:")` returns the process current directory, so the drive-root check at `:31-32` never triggers (probe:39 returned the probe project cwd). `CombineRelative("")` returns workspace root, `logs/CON` is accepted, and `logs/name. ` normalizes to `logs/name` (probe:36-38; `:122-128`); reserved device names/trailing-dot forms are not rejected. `PathGuard.ValidateUnderRoot` never checks the root itself for `ReparsePoint` (`:163-186`); CLI `--workspace <junction> bootstrap --json` exited 0 and wrote the marker into the real junction target. F-19. |
| 04 | PASS | Invalid inputs return explicit `PathValidationResult` issue codes (`Empty`, `InvalidCharacters`, `AbsoluteNotAllowed`, `OutsideWorkspace`, `Traversal`, `ReparsePoint`) or throw explicit `InvalidOperationException`/`ArgumentNullException` in `CombineRelative`; UNC/drive-relative rejected by guard (probe:34-35). `RedactPath` catches normalization failures and falls back to value normalization; no swallowed errors beyond its intended catch. |
| 05 | FAIL | Side-effect confinement is bypassed by a junction workspace root: guard's root reparse blind spot means `Ensure` accepted `--workspace <junction>` and created the workspace marker/tree in the real target through the junction (observed `marker-created-in-real=True`). Inside-root reparse segments are rejected as intended (`:163-185`; tests). F-19. |
| 06 | PASS | Pure path logic; no disposable/unmanaged resources, no file handles, no temp files created by this component. |
| 07 | PASS | `PathGuard` state is immutable after construction (`Root` get-only); methods are pure over inputs/environment; no shared mutable state; safe for concurrent calls. |
| 08 | PASS | Windows 11 path semantics exercised on host: ADS `:` rejection, traversal, reparse point inside root, UNC, drive-relative, and junction root; tests `PathGuard_RejectsTraversalOutsideAbsoluteAndAds`, `PathGuard_RejectsReparsePointInsideWorkspace`, and `PathGuard_RedactPathHidesPersonalAndExternalPaths` pass. |
| 09 | PASS | Deterministic path normalization/comparison for same inputs and root; uses `OrdinalIgnoreCase` consistent with Windows; profile redaction stable on host; tests assert exact redacted strings (`:366-378`). |
| 10 | PASS | `PathGuard_RejectsTraversalOutsideAbsoluteAndAds` (`:312`) asserts valid root, `allowRoot:false` rejection, escape path issue, relative/empty/ADS rejection, CombineRelative valid path, traversal/absolute throw; `PathGuard_RejectsReparsePointInsideWorkspace` (`:336`) asserts `ReparsePoint`; `PathGuard_RedactPathHidesPersonalAndExternalPaths` (`:366`) asserts workspace/home/external redaction. Probe/CLI gaps recorded #03/#05/#11/#12. |
| 11 | FAIL | Edge cases not covered and failing: `FromRoot` drive root, `CombineRelative` empty/reserved `CON`/trailing dot/space, `RedactPath` UNC and relative-with-username, and junction root acceptance (probe:31-32,36-39; CLI junction check). Tests do not cover these. F-19, F-20. |
| 12 | FAIL | `RedactPath` only redacts fully-qualified paths under workspace/home/other drive letters (`:198-224`); UNC `\\server\share\dir\secret.txt` is returned unchanged and relative `Users\user\Documents\secret.txt` is returned with the user name (probe:31-32). Workspace, profile, and other drive paths redact correctly. F-20. |
| 13 | PASS | `Compat.Core` targets `net10.0`; uses `Path` APIs, `StringComparison.OrdinalIgnoreCase`, `Path.IsPathFullyQualified`, and `FileAttributes.ReparsePoint`; no P/Invoke; Windows separator/reparse behaviour tested on host. |
| 14 | PASS | Bounded work: segment walk limited by path segments/length; `Path.GetFullPath` exceptions caught; fixed invalid-char array; no unbounded collections or loops over external data. |
| 15 | PASS | Comments match primary behaviour: workspace root owns writable state (`:3-4`); guard rejects traversal, ADS, and reparse-point segments inside the workspace (`:97-101,163-185`); `allowRoot` documented via parameter and enforced (`:160-161`). Root-junction blind spot is recorded as a behavioural gap under #03/#05/#11 rather than a stale comment. |
| 16 | PASS | 3 `WorkspaceTests` path tests pass in 70/70 (`:312,336,366`); edge-case gaps recorded under #11/#12. |
| 17 | PASS | Failure modes explicit: issue codes and messages for invalid/outside paths; `CombineRelative` throws on unsafe segments; `RedactPath` returns `(none)` for null/whitespace (`:193-194`). Intended fallback for malformed paths is documented by comment; UNC/relative leakage captured #12. |
| 18 | PASS | Callers integrate: `SettingsStore`, `TargetService`, `WorkspaceBootstrap`, `TempWorkspace`, and `BenchmarkStore` use `PathGuard`; CLI `--workspace` builds `WorkspacePaths`/`PathGuard`; build clean; selftest `path-guard-rejects-traversal — OutsideWorkspace` passes. |
| 19 | PASS | Matches neighbour style: path model + guard in one focused file; no duplicate path check elsewhere; CLI reuses `Guard.RedactPath` for most paths (leaks in bootstrap/audit tracked under Pass 13 #12). |
| 20 | PASS | Evidence: 3 path tests pass, probe:31-39, CLI junction-root bootstrap output (`exit=0`, marker in real target), build/test logs. |

---

## Pass 13 — Workspace bootstrap, temp/cleanup and repository audit

Scope files: `src\Compat.Core\Workspace\WorkspaceBootstrap.cs` (WorkspaceBootstrap, TempWorkspace,
TempJanitor), `src\Compat.Core\Workspace\RepositoryAuditor.cs`; CLI `Commands.cs:23-55,121-136`,
`CliApp.cs:135`. Tests: `WorkspaceTests` (`tests\Compat.Tests\SettingsAndWorkspaceTests.cs:381-449`)
and `TestSupport.cs` sandbox bootstrap.

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` (workspace bootstrap) and summaries `WorkspaceBootstrap.cs:12`, `TempWorkspace` (`:66`), `TempJanitor` (`:125`), `RepositoryAuditor.cs:17`. |
| 02 | PASS | Complete surface: `WorkspaceBootstrap.Ensure`, `TempWorkspace` (`DirectoryPath`, `CreateFile`, `Dispose`), `TempJanitor.CleanupStale`, `RepositoryAuditor.Audit` with records; no stubs/TODO. |
| 03 | FAIL | Validation gaps: forbidden system directories are compared by exact equality only (`WorkspaceBootstrap.cs:31-35`), so descendants such as `C:\Windows\Temp\ws` are not refused; `Ensure` accepts a junction workspace root because `PathGuard.ValidateUnderRoot(paths.Root)` does not inspect the root for reparse (`:20`; CLI junction check wrote marker through junction); `RepositoryAuditor.Audit(null)` throws `ArgumentNullException` and invalid path throws `ArgumentException` (probe:29-30); drive-root bug in `FromRoot` (Pass 12 #03) also feeds Ensure. F-21, F-19. |
| 04 | PASS | `Ensure` catches `IOException`/`UnauthorizedAccessException`/`SecurityException`/`InvalidOperationException` and returns `BootstrapResult(false, ..., error)` (`:59-62`); `TempWorkspace.CreateFile` throws explicit `InvalidOperationException` if escape (`:88-98`); `TempJanitor` catches delete `IOException`/`UnauthorizedAccessException` (`:138-146`); `Audit` returns `Exists=false` with observation for missing directory (`RepositoryAuditor.cs:29-30`). `Audit` null/invalid throws before side effects (recorded #03). |
| 05 | FAIL | `TempJanitor.CleanupStale` deletes any stale non-reparse directory inside workspace temp without checking the app's naming prefix (`:132-146`); probe deleted an unrelated old folder along with a prefixed old folder (`removed=2 unrelatedExists=False prefixedExists=False`). It stays within workspace temp but wider than the documented naming contract, risking unrelated workspace-temp data. F-22. |
| 06 | PASS | `TempWorkspace.Dispose` resets file attributes and deletes its own directory, catches IO/Unauthorized as best-effort leaving for next pass (`:101-121`); `TempJanitor` catches per-directory delete failures with comment; `Ensure` deletes write-probe in `temp` (`:53-55`); no open handles retained. |
| 07 | PASS | `TempWorkspace` names include timestamp + GUID so concurrent instances cannot collide (`:77`); no shared mutable static state; `TempJanitor` skips reparse points and guard-validates before delete; age threshold parameter controls staleness (a concurrent janitor could race an active workspace only if older than caller's threshold; not documented, low risk). |
| 08 | PASS | Exercised on Windows host in `%TEMP%` sandbox: bootstrap creates 9 dirs + marker + probe cleanup; temp workspace self-removes and rejects `..\escape.txt`; janitor removes stale/keeps fresh; audit reports tree/observations; reparse/junction behaviour observed. No hardware dependency. |
| 09 | PASS | Bootstrap creates fixed standard directories and marker deterministically; audit entries ordered `OrdinalIgnoreCase` and uses injected clock; TempWorkspace folder names include GUID/timestamp by design, tests assert lifecycle not exact name (`:395-409`). |
| 10 | PASS | 4 `WorkspaceTests` pass: `Bootstrap_CreatesStandardTreeMarkerAndCleansProbe` (`:381`), `TempWorkspace_RemovesItselfAndConfinesFileNames` (`:395`), `TempJanitor_RemovesOnlyStaleDirectories` (`:412`), `RepositoryAuditor_ReportsStructureWithoutModifyingIt` (`:434`) assert standard tree/marker/probe cleanup, temp self-removal/escape rejection, stale-by-age removal/fresh kept, audit entries/notes/missing. Probe/CLI gaps under #03/#05/#11/#15/#17. |
| 11 | FAIL | Edge cases uncovered/failing: unrelated old folder removed by janitor (probe:43); 520 top-level files silently yield 500 entries and `topLevelFileCount=500` (probe:44); system-directory descendants and junction root accepted (code + CLI junction check). No tests for these boundaries. F-21, F-22, F-23. |
| 12 | FAIL | CLI emits raw workspace root with user name: `bootstrap --json` `workspace = ctx.Paths.Root` (`Commands.cs:41`) and human `Workspace ready: {Root}` (`:49`); `audit --json` serializes `RepositoryAuditResult.Root` (`:126`) and human `Workspace audit: {Root}` (`:129`). Observed `%USERPROFILE%\...` in sandbox outputs (`milo-review-checks.out:5,22,349-350`), although log output was redacted (log check clean). F-24. |
| 13 | PASS | `Compat.Core` targets `net10.0`; uses Windows file attributes/reparse point checks, `Directory`/`File` APIs, `StringComparison.OrdinalIgnoreCase`; no P/Invoke; sandbox tests on Windows 11 pass. |
| 14 | PASS | Audit defensively caps at 500 entries (`.Take(500)`, `RepositoryAuditor.cs:36`) — bounded but silent, tracked #17; temp purpose sanitized/capped 32 chars (`:74-77`); janitor loops bounded by entries in workspace temp; no unbounded reads/allocations. |
| 15 | FAIL | `TempJanitor` XML doc says "Cleans only stale scratch directories that match our naming prefix" (`WorkspaceBootstrap.cs:125`), but the loop has no prefix condition (`:132-146`); probe confirmed unrelated folder deleted. F-22. `WorkspaceBootstrap` summary "Validates the workspace root" (`:12`) also overstates the exact-equality forbidden check (F-21). |
| 16 | PASS | 4 `WorkspaceTests` pass in 70/70 (`:381,395,412,434`); probe/CLI findings recorded #03/#05/#11/#12/#15/#17. |
| 17 | FAIL | `RepositoryAuditor` silently truncates at 500 entries (`RepositoryAuditor.cs:36`) with no `Truncated` flag or observation; probe 520 files returned `entries=500 topLevelFiles=500` and only the "No git repository" observation, presenting a partial inventory/counts as complete. Limitations are not surfaced. F-23. |
| 18 | PASS | CLI startup calls `WorkspaceBootstrap.Ensure(paths, guard)` (`CliApp.cs:135`); `Commands.Bootstrap`/`Audit` integrate with `WorkspacePaths`/`RepositoryAuditor`; build clean 0 warnings/0 errors; tests pass; output-path redaction leak tracked #12. |
| 19 | PASS | Matches neighbour style: bootstrap/temp/janitor in one cohesive file, audit separate with record types; no duplicate audit logic; uses shared guard/clock/records. |
| 20 | PASS | Evidence: CLI bootstrap/audit outputs (`milo-review-checks.out:1-60,340-368`), junction bootstrap check (`exit=0`, marker in real target), probe:29-30,43-44, 4 tests pass. |

---

## Pass 14 — Benchmarks statistics, validation, compare, store and export

Scope files: `src\Compat.Core\Benchmarks\BenchmarkStore.cs`,
`src\Compat.Core\Benchmarks\FrameTimeAnalyzer.cs`, `src\Compat.Core\Models\BenchmarkModels.cs`;
CLI `Commands.Data.cs` bench commands. Tests: `BenchmarkTests` (11 tests,
`tests\Compat.Tests\LoggingAndBenchmarkTests.cs:146-447`).

| # | Result | Evidence / finding |
|---:|---|---|
| 01 | PASS | Scope traceable to `README.md:17` (benchmarks) and schema constants (`BenchmarkModels.cs:6-12`), store/analyzer summaries (`BenchmarkStore.cs:23-46`, `FrameTimeAnalyzer.cs:5`). |
| 02 | PASS | Complete surface: `FrameTimeAnalyzer.Analyze/NearestRank`, `BenchmarkValidator.Validate`, `BottleneckClassifier.Classify`, `BenchmarkComparer.Compare`, `BenchmarkStore.ImportText/ImportFile/StoreRecord/LoadLibrary/ToCsv/SummaryToCsv`, v0 migration; no stubs/TODO. |
| 03 | FAIL | `ImportText` duplicate JSON keys throw uncaught `ArgumentException` at `TryGetInt`/materialization; `ImportText(null)` throws `ArgumentNullException` (probe:23-24); `ImportFile` catches only `IOException`/`UnauthorizedAccessException`, so duplicate-key files escape to CLI generic failure. `ImportText("null")` returns a clean root error (probe:25). `StoreRecord` is public and writes unvalidated records (probe:27). F-25, F-27. |
| 04 | FAIL | Duplicate-key malformed JSON is not returned as `BenchmarkImportResult(false, ...)` but throws through `ImportText`/`ImportFile` (probe:24; `BenchmarkStore.cs:55,142`), surfaced as CLI `The command failed: ...`. `BenchmarkComparer.Compare` returns `IsComparable=false` with `BlockingDifferences=[]` when either `Summary` is null (`FrameTimeAnalyzer.cs:187-190`; probe:28); CLI then prints `Records differ in blocking conditions; deltas are withheld.` (`Commands.Data.cs:336`) — a misleading error path. F-25, F-26. |
| 05 | PASS | Import/analyze/validate are pure or write only inside workspace `benchmarks/` via guard (`BenchmarkStore.cs:209-213`); v0 migration is in memory and source preserved (`:70`, `:156-194`); `LoadLibrary` and CSV read-only; CLI checks ran in isolated `--workspace` sandbox; no target/repo modifications. |
| 06 | PASS | No unmanaged resources or retained handles: `File.WriteAllText`/`ReadAllText` within scoped try blocks, `FileStream` none; `StringBuilder` CSV local; sorting/analysis arrays are managed and bounded; `using` not needed for value types; no partial files left in tests. |
| 07 | PASS | Instance state limited to injected paths/guard/clock/logger (`BenchmarkStore.cs:34-46`); `StoreRecord` names files with timestamp + GUID (base name capped 110 chars) so concurrent stores do not collide (`:205-208`); no mutable static state. `LoadLibrary` reading a file mid-write could mark it unreadable transiently, but no corruption — assumption not documented (minor). |
| 08 | PASS | Pure CPU analysis exercised on review host: 60 fps synthetic output `avg=60.00 p99=16.667ms`; all benchmark subcommands work; CLI notes synthetic compatibility testbed, not a game performance measurement; no GPU/hardware claim. |
| 09 | PASS | Deterministic statistics, sorting, nearest-rank and comparing for same samples; timestamps use injected clock/default only when missing (`:99`, `:205`); tests assert exact known statistics (`LoggingAndBenchmarkTests.cs:149-173`) and CLI outputs repeated cleanly. |
| 10 | PASS | 11 `BenchmarkTests` pass: `FrameTimeAnalyzer_ComputesKnownStatistics` (`:149`), `FrameTimeAnalyzer_ValidatesSampleInputs` (`:174`), `NearestRank_HandlesBoundaries` (`:188`), `BenchmarkValidator_FlagsRequiredFieldsAndCaps` (`:200`), `BottleneckClassifier_ProvidesEvidenceAndHonestLimits` (`:246`), `BenchmarkComparer_BlocksIncomparableAndReportsDeltas` (`:277`), `BenchmarkStore_ImportRecomputesSummaryAndLists` (`:326`), `BenchmarkStore_RejectsBadImportAndPreservesSource` (`:354`), `BenchmarkStore_MigratesLegacyV0InMemory` (`:383`), `BenchmarkStore_LoadLibraryReportsUnreadableFiles` (`:416`), `CsvExport_IsWellFormed` (`:429`). |
| 11 | FAIL | Edge cases not covered: duplicate-key JSON crashes `ImportText` (`probe:24`); null input crashes (`probe:23`); `Compare` on raw records without summaries gives `blocking=0`/`comparable=False` (`probe:28`) and CLI misreports blocking conditions; `StoreRecord` accepts unvalidated record (`probe:27`); no tests for duplicate keys/null/summary-less compare. F-25, F-26, F-27. |
| 12 | PASS | CLI redacts `storedPath` (`Commands.Data.cs:276,284`) and unreadable file names via `ctx.Guard.RedactPath` (`:302`); store logs `sourceName`/error count only (`BenchmarkStore.cs:114,122-127`); analyzer/validator/comparer outputs contain no personal paths or secrets. CLI `bench list` on duplicate-key/broken/newer-schema files reported 3 unreadable preserved names only, exit 0. |
| 13 | PASS | `Compat.Core` targets `net10.0`; uses System.Text.Json with explicit camelCase/enum options (`BenchmarkStore.cs:11-21`), `InvariantCulture`, `double`; platform-agnostic; CLI consumes on `net10.0-windows`. |
| 14 | PASS | Bounded: import file cap 64 MiB (`:137-139`), analyzer sample cap 5,000,000 (`FrameTimeAnalyzer.cs:12-17`), min 30 samples, required field caps (validator), CSV linear in rows/samples, importer stores unique bounded filenames; no unbounded growth over untrusted data. |
| 15 | PASS | Code comments/doc accurate: schema constants (`BenchmarkModels.cs:6-12`), recompute-from-samples comment (`BenchmarkStore.cs:103`), nearest-rank ascending requirement, bottleneck evidence/limits. CLI compare wording defect recorded under #04. |
| 16 | PASS | 11 `BenchmarkTests` pass in 70/70; CLI benchmark block exercised (analyze/import/validate too-few/newer schema/v0 migration/compare/list/summary-csv/csv) and matches expected `Comparable: True`, `+43.37` avg, `+115` low for stored records; gaps under #03/#04/#11. |
| 17 | PASS | Limitations honest: CLI analyze prints synthetic compatibility-testbed note rather than claiming game FPS; bottleneck classifier returns `Indeterminate` with reason when sensors missing/out of range; comparer lists blocking/advisory reasons and withholds deltas; validator emits warnings for missing sensors/interference/thermal; no overclaim of native frames. |
| 18 | PASS | Callers integrate: CLI bench commands use `BenchmarkStore`/`FrameTimeAnalyzer` with `ctx.Guard` (`Commands.Data.cs:230-356`); build clean 0 warnings/0 errors; selftest `benchmark-synthetic-60fps — avg=60.00 p99=16.667ms` passes. |
| 19 | PASS | Matches neighbour style: store/analyzer/models separated per concern, shared `BenchmarkJson.Options`, guard/clock/logger reuse, no duplicate statistics code; minimal diff surface. |
| 20 | PASS | Evidence: CLI bench block (`milo-review-checks.out:625-851`), probe:23-28, 11 `BenchmarkTests` pass list, selftest, build/test logs. |

<!-- END passes-08-14 -->

---

<!-- BEGIN passes-15-20 -->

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

<!-- END passes-15-20 -->
