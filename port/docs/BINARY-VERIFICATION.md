# Binary Verification — Suspect Launcher v3.2.0 and Engine 3.1.0

- **Verified:** 2026-12-30, 04:42–04:49 UTC (initial run) · 05:04–05:09 UTC (follow-up hash re-verification)
- **Verifier:** Tester
- **Task:** `23a423bb` (initial), `edffd5e2` (follow-up fix)
- **Mode:** read-only verification (no game launch, no `--settings`, `--plan`, `--prepare`, or `--play`)

## Paths under test

```text
<repo>\references\Suspect\dist\launcher\v3.2.0\
<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\
<repo>\port\bin\
```

## Verdict summary

| # | Check | Result |
|---|---|---|
| 1 | Launcher file present, size 22,471,680 bytes | **PASS** |
| 2 | Launcher SHA-256 matches `build-info.json` → `sha256` | **PASS** |
| 3 | Launcher SHA-256 matches `SHA256SUMS.txt` (both entries) | **PASS** |
| 4 | Launcher is PE32+ x64 (`AMD64`, machine `0x8664`) | **PASS** |
| 5 | `Suspect-Launcher.exe --version` exits 0, reports `3.2.0` | **PASS** |
| 6 | `Suspect-Launcher.exe --gpu` exits 0, emits valid GPU/feature JSON | **PASS** |
| 7 | `%LOCALAPPDATA%\Suspect` unchanged by the launcher runs | **PASS** — `--version` wrote nothing; `config.json` rewrite at 04:44:32Z was Builder's concurrent `--engine`/`--settings`/`--add-engine` work (see §7) |
| 8 | Engine `suspect-classic.exe` present, size 49,006,592 bytes | **PASS** |
| 9 | Engine SHA-256 matches `build-info.json` → `sha256` | **PASS** |
| 10 | Engine SHA-256 matches `SHA256SUMS.txt` | **PASS** — manifest added 05:04:50Z; all 4 entries verified (see §5, §10) |
| 11 | Engine `suspect-classic.exe` is PE32+ x64 (`AMD64`, machine `0x8664`) | **PASS** |
| 12 | Engine version resource `3.1.0` matches `build-info.json` | **PASS** |
| 13 | Engine `SHA256SUMS.txt` — all 4 files match | **PASS** |
| 14 | `port\bin\SHA256SUMS.txt` — all 4 entries match | **PASS** |
| 15 | `port\bin` copies equal upstream build outputs (hash equality) | **PASS** (5/5 pairs) |
| 16 | `port\bin\build-info.json` duplicate equals engine `build-info.json` | **PASS** |
| 17 | `build-info.json` `sha256` fields match their executables (engine + launcher) | **PASS** |

**Overall:** **17 PASS, 0 FAIL.** Both executables are valid x64 PE32+ binaries; all available hashes match; the engine and `port\bin` checksum manifests are now present and fully verified; `port\bin` copies are byte-identical (SHA-256 equal) to the upstream build outputs; both `build-info.json` `sha256` fields match their executables.

---

## 1. File inventory and sizes

Command:

```powershell
$l = "<repo>\references\Suspect\dist\launcher\v3.2.0"
$e = "<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132"
Get-ChildItem -LiteralPath $l -Force | ForEach-Object { "$($_.Name)`t$($_.Length)`t$($_.LastWriteTimeUtc.ToString('o'))" }
Get-ChildItem -LiteralPath $e -Force | ForEach-Object { "$($_.Name)`t$($_.Length)`t$($_.LastWriteTimeUtc.ToString('o'))" }
```

Output — launcher directory:

```text
build-info.json	229	2026-12-30T04:20:14.7998442Z
SHA256SUMS.txt	182	2026-12-30T04:20:14.6184811Z
Suspect-Launcher.exe	22471680	2026-12-30T04:20:13.4110115Z
VIctory-Suspect-Launcher.exe	22471680	2026-12-30T04:20:13.4110115Z
```

Output — engine directory (initial snapshot):

```text
build-info.json	274	2026-12-30T04:25:29.4142434Z
build.log	14453	2026-12-30T04:25:26.8403744Z
suspect-classic.exe	49006592	2026-12-30T04:25:24.8072222Z
victory-suspect.pdb	130887680	2026-12-30T04:25:26.0495201Z
```

Output — engine directory (after Builder added `SHA256SUMS.txt`):

