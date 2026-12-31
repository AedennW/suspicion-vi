# Suspect Launcher — Exhaustive Parity Specification

**Purpose.** Implementation spec for the CompatLab VI launcher, derived read-only from the Suspect launcher. Covers every global/chrome feature and every control and setting on all 21 pages.

**Source pin.** `<repo>\references\Suspect`, launcher revision `25ca103d50972ad54d207c3a1b63c377ba34d807` (launcher 3.2.0; SUSPECT CLASSIC engines, SUSPECT NATIVE 3.x). Primary sources: `launcher/ui/app.js`, `settings.js`, `native-settings.js`, `tools.js`, `boost.js`, `import.js`, `picture.js`, `prepare.js`, `share.js`, `index.html`; backend `launcher/src-tauri/src/*.rs`; option tables `engine/crates/suspect-settings-core/src/{registry,own,presets}.rs` and `launcher/src-tauri/src/native_settings.rs`.

**Reading the tables.**
- **Widget** names are the DOM controls used by Suspect: `switch` = `<input type=checkbox class=switch>`; `seg` = segmented button group (`aria-pressed`); `select` = native `<select>`; `range` = slider; `number` = numeric input; `text` = text field; `button` = one-shot action.
- **Defaults** are the Suspect defaults. "—" means no persisted value (action, readout, or transient UI state).
- Engine-generated option rows are not duplicated inline on each page; each page lists its sections and the option ids that land there, and the complete rows (label, values, default, env var) are in **Appendix A** (TOML engines: REGISTRY / RAW_BLOCK_REGISTRY / OWN / MORE), **Appendix B** (SUSPECT NATIVE DEFS), **Appendix C** (legacy Classic pre-TOML rows).
- Read-only contract: `/ai` inventory is of the launcher UI. Nothing in `references/Suspect` was modified.

---

## 1. Architecture and runtime model

| Layer | Detail |
|---|---|
| Shell | Tauri 2 desktop window, plain JS modules loaded in order from `index.html` (`i18n`, `options`, `locales`, `motion`, `crystal`, `stage`, `picture`, `settings`, `native-words`, `native-settings`, `share`, `import`, `tools`, `boost-words`, `boost`, `prepare`, `app`). No framework, no bundler; `h()` DOM helper, text always set as text. |
| Persistence | `%LOCALAPPDATA%\Suspect\launcher\config.json` (atomic write). `SUSPECT_HOME=<absolute path>` (or legacy `VICTORY_SUSPECT_HOME`) relocates the entire home. |
| Home folders | root contains `launcher/`, `versions/`, `data/`, `logs/`, `downloads/`, `bench/`, `reports/`, `mods/`, `screenshots/`, plus caches (`suspect-cache`, `suspect-cache-2`, `suspect-cache-native`) and backups (default under home, overridable via `backups_dir`). |
| Boot payload (`boot`) | `version`, `label`, `chosen`, `engines[]`, `engine_online`, `updates_configured`, `channel`, `config`, `pc` (card, RAM, screen, CPU, tier), `checks[]`, `in_game` values/profile, `picture`, `pictures[]`, `options[]` (legacy rows), `settings_file` (`suspect.toml` or legacy), `profiles[]`, `experiments[]`, `vram`, `addons[]`, `mods{}`, `seed`, `suggestion`, `fsr4xyz_available`, `optiscaler`, `mfg_unlocker`, `nvidia_files`, `engine_bar`, `home_fresh`, `home_notice`, `home_why`, `launcher_twin`, `preview_mode`, `running`, `busy`, `stable`, `last_bad`, `home`, `cache`, `screen`, `effective_tier`, `settings_file`. |
| Three option dialects | 1. **Classic legacy** (`settings_file != suspect.toml`, engines ≤ 2.0.0-beta): rows from `options.rs` ROWS rendered by `gameOption()`/`optionPanels()`, written into `config.options{}` and exported to the engine via env (`VICTORY_F10_START`, `SUSPECT_RESOLUTION`). 2. **Classic TOML** (`settings_file == suspect.toml`): rows come from engine table via `settings_view`; pages built by `optionPage()` + `OPTION_PAGES`; edits via `settings_*` commands. 3. **SUSPECT NATIVE**: pages from `native_settings.rs` DEFS via `native_options`; edited via `native_options_change` / `native_options_reset`. |
| Front-end state `S` | `boot`, `page`, `engines` (active native/classic), `view` (TOML settings view), `draft` (staged quick-edit values), `advanced` (Advanced shape open), `form`/`vgForm` (bench/VIrage forms), `given` (pending mod drop), `find`/`only`/`raw` (Options page filter), `trophies` (achievement filter), `music`, `loud`, `hush`, `quick` (shortcut launch reason), `down` (download progress), `engine` (`idle/preparing/running/compiling`), `compiling`, `nativeFail`, `noRoom`, `open` (open diag session id), `nrFound` (DLSS 5 model search result), `share` (share code/look), `import*`, `vg*` (VIrage run state), `cache`/`measuring` (storage). |
| Engine selector | `set_engine {engine: "native"|"classic"}`. `S.engines.active` drives `nativeOn()`; switching while a settings draft is staged asks confirmation. Persisted in `config.engine`. |

### 1.1 Page registry and visibility

All pages, in nav/`ORDER` order (used for page dispatch and ordering):

`play, graphics, display, nvidia, performance, boost, mods, bench, pc, saves, achievements, storage, versions, diag, news, settings, controls, overlay, options, presets, community`

Visibility rules (`pageThere`, `classicOnly`, `NEEDS_ENGINE`, `TOML_ONLY`):
- `NEEDS_ENGINE = ['graphics','nvidia','performance']` — hidden/redirected until a Classic engine is chosen.
- `TOML_ONLY = ['display','achievements','controls','overlay','options','presets']` — available only when a TOML engine (`suspect.toml`) is chosen (except `achievements` is also reachable through tools when applicable).
- `CLASSIC_ONLY = ['graphics','display','nvidia','performance','achievements','controls','overlay','options','presets']` — while SUSPECT NATIVE is active these show a Classic-only note or are replaced by Native pages (`display`, `graphics`, `nvidia`, `performance` exist for Native where listed in `NATIVE_PAGES`).
- `NATIVE_PAGES` (native-settings.js): `graphics: ['picture','detail','shadows','rt','effects','camera','raw']`, `display: ['screen','limits','hdr']`, `nvidia: ['upscaling','fg','latency','neural']`, `performance: ['world','memory','start']`. Any page not present falls back to `classicNote()` or the Classic-only state.
- Dispatch (`pageOf(page)`): `nativeOn() && NATIVE_PAGES[page]` → Native page; `classicOnly(page)` → classic note/state; Native settings special-case; `NEEDS_ENGINE` without chosen engine → empty state; else `PAGES_TOOLS[page] || (toml() && PAGES_TOML[page]) || PAGES[page]`. Unknown page → `settings`.

### 1.2 Garage grouping (page frame)

Non-play pages render inside a "garage" frame (`garage(page, parts)`): group title (`graphics`→title, `saves`→"Library", `diag`→"Tools", etc.), top tabs for sibling pages when ≥2 exist, GPU context button (graphics/performance only, opens `pc`), primary content, collapsible "Advanced settings" (`g-more`, sticky at foot) that reveals the page's full option sections when `toml()` and `QUICK_OPTIONS[page]` exists (or legacy `NEEDS_ENGINE`).

```
graphics:    ['display','graphics','nvidia']         tabs: Display / Quality / Advanced
performance: ['performance','boost','bench']         tabs: Performance / Boost / Bench
mods:        ['mods']
saves:       ['saves','achievements','storage','versions']   (More → Library)
diag:        ['diag','pc','news','community']                (More → Tools)
settings:    ['settings','controls','overlay','options','presets']
```

Quick editor (`garageEditor` before a draft is opened on legacy/Toml quick lists; `optionEditor` for TOML): shows `QUICK_OPTIONS[page]` first, staged in `S.draft`, with "Apply" (one `save_config` or batched `settings_change`, including picture/profile/vram side effects) and "Reset" (clears staged/page values). Navigating away with a staged draft asks `pro_change` / discards via `pro_discard`.

---

## 2. Global chrome and cross-page features

### 2.1 Title bar (`index.html`, `start()`)

| Control | Widget | Options / behaviour | Default | Backing |
|---|---|---|---|---|
| Drag region | `header.titlebar[data-tauri-drag-region]` | Dragging empty titlebar area moves window | — | Tauri window |
| Brand mark `.vs-mark` | icon button | Shows Suspect S mark; click navigates to `play` | — | `go('play')` |
| Launcher version `#tb-version` | text button | Shows `S.boot.version` (stripped leading `v`, `-beta` → " Beta"); tooltip "Launcher <version>"; click opens `versions` | — | `S.boot.version`, `go('versions')` |
| Support `#btn-kofi` | icon+label button | Ko-fi link, localised label `kofi`, tooltip `kofi_title` | — | `open_link {which:'kofi'}` |
| Minimise `#btn-min` | icon button | Title/aria "minimise" | — | `win.minimize()` |
| Maximise `#btn-max` | icon button | Toggle maximise | — | `win.toggleMaximize()` |
| Close `#btn-close` | icon button `.close` | Close window (engine close_to_game handled by backend) | — | `win.close()` |

Boot splash `#splash` covers window while `boot` loads (`loading` text; on failure `loading_failed: <error>` and `ready {failed:true}`). Intro overlay (`intro: true` config) plays once unless game is open; `#intro-skip` caption. Reduced motion (`reduced_motion`, plus OS prefers-reduced-motion) disables movement.

### 2.2 Left rail and "more" flyout (`nav()`)

Rail (5 glass entries, icons + labels; `RAIL = {play:'home', graphics:'monitor', performance:'gauge', mods:'cube', settings:'gear'}`):
- Clicking a rail entry returns to that group's last-visited/first available page (`garageGroups`); `aria-current=page` when the current page belongs to the group; the active tile slides (`data-at`).
- Status dots on rail: `play` shows a busy dot when a job/download runs and the user is away from Play; `versions` and the More button show a dot when any update is newer (`newer()`); `news` shows a dot when the latest manifest news id ≠ `config.news_seen`.
- The More flyout (`.vs-menu`, label "More sections") opens a glass panel with two columns plus footer:
  - **Library** (`more_library`): `saves`, `achievements`, `storage`, `versions`.
  - **Tools** (`more_tools`): `diag`, `pc`, `news`, `community`.
  - Each entry is a button with icon+label; current page marked. Entries filtered by `pageThere`.
  - **Footer** (`#more-foot`): music key `#music-key` (toggles music box), spacer, social buttons `#btn-x` (X @DKSuspect), `#btn-tiktok` (TikTok @dksuspect), `#btn-fluxer` (Fluxer · Suspect) → `open_link {which:'x'|'tiktok'|'fluxer'}`.
- Keyboard: Escape closes flyout/modal/dialog; music box returns focus to `.vs-menu`.

### 2.3 Music player (`initMusic`, `#music-key` / `#music-box`)

No music is shipped; player uses one local file the user picks.

