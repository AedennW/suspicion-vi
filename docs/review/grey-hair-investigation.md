# Grey hair investigation — CompatLab VI engine build

Read-only investigation. No engine source was modified. All paths are relative to
`<repo>\port\suspicion\engine-src\` unless stated otherwise.
Date: 2026-12-30.

## 1. Summary

- The fork already carries the VODKA colour-table snapshot fix (`#4932` / PR `#1881`, upstream
  `larpcity/larp#3450`): hair colour table sources are read where the title records the copy, on
  both the direct list path and the deferred/thin path, and the runtime log confirms the pass
  named the two colour tables and a 32768-byte table was read at recording.
- The fork is **missing the third hair table** (strand width) added by upstream VODKA Continued
  commit `b6f2bd9c6a1d990468c2d749313ca2d51e783dba` (adapted from Tequila `31adb2df6`,
  "gpu: read the hair's tables when their copy is recorded"). Our `hairtables.rs` tracks only two
  colour slots and recognises only the eight `CS_ResolveToGBufferTiled` variants. The width table
  is read by compute shader `72f552f4553fb5f9` at root table 0, dword 240 (byte 960). That shader
  exists in the fork's shader catalogue (`crates/suspect-gpu/src/t4.rs:645`, as a negative
  admission test), so the pass runs but its table copies are left to submission.
- Caveat: upstream describes the third-table change as keeping **strand width** correct at low
  frame rates, while the grey-flash issue is attributed to the two **colour** tables. So the
  missing width table is a confirmed source gap and the exact upstream parity fix, but it is not
  proven to be the whole cause of the grey seen in the screenshots.
- The screenshots show Lucia's crown/top pale grey while the ponytail stays dark brown
  (`screenshots/suspect 2026-12-30 14-55-14.png`, `... 14-55-45.png`) versus normal brown at
  `... 14-55-02.png`. A region-local, view-dependent split like that fits a shading/lighting
  contribution (tile-shadow bit patch, DLSS Ray Reconstruction, specular) at least as well as a
  stale table row, which would normally tint the whole hair draw. Ranking reflects that.
- Hair source files in the fork are byte-identical to `references\Suspect\engine` 3.2.0
  (`hairtables.rs`, `hair_table_tests.rs`, `apps/suspect/src/hair.rs`, `hair_shadows.rs`); the
  reference has no hair fix we lack. The post-3.2.0 upstream third-table commit is the only known
  delta.

## 2. Runtime evidence (`port\suspicion\logs\fidelity30-runtime.log`)

| line | content (trimmed) | reading |
|---|---|---|
| 9–10 | `Upscaler: dlss -> dlss`, `Ray Reconstruction: on -> on` | DLSS Quality + RR active |
| 46 | `frame interval: applied startup SUSPECT_FRAME_RATE setting fps=30 interval=33.333ms` | 30 fps cap, the condition both upstream hair issues cite |
| 134 | `CompatLabVI::hair: title patch: hair in the hair tile shadows whatever rt_local_shadows is (SUSPECT_HAIR_TILE_SHADOWS=off leaves it out)` | `apps/suspect/src/hair.rs` bit-28 patch is applied |
| 438 | `perf: hair colour tables read where their copy is recorded (SUSPECT_HAIR_TABLES, default on) on=true` | snapshot flag on |
| 617 | `DLSS Ray Reconstruction: the title's G-buffer found ... size=[1280, 720]` | RR guides at render res |
| 630 | `suspect_gpu::hairtables: hair: the pass that draws it named its two colour tables` | `note()` saw both colour views non-null; `TABLES.both()` true |
| 659 | `suspect_gpu::hairtables: hair: its colour tables are read where the title records their copy (SUSPECT_HAIR_TABLES) len=32768` | first snapshot read succeeded; `read()`'s success `Once` fired |
| — | no `hair: a colour table could not be read ...` | `read()`'s failure `Once` never fired in this session |
| — | no `hair: a colour table's rows are written by the list that copies them ...` | `written_first()` never fired in this session |
| 915 | `WARN suspect_gpu::list: indirect execution: dropped (said once per signature) stride=12 args=[[10, 0, 825190063, 32767]] max=1 address=Some("0x149602700") counted=false` | one indirect execution dropped once; signature unidentified |
| 918 | `28.9 fps ... dropped per frame: 0 without a host pipeline (0 being made), 0 indirect executions` | at steady state nothing is dropped per frame |