```text
build-info.json	274	2026-12-30T04:25:29.4142434Z
build.log	14453	2026-12-30T04:25:26.8403744Z
SHA256SUMS.txt	334	2026-12-30T05:04:50.8081074Z
suspect-classic.exe	49006592	2026-12-30T04:25:24.8072222Z
victory-suspect.pdb	130887680	2026-12-30T04:25:26.0495201Z
```

**Result:** launcher PASS (expected `Suspect-Launcher.exe`, 22,471,680 bytes). Engine PASS for `suspect-classic.exe` (49,006,592 bytes) and `SHA256SUMS.txt` (334 bytes, present).

---

## 2. SHA-256 — launcher

Command:

```powershell
$l = "<repo>\references\Suspect\dist\launcher\v3.2.0"
Get-FileHash -Algorithm SHA256 -LiteralPath "$l\Suspect-Launcher.exe","$l\VIctory-Suspect-Launcher.exe" | ForEach-Object { "$($_.Hash.ToLower())  $($_.Path)" }
```

Output:

```text
054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede  <repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe
054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede  <repo>\references\Suspect\dist\launcher\v3.2.0\VIctory-Suspect-Launcher.exe
```

`build-info.json`:

```json
{
  "project": "victory-suspect-launcher",
  "version": "3.2.0",
  "commit": "25ca103d",
  "dirty": false,
  "sha256": "054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede",
  "built": "2026-12-30T04:20:14Z"
}
```

`SHA256SUMS.txt`:

```text
054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede  Suspect-Launcher.exe
054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede  VIctory-Suspect-Launcher.exe
```

**Result:** PASS.
- `Suspect-Launcher.exe` computed hash `054441fc…5ede` equals `build-info.json.sha256`.
- Both `SHA256SUMS.txt` entries equal the computed hash for both filenames.
- Launcher file version resource: `FileVersion 3.2.0`, `ProductVersion 3.2.0`, `FileDescription Suspect`, `CompanyName Suspect`.

---

## 3. PE header — launcher

Command (header read only, no execution):

```powershell
$b = [IO.File]::ReadAllBytes("<repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe")
$e = [BitConverter]::ToInt32($b, 0x3c)
"MZ=$([char]$b[0])$([char]$b[1]) e_lfanew=0x$($e.ToString('X')) Signature=0x$([BitConverter]::ToUInt32($b,$e).ToString('X8')) Machine=0x$([BitConverter]::ToUInt16($b,$e+4).ToString('X4')) OptionalMagic=0x$([BitConverter]::ToUInt16($b,$e+24).ToString('X4')) Subsystem=$([BitConverter]::ToUInt16($b,$e+24+68))"
```

Output:

```text
MZ=MZ e_lfanew=0xF8 Signature=0x00004550 Machine=0x8664 OptionalMagic=0x020B Subsystem=2
```

**Result:** PASS — valid DOS/PE signature, `Machine 0x8664` = AMD64 (x64), `OptionalMagic 0x020B` = PE32+, subsystem 2 = Windows GUI.

---

## 4. Launcher CLI checks (`--version` and `--gpu` only)