| Control | Widget | Options/range | Default | Backing |
|---|---|---|---|---|
| Music toggle | rail footer icon button `#music-key` | Opens/closes `#music-box`; `.listening` class while playing | closed | local state |
| Song title | bold text | Shows chosen filename or "Your music" | — | `music_song` / `music_choose` |
| Play/Pause | quiet button | Disabled while game is open; resumes/plays from start offset | paused | `music_bytes` (blob), `game_on` |
| Volume −/+ | text buttons | Steps ±5 | — | local |
| Volume slider | range 0–100 step 1 | Sets `audio.volume` | 12 (`0.12`) | `localStorage['vs.music.volume']` |
| Start at | text `m:ss` or seconds, maxlength 7 | Changes playback start offset; re-syncs current time | 0:00 (or file's fixed value) | `music_from {second}` |
| Auto-start | switch | On: play when launcher starts; stored on/off | on | `localStorage['vs.music.start']` |
| Choose/Change song | button | File picker filters `mp3, m4a, ogg, opus, flac, wav` | — | `music_choose {path}` |
| Remove song | quiet button (only when user song, not `fixed`) | Clears stored song | — | `music_remove` |
| Format error toast | — | On playback error: "file type not supported" | — | `e_song_kind` |

Behaviour: song loops (ended → restart at `from`); when the game opens/runs the song fades out over 1.5 s and stays paused; music is suppressed while `gameOpen()`; external game launch detected at 3 s poll also hushes; media keys allowed except over game.

### 2.4 Notifications, dialogs, drag-and-drop, events

| Surface | Behaviour |
|---|---|
| Toasts `#toasts` | `toast(text, bad, ms)`: one toast in sight, newest replaces; info 3200 ms, error 9000 ms (bad class `bad`, `role=alert`). Errors from `attempt()` auto-toast via `errorText`. |
| Dialog `#modal` | `dialog(text, {input, max=48, yes, no, danger})` / `ask(text, opts)`: promise resolves boolean or text/null; Escape cancels, Enter accepts input; focus returned to previous element; used for all confirmations/deletes/input (save copy name, preset name, copy note). |
| Drag & drop on main | `tauri://drag-enter/leave` highlights `main.is-drop`; drop routes to DLSS 5 file handler (`nvngx_dlssnr.dll` / names containing dlss5/dlss-nr) or mod add flow (`mods_add` look-first); refused while modal/other add busy (`mo_later`), max 8 paths per DLSS scan, else mod batch. |
| Engine events | `engine` (preparing/running/compiling/compiled/failed/cancelled with progress `percent/done/total/step/parts/rate/eta_s/message/stage/short`), `prepared`, `poweroff` (60 s countdown), `boost`/`boost-rest`, `download` (progress what/done/total/rate/eta), `session`, `window` (focus/visible for stage), `tauri://focus` (retry DLSS5 quick check, refresh mods page). |
| Shortcut/Steam launch | `--play` / `quick_reason` on startup: shows why (`prepare_first`, `virage`, `safe`, `clean`, busy) and may begin preparation immediately. |
| Update check on startup | If `check_updates` true: silent manifest fetch via `checkUpdates(true)`; surfaces dots/notice/banners. DLSS 5 auto-placement runs at boot and on focus (at most once/min). |
| Game polling | 3 s interval while a game runs outside launcher: reload boot/checks, redraw. |

### 2.5 Settings → Launcher (global config controls)

These live in the `settings` page panels (`launcherPanel`, `quickPanel`, `foldersPanel`, `aboutPanel`) and apply app-wide:

| Control | Widget | Options / range | Default | Config key / action |
|---|---|---|---|---|
| Language | select `#launcher-language` | Auto (Windows) + `en, es, fr, pt, ru, de, ro, ar, it, tr, pl, zh, ja` | `""` = auto | `config.lang`; `save_config`; `dir=rtl` for ar |
| Game folder | label + button "Choose" | Shows `game_dir` or "not set"; opens directory picker | `""` | `set_game {path}` / `config.game_dir` |
| Skip intro movies | switch (only non-TOML/non-Native) | on/off | on | `config.skip_intro` |
| Minimise when game starts | switch | on/off | off | `config.close_to_game` |
| Discord Rich Presence (Native only) | switch (in `discordRow`) | on/off; shown only Native | `None` (follows Classic setting) | `config.native_discord` |
| Check for updates on start | switch (only if `updates_configured`) | on/off | on | `config.check_updates` |
| Launcher intro | switch (`s_intro`) | on/off | on | `config.intro` |
| Reduced motion | switch (`s_motion`) | on/off | off | `config.reduced_motion` |
| Window quality | choice/seg (`s_quality`) | Auto / Full / Light | auto | `config.ui_quality` (`saveAndReload`) |
| Desktop shortcut | button create/remove | Shows detection state "on desktop: <path>"; creates/removes launcher shortcut | — | `shortcut_look`, `shortcut_make`, `shortcut_remove` |
| Steam launch option | copy button | Copies `--play` to clipboard | — | clipboard |
| Import from other launchers | panel (only non-TOML/Toml) | Scan/found list from Tequila, VODKA, larp-more-better, VIctory Bogdy, Coroq, Kelvaroq; choose settings/files to bring; nothing changes before confirm | — | `import_find`, `import_look`, `import_use`, `config.import_seen` |
| Add-ons panel | list rows | Shows detected/undetected game add-on folders (`ultimate_edition`, `vice_city_pack` etc.); Native has per-add-on switch, Classic shows tag only; licence note | switches default off unless package present | `config.native_addons{a.key}` / `boot.addons` |
| Folders panel | 4 rows (Home, Logs, Reports, Screenshots) | Shows path (home has homeWhy note) + "Open folder" | — | `open_folder {which:'home'|'logs'|'reports'|'screenshots'}` |
| Rename launcher | button (when `boot.launcher_rename`) | Confirms; renames `VIctory-Suspect-Launcher.exe` → `Suspect-Launcher.exe` and restarts | — | `launcher_rename` |
| About | static text + version line | Launcher version, Native version if installed, Classic version if chosen | — | `boot.version`, `boot.chosen` |

### 2.6 Config schema (`Config`, `home.rs`)

| Key | Type | Default | Meaning |
|---|---|---|---|
| `lang` | string | `""` | UI language (empty = Windows language): en/es/fr/pt/ru/de/ro/ar/it/tr/pl/zh/ja |
| `game_dir` | string | `""` | GTA VI game folder (validated by `set_game`) |
| `selected` | string | `""` | Last chosen Classic engine version tag (`boot.chosen` source) |
| `engine` | string | `""` | `"native"` or `"classic"` (empty = never chosen) |
| `channel` | string | `"stable"` | Update channel: `stable` or `experimental` |
| `picture` | string | `""` | Console picture profile key (empty = as in game menu) |
| `options` | map<string,string> | `{}` | Legacy Classic options (key → word); absent = as in game menu |
| `vram.profile` | string | `"auto"` | `auto` / `engine` / `custom` |
| `vram.guard` | bool | `true` | VRAM guard (custom mode) |
| `vram.target_pct` | u32 | `0` | % of budget target (0 = engine's own) |
| `vram.kept_mips_mb` | u32 | `0` | Kept fine textures MB (0 = auto) |
| `vram.stream_budget_mb` | u32 | `0` | Streaming budget MB |
| `vram.card_budget_mb` | u32 | `0` | Card budget MB |
| `vram.inflate_cache_mb` | u32 | `0` | Decompressed data cache MB |
| `experiments` | map<string,string> | `{}` | Classic experimental switches (key → word) |
| `mfg_unlocker` | string | `""` | Path to user's MFG Unlocker DLL (set only via `mfg_install`) |
| `fsr4xyz_enabled` | bool | `false` | Opt-in FSR4XYZ provider (never inferred) |
| `skip_intro` | bool | `true` | Classic skip intro movies |
| `defaults_round` | u32 | `3` | Migration round for new defaults (missing = 0) |
| `measure` | bool | `true` | Per-frame timing measurement file (percentiles/lows) |
| `dred` | bool | `false` | Force DRED every start (else only after GPU hang) |
| `backups_dir` | string | `""` | Backup folder override (empty = default) |
| `check_updates` | bool | `true` | Check updates on launch |
| `close_to_game` | bool | `false` | Minimise launcher when game starts |
| `intro` | bool | `true` | Launcher's own logo intro |
| `reduced_motion` | bool | `false` | Less window movement |
| `ui_quality` | string | `"auto"` | `auto` / `full` / `light` |
| `news_seen` | string | `""` | Last seen manifest news id |
| `import_seen` | bool | `false` | One-time import offer from other launchers |
| `mods_told` | bool | `false` | One-time notice that Suspect brings no mods |
| `radio_told` | bool | `false` | One-time Spotify Radio rename notice |
| `keys_told` | bool | `false` | One-time PC-keys offer answered |
| `native_controls` | string | `""` | `""` auto / `"keys"` / `"pad"` for Native |
| `native_addons` | map<string,bool> | `{}` | Native add-on switches |
| `native_discord` | bool? | `null` | Native Discord presence (null = follow Classic) |
| unknown (`later`) | flattened map | preserved | Forward-compatible unknown keys kept verbatim |
| *(runtime-only, saved by UI)* | | | `update_closed{launcher,engine,native}` (closed update notice tags) — kept in config by `save_config` |

### 2.7 Environment variables (Suspect)

| Var | Scope | Meaning |
|---|---|---|
| `SUSPECT_HOME` / `VICTORY_SUSPECT_HOME` | launcher | Absolute home folder override (tests, bench runs) |
| `LOCALAPPDATA` | launcher | Default home root (%LOCALAPPDATA%\Suspect) |
| `SUSPECT_F9_MODE` | engine | Performance monitor mode (`suspect.monitor`) |
| `SUSPECT_*` (per option) | engine | Every option's env variable from the Backend/env column of Appendix A overrides the option; variables can also be injected freely from Options → Variables (`settings_variable`) |
| `VICTORY_DISCORD_PRESENCE` | engine | Classic Discord Rich Presence |
| `VICTORY_F10_START` | engine (legacy) | `key=value;...` legacy option export |
| `SUSPECT_RESOLUTION` | engine (legacy) | Output size export |
| `SUSPECT_XESS_PATH` | engine | Not set by launcher; engine looks in `<home>\versions\<chosen>\xess` |
| `--play` | launcher CLI | Start shortcut/Steam flow (skip launcher UI and prepare/play) |

### 2.8 Install / update / launch orchestration (global mechanics)

- **Updates (`versions` page)**: update hub shows GitHub repo `DKSus17/Suspect`, channel switch (`stable` / `experimental`), checking state, errors, download progress, and two cards: **Launcher** and **Engine** (`updateCard(launcher)`). Card shows current tag or "not installed", latest target tag, package size (engine also shader/runtime size), compatibility note, and action button:
  - `launcher_update` (restart/update launcher),
  - `engine_install` / `engine_update` / `engine_download` depending on installed state and fallback bundled engine,
  - `native_update` for Native (separate row/section),
  - `engine_add_local` (install a local engine archive/folder through file dialog; `localChange`).
- **Classic version list**: installed versions list with chosen tag, select (`use`), remove/delete, install/update; `checkUpdates()` manual refresh.
- **Native version**: one managed version; old versions auto-update required before play; `native_update` downloads/installs.
- **Engine choice**: `set_engine`; `engineBar(engine)` reasons (`no_engine`, `old`, `incompatible`, `os_old`, etc.); `pickEngine` checks compatibility, offers route to Versions when missing/unavailable.
- **Launch (`play`)**: `doPlay(safe, quick, clean)` → `play {safe, clean}` with Tauri events updating progress; special flows: Classic safe mode (minimal settings), clean mode (start without mods), skip-intro; Native `prepare` flow includes "Play now" during pipeline compile, optional post-prepare action dialog (nothing / notice / shut down PC with 60 s countdown from `prepare.js`), `cancel_prepare`.
- **Diagnostics**: every engine run writes a session (fps, lows, p95, VRAM, advice, report text, curve); accessible on `diag`, `bench` and `play` ("Last session").
- **Community tools**: Discord/Fluxer link, report text copy, support Ko-fi, X/TikTok links, DLSS 5 model lookup/placement, MFG Unlocker install/remove, clean-start (no mods), large pages / pagefile helpers, driver shader-heap profile command.

---

## 3. Page-by-page specification

Each page section lists its layout, every hard-coded control, and the engine-generated sections (ids resolve in the appendices). Tables use: **Control — Widget — Options/Range — Default — Backing key/action**.

### 3.1 `play` (Home)

Layout (`PAGES.play` → `vsHome`): vertical stage over the animated scene; no `head()`. Status button, title, rule, engine selector, warning stack, controls switch, PLAY button and action row, collapsible info sheet with checks, last-session panel and hardware card.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Status pill `#vs-status` | button with LED (`.vs-led` live/busy/bad) + `#play-text` | First sentence of `playText()`; toggles `#vs-info` (`aria-expanded`, `vsToggleInfo`) | — | local state |
| Title | `<h1 class="vs-title">Suspect</h1>` + `.vs-rule` | Static | — | — |
| Engine switch | seg `vs-engines` (`Classic` / `Native`) | Each button: short name + small line (`engineWord`: version, safe mode note, "not installed · install", or compatibility reason); disabled while busy; clicking calls `pickEngine` | active engine `config.engine`; empty → Classic | `set_engine {engine}` (asks `pro_change` if settings draft open); unavailable → toast + jumps to `versions` when installable |
| GPU name | span `.vs-gpu` (in `vs-info`) | Card name without "NVIDIA GeForce" prefix; Native: "your PC" if no card; Classic: "no card" | — | `boot.pc.card` |
| Latest FPS | number readout | Session `avg_fps` or `summary.real_fps`, if > 0 | — | `session_list[0]` |
| Controls selector | seg (Auto / Keys / Gamepad) + controls icon; hidden while working/downloading or when Classic controls unavailable | `auto` / `keys` / `pad` | Native: `config.native_controls` (`""`→auto); Classic: derived from `controls.mode` | Native: `save_config`; Classic: `settings_change` `controls.kbm_enabled` (`off` for pad else null) and `controls.prompts` (`keys` for keys / null otherwise) |
| PLAY button | primary large button (`#vs-play` / `playButton`) | Label from state: PREPARE & PLAY / PLAY / PLAY NOW / CANCEL / STOP / INSTALL ENGINE / etc. Disabled per readiness reasons | — | `doPlay(...)` / `play {safe,clean}`; Native uses `native_play_now`; during prepare `cancel_prepare` |
| Preparing progress | progress bar + stage/parts/ETA/rate text | Shows prepare progress and step; CANCEL button cancels preparation (`poweroff::cancel_prepare`) | — | `S.engine`, `S.down`, `cancel_prepare` |
| Play once (clean, Classic) | button | Starts game with no script mods (sets ignored for run) | — | `doPlay(false,false,true)` / `play {clean:true}` |
| Safe mode (Classic, `last_bad` retry) | button | Starts with safe settings (excludes user options, FSR, add-ons) | — | `doPlay(true,...)` / `play {safe:true}` |
| Warnings stack `.vs-warnings` | notices, priority order: home notices, Native files notice, import offer, keys offer, update notice, compiling notice, Native notice, prepare notice, quick-failure, last-bad safe start, home place | Multiple collapse behind "N more" toggle (`notices_more`); gravest visible first | — | See below |
| Home notices (`homeNotices`) | callout / vs-notice with optional close × / open folder / replace | `home_notice`: `moved` (renamed folder, close), `old_again`, `old_other`, `both_exist`, `both_data`, `launcher_inside`, `radio` (close + open folder, sets `radio_told`); `launcher_twin` notice with `launcher_twin_replace`; `mods_before` notice with close (sets `mods_told`) | — | `config.radio_told`, `config.mods_told`, `launcher_twin_replace` |
| Native files notice | callout + install button | If Native and card needs upscaler missing: says what's missing, button `native_fetch {what:'fsr'|'dlss'}` | — | `native_files` |
| Import offer | callout | Shown when another launcher's settings found and `import_seen` false; buttons open import flow on settings page or dismiss; dismiss saves `import_seen` | — | `config.import_seen`, `import_find` |
| Keys offer (`keysOffer`) | callout + "Keep" / "Use PC keys" | Shown once for Classic players with remapped legacy keys and `keys_told` false | — | "Use" sends `settings_change` `{controls.preset:'classic', controls.keyboard_driving:'on'}` + `keys_told`; "Keep" sets `keys_told` |
| Update notice | quiet line(s) + close × | Lists newer launcher/engine/native tags; close writes `config.update_closed{launcher,engine,native}`; hidden for closed/unseen tags | `update_closed={}` | `config.update_closed` |
| Compiling notice | status line | Shown when Native still compiles pipelines after close (`S.compiling`) or engine working with short stage; or Native no-room notice (`native_room`) | — | local/event |
| Native notice | bad callout | Native failed to start or cannot run: text + detail fold, close, and "switch to Classic" button (`pickEngine('classic')`) | — | `event engine`, `S.nativeFail` |
| Prepare-followup notice | panel/callout | `prep.ended` outcomes: held/declined notice text | — | `prep` state |
| Quick failure | toast/callout | `quick_reason` from `--play` launch explains why not started | — | `quick_reason` |
| Last bad start / Safe mode | callout + start button | Classic only, `boot.last_bad` set, game present: says last start failed; offers Safe mode start | — | `play {safe:true}` |
| Home place (`homePlace`) | fixed line over PLAY when `boot.home_fresh` | Shows data folder path (middle-elided, tail bold) with "Change folder" button → directory picker → confirm → `home_choose {path}` (modal waits; app reopens) | — | `home_choose` |
| Info sheet `#vs-info` | collapsible panel | Checks list (`nativeChecks()` for Native: card/GPU line, engine installed/why, game folder, warnings; `checksList()` for Classic with fix buttons), hardware facts, last session. Toggled by `vsToggleInfo`; opens automatically on failure or state changes. | — | `get_checks`, `session_list` |
| Last session panel (`lastPanel`) | panel with 4 stats | Real FPS, 1% low, p95 ms, VRAM peak; button "Diagnostics" → `diag` for that session id | — | `session_list`, `open` |
| Hardware card (`pcPanel`) | panel | GPU/CPU/RAM facts, budget bar, VRAM, RAM free, tier; "See this PC" link to `pc` | — | `boot.pc` |

No `reset` button on play; no page-level gallery.

### 3.2 `graphics`

`head('graphics', resetButton('graphics'))`; TOML layout (`PAGES_TOML.graphics`), in order:
1. `suggestedPanel()` — panel "Suggested for <tier>" listing suggested options (diff against current); Apply sends all in one `settings_change`; shows "In use" tag when identical.
2. `picturePanel()` — picture-mode card grid from `suspect.picture_mode` choices: `custom`, `series-s-upscaled`, `series-s`, `1080p-to-1440p`, `1080p-upscaled`, `native-1440p`, `series-x`, `ps5-pro` (PS5 Pro card hidden without ray tracing support); each card shows name, description, resolution/size note; click sets `suspect.picture_mode` (special semantics: writes whole option set).
3. `fsrProviderPanel()` — provider seg: `Official` vs `FSR 4 INT8 · Experimental`; writes `config.fsr4xyz_enabled` (`saveAndReload`); disabled when `fsr4xyz_available` false with missing note.
4. `optiScalerPanel()` — panel for OptiScaler: shows status/installed build selector (`optiscaler`), buttons to install/change/remove (each confirmation as needed); reads `boot.optiscaler`.
5. `optionPanels('graphics')` — sections in order: `picture`, `detail`, `shadows`, `rt`, `effects`, `fixes`, `raw`.
   - picture: `suspect.picture_mode`, `meta.console`, `suspect.ultrawide`, `graphics.scaling_mode`, `graphics.taa`, `display.exposure`, `display.gamma`
   - detail: `graphics.texture_detail`, `graphics.texture_bias`, `suspect.anisotropy`, `graphics.aniso_16`, `graphics.view_distance`, `graphics.lod_scale`, `graphics.water_quality`, `graphics.reflection_quality`, `graphics.volumetrics_quality`
   - shadows: `graphics.directional_shadow_quality`, `graphics.local_shadow_quality`, `graphics.soft_shadows`, `graphics.hair_tile_shadows`
   - rt: `suspect.ray_tracing`, `suspect.host_ray_tracing`, `graphics.rt_ultra`, `graphics.rt_gi_ultra`
   - effects: `graphics.motion_blur*`, `graphics.depth_of_field`, `graphics.vignette`, `graphics.aim_vignette`, `suspect.dark_edges`, `graphics.heatwave`
   - fixes: `graphics.weather_fix`, `graphics.rain_fix`, `graphics.water_disturber_order`
   - raw: `raw_block.*` (hidden unless "Show raw fields" or already set)

Per-option row: name, hint (value meaning + feasibility/notes: `blocked`, `refused`, `overridden_by`, `no_use`, `in_game` value), control per `optionControl`; a row is hidden when `offered()` false (choice with <2 choices and non-empty default). Changing one sends `settings_change {changes:[{id, value|null}]}` (`null` when equal to default, except add-on switches). Page `Reset` button sends `settings_reset {ids: [all ids in this page's sections], every:false}`. Raw visibility toggle lives on Options page, not here.

Legacy Classic graphics (pre-TOML, `PAGES.graphics`): GPU card panel + suggested panel + `optionPanels('graphics')` built from `ROWS` (Appendix C): graphics groups picture, detail, rt, effects, then "More options" for other groups; quick editor in garage.

### 3.3 `display`

TOML layout: `optionPage('display')` → optional `optionNews`; sections:
- `screen`: `display.resolution`, `display.window_mode`, `display.monitor` (custom select: primary entry plus each detected monitor `\\.\DISPLAYn` with resolution label)
- `limits`: `display.frame_rate`, `display.background_fps`, `display.vsync`, `display.no_tearing`, `display.sync_interval`
- `hdr`: `display.hdr`, `suspect.hdr_with_windows`, `display.hdr_*` (tone map/peak/auto lookup), `suspect.game_hdr_*`

Page reset resets all displayed ids. Resolution above detected monitor size triggers `pro_driver` note. Classic legacy display page includes the same option rows sourced from legacy ROWS (display group), rendered by `gameOption`.

### 3.4 `nvidia`

`head('nvidia', resetButton('nvidia'))`; TOML layout (`PAGES_TOML.nvidia`):
1. `givesPanel()` — "What this gives" table: rows for upscaler, frame generation, ray reconstruction, DLSS NR (etc.) showing state tag (on/off/adjusted/blocked/override) and effective description from `S.view.pipeline`.
2. `capsPanel()` — GPU capability grid: DLSS, frame generation tiers, ray tracing, neural rendering, etc. Each row shows icon ok/warn/no and explanation; depends on game files (`cap_files`).
3. `filesPanel()` — NVIDIA's model/DLL files panel: shows `present/total` state, list of missing file names, link/button to get them (`nvidia_files_add` with zip or folder picker), `open_link` for NVIDIA release/help pages, `nvidia_files_remove`? (buttons exposed: add file, get from link, help). Only for NVIDIA cards with DLSS.
4. `optionPanels('nvidia')` with section order `upscaling`, `fg`, `latency`, `neural`; `fg` section additionally renders `unlockerRow(mfg_state, false)` (MFG Unlocker row) below its rows.
   - upscaling: `graphics.upscaler`, `graphics.upscaler_mode`, `graphics.dlss_preset`, `graphics.sharpening`, `graphics.sharpen_mode`, `graphics.ray_reconstruction`, `graphics.rr_*`
   - fg: `graphics.fg_multiplier`, `graphics.fg_backend`, `graphics.fg_camera`, `graphics.mfg_unlocker`
   - latency: `graphics.latency_mode`, `graphics.frame_warp_with_fg`, `suspect.frame_warp_reach`
   - neural: `graphics.dlss_nr*`, `suspect.neural_rendering_*`
5. DLSS 5 / Neural model panel (inside `capsPanel`/`filesPanel` area): `nvidia_model_find {open}` button "Find the model" / progress, opens file/folder search; status of placed/made/missing; help & Fluxer links when cut/helped; toast result on completion.
6. `driverPanel()` — driver shader heap profile: shows check `driver_profile` status, button `driver_profile` to set; toast on done.
7. `xessPanel()` — "XeSS" panel: note on where the engine looks for XeSS files (`<home>\versions\<chosen>\xess`), path shown when an engine is chosen, and an "Open folder" button (`open_folder {which:'versions'}`).

Legacy Classic nvidia: same order minus TOML-only option panels; `optionPanels('nvidia')` built from legacy ROWS (upscaler/upscaler_mode/rt/frame generation/latency groups) plus unlocker row.

### 3.5 `performance`

Garage tabs: Performance · Boost · Bench. `PAGES.performance` (TOML/legacy) shows:
- quick editor before draft: performance quick rows (picture is not here)
- `optionPanels('performance')` sections: `world`, `memory`, `shaders` (TOML; see list below); legacy: ROWS groups `performance`/`memory` (frame_rate, vsync, draw_scale, crowd_density, traffic_density, vram etc.)
  - world: `suspect.fps_mode`, `suspect.draw_scale`, `suspect.crowd_density`, `suspect.traffic_density`
  - memory: `graphics.vram_limit`, `suspect.texture_thinning`, `suspect.vram_zones`, `graphics.card_budget`, `graphics.stream_budget`, `suspect.kept_textures_mb`, `suspect.inflate_cache_mb`, `graphics.low_memory`, `graphics.nvapi_cvv`
  - shaders: `graphics.prewarm_tier`
- `profilePanel()` — performance profiles (`engine::PROFILES`): select of profile keys (e.g. `current`, `balanced`, `quality`, `latency`, etc. from boot) with description; choosing writes all `config.experiments` keys for that profile (clears unset); custom mix shows "custom" disabled option; text lists keys.
- `vramPanel()` — VRAM panel: profile seg `auto` / `engine` / `custom` (descriptions), effective tier note (`vram_effective`, `boot.effective_tier`); when `custom`: `guard` switch, five number rows `target_pct` (0–100 % step 1), `kept_mips_mb`, `stream_budget_mb`, `card_budget_mb`, `inflate_cache_mb` (min 0 step 1); writes `config.vram.*`; profile change uses `saveAndReload`.
- Experiments panel: lists `boot.experiments` (engine EXPERIMENTS) each as a switch/choice; writes `config.experiments[key]`; Classic/legacy only.
- The engine selector itself lives on `play`; `performance` shows engine-context tabs through the garage frame.

### 3.6 `boost` (Present in rail group Performance; `PAGES_TOOLS.boost` in boost.js)

Title "Boost"; subtitle; polls `boost_look {set}` every 3000 ms while page visible and no game running.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| RAM gauge | gauge with free/total GB + marked sum | `v.ram.total_mb/free_mb`; text "free of total"; note marked GB | — | `boost_look` |
| VRAM gauge | gauge with free/total and card name | `v.vram`/`boot.pc.card`, shared memory note | — | `boost_look` |
| Summary figures | 3-4 stats | An amount GB (one decimal, or MB under 0.1 GB), e.g. reclaimable memory, processes, marked | — | `boost_look` |
| Short list / processes list | rows with checkbox per process/app | Each row: name, memory size, "can be closed" state; checked = selected to close; disabled if protected (`cannot`) | none checked | local selection |
| Protected/kept list | collapsible details | Apps that will not be touched; each shown without checkbox | collapsed (`BOOST.kept=false`) | local |
| Close selected (Boost) button | primary button (`bo_go`) | Disabled while busy, while the game is open, or when no closable process is selected; on click calls `boost_free`; progress state; toast result | — | `boost_free` |
| Refresh/error state | note/empty | No data (`bo_nodata`), error via attempt toast | — | `boost_look` |
| Post-close toast | toast | Result text from program: late/enough/nothing/got RAM/VRAM with ask count etc. | — | `event boost` / `boost_free` response |
| Settings (set) | optional `set` argument on `boost_look` | Backend settings object (mode/thresholds) persisted by the Boost backend; sent when present, otherwise `null` | — | `boost_look {set}` |

While game is open the page is not polled; the `boost-rest` event lets the stage release its canvas; the Boost task takes effect on the next PLAY (`boost_play_now`) or immediately through `boost_free`.

### 3.7 `mods`

`PAGES.mods`; `S.boot.mods = {mods[], elsewhere[], also[], beside[], before[], menu, unlocker}`.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Drop zone (`modsZone`) | large click/drag zone | Accepts `.zip`, `.pak`, `.ucas`, `.utoc`, `.dll`, folder (drag/drop). Opens file/folder picker on click (two buttons: zip/folder). First time explains mods go into loader; `localStorage['vs.mods.picked']` remembers. | — | `mods_add_look {paths, base}` (look first; nothing copied until confirm) |
| Pending mod card (`modsCard`) | panel `#mods-given` | Shows mod name, file count, detected replacements/kept/scripts, skipped groups; base-folder selection buttons if multiple candidate folders (`g.bases`); warnings for loader/old menu; "Put mod in" (`mo_put`) → | — | `mods_add {paths, base, replace}`, confirms replace if conflicts (`mods_replace`/`mods_choose`), batch loop |
| Result list (`modsSaid`) | status list | One line per dropped mod: added / skipped / error; close button | — | `S.given` |
| Mod list | panel of rows (`modRow`) | Each: name, state hint (last run loaded/failed/handed with reason, off), missing-files warning, enable switch, Remove (danger confirm), focused row `data-focus` | switches on | `mods_set {id,on}`, `mods_remove {id}` |
| Refresh | quiet button in list header | Reloads boot/mods | — | `reload` |
| Guide | collapsible `<details>` (`mo_guide`) | 4 steps; open when list empty or toggled | open when no mods | local `S.guide` |
| Mods from other versions (`elsewhere`) | row per tag | Lists mods in another engine version's folder; "Bring" button | — | `mods_bring {tag}` |
| Mods also in other engine (`also`) | info rows | Shows mods also present in the other engine folder + path | — | `boot.mods.also` |
| MFG Unlocker status row | row + button to `nvidia` | Shown Classic only when unlocker present/used; last state | — | `boot.mods.unlocker` |
| Old menu panel (`oldMenuPanel`) | row + switch/button | When an earlier launcher wrote a menu into Classic: shows status, turns it off (`old_menu {tag,on}`) | — | `old_menu` |
| Native keys panel (`nativeKeysPanel`) | panel with fieldset | Shown Native ≥ 3.2.0: rows from `native_options`: `mod_keys` switch, `f10_key` switch, `pc_controls` choice (`truekeys`/`suspect`/`external` localized); disabled while game busy or options running | per Native view | `native_options_change` |
| Start without mods (`cleanPanel`) | row + button | Starts game skipping mods | — | `clean_do` → play, then `doPlay` with clean |
| Native `winmm` beside notice | row | Lists files beside the Native engine (`winmm.dll`, etc.) that clean start skips | — | `boot.mods.beside` |

### 3.8 `bench`

`PAGES.bench`: for Native returns only VIrage; for Classic/Toml: VIrage panel first, note, form, then saved benchmark plans (`bench_list` → `benchPanel`), or empty state "no plans".

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| **VIrage** (`virageParts`) | — | — | — | — |
| Engine | seg/select `vgForm.engine` | `classic` / `native` (whichever runnable; default native if available else classic) | native if Native/unavailable Classic else classic | local `vgForm` |
| Console | seg `series-s` / `series-x` | Series S or Series X | `series-s` | local |
| Kind | seg | `quick`, `portwatch`, `full` (labels `vg_k_*`; PortWatch) | `quick` | local |
| Size | select | Series S: 1280×720 / 1920×1080; Series X: 2560×1440 / 3840×2160 | first per console | local |
| Level/graphics preset | select (from port.json "settings") | Options per VIrage settings labels (`VIRAGE_SETTINGS` map: console, render_width/height, output_width/height, upscaler, etc.) | first | local |
| Chosen options | controls per `port.json` setting | Value set offered for level | — | local `vgForm` |
| Start | primary button `vg_start` | Disabled with reason (`why`) | — | `virage_start {…}` |
| Run status | `vg-status` / list | Active run name, console·kind·engine, % progress, steps; cancel button | — | `virage_status` events, `virage_cancel` |
| Run result | panel | Pass/fail per check with reasons (`virageReason`), facts, report | — | `virage_report` |
| Export | button | Exports report bundle; exported file list panel `vg-exported` | — | `virage_export {id}` |
| Remove run | button | Confirms | — | `virage_remove` |
| Run history | list from `virage_list` | Each run console·kind·engine, result | — | `virage_list` |
| Form fixture names | text | Display name for report | — | local |
| **Bench plan builder** | — | — | — | — |
| Kind | seg | `option` (one option A/B), `profile` (profile A/B) | option | `S.form` local |
| Option / profile | select | For TOML: filtered rows with `variable` excluding groups monitor/controller; profiles list for legacy/classic | first row / first profile | local |
| A / B values | select/seg/text | Per option choices (or `word` for profile); A/B can be left default | — | local |
| Engine A / Engine B | select | Installed engine tags, `tags[0]`, `tags[1]||tags[0]` | first two | local |
| Order | select | `abba` (A/B/B/A) / `abab` | `abba` | local |
| Cache | select | `warm` / cold? default `warm` | `warm` | local |
| Rounds | number | 1..N | 1 | local |
| Skip (s) | number | seconds | 60 | local |
| Length (s) | number | seconds | 180 | local |
| Route | text | optional scripted route | empty | local |
| Name | text | save plan name | — | local |
| Save/Run | buttons | Saves plan or runs benchmark | — | `bench_save`, `bench_run` |
| Plans | panels | Each plan: settings summary, Run again, delete with confirm (`bench_remove`), last result | — | `bench_list`, `bench_run`, `bench_remove` |

Legacy non-TOML bench form uses the game's own option set (`benchForm`). TOML bench form ("Later engines") filters to `variable` rows and shows A/B word controls.

### 3.9 `pc`

`PAGES_TOOLS.pc`; order: notices (if any) then PC panel, or PC panel then notices.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| PC summary (`pcPanel`) | panel | GPU card name, VRAM, RAM, CPU, OS, driver, tier, budget/free figures, hybrid note | — | `boot.pc` |
| Notices panel | list rows | Each Windows setting notice (`code`, text with value, level dot), optional Open Windows button | — | `pc_notices`, `open_windows_page {which}` |
| Pagefile panel | panel, conditionally shown | Shows pagefile status ok/low, current drive/commit MB/wanted MB, full-volume warning; Fix button (confirm) or Open Windows page | — | `pagefile_state`, `pagefile_fix {shown}`, `open_windows_page {which:'page_file'}` |
| Driver profile panel | panel (Classic only) | Shader heap profile check: status text; "Set profile" button; open NVIDIA/Windows page implicitly | — | `driver_profile` |
| Large pages panel | panel | Status (ready/missing/granted/admin_start), note; "Allow large pages" button confirms then runs elevation flow | — | `large_pages_state`, `large_pages_allow` |
| Empty state | — | "Nothing to look at" when all queries fail | — | — |

### 3.10 `saves`

Classic = active list; other engine's saves shown as bring row.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Current saves panel | panel `Saves now · <engine>` header with "Start over" | Rows: slot name, modified date/time, size bytes, Delete (danger confirm) | — | `saves_list {native}`, `saves_do {native, what:'delete_slot', id}`, `saves_do {what:'start_over'}` |
| Empty state | panel | Message no saves + copies; still shows keys/other | — | — |
| Other engine saves (`other`) | row panel | Text: version tag, count/first modified date, "Bring" button (confirm if slots exist) | — | `saves_do {what:'bring'}` |
| Copies panel (`copiesPanel`) | list of saved copies | Each: name, kind/tag, created date/when, slot count; Restore/Use button (confirm), Delete (confirm); copy failure line if any | — | `saves_list`, `saves_do {what:'restore'|'delete_copy'}` |
| Keep copy | primary button (disabled when no slots) | Prompt for name (`dialog input`, default empty, max 48?) → creates named copy | — | `saves_do {what:'keep', id:name}` |
| Import ZIP | quiet button | File picker `.zip` → import | — | `saves_do {what:'import', id:path}` |
| Import folder | quiet button | Directory picker | — | `saves_do {what:'import', id:path}` |

(Exact `saves_do` `what` tokens: `start_over`, `keep`, `restore`, `import`, `bring`, `delete_slot`, `delete_copy`; the backend switches on them.)

### 3.11 `achievements`

Classic/TOML page (`PAGES_TOOLS.achievements`); page uses `achievements_list` and the `achievements.*` option sections if `S.view` exists.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Summary | panel header | Unlocked `x / total`, Gamerscore `x / max`, progress bar | — | `achievements_list` |
| Filter | seg | All / Unlocked / Remaining (`''`, `done`, `left`) | all | local `S.trophies` |
| Achievement rows | list | Each: title (hidden as secret when `hidden && hide_secrets && !unlocked`), tier tag, imported tag, description, gamerscore, progress bar/percent or unlocked date, count/max for multi-part | — | `achievements_list` |
| Notifier / own catalog notes | paragraph | Platform notifier status and own catalog detection notes | — | response fields |
| Options (`achievements.notices`) | option panel | `achievements.position` choice (top_center/top_right/bottom_center/bottom_right), `achievements.sound` switch, `achievements.volume` range 0–100 step 5 %, `achievements.hide_secrets` switch | top_center, on, 50, on | `settings_change` / MORE table |
| Import | panel | Buttons: Find automatically (`ach_find`), Choose file (file picker), Choose folder (directory picker) | — | `achievements_import {path}` |
| Reset | quiet danger button | Confirm then resets achievements | — | `achievements_reset` |
| Broken store | bad callout | Shown when `a.broken` | — | `achievements_list` |
| Empty | empty state | "Nothing listed" | — | — |
| Hidden check | — | Secret achievements obey `config.achievements_hide_secrets` option | on | option value |

For SUSPECT NATIVE: page not in NATIVE_PAGES; `CLASSIC_ONLY` → classic-only note.

### 3.12 `storage`

`PAGES.storage`: shader cache panel, VIrage storage, saves/settings paths, backups, driver cache.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Shader cache panel (`cachePanel`) | panel by parts | Shows each cache part (engine pipeline caches, driver shaders, etc.) with size and per-part Clear (confirm); "left" part if orphaned; total + free disk note; Clear all (confirm); Move to folder (picker), Move beside engine, Reset to default (buttons per availability); folder path row + open | — | `shader_cache_state`, `shader_cache_clear {what}`, `shader_cache_move {folder}`, measure button redraws |
| Cache measuring | status | "Measuring…" before state arrives; error line with `errorText` | — | local `S.cache` |
| VIrage folder | row | Size, Delete (confirm) | — | `storage_do {what:'purge_virage'}` |
| Saves folder | row (`st_saves`, Classic only) | Path, exists/empty/size in bytes | — | `storage_state` |
| Settings file | row (`st_settings`) | Path to settings file (`suspect.toml` when TOML, else settings path); size note | — | `storage_state` |
| Backups panel | panel (Classic only) | Path row with Move (directory picker, saves `config.backups_dir`) and Open folder; Backup now (primary); Restore from ZIP (file picker, confirm) | `backups_dir=""` | `config.backups_dir`, `storage_do {what:'backup'|'restore', path}` |
| Driver cache | row | Clear (confirm, disabled while working) | — | `storage_do {what:'purge_driver'}` |
| Toast results | toast | "freed <bytes>" or done | — | — |

### 3.13 `versions`

`PAGES.versions`; update hub at top (repo link DKSus17/Suspect, channel seg Stable/Experimental, Check now button, error line), then update cards and version lists.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Channel | seg `stable` / `experimental` | Switches update channel; when changed, warns that engine compatibility may differ and asks; then saves `config.channel`, rechecks | `stable` | `switchChannel`, `save_config`, `checkUpdates` |
| Check for updates | button | Manual manifest fetch; disabled while busy; shows error toast/message | — | `checkUpdates` |
| Update state | line | Checking / last checked / error (`errorText`) | — | `releases` |
| Launcher card (`updateCard(true)`) | panel | Title "Launcher", current tag/`v_not_installed`, latest available tag + size; button `Install` / `Update` / `Restart` (launcher_update); notes if launcher older than required (`e_launcher_old`) | — | `launcher_update` |
| Engine card (`updateCard(false)`) | panel | Title "Engine", current tag or not installed, latest target tag, size (package + runtime split), shader note; button `Get` / `Update` / `Restart` (`engine_install`/`engine_update`/`engine_download`); unavailable/incompatible reasons | — | installRelease command; `runtime_bytes` |
| Local engine add | button | File/folder picker (zip archive/dir) to add an offline engine version | — | `engine_add_local {path}` |
| Installed versions list | rows | Each installed engine tag: version, chosen mark, size, "Use" (selects engine), delete version (danger confirm if possible); tags sorted | — | `localChange('engine_use'/'engine_remove')` (`engine_use`, `engine_remove`) |
| Native section | panel/row | Installed Native version tag and state; update only via `native_update` / card above; old marker | — | `native_update` |
| Older-engine note | hint | Classic-only note when Native active; Native is managed automatically | — | — |
| Download progress | progress bar + bytes/rate/ETA | Download state for launcher/engine/native with cancel if backend offers | — | `download` events |


### 3.14 `diag` (Diagnostics)

`PAGES.diag`; grouped under More → Tools.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Sessions table | table in panel | Columns: compare checkbox, When (`whenShort` + label), Engine, Real FPS, 1% low, Minutes, End state tag (bad for crash/gpu/error). Click row opens its details (`S.open = id`). | latest session open | `session_list` |
| Compare | checkbox per row | Pick up to 2 sessions (third selection evicts oldest); when 2 picked, `comparePanel` shows metric table A/B/change (%) with good/bad colouring and a settings-diff table (row for each differing option/legacy key) | none | `session_compare {a,b}` |
| Forget selected | quiet danger button | Appears when ≥1 picked; confirm; deletes sessions | — | `session_forget {ids}` |
| Session detail (`sessionPanel`) | panels | Header date · engine · end outcome + device error; three headline stats (Real FPS, 1% low, p95 ms); VRAM memory meter/percentage/state (ok/tight/over); advice list (`ad_*`); facts list (world FPS, presented FPS, 0.1% low, mean ms, p99 ms, prep ms, GPU ms, GPU wait ms, draws, shared MB, hitch count per 100); curve chart with hover tooltip (ms and FPS) from `session_curve`; share report panel: Copy report button, Save report ZIP, Save report with dump (confirm), `<pre>` report text. | — | `session_list`, `session_curve`, `report_text {id}`, `report_make {dump}` |
| Measure | switch (`measure`) | Toggle per-frame timing capture | on | `config.measure` |
| Dred | switch (`dred`) | Toggle force DRED every start | off | `config.dred` |
| Stable | row + button | Classic only: shows last stable restore timestamp (`stable_sub`) or none; "Go back" button runs `stable_restore` (toast on failure) | — | `stable_restore`, `boot.stable` |
| Log | panel | Shows current log filename; buttons "Read problems" (`log_problems`) and "Open logs folder"; reveals `<pre>` lines or "no problems" state | — | `log_problems`, `open_folder {which:'logs'}` |
| Empty state | panel | Shown when no sessions exist | — | — |

### 3.15 `news`

`PAGES.news`: reads `S.update?.manifest.news` (latest manifest). On open, marks seen: `config.news_seen = news[0].id` and refreshes nav dot.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| News entries | one panel per item | `n.title` heading (localised via `words`), `n.date`, body `<p>` preserving line breaks, max-width 72ch | — | manifest `news[]` |
| "What's here now" panel | checklist | 3 static ok items (`news_n1..n3`) describing current launcher features | — | static text |
| "On this PC" panel | checklist | 7 static items (`news_l7`, `news_l1..l6`; last is info level) about local data/version notes | — | static text |
| Empty | — | Only static panels when manifest has no news | — | — |

### 3.16 `settings`

Layout for TOML engines (`PAGES_TOML.settings`): `optionNews`, `launcherPanel`, `importPanel`, `start` section (if present), `quickPanel`, `addons` section, other TOML panels (sound etc.), `foldersPanel`, `aboutPanel`. For Native: no TOML option panels, but `launcherPanel` shows Discord row and Native add-on switches. For legacy: equivalent with legacy option sections.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Launcher panel | see §2.5 | language, game folder, classic skip intro, minimise, Native Discord, check updates, intro, reduced motion, UI quality | see §2.5 | `config.*` via `save_config` |
| Import panel (`importPanel` / `importNotHere`) | panel | Found external launchers list: source, version, how many options/files found; switches per candidate ("what it would change"); Show preview of differences; Apply import (confirm/danger); Result (brought/left lists, copies note); `import_seen`; on Native or unsupported engine shows `importNotHere` note instead | nothing applied | `import_find {asked}`, `import_look {source/folder, what}`, `import_use`, `config.import_seen` |
| Start section (`start`) | option panel | TOML rows: `graphics.movies` (intro movies), `suspect.discord_presence` | registry defaults | `settings_change` |
| Quick start (`quickPanel`) | panel | Desktop shortcut row (state path or "Make shortcut" → `shortcut_make`; existing → Remove `shortcut_remove`); Steam option row with Copy button copying `--play`; note about preparation for legacy engines | — | `shortcut_look`, `shortcut_make`, `shortcut_remove` |
| Add-ons (`addons` section / `addonsPanel`) | option rows | Classic: installed tag or "not detected" per add-on with folder hint and licence note ("nothing here checks a licence"); Native: switch per add-on (config `native_addons[key]`), state text includes packaged ownership prompt if not installed | installed detected automatically; Native switches reflect package present | `addons.*` options (Classic), `config.native_addons` (Native) |
| Sound section | option panel | `suspect.audio_output` (output device selection) | registry default | `settings_change` |
| Other sections | option panels | Every remaining TOML option grouped under `settings` page sections (see Appendix A; `GROUP_PAGE` maps `game`/`before_start` groups here) | — | `settings_change` |
| Folders panel | see §2.5 | Home, Logs, Reports, Screenshots + rename launcher | — | `open_folder`, `launcher_rename` |
| About panel | text | three localised paragraphs + version line | — | static |
| Option news (`optionNews`) | callouts | Notices about new/changed options since last version (engine view's `news` list) | — | `S.view.news` |

### 3.17 `controls`

`PAGES_TOML.controls` → `optionPage('controls', {below:{keyboard: keysPanel()}})`. Sections:
- `keyboard`: `controls.kbm_enabled`, `controls.preset`, `controls.keyboard_driving`, `controls.mixed_input`, `controls.prompts`, `suspect.native_*`
- `camera`: `controls.first_person`, `controls.first_person_fov`, `controls.pad_first_person`
- `controller`: `controls.ds_*`, `suspect.ds_*`
- `sticks`: `suspect.left_stick_*`, `suspect.right_stick_*`
- `pad`: `suspect.pad_*`

Below the `keyboard` section, `keysPanel()`:

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Default keys | row with buttons | "Undo key changes" button when `view.undo[1]` contains `controls.preset` or `controls.bindings.*`; "Default keys" button (danger confirm) resets `controls.preset` only | Classic preset (PC keys offered via `PC_KEYS`: `controls.preset=classic`, `controls.keyboard_driving=on`) | `settings_undo`, `settings_reset {ids:['controls.preset'], every:false}` |
| Old keys (1.x) | row | When `view.old_keys` present: explains whether 1.x key layout was read, whether moved by game's own setting and if whole; buttons to bring old defaults/classic layout (danger confirm): shown variants `Bring old keyboard layout` / `Bring old controller layout` when following, otherwise one `Bring old keys` | — | `old_keys_bring {pad:'default'|'classic'}` |

For Native: `controls` page is Classic-only (classic note). Native exposes the three keys in Mods → Native keys panel instead.

### 3.18 `overlay`

`PAGES_TOML.overlay`: sections:
- `monitor`: `suspect.monitor`, `suspect.monitor_*` (corner, opacity, scale, gpu, cpu, etc. — see OWN table)
- `interface`: `ui.language`, `suspect.menu_key`, `suspect.compare_key`, `ui.pad_chord`, `ui.reduce_motion`

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| F9 monitor mode | switch/choice | `off` / `compact` / `advanced` / `developer` (per OWN row; each press on F9 cycles in-game) | off | `suspect.monitor` (env `SUSPECT_F9_MODE`) |
| Monitor position | choice | corner values (top-left, top-right, bottom-left, bottom-right) | top-left | `suspect.monitor_corner` |
| Background opacity | choice | 50 / 60 / 70 / 85 / 95 / 100 % | 85% | `suspect.monitor_opacity` |
| Monitor size | choice | 75 / 100 / 125 / 150 / 200 % | 100% | `suspect.monitor_scale` |
| Show GPU / CPU etc. | switches | on/off per monitor component rows in OWN | on where listed | `suspect.monitor_*` |
| UI language | choice | game UI language values | engine default | `ui.language` |
| Menu key | choice | allowed menu hotkeys; cannot equal the monitor key | F10 | `suspect.menu_key` |
| Compare key | choice | compare hotkey (modifier/key); cannot collide with menu/monitor keys | F3 (per OWN row default) | `suspect.compare_key` |
| Pad chord | choice | controller chord options for menu | — | `ui.pad_chord` |
| Reduce motion (game UI) | switch | on/off | engine default | `ui.reduce_motion` |

All rows use the standard TOML row semantics (`settings_change`); page Reset resets all overlay ids. For Native: `overlay` is Classic-only (classic note).

### 3.19 `options` (All options)

`PAGES_TOML.options`: every engine option in one searchable list plus variables.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Search `#o-find` | text input, maxlength unbounded, `placeholder` "Find an option…" | Filters rows live (accent/case/underscore-insensitive, terms AND, matches id/label/section/keywords); focuses field without redraw | `""` | local `S.find`; `filterOptions` |
| Filter seg | seg | All / Changed only | All | local `S.only` |
| Count `#o-count` | status text | "<n> options" / singular, "no match", "no changes" | — | derived |
| Undo / Reset all / Open file | buttons | Undo last change (label describes what, e.g. "Undo X", "Undo preset…", "Undo many (N)"); Reset all (danger confirm → `settings_reset {every:true}`); Open file (reveals settings file in Explorer) | — | `settings_undo`, `settings_reset`, `settings_file_show` |
| Show raw fields | switch (`raw`) | Reveals `raw_block.*` rows (also shown if already set) | off | local `S.raw` |
| Section panels | one per page/section | Headings `<Page> · <section>` when section name not already unique; rows are standard option rows | — | `S.view.rows` |
| Variables (`variablesPanel`) | collapsible details, open when variables exist | Lists current env var overrides `name value` with Remove button; add row: name input maxlength 80 placeholder `SUSPECT_…`, value input maxlength 1024, Add button (ignores empty name) | no vars | `settings_variable {name, value|null}` |
| Option news | callouts | New/changed option notices (`optionNews`) | — | `S.view.news` |

For Native: Options page is Classic-only; Native has its own pages with raw rows under each page's `raw` section.

### 3.20 `presets`

`PAGES_TOML.presets`: share code panel, built-in presets, own presets, extra option sections, copies (snapshots), brought panel.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Share code panel (`sharePanel`) | panel | "Copy this settings code" button (`share_make` → clipboard + shown), textarea/input for pasting another player's code (`Look at code` look button), `share_look {text}` result: changes count → each option `now → then` (max 40 then more), kept list, unknown count, Apply (primary, disabled while running) / OK-Cancel; code max length 4096 | — | `share_make`, `share_look`, `settings_change` (Apply) |
| Built-in presets | panel rows | Each engine preset (`view.presets` kind builtin, e.g. `ps5_pro`, `series_x`, `series_s`, `low_spec_8gb`, `high_end_pc`, `low-end`, `performance`, `best_picture`): name, description, "Apply" or "In use" (disabled) | — | `preset_apply {name}` |
| Own presets | panel rows | User presets saved as TOML: name, option count, Apply, Delete (confirm); buttons "Save preset" (prompt name → `preset_save`), "Import TOML" (file picker → `preset_import`), "Export TOML" (save dialog default Suspect.toml → `preset_export`); empty note when none | — | `preset_save`, `preset_import`, `preset_export`, `preset_forget` |
| More built-in rows | panel | `sectionsOf('presets')` rows excluding `meta.profile` (e.g. experimental presets / other registry options landing here) | — | `settings_change` |
| Copies (snapshots) | panel | "Make a copy" button prompts for note → `snapshot_make`; list of copies: when made, kind tag (manual/auto/pre/before names), note, count of differences or "same as now"; details expandable diff list; Use/Restore (confirm, disabled when no differences or running) → `snapshot_restore`; Delete (danger confirm); empty note | — | `snapshots_list`, `snapshot_make`, `snapshot_restore`, `snapshot_remove` |
| Brought panel | collapsible details | What came from earlier engines' settings once: left behind list with reasons, brought list, copies note | collapsed | `S.view.brought` |

### 3.21 `community`

`PAGES.community`: static/share panel.

| Control | Widget | Options / range | Default | Backing key / action |
|---|---|---|---|---|
| Join community | row with button | "Fluxer" marked button (icon cloned from footer) | — | `open_link {which:'fluxer'}` |
| Share report | row with button | "Copy report text" (copies `report_text` for no session) | — | `report_text {id:null}`, clipboard |
| Report preview | `<pre>` | Preview of the report text users can paste when asking for help | — | `report_text` |

---

## 4. Engine option tables (per-page landing)

The rows below are generated from the engine tables and rendered on the pages listed. Group mapping fallback (`GROUP_PAGE`): `graphics→graphics`, `display→display`, `controls→controls`, `overlay→overlay`, `experimental→graphics`, `before_start→settings`, `advanced→graphics`, `achievements→achievements`, `monitor→overlay`, `game→settings`, `performance→performance`, `ray_tracing→graphics`, `controller→controls`, `picture→graphics`, `memory→performance`. Unlisted groups land on `options` → "more". A row is hidden on its page when `offered(row)` is false (choice with fewer than 2 choices and non-empty default) or filtered by `offered.rs`/`LEFT_OUT` (marked `**` in Appendix A).

Standard option-row behaviour (TOML):
- Widget selection by `row.kind`: `switch` → checkbox switch (on = `"on"`/`"hardware"`, off = `"off"`); `choice` → segmented buttons when ≤4 words and labels fit 450 px, else `<select>`; `number` (`int`/`float`) → slider when `(max−min)/step ≤ 120`, else numeric input, with unit suffix; `text` → text input `maxlength=512`; `display.monitor` → custom select of primary + monitors (`\\.\DISPLAYn (WxH)`).
- Row styling: `.set` when value differs from default; notes show default refusal, override, no-effect, blocked reason, in-game value ("as in the game" when unset, "game profile"/"now: X" when set), and card-specific hints (FG tier, neural-driver note).
- Change: `settings_change {changes:[{id, value}]}`; value `null` when equal to default (except add-on switch rows, where a found game file is on when key absent). A layout choice `controls.preset` first marks `keys_told`. Row with `variable` also exports env var; page Reset sends `settings_reset {ids, every:false}`; Undo stack (`settings_undo`) restores previous values/preset/import.
- Running engine: `S.view.running` disables editing with a callout "engine is running" (live-applied rows still queue as configured; restart rows warn).

### 4.1 TOML landing summary

| Page | TOML sections (order) |
|---|---|
| graphics | suggested panel, picture cards, FSR provider, OptiScaler, then `picture`, `detail`, `shadows`, `rt`, `effects`, `fixes`, `raw` |
| display | `screen`, `limits`, `hdr` |
| nvidia | gives panel, capabilities, NVIDIA files, `upscaling`, `fg` (+ MFG Unlocker row under fg), `latency`, `neural`, driver profile, XeSS |
| performance | `world`, `memory`, `shaders`; plus profile panel, VRAM panel, experiments panel |
| controls | `keyboard` (+ keys panel), `camera`, `controller`, `sticks`, `pad` |
| overlay | `monitor`, `interface` |
| achievements | `notices` (MORE table) |
| settings | `start`, `sound`, `addons`, plus any `game`/`before_start` groups; launcher/folders/about/quick/import panels |
| options | every section of every page + `more` + variables |
| presets | `presets` (`meta.profile`), `more`; share/copies panels |

### 4.2 SUSPECT NATIVE landing summary

Native pages (`native-settings.js`) render sections over the Native INI/menu rows (Appendix B), in page order `NATIVE_PAGES`, with a header, profile cards on graphics (`nativeProfile` — picture-mode/profiles), running callout, optional `raw` toggle (shows all rows incl. untested), and `nativeFilesPanel` at the bottom of graphics (files needed: DLSS/FSR/XeSS model files, fetch buttons).

| Native page | Sections (order) |
|---|---|
| graphics | `picture`, `detail`, `shadows`, `rt`, `effects`, `camera`, `raw` |
| display | `screen`, `limits`, `hdr` |
| nvidia | `upscaling`, `fg`, `latency`, `neural` |
| performance | `world`, `memory`, `start` |

Native change path: `native_options_change {changes:[{key, value}]}`; reset: `native_options_reset`; live restart flags; rows gated by `Need` (GPU capability) and `At` (`INI` writable, `Menu` view-only, `Untested` hidden unless raw). `native-settings.js` `nativeWord()` renders values through `native-words.js`; keys use `nativeOption(key)` labels in current language if provided by `native-words.js` (fallback key).

---


### Appendix E — Per-option environment variables (extracted from Appendix A)

The **Backend / env** column of Appendix A names the engine variable for rows in REGISTRY, and the **Env** column names it for OWN rows (`Some("SUSPECT_…")` in source). A row's env variable, when set in the process environment, overrides the option value; the Options → Variables panel writes additional variables of the same form via `settings_variable`.

Common variables visible in the tables: `SUSPECT_F9_MODE` (monitor), `SUSPECT_HDR`, `SUSPECT_HDR_AUTO`, `SUSPECT_HDR_TONEMAP`, `SUSPECT_HDR_PEAK_NITS`, `SUSPECT_UPSCALER`, `SUSPECT_UPSCALER_SCALE`, `SUSPECT_DLSS_PRESET`, `SUSPECT_TEXTURE_DETAIL`, `SUSPECT_TEXTURE_BIAS`, `SUSPECT_RT_ULTRA`, `SUSPECT_ULTRAWIDE`, `SUSPECT_ANISOTROPY`, `SUSPECT_CROWD_DENSITY`, `SUSPECT_TRAFFIC_DENSITY`; the complete list is the Backend/env column of A.1 and Env column of A.3.

### Appendix F — Source trace map

| Topic | Source |
|---|---|
| Page order, rail, garage groups, dispatch, page visibility | `launcher/ui/app.js` (ORDER ~2416, TOML_ONLY ~2418, NEEDS_ENGINE ~2420, CLASSIC_ONLY ~2423, RAIL/MORE/garageGroups ~2428–2520, PAGES ~826–2413) |
| Title bar, nav, music, global state | `launcher/ui/app.js` (~1–310, ~2414–3033), `launcher/ui/index.html` |
| TOML option widgets, page sections, quick options, panels | `launcher/ui/settings.js` (OPTION_PAGES 11–55, QUICK_OPTIONS 60–65, optionControl 170–204, optionEditor 304–342, PAGES_TOML 388–559) |
| Native option pages | `launcher/ui/native-settings.js`, `native-words.js`, `launcher/src-tauri/src/native_settings.rs` |
| Tools pages (pc, achievements, storage, MFG, clean) | `launcher/ui/tools.js` |
| Boost | `launcher/ui/boost.js`, `boost-words.js` |
| Picture modes, prepare flow, share codes, import | `launcher/ui/picture.js`, `prepare.js`, `share.js`, `import.js` |
| Config schema and defaults | `launcher/src-tauri/src/home.rs` (Config ~140–260, VramChoice, DEFAULTS_ROUND=3) |
| Engine option tables | `engine/crates/suspect-settings-core/src/registry.rs` (REGISTRY 110 raw incl. 76 raw_block), `own.rs` (OWN 66), `presets.rs`, `launcher/src-tauri/src/settings.rs` (MORE 6) |
| Classic legacy rows | `launcher/src-tauri/src/options.rs` (ROWS 49), `engine/src/options.rs` |
| Update manifests / channels | `launcher/src-tauri/src/updates.rs`, `updates/*`, manifest in boot `update` |

## Appendices — engine option tables and command surface

### Appendix A — Classic TOML engine options (`suspect.toml`, `settings_view`)

Every row below is emitted by the engine tables and rendered by the launcher as a dynamic option row (`o-line`). The **Group/Page** column is the engine `group` mapped by `GROUP_PAGE` to a launcher page unless an explicit `OPTION_PAGES` entry claims its id (that mapping is in the per-page sections). `Kind/values` is the widget: `switch` renders a checkbox, `choice` renders a segmented control when ≤4 words fit, else a `<select>`, `number` renders a slider when `(max-min)/step <= 120` else a numeric input with unit, `text` renders a text input (maxlength 512). Rows marked `**` are filtered out by `offered.rs` / `LEFT_OUT` and are not shown.

#### A.1 REGISTRY (`suspect-settings-core/src/registry.rs`)

| id | Label | Kind / values | Default | When | Tab / Tier / Surface | Backend / env |
|---|---|---|---|---|---|---|
| meta.profile | Graphics preset | custom, ps5_pro, series_x, series_s, low_spec_8gb, high_end_pc, best_picture, low-end, performance, restore | custom | Restart | Graphics / Standard / Both | Engine(graphics_preset) |
| graphics.upscaler | Upscaler | off, dlss, fsr, dittosr, xess | dlss | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_UPSCALER) |
| graphics.upscaler_mode | Upscaling quality | native, ultra-quality, 70%, quality, balanced, perf, ultra-perf | quality | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_UPSCALER_SCALE) |
| graphics.dlss_preset | DLSS model preset | default, j, k, l, m | default | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_DLSS_PRESET) |
| graphics.ray_reconstruction | Ray Reconstruction | switch (off/on) | off | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_UPSCALER) |
| graphics.rr_mode | Ray Reconstruction quality | default, native, quality, balanced, perf, ultra-perf | default | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_DLSS_RR_SCALE) |
| graphics.fg_camera | FG camera mode | projection, synced, real | projection | Restart | Graphics / Standard / Both | Engine(SUSPECT_FG_CAMERA) |
| graphics.fg_backend | Frame generation backend | auto, off, dlss_streamline, dlss_ngx, fsr, xess, mvfg | auto | Restart | Graphics / Standard / Both | Engine(SUSPECT_FG_BACKEND) |
| graphics.fg_multiplier | Frame generation multiplier | off, 2x, 3x, 4x, 5x, 6x | off | FrameReset | Graphics / Standard / Both | Engine(SUSPECT_FRAME_GENERATION) |
| graphics.latency_mode | Latency mode | off, reflex, reflex_boost, frame_warp | reflex | Live | Graphics / Standard / Both | Engine(SUSPECT_REFLEX) |
| graphics.sharpening | Sharpening | 0.0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0 | 0 | Live | Graphics / Standard / Both | Engine(SUSPECT_SHARPENING) |
| graphics.sharpen_mode | Sharpening mode | nis, cas, rcas | cas | Live | Graphics / Standard / Both | Engine(SUSPECT_SHARPEN_MODE) |
| graphics.texture_detail | Texture detail | full, 1 level down, 2 levels down | full | Live | Graphics / Standard / Both | Engine(SUSPECT_TEXTURE_DETAIL) |
| graphics.texture_bias | Texture LOD bias | auto, nyquist, crisp, 0, 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2 | auto | Live | Graphics / Standard / Both | Engine(SUSPECT_TEXTURE_BIAS) |
| graphics.rt_ultra | Ray tracing quality | off, auto, crisp, max, raw, rr | off | Restart | Graphics / Standard / Both | Engine(SUSPECT_RT_ULTRA) |
| graphics.motion_blur | Motion blur | switch (off/on) | on | FrameReset | Graphics / Standard / Both | block(0x56C, BlockKind::Bool) |
| graphics.depth_of_field | Depth of field | switch (off/on) | on | Live | Graphics / Standard / Both | Engine(SUSPECT_DOF) |
| graphics.vignette | Screen vignette | switch (off/on) | on | Live | Graphics / Standard / Both | Engine(SUSPECT_VIGNETTE) |
| graphics.aim_vignette | Aim vignette | switch (off/on) | on | Restart | Graphics / Standard / Both | Engine(SUSPECT_AIM_VIGNETTE) |
| graphics.heatwave | Heatwave | switch (off/on) | on | Restart | Graphics / Standard / Both | Engine(SUSPECT_SKIP_PIPELINES) |
| graphics.view_distance | View distance | 0.75, 1.0, 1.25, 1.5 | 1 | Restart | Graphics / Standard / Both | Engine(SUSPECT_LOD_SCALE_DEFAULT) |
| graphics.soft_shadows | Soft shadows | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x5AC, I32) |
| graphics.lod_scale | Object detail distance | LOD_SCALE | default | Restart | Graphics / Standard / Both | block(0x524, F32) |
| graphics.aniso_16 | 16x anisotropic filtering | switch (off/on) | on | Restart | Graphics / Standard / Both | Engine(SUSPECT_ANISO_16) |
| graphics.hair_tile_shadows | Hair tile shadows | switch (off/on) | on | Restart | Graphics / Standard / Both | Engine(SUSPECT_HAIR_TILE_SHADOWS) |
| graphics.tree_tessellation | Tree tessellation | switch (off/on) | off | Restart | Graphics / Standard / Both | block(0x5CC, BlockKind::Bool) |
| graphics.rr_rt_blend | RR ray tracing blend | off | off | Restart | Graphics / Standard / Both | Engine(SUSPECT_RR_RT_BLEND) |
| graphics.directional_shadow_quality | Sun shadow quality | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x4A0, I32) |
| graphics.local_shadow_quality | Local shadow quality | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x4B8, I32) |
| graphics.volumetrics_quality | Volumetrics quality | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x4D8, I32) |
| graphics.reflection_quality | Reflection quality | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x4C4, I32) |
| graphics.water_quality | Water quality | INHERITED_QUALITY | default | Restart | Graphics / Standard / Both | block(0x4DC, I32) |
| graphics.card_budget | Video memory budget | int(0, 65536, 1, MB) | 0 | Restart | Graphics / Standard / Both | Engine(--card-budget) |
| graphics.scaling_mode | Title render scale | choice default, 1/1, 1/2, 2/3, 3/4, 4/5, 5/6, 7/8, 9/10, 11/12, 14/15, 29/30 | default | FrameReset | Graphics / Standard / Both | block(0x594, I32) |
| graphics.taa | Temporal anti-aliasing | choice default, 0, 1, 2 | default | FrameReset | Graphics / Standard / Both | block(0x4CC, I32) |
| display.gamma | Gamma | int(0, 30, 1, ) | 15 | Live | Graphics / Standard / Both | block(0x490, U32) |
| graphics.stream_budget | Texture streaming budget | int(0, 65536, 1, MB) | 0 | Restart | Graphics / Standard / Both | Engine(--stream-budget) |
| graphics.motion_blur_scale | Motion blur strength | 0.25, 0.5, 0.75, 1.0, 1.5, 2.0 | 1 | Live | Graphics / Standard / Both | block(0x574, F32) |
| graphics.nvapi_cvv | CPU-visible video memory | default, off, on | default | Restart | Graphics / Standard / Both | Engine(SUSPECT_CVV) |
| graphics.motion_blur_limit | Motion blur limit | 4.0, 8.0, 12.0, 16.0, 24.0, 32.0 | 16 | Live | Graphics / Standard / Both | block(0x570, F32) |
| display.resolution | Resolution | choice match_monitor, output_size(5120x2160, 5120, 2160), output_size(3840x2400, 3840, 2400), output_size(3840x2160, 3840, 2160), output_size(5120x1440, 5120, 1440), output_size(3840x1600, 3840, 1600), output_size(3440x1440, 3440, 1440), output_size(2560x1600, 2560, 1600), output_size(2560x1440, 2560, 1440), output_size(3840x1080, 3840, 1080), output_size(2560x1080, 2560, 1080), output_size(1920x1200, 1920, 1200), output_size(1920x1080, 1920, 1080), output_size(1680x1050, 1680, 1050), output_size(1664x936, 1664, 936), output_size(1280x800, 1280, 800), output_size(1280x720, 1280, 720) | match_monitor | Restart | DisplayHdr / Standard / Both | block(0x654, BlockKind::Resolution) |
| display.window_mode | Window mode | borderless, fullscreen, windowed | borderless | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_DISPLAY_MODE) |
| display.frame_pacing | Frame pacing | manual, auto_vrr | manual | Restart | DisplayHdr / Standard / Both | Engine(SUSPECT_FRAME_PACING) |
| display.frame_rate | Frame rate cap | int(0, 1000, 1, fps) | 0 | Live | DisplayHdr / Standard / Both | block(0x660, U32) |
| display.vsync | VSync | switch (off/on) | off | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_VSYNC) |
| display.no_tearing | Disable tearing | switch (off/on) | off | Restart | DisplayHdr / Standard / Both | Engine(SUSPECT_NO_TEARING) |
| display.sync_interval | Sync interval | int(0, 4, 1, refreshes) | 0 | FrameReset | DisplayHdr / Standard / Both | block(0x664, U32) |
| display.background_fps | Background FPS | int(0, 240, 1, fps) | 30 | Restart | DisplayHdr / Standard / Both | Engine(SUSPECT_UNFOCUSED_FPS) |
| display.hdr | HDR output | switch (off/on) | off | Restart | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR) |
| display.hdr_auto | Automatic HDR detection | switch (off/on) | on | Restart | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR_AUTO) |
| display.hdr_tonemap | HDR tone mapping | vanilla, off, renodrt, renodx, psychov, aces, dice, reinhard | vanilla | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR_TONEMAP) |
| display.hdr_peak_nits | HDR peak brightness | int(0, 10000, 1, nits) | 0 | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR_PEAK_NITS) |
| display.hdr_paper_white | HDR paper white | int(80, 500, 1, nits) | 203 | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR_PAPER_WHITE) |
| display.exposure | Exposure (EV) | default, -2.0, -1.5, -1.0, -0.75, -0.5, -0.25, 0.0, +0.25, +0.5, +0.75, +1.0, +1.5, +2.0 | default | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_EXPOSURE) |
| display.hdr_brightness | HDR brightness | 0.25, 0.5, 0.55, 0.60, 0.65, 0.70, 0.75, 0.80, 0.85, 0.90, 0.95, 1.0, 1.05, 1.10, 1.15, 1.20, 1.25, 1.30, 1.35, 1.40, 1.45, 1.50, 1.55, 1.60, 1.65, 1.70, 1.75, 1.80, 1.85, 1.90, 1.95, 2.0, 2.5, 3.0, 4.0 | 1 | Live | DisplayHdr / Standard / Both | Engine(SUSPECT_HDR_BRIGHTNESS) |
| controls.kbm_enabled | Keyboard and mouse | switch (off/on) | on | Live | Controls / Standard / Both | Engine(SUSPECT_CONTROLS) |
| controls.keyboard_driving | Keyboard driving | switch (off/on) | off | Live | Controls / Standard / Both | Engine(keyboard_driving) |
| controls.mixed_input | Mixed input | switch (off/on) | on | Restart | Controls / Standard / Both | Engine(SUSPECT_MIXED_INPUT) |
| controls.prompts | Button prompts | auto, xbox, playstation, steam, keys | auto | Live | Controls / Standard / Both | Engine(SUSPECT_PROMPTS) |
| controls.preset | Keyboard and mouse preset | default, classic, vodka, custom | default | Live | Controls / Standard / Both | Engine(control_preset) |
| controls.first_person | First person | switch (off/on) | off | Live | Controls / Standard / Both | Engine(first_person) |
| controls.pad_first_person | First-person shortcut | square_dpad_down, off, stick_clicks, steam_grip | off | Live | Controls / Standard / Both | Engine(SUSPECT_PAD_FIRST_PERSON) |
| controls.ds_haptics | DualSense haptics | switch (off/on) | on | Live | Controls / Standard / Both | Engine(SUSPECT_DS_HAPTICS) |
| controls.ds_ps5_feel | DualSense PS5 feel | auto, on, off | auto | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_PS5_FEEL) |
| controls.ds_haptics_gain | DualSense haptics gain | int(-12, 12, 1, dB) | 0 | Restart | Controls / Standard / Both | Engine(SUSPECT_HAPTICS_GAIN_DB) |
| controls.ds_triggers | DualSense adaptive triggers | switch (off/on) | on | Live | Controls / Standard / Both | Engine(SUSPECT_DS_TRIGGERS) |
| controls.ds_trigger_strength | DualSense trigger strength | int(0, 100, 1, %) | 100 | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_TRIGGER_STRENGTH) |
| controls.ds_trigger_rumble | DualSense trigger rumble | switch (off/on) | on | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_TRIGGER_RUMBLE) |
| controls.ds_speaker | DualSense speaker | switch (off/on) | on | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_SPEAKER) |
| controls.ds_speaker_gain | DualSense speaker gain | int(-12, 12, 1, dB) | 0 | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_SPEAKER_GAIN_DB) |
| controls.ds_police_radio | DualSense police radio | switch (off/on) | on | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_POLICE_RADIO) |
| controls.ds_lightbar | DualSense lightbar | switch (off/on) | on | Restart | Controls / Standard / Both | Engine(SUSPECT_DS_LIGHTBAR) |
| controls.ds_touchpad_map | DualSense touchpad map | switch (off/on) | on | Live | Controls / Standard / Both | Engine(SUSPECT_DS_TOUCHPAD_MAP) |
| ui.perf_overlay | Performance HUD ** | off, mini, medium | mini | Live | OverlayHud / Standard / Both | Engine(SUSPECT_PERF_OVERLAY) |
| ui.perf_overlay_style | FPS monitor style ** | modern, classic | modern | Live | OverlayHud / Standard / Both | Engine(SUSPECT_PERF_OVERLAY_STYLE) |
| ui.panel_corner | HUD corner ** | top-left, top-center, top-right, bottom-left, bottom-right | top-right | Live | OverlayHud / Standard / Both | Engine(SUSPECT_PANEL_CORNER) |
| ui.hud_specs | HUD hardware specs ** | switch (off/on) | off | Restart | OverlayHud / Standard / Both | Engine(SUSPECT_HUD_SPECS) |
| ui.shader_toast | Shader notification | switch (off/on) | on | Live | OverlayHud / Standard / Both | Engine(SUSPECT_SHADER_TOAST) |
| ui.reduce_motion | Reduce motion | switch (off/on) | off | Live | OverlayHud / Standard / Both | Engine(reduce_motion) |
| ui.language | Language | default, en, de, fr, pl, tr, zh-CN, zh-TW, es, pt-BR, ru | default | Live | OverlayHud / Standard / Both | Engine(SUSPECT_LANGUAGE) |
| ui.boot_hint | Startup shortcut hint ** | switch (off/on) | on | Live | OverlayHud / Standard / Both | Engine(boot_hint) |
| ui.pad_chord | Controller overlay shortcut | switch (off/on) | on | Live | OverlayHud / Standard / Both | Engine(SUSPECT_OVERLAY_PAD_CHORD) |
| achievements.enabled | Achievements | switch (off/on) | on | Live | OverlayHud / Standard / Both | Engine(achievements_enabled) |
| graphics.dlss_nr | DLSS 5 Neural Rendering | switch (off/on) | off | Restart | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR) |
| graphics.dlss_nr_intensity | DLSS 5 NR intensity | int(0, 100, 1, %) | 100 | Live | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR_INTENSITY) |
| graphics.dlss_nr_structure | DLSS 5 NR structure | int(0, 100, 1, %) | 50 | Live | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR_STRUCTURE) |
| graphics.dlss_nr_tone | DLSS 5 NR tone | int(0, 100, 1, %) | 50 | Live | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR_TONE) |
| graphics.dlss_nr_skin | DLSS 5 NR skin | int(0, 100, 1, %) | 50 | Live | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR_SKIN) |
| graphics.dlss_nr_build | DLSS 5 model build | auto, fp8, fp16 | auto | Restart | Experimental / Experimental / Both | Engine(SUSPECT_DLSS_NR_BUILD) |
| graphics.rt_gi_ultra | Ultra ray-traced GI | switch (off/on) | off | Restart | Experimental / Experimental / Both | Engine(SUSPECT_RT_GI_ULTRA) |
| graphics.rr_raw | Beer RR (Raw Reflections) | switch (off/on) | off | Restart | Experimental / Experimental / Both | Engine(SUSPECT_RR_RAW) |
| graphics.frame_warp_with_fg | Allow Frame Warp with frame generation | switch (off/on) | off | Restart | Experimental / Experimental / Both | Engine(SUSPECT_FRAME_WARP_WITH_FG) |
| graphics.mfg_unlocker | MFG Unlocker | auto, off | auto | Restart | Experimental / Experimental / Both | Engine(SUSPECT_MFG_UNLOCKER) |
| controls.first_person_fov | First-person FOV (Experimental) | int(60, 120, 1, °) | 0 | Live | Experimental / Experimental / Both | Engine(first_person_fov) |
| graphics.weather_fix | Weather fix | switch (off/on) | on | Restart | Experimental / Experimental / Both | Engine(SUSPECT_WEATHER_FIX) |
| graphics.rain_fix | Rain fix | switch (off/on) | on | Live | Experimental / Experimental / Both | Engine(SUSPECT_RAIN_FIX) |
| graphics.water_disturber_order | Water disturber order | switch (off/on) | on | Restart | Experimental / Experimental / Both | Engine(SUSPECT_WATER_DISTURBER_ORDER) |
| meta.console | Console base profile | series-x, series-s | series-x | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| display.monitor | Monitor | text | primary | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| graphics.movies | Startup movies | intro, all, off | intro | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| addons.ultimate_edition | Ultimate Edition | switch (off/on) | off | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| addons.vice_city_pack | Vice City Pack | switch (off/on) | off | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| addons.extra_ids | Other add-on IDs | text |  | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| graphics.low_memory | Memory mode | auto, on, off | auto | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| graphics.prewarm_tier | Shader prewarm | full, essential, fast, off | full | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| graphics.vram_limit | VRAM cap | off, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95 | off | Restart | PreLaunch / Standard / LauncherOnly | Engine(SUSPECT_CARD_BUDGET_PERCENT) |
| graphics.shader_replace | Shader replacements | auto, on, off | auto | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| graphics.ui_half | HUD and UI resolution | default, off | default | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| updates.check_on_startup | Check for updates ** | switch (off/on) | on | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |
| updates.channel | Update channel ** | auto, stable, experimental | auto | Restart | PreLaunch / Standard / LauncherOnly | Backend::LauncherOnly |

