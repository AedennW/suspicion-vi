# Suspicion VI — Suspect Port Tooling

Local tooling for running and configuring the Suspect-based compatibility port against the GTA VI files in
`C:\Games\GTA6` (read-only; nothing here writes to the game folder).

The port wraps unmodified upstream Suspect binaries built from the GPL-3.0-or-later source at
`DKSus17/Suspect` commit `25ca103d50972ad54d207c3a1b63c377ba34d807` (v3.2.0), staged in `port\bin`. The
reference clone in `references\Suspect` is kept read-only.

## Contents

| Path | Purpose |
| --- | --- |
| `port\Launch-Port.cmd` | Double-click / cmd entry point; forwards all arguments to `Launch-Port.ps1` (`pwsh` if installed, else `powershell`). |
| `port\Launch-Port.ps1` | Detects GPU vendor via `--gpu`, sets engine `native` on AMD/Intel (Classic is NVIDIA-only), passes `--set SUSPECT_ANTILAG=1` on NVIDIA for `--play`/`--plan`/`--prepare`, then runs or opens `Suspect-Launcher.exe`. |
| `port\Set-VendorProfile.ps1` | Vendor-aware core: optional preset, engine switch, Classic TOML vendor overrides, Native `settings.ini` / `menu_style.ini` writes, backups, `-WhatIf`. |
| `port\Apply-Preset.ps1` | User-facing preset command (`list` plus the six built-in presets) wrapping `Set-VendorProfile.ps1`. |
| `port\bin\Suspect-Launcher.exe` | Suspect launcher v3.2.0 (SHA-256 `054441fc…5ede`). |
| `port\bin\suspect-classic.exe` | Suspect Classic engine v3.1.0 built from commit `25ca103d` (SHA-256 `61431c76…0ff2`). |
| `port\bin\SHA256SUMS.txt` | SHA-256 manifest for the staged binaries and build-info files. |
| `port\bin\build-info.json`, `engine-build-info.json`, `launcher-build-info.json` | Build provenance (commit, dirty flag, profile, CPU target, hash). |
| `port\presets\preset-summary.json`, `*.json` | Captured launcher output for each of the six built-in presets (`--settings --option meta.profile=<name>`). |
| `port\docs\PRESETS.md` | Preset catalog: every key each built-in preset stamps, picture modes, fit notes. |
| `port\docs\VENDOR-MATRIX.md` | Vendor/feature matrix: NVIDIA/AMD/Intel, Classic vs Native, upscalers, frame generation, latency, ray tracing, env-var caveats. |
| `port\docs\PORT-STATUS.md` | Verification record: commands run, outputs, sandbox tests, limitations. |
| `port\docs\BINARY-VERIFICATION.md` | Binary/hash verification of `port\bin` against upstream build outputs. |
| `port\suspicion\` | Own Suspicion VI launcher and engine build (`SuspicionLauncher.exe`, `SuspicionVI.exe`, sources, brand assets, build/test scripts). See `port\suspicion\README.md`. |

## Usage

### Launch the port

```cmd
port\Launch-Port.cmd
```

With no arguments the launcher window opens. Arguments are passed through to `Suspect-Launcher.exe`:

```cmd
port\Launch-Port.cmd --version
port\Launch-Port.cmd --plan
port\Launch-Port.cmd --play
```

The launcher's configured game folder is `C:\Games\GTA6\game` (executable `game_scarlett_master.exe`).

### Apply a graphics preset

PowerShell 7 or Windows PowerShell 5.1:

```powershell
.\port\Apply-Preset.ps1 -Preset low_spec_8gb
.\port\Apply-Preset.ps1 -Preset list
.\port\Apply-Preset.ps1 -Preset high_end_pc -FgMultiplier 4x
.\port\Apply-Preset.ps1 -Preset series_x -WhatIf
```

Valid presets: `ps5_pro`, `series_x`, `series_s`, `low_spec_8gb`, `high_end_pc`, `best_picture`.

What `Apply-Preset.ps1` / `Set-VendorProfile.ps1 -Preset <name>` does:

1. Backs up `config.json`, `suspect.toml` and (AMD/Intel) Native `settings.ini` / `menu_style.ini` to
   `<repo>\backups\launcher\`.
2. Applies the built-in preset through the launcher CLI:
   `Suspect-Launcher.exe --settings --option "meta.profile=<preset>"`.
3. Switches the engine for the detected GPU vendor (`classic` on NVIDIA, `native` on AMD/Intel).
4. Applies vendor overrides when they differ from the preset:
   - NVIDIA: none by default (presets already use DLSS / `fg_backend = auto` / Reflex). Optional
     `-FgMultiplier off|2x|3x|4x|5x|6x` (clamped to the card's `features.frame_generation`, 6 on RTX 50) and
     `-DlssNr` (`graphics.dlss_nr=on`, DLSS 5 Neural Rendering, `neural_rendering` `native`/`driver` cards).
   - AMD: Classic TOML `graphics.upscaler=fsr`, `graphics.fg_backend=fsr`; Native `upscaler=fsr`,
     `frame_generator=fsr`, `frame_generation=2x` (or `off`), `reflex=off`, plus preset console / upscaler mode /
     ray tracing.
   - Intel: same as AMD, with Classic TOML `xess` for the unreachable Classic path; Native upscaler stays `fsr`
     (Native has no XeSS upscaler; its F1 menu still offers XeSS FG and MVFG).
5. Prints the resulting engine, TOML keys, Native keys and detected features.

Vendor override after a preset flips `meta.profile` to `custom` (launcher `settings.rs` `change_in`); the values
are the preset's plus the vendor keys above.

### Run the vendor profile directly

```powershell
.\port\Set-VendorProfile.ps1 -Preset ps5_pro
.\port\Set-VendorProfile.ps1 -Vendor amd -Preset series_s -WhatIf
.\port\Set-VendorProfile.ps1 -Preset high_end_pc -FgMultiplier 6x -DlssNr
```

`-Vendor auto` (default) reads `pc.card.maker` from `Suspect-Launcher.exe --gpu`. Use `-Vendor nvidia|amd|intel`
to preview another vendor's output on this PC (with `-WhatIf` to avoid writing that profile to the real store).

### Built-in presets (from `port\presets\preset-summary.json`)

| Preset | Console | Upscaler / mode | FG backend / multiplier | Latency | Ray Reconstruction | RT ultra | Low memory / VRAM limit | Stream budget |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `ps5_pro` | series-x | dlss / balanced | auto / 2x | reflex_boost | on | crisp | auto / off | 0 |
| `series_x` | series-x | dlss / quality | auto / 2x | reflex_boost | off | off | auto / off | 0 |
| `series_s` | series-s | dlss / balanced | auto / 2x | reflex | off | off | auto / off | 0 |
| `low_spec_8gb` | series-s | dlss / quality | auto / 2x | reflex | off | off | on / 85 | 3600 |
| `high_end_pc` | series-x | dlss / balanced | auto / 2x | reflex_boost | on | crisp | auto / off | 0 |
| `best_picture` | series-x | dlss / quality | auto / **off** | reflex_boost | on | crisp | auto / off | 0 |

`best_picture` turns frame generation off on an 8 GB card (sized by VRAM); all other presets carry 2x frame
generation. On RTX 50 cards `auto` resolves to NVIDIA DLSS Frame Generation / Multi Frame Generation (up to 6x);
on AMD/Intel Native, `Set-VendorProfile.ps1` writes FSR frame generation 2x (the maximum FSR FG produces).

## Vendor support at a glance

| Vendor | Engine through the launcher | Upscaling | Frame generation | Latency | Notes |
| --- | --- | --- | --- | --- | --- |
| NVIDIA RTX 50 (this PC: RTX 5060 8 GB) | Classic (or Native) | DLSS SR/DLAA, FSR, XeSS (Classic) | DLSS FG / MFG up to 6x; FSR; XeSS FG; MVFG | Reflex, Reflex Boost, Frame Warp (experimental) | Ray Reconstruction + RT on Classic; optional DLSS 5 Neural Rendering (`-DlssNr`) |
| NVIDIA RTX 40 / 20–30 / GTX 16 | Classic (or Native) | same, per card | RTX 40: 2x + built-in MFG unlocker 3x–6x; RTX 20/30: MVFG 2x–6x / user unlocker | Reflex | See `VENDOR-MATRIX.md` §2–4 |
| AMD Radeon | Native only (Classic refuses non-NVIDIA: `no_nvidia`) | FSR (no XeSS upscaler, no DLSS) | FSR 2x; Native menu also has XeSS FG and MVFG 2x–6x | No Reflex; driver Radeon Anti-Lag reachable; engine Anti-Lag 2 code env-gated and not reachable through the stock launcher | Ray tracing DXR 1.1+ where supported; no Ray Reconstruction |
| Intel Arc / others | Native only | FSR only | FSR 2x; Native menu XeSS FG up to 4x on Intel (upstream: untested) and MVFG | No Reflex; no Anti-Lag | Upstream notes Native may close on Arc when the world loads (not fixed in 3.2.0) |
| CPUs | Either | — | — | — | No CPU vendor gate. Classic requires AVX2 (`x86-64-v3`); this build targets `x86-64-v3`. Native: 64-bit Windows. |

**AMD Anti-Lag 2 caveat (source-verified):** code exists in Classic (`SUSPECT_ANTILAG=1`, `suspect-gpu/src/antilag.rs`)
and in Native (`SUSPECT_NATIVE_ANTILAG=1`, `native/features.patch`), Radeon-only. The launcher strips inherited
`SUSPECT_*` variables before spawning either engine. For Classic the documented route is `--set SUSPECT_ANTILAG=1`
(delivered into the engine's settings map; `Launch-Port.ps1` appends it on NVIDIA `--play`/`--plan`/`--prepare` runs),
but the switch is inert on NVIDIA and Classic refuses AMD hosts (`no_nvidia`). Native builds its own environment and
ignores `--set`, so `SUSPECT_NATIVE_ANTILAG` has no reachable activation path through the stock launcher. Net result:
neither engine activates Anti-Lag 2 through the launcher on an AMD host; the usable low-latency control is the Radeon
driver's Anti-Lag. Full evidence: `port\docs\VENDOR-MATRIX.md` §5 and §8; Tester checks TP-04/TP-06 in
`port\docs\PORT-STATUS.md`.

## Build provenance

- **Suspect Launcher**: `dist\launcher\v3.2.0\Suspect-Launcher.exe` from the reference tree at commit
  `25ca103d50972ad54d207c3a1b63c377ba34d807` (tag `v3.2.0`). SHA-256:
  `054441fc6b55e9c385cac1472cb2ade883e77bf0a89b5eb4b4f5310055005ede`, 22,471,680 bytes.
- **Suspect Classic engine**: release build `3.1.0-25ca103d-20261229-232132` (project `victory-suspect`,
  commit `25ca103d`, `dirty: false`, profile `release`, CPU target `x86-64-v3`, built
  `2026-12-30T04:25:29Z`). SHA-256: `61431c765c549e0ccd2fc848153648c7153ff1d9a6c32686f5eaac9ec5f60ff2`,
  49,006,592 bytes (matches `port\bin\build-info.json`). Full build logs: `logs\suspect-launcher-build.log`,
  `logs\suspect-engine-build.log`.
- Built engine installed with `Suspect-Launcher.exe --add-engine <build-dir>` as version tag
  `v3.1.0-local-61431c76` under `%LOCALAPPDATA%\Suspect\versions\`; launcher `config.json` selects it with
  `engine = classic` and `game_dir = C:\Games\GTA6\game`.
- Both binaries verified byte-identical to the upstream build outputs; see `port\docs\BINARY-VERIFICATION.md`.
- Runtime smoke tests (2026-12-30, five runs): Classic v3.1.0 booted `C:\Games\GTA6\game\game_scarlett_master.exe`
  through `Launch-Port.ps1 --play`, selected the RTX 5060, loaded DLSS + Streamline DLSS FG + Reflex, applied the
  85% VRAM limit and received `SUSPECT_ANTILAG=1` via `--set`. Run 5 (`low_spec_8gb`, focused) reached gameplay and
  ran ~5.5 minutes with FG active at 2x (`status=ok eff_mult=2 presented_per_real=2.00`), ~30.4 real / ~61.5
  presented fps, VRAM 5.48 of 6.4 GB, no crash. Run 4 (`high_end_pc` 4x on the 8 GB card) reported FG `status=ok
  eff_mult=4` briefly but overran VRAM (8.6 of 6.4 GB) and failed — `high_end_pc` needs a 12 GB+ card. Single
  observed scene per preset, not a benchmark. Evidence: `port\docs\RUNTIME-SMOKE.md`, `logs\port-smoke-*`.

## Licensing and credit

Suspect is Copyright its authors and contributors and is licensed under **GPL-3.0-or-later**. This port tooling
wraps and invokes the unmodified built binaries; the scripts in `port\` are original Suspicion VI tooling.

- Upstream project: **DKSus17/Suspect** — <https://github.com/DKSus17/Suspect>
- Pinned commit: `25ca103d50972ad54d207c3a1b63c377ba34d807` (v3.2.0)
- License: GNU General Public License v3.0 or later (see the upstream `LICENSE`, `launcher\NOTICE.md`, and
  `engine\NOTICE.md` for third-party notices and upstream credits, including larp-more-better, Darner, and
  VIctory Bogdy components). Copies shipped with this port for the staged binaries: `port\licenses\`
  (`GPL-3.0-or-later-LICENSE.txt`, `NOTICE-engine.md`, `NOTICE-launcher.md`).

## Related docs

- [Preset catalog](docs/PRESETS.md)
- [Vendor feature matrix](docs/VENDOR-MATRIX.md)
- [Port status and verification record](docs/PORT-STATUS.md)
- [Binary verification notes](docs/BINARY-VERIFICATION.md)
- [Runtime smoke test](docs/RUNTIME-SMOKE.md)
