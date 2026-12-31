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
