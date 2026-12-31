# Runtime Smoke Test — Suspect Classic v3.1.0 (local build) against `C:\Games\GTA6`

Date: 2026-12-30 (local time 00:17–00:18). Machine: Core Ultra 5 225F, 16 GB RAM, NVIDIA GeForce RTX 5060 8 GB (driver 621.47), 1920x1080@240 Hz, Windows 11 10.0.26300.

This is the first run of the port against the user's game files. `C:\Games\GTA6` was used read-only. Nothing under `references/Suspect` was modified.

## Command

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File <repo>\port\Launch-Port.ps1 --play *> <repo>\logs\port-play-smoke.log
```

`Launch-Port.ps1` detected NVIDIA (auto vendor), kept `engine = classic`, and invoked the installed launcher with `--play --set SUSPECT_ANTILAG=1` so the vendor env override reaches Classic (the launcher strips inherited `SUSPECT_*` variables; `--set` is merged into the engine env, verified in the launch manifest below).

Active config at launch: `meta.profile = low_spec_8gb`, `meta.console = series-s`, `graphics.upscaler = dlss`, `graphics.upscaler_scale = quality`, `graphics.fg_multiplier = 2x`, `graphics.fg_backend = auto` (resolved to `streamline`), `graphics.latency_mode = reflex`, `graphics.low_memory = on`, `graphics.vram_limit = 85`, `graphics.stream_memory_budget_mb = 3600`, `graphics.dlss_nr` off, `graphics.ray_reconstruction` off, `graphics.ray_tracing` off (preset defaults).

## Result — PASS (booted to game window, ran ~40 s, closed by operator)

1. **Launcher prepared and started the engine.** `logs\port-play-smoke.log` shows `boost {"what":"nothing",...}` then `preparing  0/0 starting`. The launcher's session wait did not return a JSON summary because the run was force-closed by the operator (see "Close" below); `sessions.json` therefore has no new entry (count stayed 27).
2. **Game files loaded.** `first-build.json` (copied to `logs\port-smoke-first-build.json`):
   ```json
   {"phase":"window_ready","done":1,"total":1,"message":"Game window ready","pid":10260}
   ```
   The `suspect-classic` process reached `window_ready` and the title ran.
3. **Correct GPU and API path.** Runtime log (`logs\port-smoke-classic-runtime.log`, 86,356 bytes):
   - `D3D12 runtime: asking Windows for SDK version 616`
   - `host device: selected high-performance adapter adapter=NVIDIA GeForce RTX 5060 vendor=0x10de vram_mb=7895`
   - `card memory: video memory limit (0: none); caps the budget to a share of dedicated VRAM percent=85`
   - `streamed memory: 12 GiB stream-pool unlock armed (SUSPECT_STREAM_POOL_12G=1)`
4. **Upscaling active.** `Upscaler: dlss -> dlss`; `samplers: upscaler texture mip LOD bias updated live mode="auto" curve="nvidia" scale=0.6666666865348816 bias=-1.5`; `samplers: auto mip LOD bias follows the NVIDIA DLSS guide curve (default)`.
5. **Frame generation loaded, Streamline 2.14.16 / NGX 310.9.16.** `Streamline: DLSS Frame Generation loaded streamline=2.14.16 ngx=310.9.16`; `Streamline: Reflex loaded streamline=2.14.16 ngx=0.0.0`; `Streamline: DLSS Frame Generation is supported on this GPU`; `Streamline: Reflex is supported on this GPU`; `Streamline: native device registered (factory-only proxy; native direct queue)`. `frame generation: Streamline backend asked for (SUSPECT_FG_BACKEND=streamline)`.
6. **Vendor env override reached the engine.** `logs\port-smoke-classic-launch.json` settings map contains `"SUSPECT_ANTILAG":"1"` alongside the preset keys. The runtime `frames.txt` header lists `SUSPECT_ANTILAG=1`.
7. **Steady-state frame meter (at the title screen, window unfocused).**
   - `times between presents over 153 frames: shortest 32.4 ms, median 33.3, 95th percentile 33.8, 99th 33.9, longest 34.1`
   - `30.0 fps, 33.3 ms/frame ... 11 draws/frame`
   - `card memory, the system's count: the card's own in use 1629 MB of a budget of 7127 MB, the PC's shared with the card in use 535 MB ...`
   - `frame rates: presented_fps=30.0 card_busy_pct=18 card_busy_ms=6.0`
   - `fg_state backend=streamline req_mult=2 eff_mult=1 presented_per_real=1.00 status=paused_no_inputs vram_est_mib=15 tag_drops=0`
