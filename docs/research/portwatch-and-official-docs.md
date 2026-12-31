# PortWatch VI and Official Graphics/Platform Docs — Research Note

Retrieved: 2026-12-30 (05:30–05:45 UTC) by Milo for task `20ee5758`. Scope: PortWatch VI main page and Lab rules/scoring engine; NVIDIA DLSS and Reflex developer docs; Microsoft D3D12 feature/option docs and PIX blog; AMD GPUOpen FSR docs; Intel XeSS developer pages; Rust language and documentation site. All URLs below were fetched on the retrieval date.

Caveats:
- PortWatch VI is a fan-made tracker, not affiliated with Rockstar Games, Take-Two or Microsoft. Its numbers are community/owner-reported and are not a validated benchmark standard outside that site.
- The site is live and changing. Where the live copy, the older `scoring.js` model and the trial `lab-engine.js` engine disagree, that is recorded explicitly rather than resolved by guessing.
- Vendor docs describe hardware/SDK capability, including hardware this workspace does not own. Nothing here is evidence that a feature was exercised at runtime on the research machine (RTX 5060, Windows 11 x64).

---

## 1. PortWatch VI — main page and site scoring

URL: `https://portwatch-vi.xyz/` (retrieved 2026-12-30). Supporting public script: `https://portwatch-vi.xyz/assets/js/scoring.js` (retrieved 2026-12-30).

### 1.1 What the main page says

- Header: "Does GTA VI run on PC yet? Not yet." (on 2026-12-30).
- Description: "Every serious attempt to recompile, emulate or port the leaked Xbox Series build to PC, scored on one scale from groundwork to a game you can play to the end."
- Leaderboard "The race": builds tested by PortWatch Lab community, sorted by score; filters/platform labels include AMD, NVIDIA, Intel, Windows, Linux.
- Live "Methodology" text (2026-12-30): "Every build is scored by the players who run it, in PortWatch Lab. Getting in is a ladder to 30%: each step needs the one before it, up to Playable. Playing well fills the other 70%: frame rate and how close it looks to the Xbox Series X, half each. 100% means console looks at 30 fps on a mid-range PC, and past 60 fps a build can go over 100%." Rules: "A step counts once at least three testers reach it; from In the world up, they need a screenshot or log too. The tracks only count once a build is Playable: you can't judge how well a game plays before you can play it."
- Data note: `tracker.json`, refreshed every 3 hours by the scout.
- Footer: no leaked game files, keys or executables hosted or linked; sponsor/affiliate links marked.

### 1.2 Site scoring model (`scoring.js`, version of the 2026-11-24 scale)

`scoring.js` defines the site's 0–100 model, "how close is it to playing GTA VI on PC, start to finish":

Milestones (ladder):

| Key | Label | At |
|---|---|---|
| groundwork | Groundwork | 0 |
| loads | Exe runs | 10 |
| boots | First frame | 20 |
| menu | Main menu | 30 |
| world | In the world | 40 |
| playable | Playable | 50 |
| complete | Complete | 100 |

- Groundwork parts and weights: loader & system libraries 0.20, shader translation 0.28 (share of ~26,500 precompiled RDNA2 shaders translated to SPIR-V/DXIL), graphics layer 0.32 (Xbox D3D12.X → PC D3D12/Vulkan), proven on another game 0.20. `loads` contributes `10 * groundworkFraction`.
- Ladder values are 0, 0.5 (partial, e.g. menu reached but broken) or 1 (yes); each step requires the previous one. A partial step fills `prevTick + v * (tick - prevTick)` and stops the walk.
- Tracks only count once a build is Playable: `score = 50 + quality * 50`, where `quality = 0.35*story + 0.25*render + 0.20*perf + 0.20*stability`.
- Story: step values 0 (stuck in opening), 0.1 (prologue cleared), 0.25 (first missions), 0.4 (first act), 0.6 (half story), 0.85 (main story to credits), 1 (100% completion).
- Rendering: 0 black/broken, 0.25 shapes mostly unlit, 0.5 lit but major effects missing, 0.75 close to console with minor glitches, 1 matches console.
- Performance: `clamp(average FPS / 30)` on a named PC.
- Stability: unknown/constant 0, often 0.25, sometimes 0.55, rarely 0.8, stable 1.
- `complete` is reached when quality ≥ 1 (whole game finishable, console look, ≥30 FPS, no crashes).
- Owner override: a finite `manualScore` replaces the computed score (clamped 0–100).
- Scores are rounded to one decimal. Equal scores rank by GitHub stars; private builds (`repo: null`) are listed without rank; nuked efforts leave the headline unless `nuked.keepScore` is true. Headline score = leader score (private builds included); top-3 average also published.
- Historical note: `scoring.js` still carries the 0–50 ladder/4-track model, while the live main page copy on 2026-12-30 describes the newer 0–30 ladder + frame-rate/fidelity split from the Lab. Treat the live page as the presentation layer and the scripts as the persisted/scoring implementation.