#### A.2 RAW_BLOCK_REGISTRY (`raw_block.*`, shown only when "Show raw fields" is on, or when already set)

| id | Label | Kind / values | Offset | When |
|---|---|---|---|---|
| raw_block.ambient_lighting_quality | Ambient lighting quality | int QUALITY | 0x494 | restart |
| raw_block.desired_fps | Desired frame rate | uint 30, 40, 60 | 0x49c | restart |
| raw_block.global_illumination_quality | Global illumination quality | int QUALITY | 0x4a8 | restart |
| raw_block.graphics_quality_preset | Graphics quality preset | float 0, 1, 2, 3 | 0x4ac | restart |
| raw_block.lighting_quality | Lighting quality | int QUALITY | 0x4b4 | restart |
| raw_block.mirror_quality | Mirror quality | int QUALITY | 0x4bc | restart |
| raw_block.particle_quality | Particle quality | int QUALITY | 0x4c0 | restart |
| raw_block.subsurface_scatter_quality | Subsurface scattering | int QUALITY | 0x4c8 | restart |
| raw_block.tessellation | Tessellation | int QUALITY | 0x4d0 | restart |
| raw_block.texture_quality | Texture quality | int QUALITY | 0x4d4 | restart |
| raw_block.async_compute_enabled | Asynchronous compute | switch (off/on) | 0x4f0 | restart |
| raw_block.alpha_transmission | Light through thin surfaces | int QUALITY | 0x4f4 | restart |
| raw_block.bvh_quality | Ray-tracing structure quality | int QUALITY_BVH | 0x4f8 | restart |
| raw_block.damage_models_enabled | Damage models | switch (off/on) | 0x4fc | restart |
| raw_block.decal_quality | Decal quality | int QUALITY | 0x500 | restart |
| raw_block.decoration_resolution_shift | Decoration texture shift | int 0, 1, 2, 3 | 0x504 | restart |
| raw_block.deepsurface_quality | Deep surface quality | int QUALITY | 0x508 | restart |
| raw_block.directional_screen_space_shadow_quality | Sun screen-space shadows | float 0, 1, 2, 3 | 0x50c | restart |
| raw_block.fur_display_quality | Fur display quality | int QUALITY | 0x514 | restart |
| raw_block.grass_lod | Grass detail distance | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x518 | restart |
| raw_block.hair_gpu_memory_budget | Hair memory budget | int QUALITY | 0x51c | restart |
| raw_block.hair_simulation_quality | Hair simulation quality | int QUALITY | 0x520 | restart |
| raw_block.tex_lod_scale_global | Texture distance, all | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x528 | restart |
| raw_block.tex_lod_scale_mat_high | Texture distance, high mat. | float 0.0625, 0.125, 0.1875, 0.25, 0.375, 0.5, 1 | 0x52c | restart |
| raw_block.tex_lod_scale_mat_med | Texture distance, medium mat. | float 0.125, 0.25, 0.375, 0.5, 0.75, 1, 2 | 0x530 | restart |
| raw_block.tex_lod_scale_mat_low | Texture distance, low mat. | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x534 | restart |
| raw_block.tex_lod_scale_buildings | Texture distance, buildings | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x538 | restart |
| raw_block.tex_lod_scale_objects | Texture distance, objects | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x53c | restart |
| raw_block.tex_lod_scale_hd | Texture distance, HD models | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x540 | restart |
| raw_block.tex_lod_scale_orphan_hd | Texture distance, lone HD | float 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | 0x544 | restart |
| raw_block.tex_lod_scale_lod | Texture distance, distant | float 0.5, 1, 1.5, 2, 3, 4, 8 | 0x548 | restart |
| raw_block.tex_lod_scale_slod1 | Texture distance, far 1 | float 1, 2, 3, 4, 6, 8, 16 | 0x54c | restart |
| raw_block.tex_lod_scale_slod2 | Texture distance, far 2 | float 2, 4, 6, 8, 12, 16, 32 | 0x550 | restart |
| raw_block.tex_lod_scale_slod3 | Texture distance, far 3 | float 4, 8, 12, 16, 24, 32, 64 | 0x554 | restart |
| raw_block.tex_lod_scale_slod4 | Texture distance, far 4 | float 8, 16, 24, 32, 48, 64, 128 | 0x558 | restart |
| raw_block.small_cull_threshold | Small object cull size | float 0, 0.5, 1, 2, 4 | 0x55c | restart |
| raw_block.max_tex_upgrades_per_frame | Texture upgrades a frame | int 1, 2, 5, 10, 20, 40 | 0x560 | restart |
| raw_block.texture_streaming_quality | Texture streaming quality | int QUALITY | 0x564 | restart |
| raw_block.lens_flares_screen_res_div_exponent | Lens flare resolution shift | int 0, 1, 2, 3, 4 | 0x568 | restart |
| raw_block.particle_lighting_quality | Particle lighting quality | int QUALITY | 0x578 | restart |
| raw_block.ped_max_texture_quality | People texture limit | int QUALITY | 0x57c | restart |
| raw_block.ped_prop_max_texture_quality | People props texture limit | int QUALITY | 0x580 | restart |
| raw_block.pom_quality | Parallax occlusion quality | int QUALITY | 0x584 | restart |
| raw_block.rt_directional_shadows | Ray-traced sun shadows | int QUALITY | 0x588 | restart |
| raw_block.rt_local_shadows | Ray-traced local shadows | int QUALITY | 0x58c | restart |
| raw_block.rt_lod_light_shadows | Ray-traced distant lights | switch (off/on) | 0x590 | restart |
| raw_block.rt_dynamic_shadows | Ray-traced moving shadows | switch (off/on) | 0x591 | restart |
| raw_block.shadow_alpha_shadow_quality | See-through shadow quality | int QUALITY | 0x59c | restart |
| raw_block.shadow_alpha_tinted_shadows | Tinted see-through shadows | switch (off/on) | 0x5a0 | restart |
| raw_block.shadow_grass_shadows | Grass shadows | int QUALITY | 0x5a4 | restart |
| raw_block.shadow_long_shadows | Long shadows | switch (off/on) | 0x5a8 | restart |
| raw_block.shadow_particle_shadows | Particle shadows | switch (off/on) | 0x5a9 | restart |
| raw_block.sharpen_intensity | Sharpening strength (adv.) | float 0, 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2 | 0x5b4 | restart |
| raw_block.ssro_sample_count | Screen-space samples | int 1, 2, 4, 8 | 0x5b8 | restart |
| raw_block.transfer_queues_enabled | Transfer queues | switch (off/on) | 0x5c4 | restart |
| raw_block.tree_quality | Tree quality | int QUALITY | 0x5c8 | restart |
| raw_block.imposter_quality | Imposter quality | int QUALITY | 0x5d0 | restart |
| raw_block.vehicle_lod_bias | Vehicle detail bias | float -1, -0.5, 0, 0.5, 1 | 0x5d4 | restart |
| raw_block.vehicle_max_texture_quality | Vehicle texture limit | int QUALITY | 0x5d8 | restart |
| raw_block.vehicle_hd_count | High-detail vehicles | int 0, 1, 2, 3, 4, 6, 8 | 0x5dc | restart |
| raw_block.volumetrics_lighting_quality | Volumetric lighting quality | int QUALITY | 0x5e0 | restart |
| raw_block.volumetrics_raymarch_quality | Volumetric ray-march quality | int QUALITY | 0x5e4 | restart |
| raw_block.volumetrics_raymarch_resolution_unclamped | Volumetric full resolution | switch (off/on) | 0x5e8 | restart |
| raw_block.water_lighting_quality | Water lighting quality | int QUALITY | 0x5ec | restart |
| raw_block.water_reflection_res_x | Water reflection width | int 256, 512, 1024, 2048 | 0x5f0 | restart |
| raw_block.water_reflection_res_y | Water reflection height | int 128, 256, 512, 1024 | 0x5f4 | restart |
| raw_block.water_reflection_ssr | Water screen-space reflection | switch (off/on) | 0x5f8 | restart |
| raw_block.water_simulation_quality | Water simulation quality | int QUALITY | 0x604 | restart |
| raw_block.water_surface_wave_sim_quality | Water wave simulation | int QUALITY | 0x608 | restart |
| raw_block.water_tessellation_quality | Water tessellation | int QUALITY | 0x60c | restart |
| raw_block.weapon_max_texture_quality | Weapon texture limit | int QUALITY | 0x610 | restart |
| raw_block.world_height_shadow_quality | Height-map shadow quality | float 0, 1, 2, 3 | 0x614 | restart |
| raw_block.map_msaa | Map multisampling | switch (off/on) | 0x618 | restart |
| raw_block.vrs_enabled | Variable-rate shading | switch (off/on) | 0x619 | restart |
| raw_block.timecycle_quality | Time-of-day quality | int QUALITY | 0x61c | restart |
| raw_block.manual_mip_bias | Texture level bias | float -2, -1, -0.5, 0, 0.5, 1 | 0x620 | restart |