8. **Why 30 fps is not a performance result.** The log shows `frame interval: unfocused FPS cap armed (SUSPECT_UNFOCUSED_FPS) fps=30 interval=33.333ms`, and the run had no keyboard/mouse input (operator did not focus the window), so the cap held presentation at 30 fps (33.3 ms). GPU busy was 6.0 ms per frame and card use 1629 MB of 7127 MB — the cap, not the GPU, set the cadence. Similarly, frame generation reported `paused_no_inputs`: Streamline FG needs real input/camera motion and did not generate frames at the idle title screen (`eff_mult=1`, `presented_per_real=1.00`).
9. **No crash, no GPU device loss, no errors in the log tail.** The run ran to the operator's close; median frame interval stayed flat at 33.3 ms.

## Close

`CloseMainWindow()` was sent to PID 10260 and returned `True`; the process did not exit within 15 s and was ended with `Stop-Process -Force` (typical of a D3D12 title without a console close handler). Zero `game_scarlett_master` / `suspect-classic` / `suspect-native` processes remained afterwards. Because the process was force-ended, the launcher recorded no session summary and `Launch-Port.ps1 --play` returned exit code 1 after losing the child.

## Evidence files (under `<repo>\logs\`)

| File | Content |
|---|---|
| `port-play-smoke.log` | Launcher stdout/stderr from the `--play` invocation |
| `port-smoke-classic-runtime.log` | Copy of `%LOCALAPPDATA%\Suspect\logs\20261230-001747-404-1906a400-runtime.log` |
| `port-smoke-classic-frames.txt` | Copy of the matching `.frames.txt` (settings header + meter rows) |
| `port-smoke-classic-launch.json` | Copy of `.launch.json` (engine, version, settings map incl. `SUSPECT_ANTILAG=1`) |
| `port-smoke-first-build.json` | Copy of `first-build.json` (`window_ready`) |

## Follow-up runs — window focused, `high_end_pc` with `-FgMultiplier 4x` (00:21–00:27)

A second run (`logs\port-focus-smoke2.log`) forced the game window to the foreground (`SetForegroundWindow` + attach-thread-input; `foreground match=True`) and moved the mouse for 40 s. A third run (`logs\port-focus-smoke3.log`, archived `logs\port-smoke-focused-runtime.log` / `-frames.txt`) stayed focused, sent mouse motion and periodic Enter/Space for 170 s.

- **Focused presentation reached the configured 120 fps cap**: `frame rates: presented_fps=120.0 card_busy_pct=7 card_busy_ms=0.6` and `120.0 fps, 8.3 ms/frame ... 11 draws/frame`, window title `Suspect Classic 3.1.0 | 120.0 Real FPS`. Under the unfocused cap (first run) the same title sat at 30.0 fps / 33.3 ms. So the earlier 30 fps was the `SUSPECT_UNFOCUSED_FPS=30` cap, not the title.
- **The title screen never left the loading/first-run pipeline build during these runs.** The log shows `pipelines: those of the title's creations in earlier runs are queued listed=93631 queued=93631` and, throughout, `11 draws/frame; dropped per frame: 0 without a host pipeline (42,6xx being made)`. Draws stayed at 11, so the run was on the startup/title screen compiling pipelines (first run of this build on this machine), not in gameplay.
- **Frame generation therefore still reported `paused_no_inputs`** (`backend=streamline req_mult=4 eff_mult=1 presented_per_real=1.00 status=paused_no_inputs`): in `slfg.rs` (L1737–1750) that status is shown when no frames carry Streamline tags (`untagged_streak > 0`), i.e. the title never hands FG tagged inputs at this screen. `req_mult=4` confirms the 4x request reached the engine; FG actually generating frames (status `ok`, `eff_mult=4`) was **not observed** in these runs.
- Runs were ended by the operator (`CloseMainWindow` + `Stop-Process -Force` after 15 s timeout), same as the first run; no launcher session record was written.