What the log does **not** prove (no instrumentation allowed): that every hair table copy on every
frame took the snapshot path, how many snapshot reads happened per table, or whether the width
table copies were snapshotted (they are not, by source). `read()` logs only the first success and
first failure via `std::sync::Once` (`hairtables.rs:157-164`).

Settings in force (`%LOCALAPPDATA%\SuspicionVI\config\suspect.toml`): `frame_rate = 30`,
`hair_tile_shadows = true`, `local_shadow_quality = "medium"`, `directional_shadow_quality = "high"`,
`ray_reconstruction = true`, `upscaler = "dlss"`, `upscaler_mode = "quality"`.

Screenshots (`%LOCALAPPDATA%\SuspicionVI\screenshots\`):
- `suspect 2026-12-30 14-55-02.png` — Lucia, hair normal brown.
- `suspect 2026-12-30 14-55-14.png`, `... 14-55-45.png` — Lucia crown/top pale grey, ponytail dark brown.
- `suspect 2026-12-30 14-18-02.png` and neighbours — brown-haired Lucia beside NPCs with grey hair.

## 3. Source evidence — what is already active

### 3.1 Table identification and naming

- `crates/suspect-gpu/src/hairtables.rs:28-44` — `RESOLVE` lists the eight
  `CS_ResolveToGBufferTiled` hashes; `VIEWS_AT = (0, [31 * 8, 32 * 8])` (root table slot 0, dword
  offsets 248/256 = byte 992/1024).
- `hairtables.rs:56-114` — `Tables { at: [AtomicUsize; 2], released: AtomicU64, lock: Mutex<()> }`;
  `note()` re-reads views up to twice if a release interleaved; `holds()` lock-free `Relaxed`
  check used on the copy hot path; `forget()` clears by texture and bumps `released`.
- `hairtables.rs:119-121` — `resolves(hash) = RESOLVE.contains(&hash) && perf_flags::hair_tables()`.
- `hairtables.rs:124-134` — `note()` publishes the views and logs once when both are held.
- `hairtables.rs:153-166` — `read()` snapshots `len <= MOST` (16 MiB) via
  `host::fill_at_recording(to, from, len)`, logs first success/failure.
- `crates/suspect-gpu/src/pipeline/host.rs:1097-1099` — `HostPipeline.hair_resolve`; set from
  `hairtables::resolves` at `:2393` (multi-stage) and `:4246` (single-shader test/compute path);
  `false` at `:2517`, `:2624`, `:2835` (graphics/other initializers).
- `crates/suspect-gpu/src/draw.rs:8572-8574` (direct `dispatch`) and `:14107-14109` (indirect
  execute) call `self.note_hair_tables()` when `p.hair_resolve`.
- `draw.rs:13854-13874` — `note_hair_tables` reads the bound compute root table 0 through
  `heap.checked_view_bounds()`, `rrhit::checked_descriptor_handle(base, dwords, heap_start, heap_end)`
  and `descriptor::view_safe(handle, heap.owns_memory())`.
- `crates/suspect-gpu/src/resource.rs:4014` — `hairtables::forget` on resource drop.
- `crates/suspect-gpu/src/perf_flags.rs:96,642,965-969` — `SUSPECT_HAIR_TABLES`, default on.

### 3.2 Copy snapshot coverage

- Direct list, buffer→texture: `crates/suspect-gpu/src/list.rs:2659-2676` `fill_table` — if the list
  itself writes the source before the copy (`host.writes_later`), logs `written_first()` and
  returns false (left to submission); otherwise copies snapshotted `rows` or calls
  `hairtables::read(to, data, len)`. Called from `copy_texture_region_of`
  (`list.rs:2695-2790`) at `:2775-2778`: for a named table the staging upload buffer is filled
  now (`fill_table`), otherwise the copy goes to `list.defer_fill`.
- Thin/deferred list: `crates/suspect-gpu/src/list/thin.rs:2546-2559` `copy_texture_region` —
  when `!f.closed && f.recording.is_some()`, calls `super::table_rows(to, from)`; on success emits
  `COPY_TABLE` with `TableRows { bytes }`. `super::table_rows` at `list.rs:2633-2650` requires
  `hairtables::fills(dst.kind == FOOTPRINT, dst.resource)` and `src.kind == FOOTPRINT`, rejects
  `on_card`/`card_only` sources, and calls `hairtables::read`. `thin.rs:2674-2681` replays
  `COPY_TABLE` into `copy_texture(list, ..., Some(&rows.bytes))`.
- Tests: `crates/suspect-gpu/src/list/hair_table_tests.rs` (direct + thin snapshot retention for
  the two named colour textures; `name([usize; 2])` only names two), and
  `crates/suspect-gpu/src/descriptor/table_memo_tests.rs:2784-2870`
  (`only_the_hair_pass_looks_up_the_hairs_colour_tables`, two textures at slots 31 and 32).

### 3.3 Gaps in the two-table coverage

- `list.rs:2764` — for an `on_card` source `fill_table` uses `owned_footprint_source(...)` (GPU
  host copy) instead of reading the table rows at record time; `list.rs:2767-2768` — `card_only`
  returns without snapshotting.
- `list.rs:2789+` — texture→texture copies are never snapshotted.
- A copy recorded before the hair resolve has first dispatched and named its views reads at
  submission. In the captured session naming happened at `14:53:59.696` (log 630) and the first
  snapshot read at `14:54:01.379` (log 659), so earlier warm-up copies went through submission.
- `fill_table`'s `writes_later` path leaves the copy to submission by design; not seen in the log.
- `hairtables.rs:79-99`: `note()` only updates slots for `Some(View::Shader(..))`; a missing or
  wrong-kind view leaves the previously named texture in place (intended).

## 4. Upstream comparison

- `references\Suspect\engine` 3.2.0: hair files byte-identical to fork (`hairtables.rs`,
  `hair_table_tests.rs`, `apps/suspect/src/hair.rs`, `hair_shadows.rs`); only 31 files differ from
  the reference tree, all branding/UI/locale. `references\Suspect\.git` has a single shallow commit
  `25ca103 Suspect v3.2.0`. CHANGELOG/release notes already include the colour-table fix
  (`references\Suspect\docs\v2.2.0\release\notes.md:21` and `v3.2.0\release\notes.md`).
- Upstream `larpcity/larp#3450` (closed): reporter `Ghost` measured hair flickering grey at 30 fps;
  two colour textures 64x128 and 64x150 at views 31/32; rows swap between frames so hair takes
  another hair's colour or an empty row for a frame (albedo 0.10 -> 0.36). `pedrovl97-netizen`'s
  snapshot-at-record patch gave 0 flickers in 8,132 frames vs 15–59/min before; no shader change.
- VODKA Continued `CHANGELOG.md` (commit `b6f2bd9...`, lines 158 and 201): "Hair color grey flashes
  at 30 FPS ... Snapshot both hair color lookup tables at recording time across direct and thin
  front-ends" and "**Hair** keeps the right strand width at low frame rates, by recompdev (#49)".
- Vodka Continued `crates/larp-gpu/src/hairtables.rs` at `b6f2bd9` (same role as our
  `crates/suspect-gpu/src/hairtables.rs`):
  - `TABLE_COUNT = 3`; `STRAND_WIDTH = "72f552f4553fb5f9"`;
    `RESOLVE_VIEWS = [(0, 31 * 32), (1, 32 * 32)]` (byte offsets), `WIDTH_VIEWS = [(2, 30 * 32)]`;
  - `views(hash) -> &'static [(usize, u64)]` returns the table-index/offset entries;
  - `resolves(hash) = !views(hash).is_empty()`;
  - `note_entries(entries, read_view)` resolves each listed entry outside the lock, publishes only
    those slots if no `forget()` interleaved (retry up to twice), with a steady-state no-lock fast
    path when every resolved slot already holds the same resource;
  - `note_with` kept as an adapter; `forget` clears all three slots;
  - `HostPipeline`-equivalent `PipelineFlags` gains `hair_views: &'static [(usize, u64)]`, set from
    `hairtables::views(hash)`; `draw.rs` `note_hair_tables(entries)` takes the entries and passes
    `p.hair_views` at both resolve call sites; `note_entries` logs only after naming.
  - Tequila `31adb2df6` commit message: "Every frame the title writes three small tables for hair,
    two with the colours along a strand and one with its width... The three textures are now
    recognised by the compute programs that read them, and a copy into one of them reads its
    source at once... The tables are small (at most 64x320 texels)."

## 5. Ranked hypotheses

### H1 (confirmed source gap; lead for the fix) — third strand-width table is not tracked

Our `Tables` has two slots and `resolves` matches only the colour resolve shader family.
Shader `72f552f4553fb5f9` (the strand-width builder) reads its width view at root table 0 dword
240 (byte 960), which is never named or snapshotted. At 30 fps the same row-reuse race can pair a
frame's width row indices with the next frame's rows. Upstream's fix is the three-table
`note_entries` design (§4). Effect per upstream is wrong strand width at low frame rates; whether
it also contributes to the grey/whitish look (e.g. coverage/alpha thinning under DLSS RR) is
plausible but not established upstream. Exact patch in §6.

### H2 — hair shading / lighting path under this preset

Evidence:
- Screenshots show pale grey on Lucia's crown/top while the ponytail stays dark brown; a colour
  table row swap would recolour the selected hair draw, not only the top-lit region of the head.
- `apps/suspect/src/hair.rs` forces bit 28 of the hair draw flags so hair is shadowed in the hair
  tile shadows regardless of `rt_local_shadows`
  (`apps/suspect/src/hair.rs:1-13,49-69`), log 134 confirms applied. The preset has
  `hair_tile_shadows = true`, `local_shadow_quality = "medium"`,
  `directional_shadow_quality = "high"`.
- DLSS Ray Reconstruction is on at 1280x720 -> 1920x1080 (`log 9-10, 617, 655-657`); RR guide
  handling / specular response on hair strands can desaturate highlights in the G-buffer resolve.
- 14:18 sequence shows several grey-haired NPCs alongside brown-haired Lucia; some may be intended
  grey NPCs, others lit highlights.
- `references\Suspect` CHANGELOG (v3.2.0) mentions NVIDIA Wave32 hair shadow sampling reduction and
  other hair-adjacent work; the fork carries 3.2.0 so these are present.

Suggested check (no source edit): run one session with `SUSPECT_HAIR_TILE_SHADOWS=off` and one
with Ray Reconstruction off (`ray_reconstruction = false` in `suspect.toml` or launcher UI), at the
same 30 fps location, and compare the crown. If the grey tracks RR or the tile-shadow bit, H2 is
the primary cause and the table fix alone will not clear it.

### H3 — residual colour-table snapshot coverage gaps

Coverage gaps in §3.3 (`on_card`/`card_only` upload sources, texture→texture copies, copies before
first naming, `writes_later` refusal). Runtime log shows the snapshot path is live and did not log a
failure or `written_first` in the captured run, so these are secondary to H1/H2. If H1+H2 do not
clear the grey, add per-table snapshot counters (see §7) to confirm every colour copy hits
`table_rows`/`fill_table`.

### H4 — LUT / sRGB / linear / fallback colours / material data

No fork delta found: hair files are byte-identical to reference 3.2.0; `hair.rs` only patches the
tile-shadow bit; fallback colours would tint whole hair uniformly rather than crown only. LUT fetch
out of range would produce banding/black/white artefacts across hue, not this pattern. Low.

### H5 — indirect execution drop (log 915)

One-time `indirect execution: dropped ... stride=12` at 14:54:52; the steady-state line at 14:54:52
reports `dropped per frame: ... 0 indirect executions`. If it recurs with hair draws bound it could
skip a draw, but there is no evidence it affects hair; track if H1–H3 are cleared.

## 6. Proposed fix — port upstream three-table tracking to the fork's API

Fork conventions kept: dword offsets (not bytes) for `checked_descriptor_handle`; root table slot
from `VIEWS_AT.0`; `perf_flags::hair_tables()` gate on `resolves`; existing `note()` adapter kept
for tests. Not compiled (read-only task) — apply then build with the repo's command.

### 6.1 `crates/suspect-gpu/src/hairtables.rs`

```diff
@@
-//! The colour tables of hair, read when the title records their copy.
+//! The hair tables, read when the title records their copy: two colour tables
+//! and one strand-width table (upstream VODKA Continued b6f2bd9 / Tequila 31adb2df6).
@@
 /// The programs of the pass (`CS_ResolveToGBufferTiled`, eight variants).
 const RESOLVE: [&str; 8] = [
@@
 ];
 
+/// The three tables: two for strand colours and one for strand widths.
+const TABLE_COUNT: usize = 3;
+
+/// The program that builds hair strands from the width table.
+pub(crate) const STRAND_WIDTH: &str = "72f552f4553fb5f9";
+
 /// Where the pass has their views: the first root table, 248 and 256 dwords
 /// (992 and 1024 bytes) in. Both the programs and these places are as VODKA
 /// found them. Were they others, no copy would go into what is named here,
 /// and every one would be left to the submission.
 pub(crate) const VIEWS_AT: (usize, [u64; 2]) = (0, [31 * 8, 32 * 8]);
+
+/// `(table index, dword offset in root table 0)` read by compute program `hash`.
+/// Colour tables are slots 0 and 1 at dwords 248/256; the width table is slot
+/// 2 at dword 240 (byte 960), as upstream found it.
+pub(crate) fn views(hash: &str) -> &'static [(usize, u64)] {
+    if RESOLVE.contains(&hash) {
+        &[(0, 31 * 8), (1, 32 * 8)]
+    } else if hash == STRAND_WIDTH {
+        &[(2, 30 * 8)]
+    } else {
+        &[]
+    }
+}
@@
 struct Tables {
-    at: [AtomicUsize; 2],
+    at: [AtomicUsize; TABLE_COUNT],
     released: AtomicU64,
     lock: Mutex<()>,
 }
@@
         Self {
-            at: [const { AtomicUsize::new(0) }; 2],
+            at: [const { AtomicUsize::new(0) }; TABLE_COUNT],
             released: AtomicU64::new(0),
             lock: Mutex::new(()),
         }
@@
-    fn note(&self, mut views: impl FnMut() -> [Option<View>; 2]) {
+    fn note_entries(&self, entries: &[(usize, u64)], mut read_view: impl FnMut(u64) -> Option<View>) {
+        if entries.is_empty() {
+            return;
+        }
+        for _ in 0..2 {
+            let released = self.released.load(Acquire);
+            let mut found = [None; TABLE_COUNT];
+            let mut same = true;
+            for &(table, at) in entries {
+                if table < TABLE_COUNT {
+                    if let Some(View::Shader(texture, _)) = read_view(at) {
+                        found[table] = Some(texture);
+                        if self.at[table].load(Acquire) != texture {
+                            same = false;
+                        }
+                    }
+                }
+            }
+            // Steady state: every listed slot already holds the same resource
+            // and no release interleaved; skip the lock.
+            if same && self.released.load(Acquire) == released {
+                return;
+            }
+            let _naming = self.lock.lock().unwrap_or_else(|e| e.into_inner());
+            if self.released.load(Acquire) != released {
+                continue;
+            }
+            for (at, texture) in self.at.iter().zip(found) {
+                if let Some(texture) = texture {
+                    at.store(texture, Release);
+                }
+            }
+            return;
+        }
+    }
+
+    /// The two colour views as one call: kept for tests and the old shape.
+    fn note(&self, mut views: impl FnMut() -> [Option<View>; 2]) {
+        let (_, at) = VIEWS_AT;
+        let mut held: [Option<View>; 2] = [None, None];
+        self.note_entries(&[(0, at[0]), (1, at[1])], |dwords| {
+            if dwords == at[0] {
+                held = views();
+                held[0].take()
+            } else if dwords == at[1] {
+                held[1].take()
+            } else {
+                None
+            }
+        });
+    }
@@
-    fn both(&self) -> bool {
-        self.at.iter().all(|at| at.load(Relaxed) != 0)
+    /// Both colour slots hold a texture.
+    fn both(&self) -> bool {
+        self.at[0].load(Relaxed) != 0 && self.at[1].load(Relaxed) != 0
+    }
+
+    /// The width slot holds a texture.
+    fn width(&self) -> bool {
+        self.at[2].load(Relaxed) != 0
     }
@@
 pub(crate) fn resolves(hash: &str) -> bool {
-    RESOLVE.contains(&hash) && crate::perf_flags::hair_tables()
+    !views(hash).is_empty() && crate::perf_flags::hair_tables()
 }
 
-/// The pass is dispatched with the views that `views` finds at [`VIEWS_AT`].
+fn said() {
+    static COLOURS: std::sync::Once = std::sync::Once::new();
+    if !COLOURS.is_completed() && TABLES.both() {
+        COLOURS.call_once(|| tracing::info!("hair: the pass that draws it named its two colour tables"));
+    }
+    static WIDTH: std::sync::Once = std::sync::Once::new();
+    if !WIDTH.is_completed() && TABLES.width() {
+        WIDTH.call_once(|| tracing::info!("hair: the pass that builds strands named the width table"));
+    }
+}
+
+/// A hair pass lists its `(table index, dword offset)` views in `entries`;
+/// `read_view` must resolve the bound root table 0.
+pub(crate) fn note_entries(entries: &[(usize, u64)], read_view: impl FnMut(u64) -> Option<View>) {
+    #[cfg(test)]
+    tests::count(&tests::LOOKED);
+    TABLES.note_entries(entries, read_view);
+    said();
+}
+
+/// The colour pass is dispatched with the views that `views` finds at [`VIEWS_AT`].
 pub(crate) fn note(views: impl FnMut() -> [Option<View>; 2]) {
     #[cfg(test)]
     tests::count(&tests::LOOKED);
     TABLES.note(views);
-    // With the two lines of `read` and the one of `written_first`, a log
-    // tells a pass that never came from tables whose copy never did.
-    static SAID: std::sync::Once = std::sync::Once::new();
-    if !SAID.is_completed() && TABLES.both() {
-        SAID.call_once(|| tracing::info!("hair: the pass that draws it named its two colour tables"));
-    }
+    said();
 }
```

Notes:
- `forget()` and `holds()` already iterate `self.at`; no change needed once the array is length 3.
- `views()` returns dword offsets. If the port is mirrored to upstream literals, divide upstream
  byte offsets by 4 (`31*32/4 = 31*8`, `30*32/4 = 30*8`).
- `note()`'s closure re-calls `views()` on the retry pass because the first entry's dword offset
  matches `at[0]` each iteration.
- `STRAND_WIDTH` is shared with `t4.rs:645`; keep it `pub(crate)` and reference it in the
  `resolves` test so the negative admission test stays as is.

### 6.2 `crates/suspect-gpu/src/draw.rs`

```diff
@@
-    /// The bound pipeline is the pass that puts hair into the G-buffer: its
-    /// table names the hair's two colour textures (`crate::hairtables`).
+    /// The bound pipeline reads the hair's tables (the colour resolve or the
+    /// strand-width builder): its root table names them at `entries`.
     #[cold]
     #[inline(never)]
-    fn note_hair_tables(&self) {
-        let (slot, places) = crate::hairtables::VIEWS_AT;
-        crate::hairtables::note(|| {
-            places.map(|dwords| {
-                let heap = match self.heaps[0] {
-                    0 => return None,
-                    h => crate::descriptor::heap(h as This),
-                };
-                let (heap_start, heap_end) = heap.checked_view_bounds()?;
-                let Root::Table(base) = self.roots_ref(true).get(slot)? else {
-                    return None;
-                };
-                let handle = crate::rrhit::checked_descriptor_handle(*base, dwords, heap_start, heap_end)?;
-                crate::descriptor::view_safe(handle, heap.owns_memory())
-            })
+    fn note_hair_tables(&self, entries: &[(usize, u64)]) {
+        let slot = crate::hairtables::VIEWS_AT.0;
+        crate::hairtables::note_entries(entries, |dwords| {
+            let heap = match self.heaps[0] {
+                0 => return None,
+                h => crate::descriptor::heap(h as This),
+            };
+            let (heap_start, heap_end) = heap.checked_view_bounds()?;
+            let Root::Table(base) = self.roots_ref(true).get(slot)? else {
+                return None;
+            };
+            let handle = crate::rrhit::checked_descriptor_handle(*base, dwords, heap_start, heap_end)?;
+            crate::descriptor::view_safe(handle, heap.owns_memory())
         });
     }
```

Call sites (`draw.rs:8572-8574` and `:14107-14109`):

```diff
         if p.hair_resolve {
-            self.note_hair_tables();
+            self.note_hair_tables(p.hair_views);
         }
```

### 6.3 `crates/suspect-gpu/src/pipeline/host.rs`

```diff
     /// True for the pass that puts hair into the G-buffer, whose table names
     /// the hair's colour textures (`crate::hairtables`).
     pub(crate) hair_resolve: bool,
+    /// The hair-table `(table index, dword offset)` entries this pipeline
+    /// reads, from `crate::hairtables::views`; empty for every other pipeline.
+    pub(crate) hair_views: &'static [(usize, u64)],
```

Initializer at `:2393` (multi-stage):

```diff
                 hair_resolve: shaders.iter().any(|s| crate::hairtables::resolves(&s.hash)),
+                hair_views: shaders
+                    .iter()
+                    .find_map(|s| {
+                        let views = crate::hairtables::views(&s.hash);
+                        (!views.is_empty()).then_some(views)
+                    })
+                    .unwrap_or(&[]),
```

Initializer at `:4246` (single-shader test/compute path):

```diff
             hair_resolve: crate::hairtables::resolves(&shader.hash),
+            hair_views: crate::hairtables::views(&shader.hash),
```

Initializers at `:2517`, `:2624`, `:2835`:

```diff
             hair_resolve: false,
+            hair_views: &[],
```

### 6.4 Tests to extend

- `crates/suspect-gpu/src/hairtables.rs` `mod tests` (`:177-317`):
  - extend `resolves` test (`:280-285`) to assert `resolves(STRAND_WIDTH)` and
    `views(STRAND_WIDTH) == &[(2, 30 * 8)]`, and that `views("1c8165626a581de4")` is the two colour
    entries; assert unknown/partial/uppercase hashes return `&[]` (keep `t4.rs:645` untouched).
  - add a three-slot `note_entries` test: colour entries fill slots 0/1; width entry at dword 240
    fills slot 2 without clobbering 0/1; a later colour naming leaves slot 2; `forget(0x30)` clears
    only the width slot; a `forget` interleaved during width lookup is retried and does not publish
    the released texture (mirror upstream's `note_entries_updates_width_slot_without_clobbering_...`).
- `crates/suspect-gpu/src/descriptor/table_memo_tests.rs:2784-2870`:
  - grow `textures` to 3 (`[(); 3]` at slot 30 for the width view, 31/32 for colours), `named` to
    `[false; 3]`, `forget` over all three; add `("72f552f4553fb5f9", true, 1)` to the matrix and
    assert the width texture is named; update `state.note_hair_tables(...)` at `:2862` to pass
    `crate::hairtables::views("1c8165626a581de4")` (or the pipeline's `hair_views`).
- `crates/suspect-gpu/src/list/hair_table_tests.rs`:
  - `name(at: [usize; 2])` -> accept a slice or add `name3([usize; 3])`; add the width table as a
    third named texture in `only_a_table_keeps_the_rows_its_copy_was_recorded_with` (`:212-238`) to
    prove both direct and thin paths snapshot a width-table copy; add a `TableRows` replay case.
- Build: repo's usual command (see `port\suspicion\tools\build-suspicion.ps1` / engine `cargo test`
  target for `suspect-gpu`); tests needing D3D12 print `skip: no D3D12 device` when no adapter.

## 7. Diagnostics (optional, read-only on source)

- The added one-time info logs in `said()` distinguish "pass named the width table" from "copy read
  at recording" in existing logs; no new env vars.
- If H3 needs proving, add a `#[cfg(feature = "diagnostics")]` or env-gated counter (e.g.
  `SUSPECT_HAIR_TABLES=count` prints once per 1000 frames per table: named?, copies snapshotted,
  copies left to submission, `written_first` hits). That is the only way to confirm every colour
  and width copy takes the snapshot path every frame; the current `Once` logs cannot.

## 8. What was not verified

- No engine source edits, no build, no runtime test of the proposed patch (task is read-only).
- Cannot confirm from the existing log that all per-frame hair table copies on both colour tables
  took the snapshot path; only that the path is enabled, named, and succeeded at least once.
- Whether the visible grey is table-related or shading-related remains open until the one-session
  A/B in H2 and the H1 patch are run.

## 9. Ranked next steps

1. Apply §6 (port `b6f2bd9` three-table tracking), run the hair tests, rebuild.
2. Run the H2 A/B with `SUSPECT_HAIR_TILE_SHADOWS=off` and with `ray_reconstruction = false` at the
   same 30 fps view; compare Lucia's crown against `14-55-14.png`.
3. If grey persists, add the §7 per-table counters and inspect which copies miss the snapshot.