#### A.3 OWN (`suspect.*`, `own.rs`)

| id | Label | About | Kind / values | Default | When | Env |
|---|---|---|---|---|---|---|
| suspect.monitor | Performance monitor | The F9 monitor's size; each press goes to the next one. Compact: the figures that matter. Advanced: also the frame graph, the lows and the bars. Developer: also the sensors and what the engine does inside. | choice off, compact, advanced, developer | off | Live | SUSPECT_F9_MODE |
| suspect.monitor_corner | Monitor position | Where on the screen the monitor is. | top-left | — | Live |  |
| suspect.monitor_opacity | Monitor background | How opaque the monitor's background is; its text always stays solid. | choice 50%, 60%, 70%, 85%, 95%, 100% | 85% | Live | — |
| suspect.monitor_scale | Monitor size | Size of the monitor and its text. Large sizes shrink to fit the screen. | choice 75%, 100%, 125%, 150%, 200% | 100% | Live | — |
| suspect.monitor_gpu | Show the GPU | How busy the card is and the time it works on a frame. | switch (off/on) | on | Live |  |
| suspect.monitor_cpu | Show the CPU | The processor's use by the game and the whole PC, the busiest thread and what probably limits the rate. | switch (off/on) | on | Live |  |
| suspect.monitor_memory | Show the memory | VRAM used and its budget, its last two minutes, and RAM. | switch (off/on) | on | Live |  |
| suspect.monitor_sensors | Show the sensors | Temperature, power and clock as the driver gives them, on NVIDIA cards only. Developer only. | switch (off/on) | on | Live |  |
| suspect.monitor_graph | Show the frame graph | The last frames' times as a line, with a mark at 30 FPS (and at 60 in Developer). Advanced and Developer only. | switch (off/on) | on | Live |  |
| suspect.monitor_modes | Show the active options | The main graphics options in force, in words. Developer only. | switch (off/on) | on | Live |  |
| suspect.monitor_key | Monitor key | The key that changes the monitor's size. It cannot be the menu's key. | choice (key) | F9 | Live | — |
| suspect.menu_key | Menu key | The key that opens and closes the settings menu. It cannot be the monitor's key. | choice (key) | F10 | Live | — |
| suspect.compare_key | Compare key | While playing, swaps your settings with the ones you last compared; nothing is saved. In the settings menu, it compares what is prepared. It cannot be the menu's key, the monitor's or one of the game's actions. | choice (modifier+key) | F3 | Live | — |
| suspect.crowd_density | Crowd density | People in the streets. Below 100% saves processor time (game version 1.0.2.1). | choice 0%, 10%, 25%, 40%, 50%, 65%, 75%, 85%, 100%, 125%, 150% | 100% | Live | SUSPECT_CROWD_DENSITY |
| suspect.traffic_density | Traffic density | Moving and parked vehicles. Below 100% saves processor time (game version 1.0.2.1). | choice 0%, 10%, 25%, 40%, 50%, 65%, 75%, 85%, 100%, 125%, 150% | 100% | Live | SUSPECT_TRAFFIC_DENSITY |
| suspect.discord_presence | Discord Rich Presence | Shows on your Discord profile that you play Suspect. It only speaks to the Discord app on this PC (needs PowerShell 7). | switch (off/on) | on | Live | VICTORY_DISCORD_PRESENCE |
| suspect.audio_output | Sound output | Game's own: most often only the two front channels. Surround: for 5.1 or 7.1 speakers set up in Windows; if voices are missing, there is no centre speaker: choose another. Stereo: always the two front channels (game version 1.0.2.1). | choice game, surround, stereo | game | Restart | SUSPECT_AUDIO_OUTPUT |
| suspect.fps_mode | FPS mode | On: 60% of people and cars, cheaper local shadows, reflections and mirrors, tiny objects left out. Max: about 40%. | choice off, on, max | off | Restart | SUSPECT_FPS_MODE |
| suspect.draw_scale | Draw distance scale | Scales the distance of object and grass detail, and below 100% leaves out more small objects, to save processor time. | choice 20%, 30%, 40%, 50%, 60%, 70%, 80%, 90%, 100%, 125%, 150% | 100% | Live | SUSPECT_DRAW_SCALE |
| suspect.ray_tracing | Ray tracing preset | Off: ray-traced shadows at their lowest. Lite: ray-traced shadows low. Full: the game's own. | choice off, lite, full | full | Restart | SUSPECT_RT_PRESET |
| suspect.host_ray_tracing | Ray tracing on the card | Off: rays trace an empty scene, without ray-traced shadows and with less work for card and processor. | choice hardware, off | hardware | Restart | SUSPECT_RT |
| suspect.PICTURE_MODE | Picture mode | A named set of the options below: console, upscaler, mode, frame generation and, for PS5 Pro, ray tracing. The ones with 1440p in the name also set that resolution; the others keep the one you chose. Each option can still be changed afterwards. PS5 Pro keeps your upscaler too. | choice custom, series-s-upscaled, series-s, 1080p-to-1440p, 1080p-upscaled, native-1440p, series-x, ps5-pro, | custom | Restart | — |
| suspect.ultrawide | Ultrawide | Auto: the screen's own size when the resolution matches the monitor, and exactly the size you pick otherwise. On: a 16:9 resolution also takes the screen's shape (2560x1440 becomes 3440x1440 on a 21:9 screen). Off: a wide screen gets a 16:9 picture. | choice auto, on, off | auto | Restart | SUSPECT_ULTRAWIDE |
| suspect.anisotropy | Anisotropic filtering | Least filtering of the ground and walls seen at an angle; it wins over the 16x switch. Default: the 16x switch decides. | choice default, 2x, 4x, 8x, 16x | default | Restart | SUSPECT_ANISOTROPY |
| suspect.dark_edges | Dark screen edges | The darkened top, bottom and sides of the picture. Default: they go with the screen vignette. On keeps them without the vignette, Off removes only them. | choice default, on, off | default | Live | SUSPECT_DARK_EDGES |
| suspect.hdr_with_windows | HDR when Windows has it on | HDR output only when Windows HDR is already on for the game's screen, and SDR otherwise. With HDR output on, that goes first and Windows HDR is turned on for the game. | switch (off/on) | off | Restart | SUSPECT_HDR_WITH_WINDOWS |
| suspect.game_hdr_peak | Game HDR peak brightness | The game's own HDR setting, in nits: its brightest highlights (its default is 1000). For the game's tone mapping (vanilla) with HDR output on; the engine's tone mappers have their own peak. | choice default, 400, 500, ... 2000 (step 100), 2500, 3000, 4000 | default | Live | — |
| suspect.game_hdr_black_level | Game HDR black level | The game's own HDR setting: how dark the shadows get, lower is deeper (its default is 50). For the game's tone mapping (vanilla) with HDR output on. | choice default, 0, 5, 10, ... 100 (step 5) | default | Live | — |
| suspect.game_hdr_brightness | Game HDR brightness | The game's own HDR setting: the overall brightness, with highlights kept under the peak (its default is 50). For the game's tone mapping (vanilla) with HDR output on. | choice default, 0, 5, 10, ... 100 (step 5) | default | Live | — |
| suspect.frame_warp_reach | Frame Warp reach | Degrees Frame Warp may turn a frame. Above 1.9 the edges smear more. | choice 1.0, 1.5, 1.9, 2.5, 3.0, 4.0 | 1.9 | Live | SUSPECT_FRAME_WARP_MAX_DEG |
| suspect.neural_rendering_scale | Neural Rendering resolution | The size the DLSS 5 model works at, as a part of the picture's. Lower costs the card less and changes less fine detail; the picture keeps its own size and detail. Needs DLSS 5 Neural Rendering on. | choice 100%, 75%, 50%, 25% | 100% | Live | SUSPECT_DLSS_NR_SCALE |
| suspect.neural_rendering_route | Neural Rendering model | Experimental. NVIDIA: its own signed model, for RTX 50. openNR: the openNR build in dlss-nr-compat beside the program, for RTX 20, 30 and 40 with the driver 610.88 or newer. Needs DLSS 5 Neural Rendering on; costs FPS and video memory. | choice nvidia, opennr | nvidia | Restart | SUSPECT_DLSS_NR_ROUTE |
| suspect.neural_rendering_place | Where Neural Rendering works | Experimental. The game's light: before its exposure and colours. The finished picture: on the image as you see it, to try if colours or lights look wrong with Neural Rendering; it may also change the game's interface. Needs DLSS 5 Neural Rendering on. | choice light, picture | light | Restart | SUSPECT_DLSS_NR_PLACE |
| suspect.NEURAL_STYLE | Neural Rendering style | How DLSS 5 changes the picture. Standard stays closest to the game's. Natural keeps more colour than Cinematic and darkens bright parts. Cinematic, the usual one, mutes colours and softens fine detail. If it looks too strong, try Standard, then less DLSS 5 Tone. Needs DLSS 5 Neural Rendering on. | choice standard, natural, cinematic | cinematic | Live | SUSPECT_DLSS_NR_MODEL |
| suspect.kept_textures_mb | Kept fine textures (MB) | Card memory for fine texture levels the game let go and may ask for again. Auto goes by your card. Less saves video memory, more saves loading. | choice auto, 0, 128, 192, 256, 384, 512, 1024, 2048, | auto | Restart | SUSPECT_KEPT_MIPS_MB |
| suspect.inflate_cache_mb | Decompressed data cache (MB) | RAM for game data already decompressed, so that it is not decompressed again. Auto goes by your RAM and keeps none with the memory mode on. A size chosen here holds all the same. | choice auto, 0, 64, 128, 192, 256, 512, 768, 1024, 2048, | auto | Restart | SUSPECT_INFLATE_CACHE_MB |
| suspect.texture_thinning | Automatic texture reduction | While video memory runs short, far textures get smaller so that the near ones load. Off keeps the detail you chose, with more risk of stutter or a crash when the card is full. | switch (off/on) | on | Live | SUSPECT_TEXTURE_THINNING |
| suspect.vram_zones | VRAM management by zones | Experimental. Gives spare video memory back in steps as the card nears its budget, before the engine does it by itself; nothing you see is reduced. Standard acts from 85%, early from 78%, late from 88%. | choice off, standard, early, late | off | Live | SUSPECT_VRAM_ZONES |
| suspect.ds_effects | DualSense effects | Always: the adaptive triggers and haptics you have on are ready from the start. Auto: only while a DualSense is connected, also when it connects later. | choice always, auto | always | Restart | SUSPECT_DS_EFFECTS |
| suspect.ds_lightbar_color | DualSense light bar colour | One colour for the light bar in place of the game's own. The light bar switch turned off goes first. | choice game, blue, red, amber, magenta, white, off, | game | Live | SUSPECT_DS_LIGHTBAR_COLOR |
| suspect.ds_strength_left | Left trigger strength | Strength of the left trigger's effects on a DualSense. Common: the same as the general setting. | choice common, strong, medium, weak, off | common | Live | SUSPECT_DS_TRIGGER_STRENGTH_L |
| suspect.ds_strength_right | Right trigger strength | Strength of the right trigger's effects on a DualSense. Common: the same as the general setting. | choice common, strong, medium, weak, off | common | Live | SUSPECT_DS_TRIGGER_STRENGTH_R |
| suspect.left_stick_sensitivity | Left stick sensitivity | Controller only. Below 100%, a full push reduces movement and steering (game version 1.0.2.1). | choice 25%, 50%, 60%, 70%, 80%, 90%, 100%, 110%, 120%, 130%, 140%, 150%, 175%, 200% | 100% | Live | — |
| suspect.left_stick_curve | Left stick curve | Controller only. Quadratic softens small moves and keeps the full push (game version 1.0.2.1). | choice linear, quadratic | linear | Live | — |
| suspect.right_stick_sensitivity | Right stick sensitivity | Controller only. Below 100%, a full push turns the camera more slowly (game version 1.0.2.1). | choice 25%, 50%, 60%, 70%, 80%, 90%, 100%, 110%, 120%, 130%, 140%, 150%, 175%, 200% | 100% | Live | — |
| suspect.right_stick_curve | Right stick curve | Controller only. Quadratic softens small moves and keeps the full push (game version 1.0.2.1). | choice linear, quadratic | linear | Live | — |
| suspect.pad_a | Gamepad A | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | A | Live |  |
| suspect.pad_b | Gamepad B | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | B | Live |  |
| suspect.pad_x | Gamepad X | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | X | Live |  |
| suspect.pad_y | Gamepad Y | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Y | Live |  |
| suspect.pad_lb | Gamepad LB | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | LB | Live |  |
| suspect.pad_rb | Gamepad RB | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | RB | Live |  |
| suspect.pad_ls | Gamepad left stick click | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | LS | Live |  |
| suspect.pad_rs | Gamepad right stick click | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | RS | Live |  |
| suspect.pad_view | Gamepad View | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | View | Live |  |
| suspect.pad_menu | Gamepad Menu | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Menu | Live |  |
| suspect.pad_up | Gamepad d-pad up | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Up | Live |  |
| suspect.pad_down | Gamepad d-pad down | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Down | Live |  |
| suspect.pad_left | Gamepad d-pad left | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Left | Live |  |
| suspect.pad_right | Gamepad d-pad right | The button the game sees when this one is pressed. | choice A, B, X, Y, LB, RB, LS, RS, View, Menu, Up, Down, Left, Right | Right | Live |  |
| suspect.native_actions | Native PC actions | With keyboard and mouse, sends the game actions a gamepad has no button for: the keys below and the wheel (game version 1.0.2.1). A key your key bindings already use keeps its use and does nothing here. | switch (off/on) | off | Restart | SUSPECT_NATIVE_ACTIONS |
| suspect.native_wheel | Wheel changes weapon | With the native actions: the mouse wheel goes to the next or previous weapon on foot, and through the open weapon wheel. Off: it stays the d-pad's left and right. | switch (off/on) | on | Live | — |
| suspect.native_shoulder_key | Switch shoulder key | With the native actions: changes the camera's shoulder while aiming on foot. | choice none, T, B, G, H, Y, U, O, X, Z, E, R, 5, 6, 7, 8, Ctrl, Alt, Mouse2 | 5 | Live |  |
| suspect.native_dive_key | Dive key | With the native actions: dives while swimming. | choice none, T, B, G, H, Y, U, O, X, Z, E, R, 5, 6, 7, 8, Ctrl, Alt, Mouse2 | Y | Live |  |
| suspect.native_throw_key | Quick throw key | With the native actions: throws without the weapon wheel, and sets off explosives. | choice none, T, B, G, H, Y, U, O, X, Z, E, R, 5, 6, 7, 8, Ctrl, Alt, Mouse2 | 6 | Live |  |
| suspect.native_vehicle_aim_key | Vehicle aim key | With the native actions and keyboard driving: aims from the driver's seat without braking. | choice none, T, B, G, H, Y, U, O, X, Z, E, R, 5, 6, 7, 8, Ctrl, Alt, Mouse2 | Mouse2 | Live |  |