Observed first-run startup note: this local build queued ~93,600 pipelines on first start and was still compiling after ~3 minutes on the title screen (RTX 5060). Expect a long first launch; later launches should reuse the compiled cache.

## Run 4 — long focused run, `high_end_pc` + `-FgMultiplier 4x`, gameplay reached, ended in GPU failure (00:31–00:35)

`logs\port-focus-long.log`, archived `logs\port-smoke-long-runtime.log` (449,036 bytes) and `logs\port-smoke-long-frames.txt`. The same preset as the follow-up runs (`high_end_pc`, `-FgMultiplier 4x`; frames header shows `SUSPECT_FRAME_GENERATION=4x SUSPECT_FRAME_GENERATOR=dlss SUSPECT_UPSCALER=dlss-rr SUSPECT_RR_RAW=1 SUSPECT_RT_ULTRA=crisp SUSPECT_REFLEX=boost SUSPECT_ANTILAG=1`), window forced to the foreground, mouse motion every ~110 ms and Enter/Space every 5 s, 10-minute cap.

Timeline from `port-focus-long.log` (t = seconds after launch) and the runtime log:

- **t=0–166 s — title screen, pipeline cache drained.** `pending_pipes` fell 42,520 → 0 while `draws/frame` stayed 11 and `presented_fps=120.0` (120 fps cap, GPU 0.7–1.3 ms). The ~93,600 first-run pipeline queue was not rebuilt from scratch this time; the queue was ~42.5k and finished in ~166 s.
- **t≈196–211 s — the title left the loading screen and entered the game.** `draws/frame` jumped 11 → 1,075 → 7,738; `pending_pipes` 567 → 49; in-play pipeline compiles blocked frames (`pipeline: a draw or dispatch waited for its pipeline in play ms=298…1537`), `dropped per frame: 1050 without a host pipeline`. Presentation collapsed to `0.9–5.1 fps` (0.1–5.1 fps rows; one frame 16,993.7 ms with 40.2 ms on the GPU), window title `Suspect Classic 3.1.0 | 2.9 Real FPS` then `1.9 Real FPS`, then blank title.
- **VRAM over budget by the preset.** `card memory ... 8,674 MB of a budget of 6,406 MB`, then `8,544–8,594 of 6,386–6,393 MB (stability first)`; `vram trim: tier over-budget; use 133% (8544 / 6406 MB)`; `streamline ... Allocated 8405.03MB which is more than allowed by the VRAM budget 6406.61MB` (repeated); `slDLSSGGetState returned eWarnOutOfVRAM (39); keeping DLSS-G active with reported state status=0x0 presented=4`. Far streamed textures were thinned to pressure level 3 of 4 (`card_over_target=true card_over_budget=true`).
- **Frame generation did generate: 7 `fg_state` samples with `status=ok` at 4x** (05:35:17–05:35:57 UTC): `fg_state backend=streamline req_mult=4 eff_mult=4 presented_per_real=4.00 status=ok vram_est_mib=39 tag_drops=0 watchdog_rearms=0` (first sample `presented_per_real=1.60`, then 4.00). All other 208 `fg_state` samples in this log were `status=paused_no_inputs eff_mult=1` (title/paused/transition). This is the first run where FG reported `status=ok` and `eff_mult=4`.
- **The run ended in a host GPU failure at 00:35:58 (t≈225 s).** `SUSPECT_RR_RAW_RR_FAILED why="DLSSD evaluation failed"` (NGX `0xbad00002`) → `DLSS Ray Reconstruction: Super Resolution fallback`; then `DLSS: feature made render=1120x624 output=1920x1080 ... ray_reconstruction=false`; then `DLSS: a call failed ... result=0xbad00002` and `suspect: host GPU failure: a host command list did not close (The parameter is incorrect. (0x80070057)): a command recorded into it was invalid; no debug layer messages`. The game process exited; the wrapper loop polled the dead window until its 600 s cap, then archived the logs and restored `low_spec_8gb` (`logs\port-long-restore.log`; `suspect.toml` `profile="low_spec_8gb" fg_multiplier="2x" upscaler="dlss" mode="quality"`).

