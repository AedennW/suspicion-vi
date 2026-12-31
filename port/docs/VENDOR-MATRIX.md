# Vendor and Feature Matrix — Suspect Port

Source analysis of the Suspect v3.2.0 reference tree and the port binaries, compiled 2026-12-30.
All line references are relative to `<repo>\` unless marked otherwise.
No game was run and nothing under `references\Suspect` or `%LOCALAPPDATA%\Suspect` was modified.

> Note: the engine features below are as described by the v3.2.0 reference clone and its docs.
> `port\bin` ships launcher **v3.2.0** and Classic engine **v3.1.0** (`port\README.md`; `port\bin\build-info.json`).
> The Native install already present on this PC is recorded in
> `%LOCALAPPDATA%\\Suspect\native\suspect-native.json` as `v3.2.0` (starter `suspect-native.exe`
> SHA-256 `3b566c05…faf6`; the built runtime `native\suspect-native.exe` is 120,201,728 bytes and carries no
> plain-text `SUSPECT_*` strings, so Native's env switches below are source-only evidence, not binary-verified;
> not executed). The loose `Suspect-Native-3.0.1.exe` in that folder is an older installer copy and is not the
> active runtime.

---

## 1. Engine eligibility at a glance

| | Suspect Classic | Suspect Native |
| --- | --- | --- |
| OS / CPU | 64-bit Windows 10/11; CPU with AVX2 (`x86-64-v3`) (`references/Suspect/docs/COMPATIBILITY.md:15`) | 64-bit Windows; upstream has tried Windows 11 only (`references/Suspect/docs/COMPATIBILITY.md:15`) |
| GPU vendor | **NVIDIA only** — GTX 16, RTX 20 or newer (`references/Suspect/docs/COMPATIBILITY.md:16`) | **NVIDIA, AMD or Intel** — no maker named in the check (`references/Suspect/launcher/src-tauri/src/gpu.rs:318-341`; `references/Suspect/docs/COMPATIBILITY.md:16`) |
| Required D3D12 surface | Feature level 12_0 + mesh shaders (`references/Suspect/launcher/src-tauri/src/gpu.rs:302-316`) | Feature level 12_0; mesh shader tier 1; resource binding tier 3; tiled resources tier 2; Shader Model 6.6; enhanced barriers (`references/Suspect/launcher/src-tauri/src/gpu.rs:318-341`; `references/Suspect/docs/COMPATIBILITY.md:16`) |
| Ray tracing | Off / lite / full; DXR 1.0+ (`references/Suspect/launcher/src-tauri/src/gpu.rs:369-371`) | Optional; DXR 1.1+; below that the game starts with RT off (`references/Suspect/launcher/src-tauri/src/gpu.rs:327,390-395`; `references/Suspect/docs/COMPATIBILITY.md:17`) |
| Resizable BAR | Not listed as a requirement | Not required; warning only (`references/Suspect/docs/COMPATIBILITY.md:21`; `references/Suspect/launcher/src-tauri/src/gpu.rs:202-204,327`) |
| Vendor files | NVIDIA DLSS/RR/FG/Reflex/Streamline bundled since 2.2.1 (`references/Suspect/docs/COMPATIBILITY.md:52`) | NVIDIA/AMD/Intel files are **not** part of Native; launcher/F1 fetches them on request (`references/Suspect/README.md:66`; `references/Suspect/docs/COMPATIBILITY.md:33`) |

### Why Classic is NVIDIA-only

- `CLASSIC_NVIDIA_ONLY: bool = true` in `references/Suspect/launcher/src-tauri/src/gpu.rs:290-295`. The launcher's comment says the engine source asks no maker and even carries AMD-driver workarounds, but Classic is not offered to non-NVIDIA cards until seen running on one.
- `classic_verdict` returns `no_nvidia` when there is no NVIDIA card; the launcher picks only an NVIDIA card for Classic (`references/Suspect/launcher/src-tauri/src/gpu.rs:277-280,302-316`).
- NVIDIA architecture is read from PCI device IDs / model names: RTX 50 = Blackwell, RTX 40 = Ada, RTX 30 = Ampere, RTX 20 = Turing, GTX 16 = Turing GTX (`references/Suspect/launcher/src-tauri/src/gpu.rs:89-147`).
- Native's pick is maker-agnostic: the first card in Windows' order that satisfies the five checks (`references/Suspect/launcher/src-tauri/src/gpu.rs:282-288,318-341`).

---

## 2. Suspect Classic — features by card

Classic only runs on NVIDIA, so AMD/Intel rows are "not offered by the launcher" even where feature code exists (see §5 for the AMD Anti-Lag code).

| Card (Classic) | Upscaling | Ray Reconstruction | Frame generation | DLSS 5 (experimental) | Latency |
| --- | --- | --- | --- | --- | --- |
| RTX 50 | DLSS | Yes | NVIDIA, up to 6x (MFG) | Model bundled in engine; upstream has not seen it run | Reflex; Frame Warp (experimental, in-game untested) |
| RTX 40 | DLSS | Yes | NVIDIA 2x; 3x–6x via built-in MFG unlocker (auto on Ada) | openNR build prepared by launcher; driver 610.88+ | Reflex; Frame Warp (experimental) |
| RTX 20 / 30 | DLSS | Yes | DLSS FG unavailable; auto falls to MVFG 2x–6x; DLSS 3x+ only with user's own MFG Unlocker | openNR build prepared by launcher; driver 610.88+ | Reflex; Frame Warp (experimental) |
| GTX 16 | FSR only | No | No documented mode | Not available | Reflex is in the launcher's Classic capability vector when the architecture is recognised (`references/Suspect/launcher/src-tauri/src/gpu.rs:372-374`); the upstream per-card table does not name a latency feature for GTX 16 (`references/Suspect/README.md:84`) |
| AMD / Intel | — launcher refuses Classic (`no_nvidia`) — | | | | |

Sources:
- RTX 50 / 40 / 20–30 / GTX 16 rows: `references/Suspect/README.md:79-86`, `references/Suspect/docs/COMPATIBILITY.md:45-55`.
- RTX 40/50 NVIDIA frame generation steps and HAGS gate: `references/Suspect/launcher/src-tauri/src/gpu.rs:94-104,343-358,426-435` (`dlss_can`; HAGS `false` forces frame generation 1 with reason `hags`). HAGS is "Hardware-accelerated GPU scheduling (Frame Generation needs it)" (`references/Suspect/launcher/src-tauri/src/gpu.rs:252-253`).
- Built-in MFG unlocker for RTX 40 Ada, auto unless a non-system `winmm.dll` proxy is loaded; external DLL via `SUSPECT_MFG_UNLOCKER_DLL` (`references/Suspect/engine/docs/environment-variables.md:62`; `references/Suspect/engine/crates/suspect-gpu/src/mvfg.rs:1-3`).
- openNR / DLSS 5 route: `references/Suspect/engine/docs/environment-variables.md:300-304` (`SUSPECT_DLSS_NR_ROUTE=opennr`; RTX 20/30/40; driver 610.88+); `references/Suspect/docs/COMPATIBILITY.md:52-54`.
- Launcher Classic capability vector (`classic_can`): `dlss_sr`, `dlaa`, `ray_reconstruction` on RTX; `ray_tracing` on RTX with DXR 1.0+; `reflex` when the architecture is known; `fsr_sr` + `xess_sr` on any card in that vector; `fsr_fg` + `xess_fg` only on RTX (`references/Suspect/launcher/src-tauri/src/gpu.rs:360-380`). Note `classic_can` is only populated when the Classic verdict is `ok` (`references/Suspect/launcher/src-tauri/src/gpu.rs:421,437`), and Classic never reaches `ok` without an NVIDIA card (`gpu.rs:311`).
- Classic upscaler options wired in the launcher: `off|dlss|fsr|xess` (`references/Suspect/launcher/src-tauri/src/options.rs:99`); frame generator rows `auto|dlss|fsr|xess`, multipliers `off|2x|3x|4x|6x` (`options.rs:108-109`). The engine's own env table adds `dittosr` upscaler and `ditto` generator (`references/Suspect/engine/docs/environment-variables.md:66,76,99`).

### Classic feature mechanics

| Feature | Engine variable(s) | Behaviour / limits | Source |
| --- | --- | --- | --- |
| DLSS SR / DLAA | `SUSPECT_UPSCALER=dlss` (`native`/DLAA via scale) | RTX cards only; every RTX generation | `references/Suspect/launcher/src-tauri/src/gpu.rs:90-93,345-356`; `references/Suspect/engine/docs/environment-variables.md:66-67` |
| DLSS Frame Generation / MFG | `SUSPECT_FRAME_GENERATION=2x..6x`, `SUSPECT_FRAME_GENERATOR=dlss` | RTX 40: 2x; RTX 50: up to 6x where driver offers; before RTX 40 none; engine steps down if driver refuses (`MOST_GENERATED_NVIDIA` in `dlssfg.rs`) | `references/Suspect/launcher/src-tauri/src/gpu.rs:94-104`; `references/Suspect/engine/docs/environment-variables.md:70,76` |
| Streamline vs NGX pacing | `SUSPECT_FG_BACKEND=ngx|streamline` | Streamline loads before device creation and runs DLSS FG and Reflex through it; missing files warn and present normally | `references/Suspect/engine/docs/environment-variables.md:71,88-94` |
| FSR upscaling | `SUSPECT_UPSCALER=fsr`; `SUSPECT_FSR_VERSION` | Second answer of the layer's upscaler; runtime picks newest the card has (FSR 4 on AMD cards that have it, else FSR 3.1) | `references/Suspect/engine/crates/suspect-gpu/src/fsr.rs:1-12`; `references/Suspect/engine/docs/environment-variables.md:96` |
| DittoSR | `SUSPECT_UPSCALER=dittosr`, `SUSPECT_FRAME_GENERATOR=ditto`, `SUSPECT_DITTOSR_PATH` | Third upscaler path on its own runtime; DittoSR FG supported as a generator | `references/Suspect/engine/crates/suspect-gpu/src/fsr.rs:11-13`; `references/Suspect/engine/docs/environment-variables.md:76,99` |
| FSR FG | `SUSPECT_FRAME_GENERATOR=fsr` | One generated frame per title frame (2x only); FSR 4's frame generation on cards that have it, else FSR 3.1 interpolation | `references/Suspect/engine/crates/suspect-gpu/src/fsrfg.rs:1-10` |
| XeSS upscaling | `SUSPECT_UPSCALER=xess`, `SUSPECT_XESS_PATH` | Intel `libxess.dll`; any D3D12 card with SM 6.4 (DP4a path off Intel); files must sit beside the engine or at path | `references/Suspect/engine/crates/suspect-gpu/src/xess.rs:1-14`; `references/Suspect/engine/docs/environment-variables.md:66` |
| XeSS FG | `SUSPECT_XESS_FG=2|3|4` | Multiplier 2x–4x "within what the card offers"; Intel `libxess_fg.dll` + `libxell.dll`; takes over swap chain; works with any of the layer's upscalers, not the title's own | `references/Suspect/engine/crates/suspect-gpu/src/xefg.rs:1-11`; `references/Suspect/engine/docs/environment-variables.md:284` |
| MVFG (built in) | `SUSPECT_FRAME_GENERATOR=mvfg`; default when DLSS FG cannot run | Layer's own generator from motion vectors + depth; needs no vendor runtime; 1–5 generated frames per title frame (2x–6x) on any card | `references/Suspect/engine/crates/suspect-gpu/src/mvfg.rs:1-11`; `references/Suspect/engine/crates/suspect-gpu/src/dlssfg.rs:1-11` |
| Auto generator fallback | `SUSPECT_FRAME_GENERATOR` unset | Default: DLSS where NGX offers FG, else MVFG; README 3.0.0 notes say Auto now falls to MVFG on RTX 20/30 or HAGS off (FSR up to 2.3.0) | `references/Suspect/engine/docs/environment-variables.md:76`; `references/Suspect/README.md:156` |

Validation note: upstream tested MVFG 2x and FSR 2x at 1080p on RTX 3070/Series X preset; MVFG at 4K can drop real frame rate and blur edges (`references/Suspect/TEST_RESULTS.md:11,63`; `references/Suspect/docs/COMPATIBILITY.md:35`). Multi Frame Generation at 3x or more is untested upstream (`references/Suspect/docs/COMPATIBILITY.md:53`).

---

## 3. Suspect Native — features by card

Native runs on any vendor that clears §1, but feature availability still depends on the card.

| Card (Native) | Upscaling | Frame generation | Latency | Ray tracing |
| --- | --- | --- | --- | --- |
| RTX 50 | DLSS or FSR | DLSS (up to 6x; upstream untested), FSR 2x, XeSS 2x, MVFG 2x–6x | Reflex (on/boost); Frame Warp (F1 option on RTX where DLSS runs) | DXR 1.1+; Ray Reconstruction with DLSS+RT |
| RTX 40 | DLSS or FSR | DLSS 2x; 3x+ with VSync off via built-in Native unlocker (not NVIDIA's official way, untested upstream), FSR 2x, XeSS 2x, MVFG 2x–6x | Reflex; Frame Warp | DXR 1.1+; RR |
| RTX 20 / 30 | DLSS or FSR | FSR 2x, XeSS 2x, MVFG 2x–6x; DLSS only with user-supplied MFG Unlocker (not included/downloaded) | Reflex; Frame Warp | DXR 1.1+; RR |
| AMD (Radeon) | FSR | FSR 2x, XeSS 2x (upstream: not tried on AMD), MVFG 2x–6x; no DLSS | Reflex unavailable; Anti-Lag 2 exists but is env-gated and untested (see §5) | DXR 1.1+ (RT runs without RR) |
| Intel (Arc etc.) | FSR only — **XeSS upscaler is not in Native** | FSR 2x, XeSS 2x and up to 4x on Intel (4x from Intel docs, not tested), MVFG 2x–6x; no DLSS | No Reflex; Anti-Lag 2 is AMD-only | DXR 1.1+ |

Sources:
- Native by-card table and caveats: `references/Suspect/docs/COMPATIBILITY.md:18,23-37`; `references/Suspect/README.md:64-75`.
- Launcher Native capability vector (`native_can`): DLSS/DLAA on RTX; DLSS FG RTX 40+, MFG RTX 50 via `dlss_can`; `ray_reconstruction` on RTX with DXR 1.1+; `ray_tracing` at DXR 1.1+; `reflex` only for `nvidias(c)`; `fsr_sr` + `fsr_fg` for every card (`references/Suspect/launcher/src-tauri/src/gpu.rs:382-401`). The launcher does not list XeSS or MVFG in `native_can`; Native's own F1 menu and env vars do expose them (`references/Suspect/README.md:90`; `references/Suspect/native/features.patch:70708,70712,70728-70729`).
- Native env controls: upscaler `off|dlss|fsr|dittosr`, 0..3 (`references/Suspect/native/features.patch:70708`); frame generation `off|2x..6x` (`features.patch:70712`); frame generator `dlss|fsr|mvfg|ditto|xess` (`features.patch:70729`); frame-generation backend `ngx|streamline` default `streamline` on Windows when complete else `ngx` (`features.patch:70734`).
- Native Ray Reconstruction: `SUSPECT_NATIVE_RR=1` for RTX cards with DLSS as upscaler and RT on, needs `nvngx_dlssd.dll` (`references/Suspect/native/features.patch:70745-70746`).
- Native XeSS frame generation internals: third generator; Intel swap-chain proxy with `libxess_fg.dll` + `libxell.dll`; on non-Intel cards makes one picture per frame (`references/Suspect/native/features.patch:143926-143933`); with 2x–4x multiplier, 4x on Intel untested (`references/Suspect/docs/v3.2.0/release/notes.md:10,98`).
- Native MVFG: own frame generation from Classic, 2x–6x (`references/Suspect/native/features.patch:162100-162101`); experimental, edges/thin things can blur or flicker (`references/Suspect/docs/COMPATIBILITY.md:35`; `references/Suspect/README.md:184`).
- Native MFG unlocker: built-in for RTX 40 (2x–6x with DLSS-G 310.1+/310.7+ / OTA `.bin`) and RTX 50; `SUSPECT_NATIVE_MFG_UNLOCKER` default `0`; external DLL via `SUSPECT_NATIVE_MFG_UNLOCKER_DLL`, which waits for VSync off and HAGS not disabled (`references/Suspect/native/features.patch:70701-70706`; `references/Suspect/launcher/src-tauri/src/native.rs:353-356`; `references/Suspect/docs/v3.2.0/release/notes.md:11-12`).
- DLSS chosen on a card without it: FSR makes frames at 2x; Frame Warp pauses (`references/Suspect/docs/COMPATIBILITY.md:34`; `references/Suspect/docs/v3.2.0/release/notes.md:9`).

### Native caveats to carry into port presets

- Resizable BAR absent: warning only, Native copies instead of using GPU upload heaps (`references/Suspect/docs/COMPATIBILITY.md:21`; `references/Suspect/launcher/src-tauri/src/gpu.rs:202-204,327`).
- XeSS upscaler is not in Native (`references/Suspect/README.md:183`; `references/Suspect/docs/COMPATIBILITY.md:18`).
- Upstream has no RTX 40/50, so Native DLSS FG on those cards was not seen by upstream (`references/Suspect/docs/COMPATIBILITY.md:21`; `references/Suspect/README.md:181`).
- Intel Arc: Native may close when the world loads; not fixed in 3.2.0 (`references/Suspect/README.md:185`; `references/Suspect/docs/v3.2.0/release/notes.md:112`).
- 4K + FSR 2x on an 8 GB card lowers the frame rate a lot (`references/Suspect/docs/COMPATIBILITY.md:37`; `references/Suspect/TEST_RESULTS.md:64-65`).
- NVIDIA, AMD and Intel DLLs are fetched, not redistributed with Native (`references/Suspect/README.md:66,359`; `references/Suspect/docs/COMPATIBILITY.md:33`).

---

## 4. Frame-generation backends and multipliers — consolidated

| Backend | Engine(s) | Multiplier range | Hardware gate | Runtime files / notes | Sources |
| --- | --- | --- | --- | --- | --- |
| NVIDIA DLSS Frame Generation | Classic, Native | 2x (RTX 40); up to 6x MFG on RTX 50 | RTX 40/50; HAGS required; RTX 20/30 only with user's MFG Unlocker (external, not shipped) | `nvngx_dlssg.dll`; Classic runs via Streamline (default in bundled launchers) or NGX; Native picks Streamline when complete else NGX | `references/Suspect/launcher/src-tauri/src/gpu.rs:94-104,343-358,426-435`; `references/Suspect/engine/docs/environment-variables.md:70-71,76,88`; `references/Suspect/docs/COMPATIBILITY.md:27-31`; `references/Suspect/native/features.patch:70712,70729,70734` |
| Built-in MFG unlocker | Classic, Native | RTX 40: 3x–6x; RTX 50 already up to 6x | RTX 40 Ada, DLSS-G 310.1+/310.7+/OTA `.bin` (Native) | Classic auto on Ada unless `winmm.dll` proxy; external via `SUSPECT_MFG_UNLOCKER_DLL`; Native `SUSPECT_NATIVE_MFG_UNLOCKER` off by default, needs VSync off; upstream: not NVIDIA's official way | `references/Suspect/engine/docs/environment-variables.md:62`; `references/Suspect/native/features.patch:70701-70706`; `references/Suspect/docs/v3.2.0/release/notes.md:11-12` |
| User MFG Unlocker (RTX 20/30) | Classic, Native | 3x+ | RTX 20/30 + user-supplied DLL | Not included or downloaded by Suspect; Native as upscaler DLSS may fail beside it | `references/Suspect/docs/COMPATIBILITY.md:29`; `references/Suspect/README.md:72`; `references/Suspect/docs/v3.2.0/release/notes.md:99` |
| AMD FSR Frame Generation | Classic, Native | 2x only (one generated frame per title frame) | Any card | AMD runtime; FSR 4 FG on capable cards else FSR 3.1 interpolation; FSR/FSR FG needs AMD files | `references/Suspect/engine/crates/suspect-gpu/src/fsrfg.rs:1-10`; `references/Suspect/docs/COMPATIBILITY.md:18,27-34`; `references/Suspect/native/features.patch:70712,70729` |
| Intel XeSS Frame Generation | Classic, Native | 2x–4x; non-Intel cards 2x (one generated picture) | Any card for 2x; up to 4x on Intel | `libxess_fg.dll` + `libxell.dll`; Classic `SUSPECT_XESS_FG=off|2|3|4`; Classic swap-chain proxy; needs XeSS libs fetched; 4x on Intel not tested | `references/Suspect/engine/crates/suspect-gpu/src/xefg.rs:1-11`; `references/Suspect/engine/docs/environment-variables.md:284`; `references/Suspect/native/features.patch:143926-143933`; `references/Suspect/docs/COMPATIBILITY.md:30`; `references/Suspect/docs/v3.2.0/release/notes.md:10,98` |
| MVFG (built in) | Classic, Native | 2x–6x (one to five generated frames) | Any card, no vendor runtime | Needs DLSS, FSR or DittoSR as upscaler; experimental — edges/thin things blur or flicker; 4K real frame rate can drop; Classic auto fallback where DLSS FG cannot run | `references/Suspect/engine/crates/suspect-gpu/src/mvfg.rs:1-11`; `references/Suspect/docs/COMPATIBILITY.md:33-35`; `references/Suspect/README.md:156,184`; `references/Suspect/native/features.patch:162100-162101,70712,70729` |
| DittoSR Frame Generation | Classic, Native | Selected via `ditto` generator; multiplier chosen with the engine's frame-generation setting (`SUSPECT_FRAME_GENERATION` / `SUSPECT_NATIVE_FRAME_GENERATION`) | Any card (own runtime) | `SUSPECT_DITTOSR_PATH` with `amd_fidelityfx_dx12.dll`; Native also accepts `dittosr` as upscaler | `references/Suspect/engine/crates/suspect-gpu/src/fsr.rs:11-13`; `references/Suspect/engine/docs/environment-variables.md:70,76,99`; `references/Suspect/native/features.patch:70708,70712,70729` |

### DLSS 5 / neural rendering (not a frame generator)

- Classic RTX 50: NVIDIA's model ships with the engine; upstream has not seen it run (`references/Suspect/README.md:77,81`; `references/Suspect/docs/COMPATIBILITY.md:47`).
- Classic RTX 20/30/40: openNR build prepared by the launcher, optional, driver 610.88+ (`references/Suspect/engine/docs/environment-variables.md:300-302`; `references/Suspect/docs/COMPATIBILITY.md:48-49,54`; `references/Suspect/README.md:82-86`).
- Launcher classification: `neural_rendering` is `"native"` on Blackwell, `"driver"` on other RTX, `""` without RTX (`references/Suspect/launcher/src-tauri/src/gpu.rs:105-114,233-236`).
- Native on NVIDIA reuses the Classic install's NVIDIA files, including the DLSS 5 file, when Classic is installed (`references/Suspect/README.md:66`); Native also carries `SUSPECT_NATIVE_DLSS5_DIRECT` (`references/Suspect/native/features.patch:150975`). Not verified at runtime in this task.

---

## 5. Latency features

| Feature | Engine | Enable | Vendor gate | Status upstream | Sources |
| --- | --- | --- | --- | --- | --- |
| NVIDIA Reflex | Classic | `SUSPECT_REFLEX=off|on|boost` (default `on`); or `graphics.latency_mode` | NVIDIA (Classic is NVIDIA-only); driver sleep at tick start | Driver accepted On, On+Boost and Off on RTX 3070 in tests | `references/Suspect/engine/docs/environment-variables.md:71`; `references/Suspect/engine/crates/suspect-gpu/src/reflex.rs:1-11`; `references/Suspect/TEST_RESULTS.md:462` |
| NVIDIA Reflex | Native | `SUSPECT_NATIVE_REFLEX=off|on|boost` (default `on`) | NVIDIA only (`native_can` adds `reflex` only when `nvidias(c)`) | Upstream boost bug fixed for RTX 40 3x: boost no longer requested while own wait runs | `references/Suspect/native/features.patch:70713,49817-49829`; `references/Suspect/launcher/src-tauri/src/gpu.rs:382-401` |
| Frame Warp (Reflex 2, experimental) | Classic | `SUSPECT_FRAME_WARP=on|ngx|native` or `SUSPECT_REFLEX=frame_warp`; backend `SUSPECT_FRAME_WARP_BACKEND`; `SUSPECT_FRAME_WARP_WITH_FG` default on; launcher option `frame_warp` | NVIDIA RTX path; NGX mode needs `nvngx_latewarp.dll`, falls back to native backend when missing | Compiled + unit tests incl. GPU rotation on RTX 3070; **no in-game test** (missing `nvngx_latewarp.dll`); with DLSS FG untested and needs driver profile | `references/Suspect/engine/crates/suspect-gpu/src/framewarp.rs:24-45,65-106,200-210`; `references/Suspect/engine/docs/environment-variables.md:298`; `references/Suspect/launcher/src-tauri/src/carry.rs:103-105`; `references/Suspect/TEST_RESULTS.md:448` |
| Frame Warp | Native | `SUSPECT_NATIVE_FRAME_WARP=off|on` (default `off`); `..._MAX_DEG`, `..._EDGE_PAD`, `..._WITH_FG`, `..._FG_FIELD`, `..._ORBIT`, `..._PITCH` | Shown on RTX cards where DLSS runs (F1 > Picture > NVIDIA Frame Warp) | v3.2.0 notes say Frame Warp pauses when DLSS FG is chosen on a card without it; no claim of in-game validation in docs reviewed | `references/Suspect/native/features.patch:70714-70723`; `references/Suspect/docs/v3.2.0/release/notes.md:9` |
| AMD Anti-Lag 2 | Classic | `SUSPECT_ANTILAG=1` (default `0`) | AMD only (`host.is_amd()`), loads `amdxc64.dll` `AmdExtD3DCreateInterface`; replaces Reflex; off while any frame generation runs (`xefg::on()` or `dlssfg::generated_each()!=0`) | A try: header says "none of us has such a card" equivalent wording for Native; Classic doc calls it AMD only, no test evidence | `references/Suspect/engine/crates/suspect-gpu/src/antilag.rs:1-6,107-131`; `references/Suspect/engine/docs/environment-variables.md:136` |
| AMD Anti-Lag 2 | Native | `SUSPECT_NATIVE_ANTILAG=1` (off unless set; Reflex setting turns it off too) | Radeon only; driver object from `amdxc64.dll` | "A try… none of us has such a card"; untested on hardware | `references/Suspect/native/features.patch:51783-51789,51888-51901,50850` |

### Anti-Lag 2 reachability caveat

- Classic's launcher refuses to start Classic on anything except an NVIDIA card (`references/Suspect/launcher/src-tauri/src/gpu.rs:290-316`), while Classic's Anti-Lag 2 only activates on an AMD host (`references/Suspect/engine/crates/suspect-gpu/src/antilag.rs:112-122`). Through the stock launcher, Classic Anti-Lag 2 is therefore unreachable; only a direct `suspect-classic.exe` launch on an AMD card could reach the code path (not tested here).
- Native's Anti-Lag 2 is off unless `SUSPECT_NATIVE_ANTILAG=1` is in the process environment (`references/Suspect/native/features.patch:51786,51899`), and the launcher strips inherited `SUSPECT_*` variables before starting Native (`references/Suspect/launcher/src-tauri/src/native.rs:428-444`; `references/Suspect/launcher/src-tauri/src/engine.rs:838-855`). No launcher override path for Native is present (see §7).

---

## 6. Ray tracing and Ray Reconstruction

| | Classic | Native |
| --- | --- | --- |
| Ray tracing availability | RTX with DXR 1.0+ (`ray_tracing >= 10`); modes off/lite/full (`references/Suspect/launcher/src-tauri/src/gpu.rs:369-371`; `references/Suspect/docs/COMPATIBILITY.md:17`) | Optional; DXR 1.1+ (`ray_tracing >= 11`); game starts with RT off below that (`references/Suspect/launcher/src-tauri/src/gpu.rs:327,390-395`; `references/Suspect/docs/COMPATIBILITY.md:17`) |
| Ray Reconstruction | RTX cards; on from start in a new RTX install (`references/Suspect/launcher/src-tauri/src/gpu.rs:366-368`; `references/Suspect/README.md:86`) | RTX cards, DXR 1.1+, with DLSS as upscaler and RT on; `SUSPECT_NATIVE_RR=1` (`references/Suspect/launcher/src-tauri/src/gpu.rs:390-393`; `references/Suspect/native/features.patch:70745-70746`) |
| Beer RR / raw reflections | RTX; "Beer RR" available on RTX, sets aside up to 384 MB when memory is short; off by itself on 6 GB cards (`references/Suspect/docs/COMPATIBILITY.md:55`; `references/Suspect/engine/docs/environment-variables.md:164,313`) | Native raw reflections via `SUSPECT_NATIVE_RR_RAW=1` with Native RR (`references/Suspect/native/features.patch:70749`) |
| Vendor caveat | Classic RTX-only by design (`gpu.rs:295,311`) | No RR on AMD/Intel; RT still runs on AMD/Intel if DXR 1.1+ (`gpu.rs:389-395`; `references/Suspect/docs/COMPATIBILITY.md:18`) |

---

## 7. CPU vendor neutrality

- Classic requires AVX2 (`x86-64-v3`) on 64-bit Windows 10/11; no CPU vendor is named (`references/Suspect/docs/COMPATIBILITY.md:15`; `references/Suspect/README.md:34`). The port's Classic binary is built with CPU target `x86-64-v3` (`port\bin\build-info.json`; `port\README.md:71-74`).
- Native requires 64-bit Windows; upstream tried Windows 11 only (`references/Suspect/docs/COMPATIBILITY.md:15`). No CPU vendor gate appears in the launcher or the Native verdict checks (`references/Suspect/launcher/src-tauri/src/gpu.rs:318-341`).
- The launcher identifies the CPU only as a string `cpu`, plus `microcode`, `cores`, `threads` (`references/Suspect/launcher/src-tauri/src/gpu.rs:254-258`); no vendor branch in launcher source. Upstream's test PC is an AMD Ryzen 5 5600X (`references/Suspect/README.md:177`; `references/Suspect/TEST_RESULTS.md:275`).
- CPU-count behaviour is core/thread based, not vendor based: 6-core/12-thread processors get a 6-channel subrender path; 8+ cores had a lighting bug fixed; fewer threads and P/E cores stay unchanged (`references/Suspect/README.md:157,162`). `SUSPECT_CPU_VARIANT` is a manual override; `--safe` selects `x86-64-v3` (`references/Suspect/launcher/src-tauri/src/toml_start.rs:159`).
- Intel 13th/14th generation: launcher warns if the CPU lacks the instability-fix microcode (`references/Suspect/README.md:171`).

---

## 8. How the port wrapper enables vendor features

### Shipped port files

- `port\Launch-Port.cmd`: forwards all arguments to `port\Launch-Port.ps1` (uses `pwsh` when present, else Windows PowerShell).
- `port\Launch-Port.ps1`: queries `--gpu`, switches the launcher engine to `native` on AMD/Intel (Classic is NVIDIA-only), prints the AMD latency note, and appends `--set SUSPECT_ANTILAG=1` to `--play` / `--plan` / `--prepare` runs on NVIDIA so the Classic engine receives the opt-in through the launcher's own env merge (see below). With no arguments it opens `port\bin\Suspect-Launcher.exe`.
- `port\Set-VendorProfile.ps1`: the vendor-aware core. Detects the GPU vendor, applies an optional built-in preset first (`--settings --option meta.profile=<preset>`), switches the engine (`--engine classic|native`), writes Classic vendor overrides through `--settings --option` (`graphics.upscaler`, `graphics.fg_backend`, `graphics.fg_multiplier`, optional `graphics.dlss_nr=on`), and for AMD/Intel writes Native's own `settings.ini` / `menu_style.ini` (upscaler `fsr`, frame generator `fsr`, frame generation `2x`, `reflex = off`, preset console / upscaler mode / ray tracing). Backs up `config.json`, `suspect.toml`, `settings.ini`, `menu_style.ini` to `backups\launcher\` first; `-WhatIf` shows the plan without writing. Tested live on the RTX 5060 (NVIDIA path) and in an isolated `LOCALAPPDATA`/`SUSPECT_HOME` sandbox with `-Vendor amd` and `-Vendor intel`.
- `port\Apply-Preset.ps1`: user-facing preset wrapper over `Set-VendorProfile.ps1 -Preset <name>` (`list` prints descriptions; `-FgMultiplier`, `-DlssNr`, `-Vendor`, `-WhatIf` pass through).
- `port\bin\Suspect-Launcher.exe`: Suspect launcher v3.2.0.
- `port\bin\suspect-classic.exe`: Suspect Classic engine v3.1.0, commit `25ca103d`, CPU target `x86-64-v3`.
- No Native runtime is placed in `port\bin`; the launcher manages Native under its own home (`references/Suspect/launcher/src-tauri/src/native.rs:301-374,927-940`; `port\README.md`).

### Environment-variable caveat (source-verified, runtime-checked via `--plan`)

1. The launcher strips inherited `SUSPECT_*` variables before spawning the Classic engine: `not_inherited()` matches the `SUSPECT_` prefix, and `spawn()` calls `env_remove` for every such variable (`references/Suspect/launcher/src-tauri/src/engine.rs:838-855`). Native's spawn does the same (`references/Suspect/launcher/src-tauri/src/native.rs:428-444`).
2. Consequently a shell-level `set "SUSPECT_ANTILAG=1"` does **not** reach either engine. The launcher source contains no `SUSPECT_ANTILAG` handling of its own.
3. Effective routes that do reach Classic:
   - One run: `Suspect-Launcher.exe --play --set SUSPECT_ANTILAG=1` (the CLI accepts `--set SUSPECT_NAME=value` for `--play`, `--plan`, `--prepare`; the value is merged into the engine env at `references/Suspect/launcher/src-tauri/src/engine.rs:614-630`). Verified: `port\Launch-Port.ps1 --plan` output contains `"env": { "SUSPECT_ANTILAG": "1", … }`. `Launch-Port.ps1` appends this `--set` automatically on NVIDIA for those three commands.
   - Persistent: an `[overrides]` entry in the engine's settings file (`suspect.toml`); `environment()` applies `[overrides]` after its built-in values (`references/Suspect/launcher/src-tauri/src/toml_start.rs:199-247`). `SUSPECT_ANTILAG` is not in `refused_variable` (`references/Suspect/launcher/src-tauri/src/settings.rs:836-842`). The `--settings --option` path only accepts registered option ids, so `overrides.<VAR>` cannot be written through it; overrides are written by the launcher window's `settings_variable` command or by editing `suspect.toml` directly under `[overrides]`.
   - Even then, Classic Anti-Lag 2 still requires an AMD host (`antilag.rs:117-122`), which Classic's NVIDIA-only launcher verdict excludes (`gpu.rs:290-316`). On NVIDIA, the switch is inert because Classic uses Reflex instead.
4. Effective routes for Native:
   - `run_once` sends a Native start to `native::run(home, cfg, &pc, extra.clean || extra.safe, say)` without passing `extra.set`, and `native::run` takes only a `bare` flag and calls `native::plan(home, cfg, pc)`; the CLI's `--set` list is not applied to Native (`references/Suspect/launcher/src-tauri/src/lib.rs:503-514,598-607`; `references/Suspect/launcher/src-tauri/src/native.rs:927-940`).
   - Native's start env is the fixed `SUSPECT_NATIVE_*` map built in `plan()` (`references/Suspect/launcher/src-tauri/src/native.rs:315-356`); inherited `SUSPECT_*` is stripped (`native.rs:432-436`). There is no launcher setting for `SUSPECT_NATIVE_ANTILAG`.
   - Native's own code reads `SUSPECT_NATIVE_ANTILAG=1` from its process environment (`references/Suspect/native/features.patch:51786,51899`, Radeon only). Through the shipped launcher this cannot be switched on; a direct launch of Native with the variable set would be required (not attempted). On AMD, the reachable low-latency control through the stock launcher is the Radeon driver's Anti-Lag setting (Adrenalin), plus Native's latency setting kept `off` by `Set-VendorProfile.ps1`.
5. What the wrappers do enable:
   - Full launcher CLI passthrough (`--gpu`, `--plan`/`--play`/`--prepare` with `--set`, `--settings`, `--engine`, `--version`, benchmark commands).
   - Launcher-side vendor detection and capability gating (`--gpu` reads `Pc`/`Features`; `gpu.rs:207-237,411-448`).
   - Preset application plus vendor overrides through the launcher's settings path (`Set-VendorProfile.ps1` / `Apply-Preset.ps1`), and direct Native `settings.ini` / `menu_style.ini` writes for AMD/Intel following `native_settings.rs` key rules.

### Practical implication for the port

- On NVIDIA cards, use the launcher normally; `Launch-Port.ps1 --play` / `--plan` carries `SUSPECT_ANTILAG=1` via `--set` (inert on NVIDIA, ready for the AMD-only code path if Classic ever runs on AMD).
- On AMD/Intel cards, the launcher runs Native only; Classic vendor features are not available through it. Native offers FSR upscaling, FSR FG 2x, XeSS FG (2x any card, up to 4x on Intel per upstream docs, untested) and MVFG 2x–6x through its own F1 menu; `Set-VendorProfile.ps1` writes the documented safe defaults (FSR upscaler + FSR FG 2x) into `settings.ini`.
- To toggle a Classic-only switch persistently, write it under `[overrides]` in `suspect.toml` or pass `--set` on `--plan`/`--prepare`/`--play`; do not rely on shell environment variables.
- For Native's env-only switches (`SUSPECT_NATIVE_ANTILAG`, `SUSPECT_NATIVE_XESS_*`, etc.) the stock launcher provides no override hook; they are documented as direct-launch requirements rather than wrapper features.

---

## 9. Evidence levels (hardware vs integration vs tested)

| Level | Meaning in this matrix | Examples |
| --- | --- | --- |
| Hardware capability | Card generation supports it (e.g. RTX 40/50 DLSS FG; RTX DXR) | `references/Suspect/launcher/src-tauri/src/gpu.rs:89-114,343-358` |
| Launcher/exposure | Launcher offers the option for that card | `gpu.rs:360-401`; `options.rs:99-109` |
| Engine integration | Code path exists and reads the switch/env | `antilag.rs`, `xefg.rs`, `mvfg.rs`, `framewarp.rs` cited above |
| Verified upstream | Test run documented | Reflex On/On+Boost/Off accepted (`TEST_RESULTS.md:462`); FSR/XeSS/MVFG 2x–4x at 1080p Native (`TEST_RESULTS.md:11`; `docs/v3.2.0/release/notes.md:69`); FSR image test on RTX 3070 (`TEST_RESULTS.md:464`) |
| Untested by upstream | Explicitly not tried | RTX 40/50 DLSS FG in Native (`COMPATIBILITY.md:21`); XeSS 4x on Intel (`release/notes.md:98`); XeSS on AMD/Intel (`release/notes.md:98`); Anti-Lag 2 on AMD/Native ("none of us has such a card", `features.patch:51786`); Frame Warp in game (`TEST_RESULTS.md:448`); DLSS 5 on RTX 50/openNR (`COMPATIBILITY.md:53`) |

---

## 10. Source index

- `references/Suspect/launcher/src-tauri/src/gpu.rs` — vendor/arch detection, Classic/Native verdicts, `classic_can`, `native_can`, DLSS generation limits, DLSS 5 route.
- `references/Suspect/launcher/src-tauri/src/engine.rs` — env stripping (`not_inherited`, `spawn`), Classic env merge from `Extra.set`.
- `references/Suspect/launcher/src-tauri/src/native.rs` — Native start env, Native spawn env stripping, Native run path.
- `references/Suspect/launcher/src-tauri/src/toml_start.rs`, `settings.rs`, `options.rs`, `carry.rs`, `cli.rs`, `lib.rs` — settings/overrides, option gating, CLI flags.
- `references/Suspect/engine/docs/environment-variables.md` — Classic env vars and defaults.
- `references/Suspect/engine/crates/suspect-gpu/src/{antilag,framewarp,mvfg,dlssfg,fsr,fsrfg,xefg,xess,reflex}.rs` — Classic feature implementations.
- `references/Suspect/native/features.patch` — Native env table and Native `antilag.rs`, `xess.rs`, `mvfg`, `reflex.rs` hunks.
- `references/Suspect/docs/COMPATIBILITY.md`, `README.md`, `TEST_RESULTS.md`, `docs/v3.2.0/release/notes.md` — upstream support tables, caveats, test status.
- `port/Launch-Port.cmd`, `port/README.md`, `port/bin/build-info.json` — port wrapper and shipped binary provenance.