#### A.4 MORE (`achievements.*`, launcher `settings.rs` MORE table)

| id | Label | About | Kind / values | Default |
|---|---|---|---|---|
| achievements.toasts | Achievement notices | Auto: on, unless a mod that shows its own is there. | choice auto, on, off | auto |
| achievements.progress_toasts | Progress notices | Also a notice when an achievement moves on, not only when it is unlocked. | switch (off/on) | off |
| achievements.position | Notice position | Where on the screen the notices come out. | choice top_center, top_right, bottom_center, bottom_right | top_center |
| achievements.sound | Notice sound | A short sound with each notice. | switch (off/on) | on |
| achievements.volume | Notice volume | How loud the sound is. | number 0..100 step 5 % | 50 |
| achievements.hide_secrets | Hide secret achievements | Story achievements keep their name to themselves until they are unlocked. | switch (off/on) | on |


---


### Appendix B — SUSPECT NATIVE engine options (`native_settings.rs` DEFS)

Native rows are rendered by `native-settings.js` from `native_options`; classes: `At::Ini` = read/written in the Native INI, `At::Menu` = shown from the game menu table, `At::Untested` = raw/untested field. `when` maps to restart/frame_reset/live. `Need` gates rows by GPU capability (Nvidia/RTX).

**Native page `display`**