Reading: `high_end_pc` is a high-end PC preset (RT Ultra crisp, Ray Reconstruction, 4x FG) and on this 8 GB RTX 5060 it drove dedicated VRAM ~2.1 GB over the engine's 6.4 GB budget; DLSS-G kept 4x active with an out-of-VRAM warning for ~40 s and then Ray Reconstruction / DLSS evaluation and the command list failed. This is a preset-fit result on 8 GB, not a frame-generation defect: FG did report `status=ok`, `eff_mult=4`, `presented_per_real=4.00` in the log while it ran. In-game frame rate during this run is not a performance measurement (shader/pipeline compile stutter, 0.9–5.1 fps, then the GPU failure). The default profile for this machine remains `low_spec_8gb` (2x FG, 85% budget, low-memory on, stream budget 3600).

## Run 5 — `low_spec_8gb` focused run, in-game ~5.5 minutes, frame generation active at 2x, no crash (00:42–00:50)

`logs\port-focus-low8gb.log`, archived `logs\port-smoke-low8gb-runtime.log` (455,701 bytes, 1,913 lines) and `logs\port-smoke-low8gb-frames.txt`. Default preset `low_spec_8gb` (frames header: `SUSPECT_FRAME_GENERATION=2x SUSPECT_FRAME_GENERATOR=dlss SUSPECT_FG_BACKEND=streamline SUSPECT_UPSCALER=dlss SUSPECT_UPSCALER_SCALE=quality SUSPECT_REFLEX=on SUSPECT_ANTILAG=1 SUSPECT_CARD_BUDGET_PERCENT=85 SUSPECT_LOW_MEMORY=1 SUSPECT_PREWARM_TIER=essential`, no RT/RT-ultra/RR keys). Same foreground forcing and input script as Run 4; 420 s cap.

- **t=0–45 s — title screen, warm cache.** `pending_pipes` 3,516 → 0 in ~45 s (Run 4 had ~42.5k after the earlier first-run build; Run 5 reused the compiled cache). `draws/frame` 11, `presented_fps` 119.6–120.0, GPU 0.7–1.4 ms, window title `120.0 Real FPS`.
- **t≈75–90 s — entered the game.** `draws/frame` 12 → 16 → 10,199 → 10,660 → settles around 5,100–5,300; no pipeline waits (`pending_pipes=0`, `dropped per frame: 0 without a host pipeline (0 being made)`). First `fg_state` with `status=ok` at 05:44:29 UTC (`presented_per_real=1.01`, then `2.00`); window title `Suspect Classic 3.1.0 | 30.x Real FPS` (briefly `57.3` during the transition).
- **Frame generation: `status=ok` for 339 samples at `req_mult=2 eff_mult=2 presented_per_real=2.00`** (two transitional samples 1.01/1.09, then 2.00), `tag_drops=1` max, `watchdog_rearms=0`; 84 samples were `paused_no_inputs` (title/loading). Last `ok` sample 05:50:14 UTC.
- **In-game frame meter (68 five-second summary rows with ≥100 draws/frame, 05:44:30–05:50:10 UTC).**
  - Rendered (real) frames: `min 21.4, max 35.4, avg 30.4, median 30.6 fps`; frame interval `28.2–46.7 ms` (avg 33.0 ms).
  - Presented (with 2x FG): `presented_fps` `min 50.3, max 78.9, avg 61.5`; steady rows 59.6–62.0 (`60.6–61.6` at the end); `card_busy_pct` 66–96 (avg 80), `card_busy_ms` 24.6–36.0 (avg 26.3).
  - `draws/frame` 5,091–10,660 (avg 5,356).