---

## 2. PortWatch Lab — testing rules and trial scoring

URLs: `https://portwatch-vi.xyz/lab/` and `https://portwatch-vi.xyz/assets/js/lab-engine.js` (both retrieved 2026-12-30). The Lab page is a client app whose static text exposes the rule and form fields; the scoring/validation logic lives in `lab-engine.js` (also used by `functions/api/lab` and `scripts/lab-aggregate.mjs`).

### 2.1 Test standard (rule shown on the form and enforced as hard checks)

> Render at 2560×1440, output at 3840×2160 (1440p → 4K). Upscaler: DLSS or FSR on Quality, XeSS on Ultra Quality, or > the game's own upscaler at a 67% render scale. Ray tracing ON (as on Series X; RT-off reports are refused since > 2026-12-16). No frame generation of any kind (DLSS FG, FSR FG, AFMF, Smooth Motion, Lossless Scaling). DSR/VSR to > reach 4K on a smaller screen is allowed. No RSR or NIS driver upscaling. A screenshot or frame-time log backs the > report; from "In the world" up, evidence is required.

- The tester ticks "I followed the rule for this whole test"; `native1440` is the legacy field name of that tick.
- Screenshot evidence must be at least 3840×2160 with a 3% margin per side (`width >= 3840*0.97`, `height >= 2160*0.97`), allowing window chrome/cropping; ultrawide and 16:10 captures above that qualify.
- Frame-rate input: average, lowest, highest; optional frame-time log (PresentMon, CapFrameX mentioned on the form); overlay readings after a few minutes of normal play in the world, not menu or frame-gen rates.
- Upscaler choices: `dlss` (Quality), `fsr` (Quality), `xess` (Ultra Quality), `game` (TSR or similar at 67% render scale). Legacy `none` (1440p native) reports are refused with a "rule changed 29 November" message.

### 2.2 Hard/soft validation in `lab-engine.js`

Hard rejects (report refused):
- Rule tick false; legacy upscaler `none`; unknown upscaler; `frameGen != none`; ray tracing not `on`; invalid reached step; minutes outside 1–1,440; crashes outside 0–200.
- In the world or beyond: missing average FPS; average ≤ 0 or > 300; lowest > average + 0.5; highest < average − 0.5; VRAM used > card VRAM + 0.5 GB; RAM used > system RAM + 1 GB.
- Report timestamp older than build creation; older than 14 days (`LAB_REPORT_DAYS`); more than 5 minutes in the future.
- Frame-time log `generated > 0.01` (more than 1% generated frames) is refused as hidden frame generation.

Soft warnings (shown, kept, may reduce trust): highest > 8× average ("loading screen?"); under 5 minutes in the world ("counts for less"); unknown GPU model; typed average differs from log average by > 15% ("We use the log"); log coverage < 1.5% ("unusually smooth"); log process name does not match the build's executable.

### 2.3 Lab trial score (owner decisions dated 2026-11-29 to 2026-12-29)

Header comment: "TRIAL ONLY (owner's call, 2026-11-29): nothing here changes the site's progress bar or leaderboard. Lab scores are written to `data/community.json` and shown on the Lab pages, next to the site's own score, until the owner decides to switch." (The live main page on 2026-12-30 already talks about Lab scoring — keep both facts.)

