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