- **VRAM within budget.** `the card's own in use 5475–5482 MB of a budget of 6406 MB`, shared with the card 1,088–1,093 MB of 7,294 MB; `vram trim: tier critical; use 85% (5475 / 6406 MB)`. No `eWarnOutOfVRAM`, no `SUSPECT_RR_RAW_RR_FAILED`, no `DLSS: a call failed`, no `host GPU failure`; 46 WARN/ERROR lines total (mostly pipeline blob notes and a handful of Streamline/frametime warnings).
- **Close.** At the 420 s cap: `CloseMainWindow()` timed out after 15 s → `Stop-Process -Force` (same D3D12 behaviour as Run 1–4); zero `suspect-classic` / `game_scarlett_master` processes left. The wrapper returned `done`; `suspect.toml` remained `profile="low_spec_8gb" fg_multiplier="2x" upscaler="dlss" mode="quality"`.

Reading: on this RTX 5060 8 GB at 1920x1080, `low_spec_8gb` (DLSS Quality, DLSS FG 2x, Reflex, 85% VRAM budget, low-memory on, essential prewarm) holds ~30 real fps / ~61.5 presented fps with FG active at 2x (`presented_per_real=2.00`) in the scene reached, GPU busy ~26 ms, VRAM ~5.48 GB of the 6.4 GB budget, for ~5.5 minutes without a device failure. This is a single observed scene with scripted keyboard/mouse input (mouse motion, periodic Enter/Space) — not a benchmark across scenes; no 1% low, image-quality, or 240 Hz claim is made. 30.4 real fps is close to the 30 fps cadence the 2x FG doubles to ~61 presented; the GPU is ~80% busy at 26 ms/frame, so the title is GPU-bound in this preset at 1080p on this card.

## What this proves, and what it does not

Proven: the local Classic v3.1.0 build boots GTA VI from `C:\Games\GTA6\game\game_scarlett_master.exe` through the stock launcher 3.2.0; selects the RTX 5060; loads D3D12, DLSS (Quality), Streamline DLSS Frame Generation (2x on `low_spec_8gb`, 4x on `high_end_pc`) and Reflex; applies the 85% VRAM limit and low-memory/stream settings from the preset; receives the `SUSPECT_ANTILAG=1` override via `--set`; honours the 30 fps unfocused cap and the 120 fps display cap/foreground switch; leaves the title screen and enters gameplay (Run 4 and Run 5, `draws/frame` 5,000–10,660); and generates frames with `fg_state ... status=ok eff_mult=2 presented_per_real=2.00` in Run 5 (`low_spec_8gb`, ~5.5 min in-game, ~30.4 real / ~61.5 presented fps, VRAM 5.48 of 6.4 GB, no crash) and `eff_mult=4 presented_per_real=4.00` briefly in Run 4 (`high_end_pc` 4x, 7 samples, then out-of-VRAM → GPU failure).

Not proven / not measured: performance across game scenes or a benchmark (single observed scene per preset with scripted input; no 1% low / frame-pacing distribution recorded), image quality (DLSS / FG artifacts, Ray Reconstruction quality), the `high_end_pc` preset on 8 GB is not fit (Run 4 overran the VRAM budget and failed — use `low_spec_8gb` or `series_s` on 8 GB cards; `high_end_pc` needs a 12 GB+ card), AMD/Intel runtime paths (no such hardware on this machine; sandbox/source-verified only), Native engine runtime (not launched; Native is the engine the wrapper selects for AMD/Intel), 240 Hz / 4K / other resolutions, and multi-hour session stability. No FPS, compatibility, or frame-generation claims should be made beyond the logged facts above.