Section `screen`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| resolution | 5120x2160, 5120x1440, 3840x2400, 3840x2160, 3840x1600, 3840x1200, 3840x1080, 3440x1440, 2560x1600, 2560x1440, 2560x1080, 1920x1200, 1920x1080, 1680x1050, 1664x936, 1280x800, 1280x720 | restart | INI | ANY |
| display_mode | borderless, windowed | live | INI | ANY |
Section `limits`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| frame_rate | 20, 30, 40, 60, 116, 120, 138, 144, 158, 165, 224, 240, unlimited | live | INI | ANY |
| sync_interval | 1, 2, 3, 4 | frame_reset | INI | ANY |
| pace | off, auto, 1, 2, 4 | live | INI | ANY |
| tearing | 1, 0 | restart | MENU | ANY |
Section `hdr`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| hdr | off, on | restart | INI | ANY |
| hdr_paper_white | 80, 100, 150, 200, 250, 300, 400, 500 | restart | MENU | ANY |
| hdr_max_nits | auto, 400, 600, 800, 1000, 1500, 2000, 4000 | restart | MENU | ANY |
**Native page `graphics`**

Section `detail`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| texture_detail | full, 1 level down, 2 levels down | live | INI | ANY |
| sharper_textures | off, on | live | INI | ANY |
| mip_bias | off, auto, auto-soft, 0, -3, -2.75, -2.5, -2.25, -2, -1.75, -1.5, -1.25, -1, -0.75, -0.5, -0.25, 0.25, 0.5, 0.75, 1 | restart | INI | ANY |
| aniso | 16, 8, 4, 2, 0 | restart | MENU | ANY |
| draw_distance | 20%, 30%, 40%, 50%, 60%, 70%, 80%, 90%, 100%, 125%, 150% | live | INI | ANY |
| object_detail_distance | 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | live | UNTESTED | ANY |
| texture_distance_all | 0.25, 0.5, 0.75, 1, 1.5, 2, 4 | live | UNTESTED | ANY |
| reflection_quality | low, medium, high, ultra | restart | UNTESTED | ANY |
| mirror_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| water_lighting_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| water_simulation_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| volumetrics_lighting_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
Section `shadows`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| directional_shadow_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| local_shadow_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| shadow_soft_shadows | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| shadow_grass_shadows | low, medium, high, ultra | live | UNTESTED | ANY |
Section `rt`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| ray_tracing | hardware, software, off | restart | INI | ANY |
| rt_local_shadows | low, medium, high, ultra | restart | UNTESTED | ANY |
| rt_directional_shadows | low | restart | UNTESTED | ANY |
| rt_lod_light_shadows | off, on | live | UNTESTED | ANY |
| rt_dynamic_shadows | off, on | live | UNTESTED | ANY |
| global_illumination_quality | low, medium, high | frame_reset | UNTESTED | ANY |
| bvh_quality | low, medium, high, ultra | live | UNTESTED | ANY |
Section `picture`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| scaling_mode | 1/1, 1/2, 2/3, 3/4, 4/5, 5/6, 7/8, 9/10, 11/12, 14/15, 29/30 | restart | INI | ANY |
| taa | 0, 1, 2 | frame_reset | INI | ANY |
| exposure | -2.0, -1.5, -1.0, -0.75, -0.5, -0.25, 0.0, +0.25, +0.5, +0.75, +1.0, +1.5, +2.0 | live | INI | ANY |
| gamma | 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30 | live | INI | ANY |
| color_temperature | -100%, -80%, -60%, -50%, -40%, -30%, -20%, -10%, 0%, +10%, +20%, +30%, +40%, +50%, +60%, +80%, +100% | live | INI | ANY |
| hud_placement | centered, screen edges | live | INI | ANY |
| hud_scale | 50%, 75%, 100%, 125%, 150% | live | INI | ANY |
Section `effects`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| motion_blur | off, on | frame_reset | INI | ANY |
| depth_of_field | off, on | live | INI | ANY |
| vignette | off, on | live | INI | ANY |
| aim_vignette | off, on | restart | INI | ANY |
| dark_edges | off, on | live | INI | ANY |
| heat_haze | off, on | live | INI | ANY |
| lens_flare | off, on | live | INI | ANY |
| screen_overlay | off, on | live | INI | ANY |
| weather | game, rain, varied | restart | INI | ANY |
Section `camera`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| first_person | off, on | live | INI | ANY |
| first_person_fov | 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119, 120 | live | INI | ANY |
Section `raw`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| lighting_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| particle_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| tessellation | low, medium, high, ultra | live | UNTESTED | ANY |
| subsurface_scatter_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| decal_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| hair_simulation_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| pom_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| texture_streaming_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| deepsurface_quality | low, medium, high, ultra | frame_reset | UNTESTED | ANY |
| fur_display_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| hair_gpu_memory_budget | low, medium, high, ultra | live | UNTESTED | ANY |
| damage_models_enabled | off, on | live | UNTESTED | ANY |
| decoration_texture_shift | 0, 1, 2, 3 | frame_reset | UNTESTED | ANY |
| texture_upgrades_a_frame | 1, 2, 5, 10, 20, 40 | live | UNTESTED | ANY |
| people_texture_limit | low, medium, high, ultra | live | UNTESTED | ANY |
| people_props_texture_limit | low, medium, high, ultra | live | UNTESTED | ANY |
| vehicle_texture_limit | low, medium, high, ultra | live | UNTESTED | ANY |
| weapon_texture_limit | low, medium, high, ultra | live | UNTESTED | ANY |
| vehicle_hd_count | 0, 1, 2, 3, 4, 6, 8 | live | UNTESTED | ANY |
| shadow_alpha_shadow_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| shadow_alpha_tinted_shadows | off, on | live | UNTESTED | ANY |
| shadow_long_shadows | off, on | live | UNTESTED | ANY |
| shadow_particle_shadows | off, on | live | UNTESTED | ANY |
| water_surface_wave_sim_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| volumetrics_raymarch_resolution_unclamped | off, on | frame_reset | UNTESTED | ANY |
| map_msaa | off, on | live | UNTESTED | ANY |
| timecycle_quality | low, medium, high, ultra | live | UNTESTED | ANY |
| directional_screen_space_shadow_quality | 0, 1, 2, 3 | live | UNTESTED | ANY |
| async_compute_enabled | off, on | live | UNTESTED | ANY |
**Native page `nvidia`**