Both were launched from the launcher's own directory with stdout/stderr redirected to
`%TEMP%\`, a 30 s wait, and no GUI flags. Only these two arguments were passed to the binary. Not re-run during follow-up `edffd5e2`; results below are from the initial run of 2026-12-30 04:43–04:45 UTC.

### 4.1 `--version`

Command:

```powershell
$exe = "<repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe"
$tmp = "%TEMP%\launcher-version"
$p = Start-Process -FilePath $exe -ArgumentList '--version' -WorkingDirectory (Split-Path $exe) -RedirectStandardOutput "$tmp.out" -RedirectStandardError "$tmp.err" -PassThru -WindowStyle Hidden
if (-not $p.WaitForExit(30000)) { $p.Kill(); "TIMEOUT_KILLED" } else { "exit=$($p.ExitCode)" }
Get-Content -LiteralPath "$tmp.out" -Raw
Get-Content -LiteralPath "$tmp.err" -Raw
```

Output — stdout:

```json
{
  "launcher": "3.2.0"
}
```

- exit code: `0`
- stderr: empty
- output file timestamp: `2026-12-30T04:43:25Z`

**Result:** PASS — reports launcher version `3.2.0`, matching `build-info.json.version` and the PE version resource.

### 4.2 `--gpu`

Command:

```powershell
$exe = "<repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe"
$tmp = "%TEMP%\launcher-gpu"
$p = Start-Process -FilePath $exe -ArgumentList '--gpu' -WorkingDirectory (Split-Path $exe) -RedirectStandardOutput "$tmp.out" -RedirectStandardError "$tmp.err" -PassThru -WindowStyle Hidden
if (-not $p.WaitForExit(30000)) { $p.Kill(); "TIMEOUT_KILLED" } else { "exit=$($p.ExitCode)" }
Get-Content -LiteralPath "$tmp.out" -Raw
Get-Content -LiteralPath "$tmp.err" -Raw
```

Output — stdout (2,481 bytes):

```json
{
  "effective_tier": 8,
  "pc": {
    "card": {
      "arch": "Blackwell",
      "arch_name": "Blackwell",
      "binding_tier": 3,
      "budget_mb": 7127,
      "device": 11525,
      "driver": "621.47",
      "driver_windows": "32.0.16.2147",
      "enhanced_barriers": true,
      "feature_level": "12_2",
      "feature_level_12": true,
      "index": 0,
      "integrated": false,
      "maker": "nvidia",
      "mesh_shaders": true,
      "name": "NVIDIA GeForce RTX 5060",
      "preference": 0,
      "ray_tracing": 12,
      "rebar": true,
      "shader_model": "6.8",
      "shared_mb": 7947,
      "sm": 104,
      "tiled_tier": 4,
      "vendor": 4318,
      "vram_mb": 7895
    },
    "commit_free_mb": 16311,
    "cores": 10,
    "cpu": "Intel(R) Core(TM) Ultra 5 225F",
    "features": {
      "classic": "ok",
      "classic_can": [
        "dlss_sr",
        "dlaa",
        "dlss_fg",
        "dlss_mfg",
        "ray_reconstruction",
        "ray_tracing",
        "reflex",
        "fsr_sr",
        "xess_sr",
        "fsr_fg",
        "xess_fg"
      ],
      "dlaa": true,
      "dlss": true,
      "frame_generation": 6,
      "frame_generation_why": "",
      "native": "ok",
      "native_can": [
        "dlss_sr",
        "dlaa",
        "dlss_fg",
        "dlss_mfg",
        "ray_reconstruction",
        "ray_tracing",
        "reflex",
        "fsr_sr",
        "fsr_fg"
      ],
      "neural_rendering": "native",
      "ray_reconstruction": true,
      "ray_tracing": true,
      "reflex": true,
      "verdict": "ok"
    },
    "free_ram_mb": 6025,
    "hags": null,
    "height": 1080,
    "hybrid": false,
    "microcode": 289,
    "native_card": {
      "arch": "Blackwell",
      "arch_name": "Blackwell",
      "binding_tier": 3,
      "budget_mb": 7127,
      "device": 11525,
      "driver": "621.47",
      "driver_windows": "32.0.16.2147",
      "enhanced_barriers": true,
      "feature_level": "12_2",
      "feature_level_12": true,
      "index": 0,
      "integrated": false,
      "maker": "nvidia",
      "mesh_shaders": true,
      "name": "NVIDIA GeForce RTX 5060",
      "preference": 0,
      "ray_tracing": 12,
      "rebar": true,
      "shader_model": "6.8",
      "shared_mb": 7947,
      "sm": 104,
      "tiled_tier": 4,
      "vendor": 4318,
      "vram_mb": 7895
    },
    "others": [],
    "ram_mb": 15895,
    "refresh": 240,
    "threads": 10,
    "width": 1920,
    "windows": "26300.10253"
  },
  "tier": 8
}
```

- exit code: `0`
- stderr: empty
- output file timestamp: `2026-12-30T04:45:13Z`
- observed hardware: NVIDIA GeForce RTX 5060 (Blackwell, 7,895 MB VRAM, driver 621.47 / 32.0.16.2147), Intel Core Ultra 5 225F (10 cores / 10 threads), 15,895 MB RAM, 1920×1080 @ 240 Hz, Windows `26300.10253`.
- observed feature verdict: `ok`; `effective_tier` / `tier` = 8; classic capabilities include DLSS SR, DLAA, DLSS FG/MFG, ray reconstruction, ray tracing, Reflex, FSR SR/FG, XeSS SR/FG; native lacks `xess_sr` / `xess_fg`.

**Result:** PASS — clean exit, valid JSON, expected fields populated.

---

## 5. SHA-256 — engine

Initial run (manifest not yet generated):

```powershell
$e = "<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132"
Get-FileHash -Algorithm SHA256 -LiteralPath "$e\suspect-classic.exe","$e\build-info.json" | ForEach-Object { "$($_.Hash.ToLower())  $($_.Path)" }
```

```text
61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2  <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\suspect-classic.exe
9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5  <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\build-info.json
```

`build-info.json`:

```json
{
  "project": "victory-suspect",
  "version": "3.1.0",
  "commit": "25ca103d",
  "dirty": false,
  "cpuTarget": "x86-64-v3",
  "profile": "release",
  "sha256": "61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2",
  "built": "2026-12-30T04:25:29Z"
}
```

At the time of the initial run `SHA256SUMS.txt` did not exist in the engine build directory (only launcher and DXIL shader crate had checksum manifests).

**Follow-up (`edffd5e2`):** Builder generated `build\engine\3.1.0-25ca103d-20261229-232132\SHA256SUMS.txt` at `2026-12-30T05:04:50Z` (334 bytes):

```text
61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2  suspect-classic.exe
9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5  build-info.json
8060f4c3a512acbd9c6faf93627137bf38972908b1403bdf04e59989c00f890d  build.log
4431d9362a3e535a03e22ee0ea4081d573acf0a59ed699a8048d42695b4c3add  victory-suspect.pdb
```

Re-verified against the manifest (see §10 for command and full output): all four entries **PASS**.

**Result:**
- Engine SHA-256 vs `build-info.json.sha256`: **PASS** — computed `61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2` equals the manifest value.
- Engine SHA-256 vs `SHA256SUMS.txt`: **PASS** — all 4 entries match (`suspect-classic.exe`, `build-info.json`, `build.log`, `victory-suspect.pdb`).

Engine version resource: `FileVersion 3.1.0`, `ProductVersion 3.1.0`, `FileDescription SUSPECT CLASSIC`, `CompanyName Suspect`, `OriginalFilename victory-suspect.exe`. Matches `build-info.json.version` → **PASS**.

Note: directory suffix `20261229-232132` is the build start stamp; file mtimes are 23:25:24–23:25:29 local (04:25:24–04:25:29Z), consistent with the 3m37s build logged in `build.log`. Not a failure.

---

## 6. PE header — engine

Command:

```powershell
$b = [IO.File]::ReadAllBytes("<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\suspect-classic.exe")
$e = [BitConverter]::ToInt32($b, 0x3c)
"MZ=$([char]$b[0])$([char]$b[1]) Signature=0x$([BitConverter]::ToUInt32($b,$e).ToString('X8')) Machine=0x$([BitConverter]::ToUInt16($b,$e+4).ToString('X4')) OptionalMagic=0x$([BitConverter]::ToUInt16($b,$e+24).ToString('X4')) Subsystem=$([BitConverter]::ToUInt16($b,$e+24+68))"
```

Output (header parser):

```text
MZ=True PE_SIG=0x00004550 Machine=0x8664 (AMD64 (x64)) OptionalMagic=0x020B (PE32+) Subsystem=3 Characteristics=0x8160
```

**Result:** PASS — valid DOS/PE signature, `Machine 0x8664` = AMD64 (x64), `OptionalMagic 0x020B` = PE32+, subsystem 3 = Windows console.

---

## 7. `%LOCALAPPDATA%\Suspect` mutation check (read-only constraint)

Baseline taken before either binary run (2026-12-30T04:42:29Z):

```powershell
$ls = "$env:LOCALAPPDATA\Suspect"
Get-ChildItem -LiteralPath $ls -Recurse -Force -File | Measure-Object | ForEach-Object { "files=$($_.Count)" }
Get-ChildItem -LiteralPath $ls -Force | ForEach-Object {
  $n = Get-ChildItem -LiteralPath $_.FullName -Recurse -Force -File -ErrorAction SilentlyContinue
  "$($_.Mode)`t$($_.Name)`t$($_.LastWriteTimeUtc.ToString('o'))`tfiles=$($n.Count)"
}
Get-ChildItem -LiteralPath "$ls\launcher" -Force | ForEach-Object { "$($_.Name)`t$($_.Length)`t$($_.LastWriteTimeUtc.ToString('o'))" }
```

Baseline summary:

```text
files=2334
latest=%LOCALAPPDATA%\\Suspect\launcher\settings-seen.toml	2026-12-30T04:39:51.5103325Z
launcher\config.json	893	2026-12-30T04:38:00.5897500Z
```

After `--version` (2026-12-30T04:44:19Z) — scan for files modified since 04:41Z:

```text
modified_last_3min:
(none)
```

After `--gpu` (2026-12-30T04:46:06Z) — same scan:

```text
modified_last_3min:
%LOCALAPPDATA%\\Suspect\launcher\config.json	853	2026-12-30T04:44:32.1599591Z
```

Post-run state: total files `2334` (unchanged count); `launcher\config.json` went 893 → 853 bytes with mtime `04:44:32.1599591Z`.

**Resolution (task `edffd5e2`):** Builder confirmed the `config.json` rewrite at 04:44:32Z was his concurrent `--engine/--settings/--add-engine` work, not the `--gpu` probe. `--version` wrote nothing; no file under `%LOCALAPPDATA%\Suspect` is attributable to the verification runs. The launcher was **not** re-run during the follow-up task, to keep the tree untouched.

**Result:** **PASS** — launcher runs did not modify `%LOCALAPPDATA%\Suspect`; the observed `config.json` timestamp change was external concurrent Builder work. (Metadata-based check: mtime/size/count; full-tree byte hash not taken.)

---

## 8. Commands explicitly NOT run

- `Suspect-Launcher.exe --settings`, `--plan`, `--prepare`, `--play`: **not run**
- No GUI/launcher window opened
- No game launch, no access to `C:\Games\GTA6`
- No launcher execution during follow-up `edffd5e2`
- No files written under `<repo>\references\Suspect\` or `C:\Games\GTA6`
- Only write performed: this report

---

## 9. `port\bin` copies vs upstream build outputs (follow-up `edffd5e2`)

Final `port\bin` contents:

```text
build-info.json	274	2026-12-30T04:25:29.4142434Z
engine-build-info.json	274	2026-12-30T04:25:29.4142434Z
launcher-build-info.json	229	2026-12-30T04:20:14.7998442Z
SHA256SUMS.txt	357	2026-12-30T05:04:51.2193390Z
suspect-classic.exe	49006592	2026-12-30T04:25:24.8072222Z
Suspect-Launcher.exe	22471680	2026-12-30T04:20:13.4110115Z
```

`port\bin\SHA256SUMS.txt` (357 bytes, generated `2026-12-30T05:04:51.2193390Z`):

```text
054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede  Suspect-Launcher.exe
61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2  suspect-classic.exe
9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5  engine-build-info.json
f2d19e40f024d2d29dcafb821d9da2be9ad7082aafde1be3e1dfc3dc864f1794  launcher-build-info.json
```

Command (pairwise hash equality against upstream build outputs):

```powershell
$e = "<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132"
$l = "<repo>\references\Suspect\dist\launcher\v3.2.0"
$p = "<repo>\port\bin"
$pairs = @(
  @("$p\Suspect-Launcher.exe", "$l\Suspect-Launcher.exe"),
  @("$p\suspect-classic.exe", "$e\suspect-classic.exe"),
  @("$p\build-info.json", "$e\build-info.json"),
  @("$p\engine-build-info.json", "$e\build-info.json"),
  @("$p\launcher-build-info.json", "$l\build-info.json")
)
foreach ($pr in $pairs) {
  $a = (Get-FileHash -Algorithm SHA256 -LiteralPath $pr[0]).Hash.ToLower()
  $b = (Get-FileHash -Algorithm SHA256 -LiteralPath $pr[1]).Hash.ToLower()
  "$(if ($a -eq $b) { 'PASS' } else { 'FAIL' })  $($pr[0]) == $($pr[1])  [$a]"
}
```

Output:

```text
PASS  <repo>\port\bin\Suspect-Launcher.exe == <repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe  [054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede]
PASS  <repo>\port\bin\suspect-classic.exe == <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\suspect-classic.exe  [61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2]
PASS  <repo>\port\bin\build-info.json == <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\build-info.json  [9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5]
PASS  <repo>\port\bin\engine-build-info.json == <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\build-info.json  [9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5]
PASS  <repo>\port\bin\launcher-build-info.json == <repo>\references\Suspect\dist\launcher\v3.2.0\build-info.json  [f2d19e40f024d2d29dcafb821d9da2be9ad7082aafde1be3e1dfc3dc864f1794]
```

**Result:** PASS 5/5.
- `port\bin\Suspect-Launcher.exe` = upstream `Suspect-Launcher.exe` (`054441fc…5ede`)
- `port\bin\suspect-classic.exe` = upstream `suspect-classic.exe` (`61431c76…0ff2`)
- `port\bin\engine-build-info.json` = upstream engine `build-info.json` (`9dd523b2…24e5`)
- `port\bin\launcher-build-info.json` = upstream launcher `build-info.json` (`f2d19e40…1794`)
- `port\bin\build-info.json` (unlisted duplicate, kept for compatibility) is also byte-identical to engine `build-info.json` (`9dd523b2…24e5`)

---

## 10. Follow-up manifest verification (`edffd5e2`)

Command:

```powershell
function CheckManifest($dir, $manifest) {
  "=== $dir\$manifest ==="
  Get-Content -LiteralPath "$dir\$manifest" | Where-Object { $_.Trim() } | ForEach-Object {
    $parts = $_ -split '\s+', 2
    $expected = $parts[0].ToLower(); $name = $parts[1].Trim()
    $path = Join-Path $dir $name
    if (Test-Path -LiteralPath $path) {
      $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLower()
      if ($actual -eq $expected) { "PASS  $name  $actual" } else { "FAIL  $name  expected=$expected actual=$actual" }
    } else { "FAIL  $name  MISSING" }
  }
}
$e = "<repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132"
$p = "<repo>\port\bin"
CheckManifest $e "SHA256SUMS.txt"
CheckManifest $p "SHA256SUMS.txt"
```

Output — engine `SHA256SUMS.txt`:

```text
=== <repo>\references\Suspect\build\engine\3.1.0-25ca103d-20261229-232132\SHA256SUMS.txt ===
PASS  suspect-classic.exe  61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2
PASS  build-info.json  9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5
PASS  build.log  8060f4c3a512acbd9c6faf93627137bf38972908b1403bdf04e59989c00f890d
PASS  victory-suspect.pdb  4431d9362a3e535a03e22ee0ea4081d573acf0a59ed699a8048d42695b4c3add
```

Output — `port\bin\SHA256SUMS.txt`:

```text
=== <repo>\port\bin\SHA256SUMS.txt ===
PASS  Suspect-Launcher.exe  054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede
PASS  suspect-classic.exe  61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2
PASS  engine-build-info.json  9dd523b22132cf413b56a22cdf0f732e4f2e8ecda49a7e45b8eb325945be24e5
PASS  launcher-build-info.json  f2d19e40f024d2d29dcafb821d9da2be9ad7082aafde1be3e1dfc3dc864f1794
```

`build-info.json` `sha256` field vs executable:

```powershell
$ebi = Get-Content -LiteralPath "$e\build-info.json" -Raw | ConvertFrom-Json
$lbi = Get-Content -LiteralPath "<repo>\references\Suspect\dist\launcher\v3.2.0\build-info.json" -Raw | ConvertFrom-Json
$exe_e = (Get-FileHash -Algorithm SHA256 -LiteralPath "$e\suspect-classic.exe").Hash.ToLower()
$exe_l = (Get-FileHash -Algorithm SHA256 -LiteralPath "<repo>\references\Suspect\dist\launcher\v3.2.0\Suspect-Launcher.exe").Hash.ToLower()
"engine build-info.sha256=$($ebi.sha256) exe=$exe_e match=$($ebi.sha256 -eq $exe_e)"
"launcher build-info.sha256=$($lbi.sha256) exe=$exe_l match=$($lbi.sha256 -eq $exe_l)"
```

Output:

```text
engine build-info.sha256=61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2 exe=61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2 match=True
launcher build-info.sha256=054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede exe=054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede match=True
```

**Result:** PASS — 8/8 manifest entries verified across both manifests, and both `build-info.json` `sha256` fields match their executables.

---

## 11. Sign-off

All checks pass. No open action items. Neither the launcher nor the engine binary was re-executed during `edffd5e2`; this follow-up was pure hash/manifest verification plus report correction.