Ladder compressed into 0–30 (`LADDER_SHARE = 30`, site's 0–50 ladder × 0.6): `loads` 6, `boots` 12, `menu` 18, `world` 24, `playable` 30. If not playable, `score = round(scoreEffort(ladderOnly) * 0.6, 1)`.

Once Playable (two tracks, 50/50, replacing the old 20% memory track on 2026-12-29):
- `perf = clamp(avg_fps / 30, 0, 1)`, weight 0.5.
- `render` = weighted mean of feature ratings, clamped 0–1, weight 0.5; `renderCounted = render * clamp(fps / 20, 0, 1)` (fidelity counts fully from 20 FPS, proportionally less below).
- `quality = 0.5 * perf + 0.5 * renderCounted`.
- `bonus = 0.5 * render * max(0, fps - 60) / 30`; bonus can push above 100% but never makes a build "Complete".
- `score = round(30 + 70 * (quality + bonus), 1)`. "Complete" requires `quality >= 1` and `playable`; bonus alone does not do it.
- Fidelity steps: 0 black/broken, 0.25 shapes drawn mostly unlit, 0.5 lit but major effects missing, 0.75 close to Series X with minor glitches, 1 matches Series X. Feature checklist weights: lighting 4.5, ray-traced lighting 4.5, textures 5, shadows 4, reflections 3.5, characters/faces 3, vehicles 2.5, HUD/map/phone 2, trees/grass 1, water 1, sky/weather 1.

### 2.4 Aggregation, evidence weighting and anti-brigading (from `lab-engine.js`)

- One vote per tester per build; reports identical to the last digit across accounts count as one.
- Report weight factors: tenure in Fluxer server (floor 0.15 rising to full weight over 2 days); evidence weight `[1, 2.5, 4, 6]` for none / screenshot with overlay / frame-time log / staff-checked; tester reliability learned iteratively (prior 3, range 0.05–1.5, z-cap 16); recency half-life 2 days; reports expire after 14 days.
- Build FPS is the median of tester average FPS on their own PCs (changed 2026-12-29 from an adjusted average on a reference PC). A `refFps` adjustment model (reference RTX 4070 / Ryzen 7 7700X; Huber mean k=1.5, learned GPU exponent prior 0.85, CPU exponent prior 0.35, 6 rounds) is still computed and published for brand/system labels.
- Fidelity is a plain weighted mean (trimmed mean removed 2026-12-29).
- Truth discovery: testers whose FPS residuals stay far from others lose weight, re-run for 6 rounds; FPS only (fidelity and memory removed from reliability weighting on 2026-12-29). It detects hidden frame generation or a lower upscaler preset (1.5–3× faster than peer cards).
- Ladder step counts need multiple independent testers; evidence required from `world`; minimums: perfNeff 6, perfCards 3, renderNeff 5, stepTesters 3, stepWeight 2.5.
- Burst flag: build flagged when accounts <24h old supply ≥25% of reports, ≥2× the global new-account share, and ≥10 reports; flagged mode does not count on the site's bar (`modeCounts`).
- Bounds: minutes 1–1,440; FPS avg 1–300; RAM/VRAM lower sanity thresholds 2 GB / 1 GB treated as not measured.

---

## 3. NVIDIA — DLSS and Reflex

### 3.1 NVIDIA DLSS

URL: `https://developer.nvidia.com/rtx/dlss` (retrieved 2026-12-30).

- Suite of neural rendering technologies powered by RTX Tensor Cores. "DLSS 4 introduced Multi Frame Generation (MFG) and a transformer model for high quality super resolution. DLSS 4.5 introduces Dynamic MFG and a second generation transformer model."
- DLSS Multi Frame Generation: generates "up to five frames per rendered frame" on GeForce RTX 50 Series and RTX PRO Blackwell Generation GPUs with fifth-generation Tensor Cores (i.e. 6× total with the rendered frame).
- DLSS Dynamic Multi Frame Generation: dynamically adjusts the frame-generation multiplier for smoothness across games/scenes.
- DLSS Frame Generation: AI-generated frames "while maintaining great responsiveness with NVIDIA Reflex".
- DLSS Ray Reconstruction: AI denoiser replacing hand-tuned denoisers, generating higher-quality pixels between sampled rays (transformer architecture).
- DLSS Super Resolution: lower-resolution input → higher-resolution output using motion data and prior-frame feedback; second-generation Transformer model improves stability, anti-aliasing and clarity.
- DLAA: same Super Resolution technology at native resolution for AI anti-aliasing; transformer models.
- Integration: Streamline (open-source cross-IHV single integration), DLSS Streamline plugins; UE5 plugin exposes MFG, Dynamic MFG, Ray Reconstruction, Super Resolution, DLAA, Reflex Low Latency and NVIDIA Image Scaling. Plugin page note: last updated October 2026, plugin contains SL 2.14.16 / NGX 310.9.16.

### 3.2 NVIDIA Reflex

URL: `https://developer.nvidia.com/reflex` (retrieved 2026-12-30; consumer page also checked at `https://www.nvidia.com/en-us/geforce/technologies/reflex/`).

- Reflex optimizes the rendering pipeline for click-to-photon latency. Two technologies:
- Reflex Low Latency: synchronizes CPU and GPU pipelines for just-in-time rendering, eliminating the GPU render queue and reducing CPU back pressure.
- Reflex Frame Warp: samples the latest mouse position and warps the rendered frame just before scan-out to the most up-to-date camera position.
- Measurement markers compute/visualize PC latency; metrics break down pipeline stages: input, simulation, render submission, graphics driver, render queue, GPU render.
- Integration: Reflex SDK through Streamline (preferred, open-source cross-IHV), or standalone Reflex SDK (Windows 10, NVAPI, C++). Frame Warp listed as available via notification list ("available for general integration" sign-up).

---

## 4. Microsoft — D3D12 feature documentation and PIX

### 4.1 Direct3D 12 core and feature probing

URLs (retrieved 2026-12-30):
- `https://learn.microsoft.com/en-us/windows/win32/direct3d12/direct3d-12-graphics` (page updated 2025-03-11)
- `https://learn.microsoft.com/en-us/windows/win32/direct3d12/hardware-feature-levels` (updated 2025-04-15)
- `https://learn.microsoft.com/en-us/windows/win32/api/d3d12/ne-d3d12-d3d12_feature` (updated 2026-08-21)

Facts:
- Direct3D 12 headers and libraries ship in the Windows 10 SDK; no separate download/installation is required for core D3D12.
- Feature levels: all D3D12 drivers are feature level 11_0 or better; levels cover 11_0 through 12_1 (plus newer Ultimate feature level marketing outside this table).
- `D3D12CreateDevice` chooses the feature level; if device creation succeeds, the GPU meets/exceeds that level. A feature level includes all lower levels and implies functionality, not performance.
- Optional features within a feature level must be queried with `ID3D12Device::CheckFeatureSupport`, passing a `D3D12_FEATURE` constant and its matching data struct. Examples in the enum:
- `D3D12_FEATURE_D3D12_OPTIONS` (0): basic options; `OPTIONS1` (8): HLSL 6.0 wave ops; `OPTIONS2` (18): depth bounds, programmable sample positions; `OPTIONS3` (21): timestamps, view instancing, barycentrics; `OPTIONS4` (23): 64KB-aligned MSAA, cross-API sharing, native 16-bit shaders.
- `D3D12_FEATURE_FEATURE_LEVELS` (2), `D3D12_FEATURE_FORMAT_SUPPORT` (3), `D3D12_FEATURE_SHADER_MODEL` (7), `D3D12_FEATURE_FORMAT_INFO` (5).
- `D3D12_FEATURE_D3D12_OPTIONS5` (27): render passes, ray tracing, SRV tier 3 tiled resources; requires Windows 10 1809 (build 17763).
- `D3D12_FEATURE_D3D12_OPTIONS6` (30): VRS and background processing; Windows 10 1903 (18362).
- `D3D12_FEATURE_D3D12_OPTIONS7` (32): mesh/amplification shaders, sampler feedback; Windows 10 2004 (19041).
- `D3D12_FEATURE_DISPLAYABLE` and `OPTIONS8`–`OPTIONS11`: Windows 11 (build 22000.194) additions; `OPTIONS9` covers mesh shaders + SV_RenderTargetArrayIndex ≥ 8 + WaveMMA, `OPTIONS10` SUM combiner and SV_ShadingRate from mesh shaders, `OPTIONS11` 64-bit integer atomics in descriptor heaps.
- `OPTIONS12`–`OPTIONS21`, `D3D12_FEATURE_ARCHITECTURE1` (16, supersedes `ARCHITECTURE`), `D3D12_FEATURE_SHADER_CACHE` (19), `D3D12_FEATURE_HARDWARE_COPY`, etc. are also present in the enum; later option levels are OS-gated.
- DXGI format support tables are separate per feature level (12.1, 12.0, 11.1, 11.0).
- Practical implication: device creation success proves a feature level only; each optional capability needs its own `CheckFeatureSupport` query, and OS build gating must be recorded alongside the result.

### 4.2 PIX on Windows

URL: `https://devblogs.microsoft.com/pix/` (retrieved 2026-12-30).

- Description: "Performance tuning and debugging for DirectX 12 games on Windows." Sections include GPU Captures, Shader Explorer, Timing Captures, Misc.
- Latest posts seen on 2026-12-30:
- PIX 2612.15 (Dec 16, 2026): support for analyzing DirectX Dump Files from Intel GPUs, export of Acceleration Structures (BVH) to AMD Radeon Raytracing Analyzer (RRA), LinAlg matrix variable inspection in Shader Debugger; includes PIX 2612.02 fixes.
- PIX 2612.02 (Dec 2, 2026): day-one support for DirectX Agility SDK 1.621 including LinAlg (Shader Model 6.10 to retail); LinAlg matrix debugging, rest of 2611.19 plus fixes.
- PIX 2611.19 (Nov 19, 2026): bug fixes and improvements.
- PIX 2610.28 (Oct 28, 2026): "biggest release of 2026"; supports DirectX Agility SDK 620 (retail) and 721 (preview), plus accumulated preview features and a large bug-fix list.
- PIX 2606.18-preview (Jun 18, 2026): DirectX Dump Files (`.dxdmp`) analysis in PIX UI and programmatically through the PIX API.
- PIX tracks Agility SDK releases closely; when capturing traces for validation, record the PIX version and the Agility SDK/runtime version used by the game or testbed.

---

## 5. AMD GPUOpen — FSR upscaling and frame generation

URLs (retrieved 2026-12-30):
- `https://gpuopen.com/`
- `https://gpuopen.com/amd-fsr-upscaling/` (FSR Upscaling 4.1.2, October 2026)
- `https://gpuopen.com/amd-fsr-framegeneration/` (FSR Frame Generation 4.0.2, October 2026)

Facts:
- GPUOpen portal lists AMD FSR SDK (v2.4) carrying FSR Upscaling, Frame Generation, Ray Regeneration and Radiance Caching (AMD FSR "Redstone" neural rendering); older FidelityFX SDK v1.1.4 keeps shader-based features; Radeon Developer Tool Suite and SDKs (including AMD Radeon Anti-Lag 2 SDK).
- FSR Upscaling (formerly FidelityFX Super Resolution 4): ML neural upscaler "reconstructing visuals from lower-resolution frames"; runs on Radeon RX 9000/7000/6000 discrete GPUs and select Ryzen processors with Radeon graphics (Strix Halo/Gorgon Halo, Strix Point/Gorgon Point, Ryzen AI / Z2 Extreme / Z2 A).
- Backward compatibility: analytical FSR 3.1.6 fallback on other hardware; FSR 2.3.4 and 3.1.6 included; requires Shader Model 6.2 for DX12 analytical fallback.
- API: FidelityFX API, signed prebuilt DLLs required (`amd_fidelityfx_loader_*.dll`, `amd_fidelityfx_upscaler_*.dll`); DX12 and Vulkan 1.2; Unreal Engine 5.3–5.8; Unity 2022 LTS.
- Quality modes: Native AA 1.0× per dim; Quality 1.5× (67% render res); Balanced 1.7× (59%); Performance 2.0× (50%); Ultra Performance optional 3.0× (33%).
- Shading language CS_6_6 for DX12; automatic driver updates can replace the in-game FSR version via Adrenalin.
- Reported ML upscale times: RX 9070 XT 4K ~1.3 ms, 1080p ~0.35 ms; memory working set 4K ~318 MB.
- FSR Frame Generation 4.0.2: ML frame interpolation using optical flow and motion vectors, generating intermediate frames between two consecutive source images.
- ML FSR FG requires Radeon RX 9000 Series (RDNA 4); analytical fallback (formerly FSR 3) works on SM 6.2+ GPUs.
- Supports DirectX 12 with Agility SDK 1.4.9+ (HLSL CS_6_6), Vulkan 1.2, Windows 11 for ML FG, Windows 10/11 for analytical; UE 5.3–5.8.
- Works with any upscaler that provides render-resolution motion vectors and depth; works alongside FSR Upscaling and Radeon Anti-Lag 2.
- Minimum input recommendation: 60 FPS pre-interpolation for best results; sub-30 FPS "should be absolutely avoided"; can roughly double displayed frame rate.
- Integration order: Configure (`ffxConfigure`), Prepare (`ffxDispatch` prepare params), Generate (`ffxDispatch` generate); camera position/up/right/forward vectors required, bad data can break output and driver upgrades.
- Driver-Assisted Frame Pacing 4.0.0+: RX 9000 + Adrenalin 26.10.1+, exclusive/borderless fullscreen, VSync off within VRR window, DX12 or Vulkan; requires HW GPU scheduling for best results on Win11.
- Compatibility warning: third-party software intercepting DXGI calls may cause frame-pacing issues; AMD OCAT is validated with FSR FG; PresentMon integration for FG (DX12).
- Anti-Lag 2 (GPUOpen `/anti-lag-2/`): frame alignment between CPU and GPU jobs to reduce system latency.

---

## 6. Intel — XeSS and game developer resources

URLs (retrieved 2026-12-30):
- `https://www.intel.com/content/www/us/en/developer/topic-technology/gamedev/overview.html`
- `https://www.intel.com/content/www/us/en/developer/topic-technology/gamedev/xess.html` (XeSS 3 developer page)
- `https://github.com/intel/xess` (XeSS 3 SDK)
- `https://www.intel.com/content/www/us/en/developer/articles/technical/xess-fg-developer-guide.html`

Facts:
- Intel XeSS 3 technologies: XeSS Super Resolution (XeSS-SR), XeSS Frame Generation (XeSS-FG) "now including Multi Frame Generation on Intel hardware", and Xe Low Latency (XeLL).
- SDK README: XeSS-SR runs on all GPUs with SM 6.4 (DP4a) support; XeSS-FG is available on discrete and integrated Intel Arc GPUs and on non-Intel GPUs with SM 6.4 support; XeLL is available on Intel Arc and non-Intel GPUs when combined with XeSS-FG. XeSS-FG requires XeLL integration; XeSS-SR and XeLL can be enabled independently.
- API is D3D12-based; XeSS-FG uses a proxy swapchain interface abstracting two presents per rendered frame and takes the D3D12 device used for main rendering. Recommended input targets: 40 FPS minimum, 60 FPS recommended (for XeSS-SR or native input) for latency/fluidity.
- Intel gamedev portal also links Arc gaming API optimization guide, real-time ray tracing guide, Xe-HPG architecture intro, XeSS Unreal Engine plugin, VTune Profiler.

---

## 7. Rust language and documentation

URLs (retrieved 2026-12-30):
- `https://www.rust-lang.org/`
- `https://doc.rust-lang.org/`

Facts:
- Landing page: "A language empowering everyone to build reliable and efficient software." Shows current version **1.101.0** (link to latest release blog).
- Performance: no runtime and no garbage collector; suitable for performance-critical services, embedded devices, integration with other languages.
- Reliability: type system and ownership model guarantee memory safety and thread safety, eliminating many bug classes at compile time.
- Productivity: built-in package manager/build tool (Cargo), compiler diagnostics, auto-completion/type inspection, auto-formatter; strong CLI, WebAssembly, networking and embedded ecosystems.
- Docs bookshelf (`doc.rust-lang.org`): The Rust Programming Language ("the book"), Rust By Example, Rustlings, Playground, standard library API docs, `cargo doc --open` for local docs, release notes, Edition Guide, `rustc` book, Cargo book, Rustdoc book, Clippy book, error codes, Reference, Style Guide, Rustonomicon, Unstable Book, rustc-dev-guide, Embedded Rust Book. Most are available offline via `rustup doc`.

---

## 8. Implications for this workspace

### 8.1 Visual validation framework

- Adopt PortWatch's test standard as one named capture profile, not an implicit default: render 2560×1440 → output 3840×2160, upscaler DLSS/FSR Quality (or XeSS Ultra Quality / game 67%), ray tracing ON, frame generation OFF, no RSR/NIS. Store all of these as explicit metadata on every capture record; refuse/mark mixed-config captures.
- Validate screenshot dimensions automatically against ≥3840×2160 minus 3% per side; keep the original file, not a chat-resized copy; require overlay (or attach PresentMon/CapFrameX log) for provenance.
- Use a fixed feature rubric instead of a single 0–100 "looks good" score: PortWatch's 0 / 0.25 / 0.5 / 0.75 / 1 steps and weighted checklist (textures 5, lighting 4.5, ray-traced lighting 4.5, shadows 4, reflections 3.5, characters 3, vehicles 2.5, HUD 2, vegetation/water/sky 1 each) is a ready-made, auditable structure for visual regression diffing and human ratings.
- Fidelity must not be scored independently of frame rate at very low FPS: mirror the "counts in full from 20 FPS, proportionally less below" gate if the framework compares visual quality across captures, so a broken slideshow cannot outscore a smooth build.
- Capture runs must log D3D12 adapter, feature level, OS build, driver, upscaler and RT/frame-gen state alongside the image; an image without those fields is not comparable evidence.

### 8.2 Benchmark protocol

- For a PortWatch-comparable run: fixed 1440p→4K upscale profile, RT on, no FG; report average/low/high FPS from an overlay or log after a few minutes in the world (not menus/loading); record minutes played, crashes, GPU/CPU/RAM, VRAM/RAM usage, driver, build version and executable name.
- Prefer raw frame-time logs over typed averages. PortWatch weights a frame-time log 4× a typed number and rejects logs showing >1% generated frames; it also checks typed-vs-log average (±15%), log coverage (<1.5% suspiciously smooth) and process-name match. CompatLab should record the same fields and keep the raw log as the artifact.
- Capture bounds and sanity checks worth copying: average 1–300 FPS; low ≤ avg+0.5; high ≥ avg−0.5; minutes 1–1,440; crashes 0–200; VRAM ≤ card VRAM + 0.5 GB; RAM ≤ system RAM + 1 GB; reject reports predating the build or older than a fixed age (14 days in Lab), and reject negative play time.
- PortWatch's headline metric is not raw FPS: Lab uses median FPS across testers' own PCs plus a capped performance track (FPS/30, bonus only past 60 and scaled by fidelity), and the site model uses FPS/30 at 20% weight. Any CompatLab benchmark should name its own aggregation (median vs mean, reference-PC adjustment, weighting, minimum sample count) explicitly and keep raw per-run rows so re-scoring is possible.
- Do not compare runs across different upscale/RT/FG settings; Lab refuses old-rule reports (1440p native, RT off, any FG) rather than mixing modes. Keep separate buckets per mode if such experiments are run.

### 8.3 Frame-generation capability reporting

Report three independent layers per feature; never collapse them into "supported":

| Layer | Question | Evidence examples |
|---|---|---|
| Hardware capability | Does the GPU/arch support the generator? | Vendor docs: DLSS MFG up to 5 generated frames on RTX 50/RTX PRO Blackwell 5th-gen Tensor Cores; RTX 40 supports MFG? (not established by this page — use vendor matrix/SDK docs); AMD ML FSR FG needs RX 9000 (RDNA 4), analytical fallback SM 6.2+; Intel XeSS-FG on Arc and non-Intel SM 6.4, XeLL required; XeSS MFG "on Intel hardware". |
| SDK integration | Is the generator integrated in the app/game and configured correctly? | Streamline plugins (DLSS FG/MFG/SR/RR/DLAA/Reflex), UE plugin version; AMD signed FSR DLLs and `ffxConfigure`/`ffxDispatch` order + camera data; Agility SDK 1.4.9+ for FSR FG; XeSS FG proxy swapchain + XeLL; app exposes setting and multiplier. |
| Runtime verification | Did frames actually get generated in this session, at what effective multiplier and with what quality? | PresentMon/CapFrameX frame-time log showing generated-frame ratio; overlay `eff_mult > 1`/actual generated count; FG status active (not paused/blocked by no inputs or menus); capture comparison; RUNTIME-SMOKE logs `req_mult=2/4`, `eff_mult=1`, `paused_no_inputs`, `presented_per_real=1.00` — that is integration loaded but NOT runtime generation. |

- Minimum evidence for a claim "FG works at 2× on this build": hardware capability line, SDK/DLL loaded + setting enabled, and a runtime sample with generated ratio > 0 and measured effective multiplier; a loaded DLL, menu item or requested multiplier is not proof.
- Follow PortWatch's anti-cheat rule for benchmarks: no frame generation in comparable frame-rate tests; if a frame-generation benchmark is desired, store requested multiplier, effective multiplier, generated-frame ratio, base FPS, displayed FPS, latency (if Reflex/XeLL/Anti-Lag active) and image-quality notes separately.
- CompatLab's own framegen policy rule should continue to refuse counting generated frames as native frames and not expose 4× as a native result; PortWatch Lab has no 4×/6× scoring path and rejects FG in reports.

### 8.4 D3D12 feature probing and environment checks

- Probe by capability, not by GPU marketing name: call `D3D12CreateDevice` for feature levels 12_1/12_0/11_1/11_0 (record highest that succeeds), then call `ID3D12Device::CheckFeatureSupport` for each needed feature/option level (formats, shader model, `D3D12_OPTIONS` through the options levels the OS exposes, `ARCHITECTURE1`, `DISPLAYABLE`, etc.). Record OS build too because options 5/6/7/8–11 are gated on Windows 10 1809/1903/2004 and Windows 11 22000.
- Feature level implies functionality, not performance: record it as a gating capability, never as an FPS predictor.
- D3D12 presence/feature level is necessary but not sufficient for upscalers/frame generation: FSR Upscaling needs CS_6_6 (SM 6.6) and FSR FG needs Agility SDK 1.4.9+; Intel XeSS SR/FG need SM 6.4; analytical FSR fallback needs SM 6.2. Probe shader model + Agility SDK/runtime version + DXGI adapter/VRAM, and keep vendor SDK runtime checks (DLL load/feature enable) separate from D3D12 feature probes.
- Logging D3D12 runtime version, OS build, driver version, feature level and option-level booleans makes capability reports reproducible across machines and catches false assumptions from the RTX-only research host.

### 8.5 Tooling and documentation practice

- Rust tooling references for any Rust components: pin toolchain/MSRV (current stable seen: 1.101.0), rely on Cargo/Clippy/rustfmt docs; the bookshelf is available offline via `rustup doc`, which is useful for lab machines without internet.
- PIX version and Agility SDK feature (1.620/1.621, SM 6.10 LinAlg, DirectX Dump Files) should be recorded on captures that use those features; PIX 2612.x adds Intel Dump File analysis and BVH export, useful if AMD/Intel hardware validation expands beyond this host.
- GPUOpen's "signed DLLs required", FSR quality-mode scale factors (Quality 67% render resolution), FSR FG 60 FPS input recommendation and XeSS-FG 40/60 FPS guidance belong in user-facing docs so quality/performance claims state their preconditions instead of presenting vendor-up-to-2× marketing numbers as unconditional.
- PortWatch evidence weighting (screenshot with overlay 2.5×, frame-time log 4×, staff-checked 6×) and its truth-discovery/median aggregation are good defaults for any community-submitted CompatLab benchmark data; keep hard rejection of impossible values and report age limits.

---

## 9. Source index (all retrieved 2026-12-30 UTC)

- PortWatch VI main: `https://portwatch-vi.xyz/`
- PortWatch VI Lab: `https://portwatch-vi.xyz/lab/`
- PortWatch scoring script: `https://portwatch-vi.xyz/assets/js/scoring.js`
- PortWatch Lab scoring engine: `https://portwatch-vi.xyz/assets/js/lab-engine.js`
- NVIDIA DLSS: `https://developer.nvidia.com/rtx/dlss`
- NVIDIA Reflex (developer): `https://developer.nvidia.com/reflex`
- NVIDIA Reflex (consumer): `https://www.nvidia.com/en-us/geforce/technologies/reflex/`
- Microsoft D3D12 guide: `https://learn.microsoft.com/en-us/windows/win32/direct3d12/direct3d-12-graphics`
- Microsoft hardware feature levels: `https://learn.microsoft.com/en-us/windows/win32/direct3d12/hardware-feature-levels`
- Microsoft `D3D12_FEATURE`: `https://learn.microsoft.com/en-us/windows/win32/api/d3d12/ne-d3d12-d3d12_feature`
- PIX on Windows blog: `https://devblogs.microsoft.com/pix/`
- AMD GPUOpen: `https://gpuopen.com/`
- AMD FSR Upscaling: `https://gpuopen.com/amd-fsr-upscaling/`
- AMD FSR Frame Generation: `https://gpuopen.com/amd-fsr-framegeneration/`
- Intel gamedev overview: `https://www.intel.com/content/www/us/en/developer/topic-technology/gamedev/overview.html`
- Intel XeSS 3: `https://www.intel.com/content/www/us/en/developer/topic-technology/gamedev/xess.html`
- Intel XeSS SDK: `https://github.com/intel/xess`
- Intel XeSS-FG guide: `https://www.intel.com/content/www/us/en/developer/articles/technical/xess-fg-developer-guide.html`
- Rust: `https://www.rust-lang.org/`
- Rust docs: `https://doc.rust-lang.org/`