Section `upscaling`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| upscaler | off, dlss, fsr | frame_reset | INI | ANY |
| upscaler_mode | native, ultra quality, quality, balanced, performance, ultra performance | frame_reset | INI | ANY |
| upscaler_sharpening | off, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1 | live | INI | ANY |
| upscaler_sharpener | rcas, cas, nis | live | INI | NV |
| ray_reconstruction | off, on | live | INI | RTX |
| rr_raw | off, on | restart | INI | RTX |
| rr_preset | d, e | live | INI | RTX |
| dlss_preset | k, j, m, l | live | INI | RTX |
Section `fg`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| frame_generation | off, 2x, 3x, 4x, 5x, 6x | live | INI | ANY |
| frame_generator | dlss, fsr, xess, mvfg | live | INI | ANY |
| stay_under_screen | off, on | live | INI | ANY |
Section `latency`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| reflex | off, on, boost | live | INI | NV |
| frame_warp | off, on | live | INI | RTX |
| frame_warp_reach | 1.0°, 1.5°, 1.9°, 2.5°, 3.0°, 4.0° | live | INI | RTX |
Section `neural`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| neural_rendering | off, on | live | INI | RTX |
| neural_rendering_scale | 100%, 75%, 50% | live | INI | RTX |
**Native page `performance`**

Section `world`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| crowd_density | 0%, 10%, 25%, 40%, 50%, 65%, 75%, 85%, 100%, 125%, 150% | live | INI | ANY |
| traffic_density | 0%, 10%, 25%, 40%, 50%, 65%, 75%, 85%, 100%, 125%, 150% | live | INI | ANY |
Section `memory`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| card_budget | 4096, 6144, 8192, 10240, 12288, 16384, 20480 | restart | MENU | ANY |
| stream_budget | 2000, 2200, 2500, 3000, 4000, 5000, 6000 | restart | MENU | ANY |
| nvapi_cvv | off, on | restart | INI | NV |
Section `start`:

| key | Values | When | At | Need |
|---|---|---|---|---|
| skip_intro | off, on, all | live | INI | ANY |
| perf_overlay | 0, mini, 1 | restart | MENU | ANY |


---


### Appendix C — Classic pre-TOML rows (`launcher/src-tauri/src/options.rs` ROWS, engines up to 2.0.0-beta)

These are emitted as `S.boot.options`; a chosen row is sent to the engine in `VICTORY_F10_START=key=value;...` and the output size as `SUSPECT_RESOLUTION`. Missing key = "as in the game menu".

| Page | Group | key | Need | Values |
|---|---|---|---|---|
| graphics | picture | RESOLUTION | Any | 1280x720, 1920x1080, 1920x1200, 2560x1080, 2560x1440, 2560x1600, 3440x1440, 3840x1080, 3840x1600, 3840x2160, 3840x2400, 5120x1440 |
| graphics | picture | ULTRAWIDE | Any | auto, on, off |
| graphics | picture | display_mode | Any | borderless, windowed |
| graphics | picture | hdr | Any | auto, off, on |
| graphics | picture | exposure | Any | -1.0, -0.5, -0.25, 0.0, +0.25, +0.5, +1.0 |
| graphics | picture | gamma | Any | 9, 11, 13, 15, 17, 19, 21 |
| graphics | detail | texture_detail | Any | full, 1 level down, 2 levels down |
| graphics | detail | texture_bias | Any | off, nyquist, crisp |
| graphics | detail | anisotropy | Any | 2x, 4x, 8x, 16x |
| graphics | detail | lod_scale | Any | DETAIL |
| graphics | rt | ray_tracing | RayTracing | off, lite, full |
| graphics | rt | rt_directional_shadows | RayTracing | LEVELS |
| graphics | rt | rt_local_shadows | RayTracing | LEVELS |
| graphics | effects | motion_blur | Any | OFF_ON |
| graphics | effects | depth_of_field | Any | OFF_ON |
| graphics | effects | vignette | Any | OFF_ON |
| graphics | effects | aim_vignette | Any | OFF_ON |
| graphics | effects | dark_edges | Any | OFF_ON |
| graphics | effects | heat_haze | Any | OFF_ON |
| nvidia | upscaling | upscaler | Any | off, dlss, fsr, xess |
| nvidia | upscaling | upscaler_mode | Any | native, ultra quality, 70%, quality, balanced, performance, ultra performance |
| nvidia | upscaling | dlss_preset | Dlss | J, K, L, M |
| nvidia | upscaling | upscaler_sharpening | Any | off, 0.2, 0.4, 0.6, 0.8, 1 |
| nvidia | upscaling | ray_reconstruction | Dlss | OFF_ON |
| nvidia | upscaling | rr_raw | Dlss | OFF_ON |
| nvidia | neural | neural_rendering | NeuralRendering | OFF_ON |
| nvidia | neural | neural_rendering_scale | NeuralRendering | 100%, 75%, 50%, 25% |
| nvidia | latency | reflex | Reflex | off, on, boost |
| nvidia | fg | frame_generator | FrameGeneration | auto, dlss, fsr, xess |
| nvidia | fg | frame_generation | FrameGeneration | off, 2x, 3x, 4x, 6x |
| performance | limits | frame_rate | Any | 20, 30, 40, 60, 120, unlimited |
| performance | limits | vsync | Any | OFF_ON |
| performance | world | fps_mode | Any | off, on, max |
| performance | world | crowd_density | Any | DENSITY |
| performance | world | traffic_density | Any | DENSITY |
| performance | world | draw_scale | Any | 40%, 50%, 60%, 80%, 100%, 125%, 150% |
| settings | game | language | Any | en, es |
| settings | game | first_person | Any | OFF_ON |
| settings | game | first_person_fov | Any | 80, 90, 100, 110, 120 |
| settings | game | weather_fix | Any | OFF_ON |
| settings | game | rain_fix | Any | OFF_ON |
| settings | game | discord_presence | Any | OFF_ON |
| settings | game | panel_scale | Any | 75%, 100%, 125%, 150%, 200% |
| settings | game | monitor_corner | Any | top left, top centre, top right, bottom left, bottom right |
| settings | controller | ds_triggers | Any | on, off, auto |
| settings | controller | ds_haptics | Any | auto, on, off |
| settings | controller | ds_lightbar | Any | blue, red, amber, magenta, white, off |
| settings | controller | ds_strength_left | Any | STRENGTH |
| settings | controller | ds_strength_right | Any | STRENGTH |


---


### Appendix D — Tauri command surface (124 registered commands, `launcher/src-tauri/src/lib.rs` `generate_handler!`)

| Group | Commands |
|---|---|
| Boot, config, shell, links (17) | `boot`, `save_config`, `set_game`, `get_checks`, `quick_reason`, `shortcut_look`, `shortcut_make`, `shortcut_remove`, `get_engines`, `set_engine`, `ready`, `home_choose`, `launcher_twin_replace`, `launcher_rename`, `open_link`, `open_folder`, `game_on` |
| Play and engines (16) | `play`, `native_play_now`, `native_files`, `native_fetch`, `stable_restore`, `cancel_download`, `native_update`, `launcher_update`, `update_check`, `runtime_bytes`, `engine_install`, `engine_update`, `engine_download`, `engine_select`, `engine_add_local`, `engine_remove` |
| Power-off and prepare (4) | `prepare`, `poweroff_count`, `poweroff_cancel`, `cancel_prepare` |
| Classic TOML settings (17) | `settings_view`, `controls_look`, `settings_change`, `settings_reset`, `settings_undo`, `old_keys_bring`, `settings_seen`, `settings_variable`, `preset_apply`, `preset_export`, `preset_import`, `preset_save`, `preset_forget`, `share_make`, `share_look`, `share_use`, `settings_file_show` |
| SUSPECT NATIVE settings (6) | `native_options`, `native_options_change`, `native_options_ps5`, `native_options_console`, `native_options_reset`, `native_options_undo` |
| Boost (3) | `boost_look`, `boost_free`, `boost_play_now` |
| Import from other launchers (3) | `import_find`, `import_look`, `import_use` |
| Benchmarks (VIrage + bench plans) (11) | `bench_list`, `bench_new`, `bench_again`, `bench_remove`, `bench_run`, `virage_list`, `virage_status`, `virage_run`, `virage_cancel`, `virage_export`, `virage_report` |
| Diagnostics and reports (7) | `session_list`, `session_curve`, `session_compare`, `session_forget`, `report_text`, `report_make`, `log_problems` |
| Drivers, NVIDIA files, mods (12) | `nvidia_files_add`, `nvidia_model_find`, `nvidia_model_auto`, `nvidia_model_take`, `driver_profile`, `old_menu`, `mods_look`, `mods_add`, `mods_set`, `mods_remove`, `mods_bring`, `set_optiscaler` |
| PC tools (6) | `large_pages_state`, `large_pages_allow`, `pagefile_state`, `pagefile_fix`, `pc_notices`, `open_windows_page` |
| Achievements (3) | `achievements_list`, `achievements_import`, `achievements_reset` |
| Storage and snapshots (9) | `shader_cache_state`, `shader_cache_clear`, `shader_cache_move`, `snapshots_list`, `snapshot_make`, `snapshot_restore`, `snapshot_remove`, `storage_state`, `storage_do` |
| MFG Unlocker (3) | `mfg_state`, `mfg_install`, `mfg_remove` |
| Saves (2) | `saves_list`, `saves_do` |
| Music (5) | `music_song`, `music_choose`, `music_bytes`, `music_from`, `music_remove` |

Total: 124 commands registered in `generate_handler!` (115 in `lib.rs` plus 24 module-qualified entries: 4 in `poweroff`, 20 in `tools`, listed above under their flat names; `lib.rs` also declares 100 plain `#[tauri::command]` functions directly, the rest are module functions re-exported by the handler). Front-end callers use `T.core.invoke(name, args)` via `call()`/`attempt()`; failures are surfaced as error toasts using `errorText`.
