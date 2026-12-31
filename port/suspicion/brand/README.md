# Suspicion VI brand assets — S-mark icon

## Chosen icon

The S mark is original vector geometry, not sourced from any game: a thick geometric **S band** in a
cyan-to-cold-white-to-lavender gradient, set on a dark **midnight rounded tile** with an aurora rim.

- View box 42 × 46; a 9.6-unit band on two 9.0-radius arcs centred at (21, 14) and (21, 32), tangent at the middle
  (21, 23), upper terminal cut at -40° and lower at 140°; the outline is point-symmetric about (21, 23).
- S gradient: cyan `#3FE7FF` → cold white `#ECF8FF` (mid) → lavender `#B28CFF`; below 24 units the in-game mark
  uses cold white `#F5F9FF` (engine `logo.rs` `INK` / `SILVER`).
- Tile: rounded corners radius 27% of the side, gradient `#192338` → `#060912` at 62°, rim gradient cyan → lavender
  at 45° (4% of the side). This matches `Brand.DrawAppMark` in the launcher.

## Files

| File | What it is |
| --- | --- |
| `brand\suspicion.ico` | Canonical application icon — 9 PNG-compressed entries: 16, 20, 24, 32, 40, 48, 64, 128, 256 px (tile + S mark). |
| `brand\suspicion-icon-256.png` | Tile icon preview, 256 px. |
| `brand\suspicion-icon-512.png` | Tile icon preview, 512 px. |
| `launcher-src\SuspicionLauncher\Assets\suspicion.ico` | Launcher `ApplicationIcon` and embedded `SuspicionLauncher.app.ico` resource. |
| `launcher-src\SuspicionLauncher\Assets\suspicion-mark-256.png` | Embedded in-app S-mark PNG (transparent background). |
| `launcher-src\SuspicionLauncher\Assets\suspicion-mark-512.png` | In-app S-mark PNG at 512 px (transparent background). |
| `engine-src\crates\suspect-gpu\assets\suspicion.ico` | Engine icon resource 1, used by `apps\suspect\build.rs` and `WM_SETICON`. |
| `engine-src\crates\suspect-gpu\assets\suspicion-mark-256.png` | Engine-side S-mark PNG (transparent background). |

Regenerate everything from the repository root with:

```powershell
pwsh -NoProfile -File .\port\suspicion\tools\make-brand-assets.ps1
```

The `source-*` files in this folder are local reference art only and are gitignored; the S mark and its generated
outputs are original procedural drawings.

## Palette reference (`Brand.cs`)

- Midnight glass: void `#05060B`, base `#080C15`, raised `#0F1624`, overlay `#162033`, hover `#1F2D47`,
  line `#1D2940`, line-soft `#141C2B`.
- Text: `#F7F9FF`, secondary `#C6D0E4`, tertiary `#93A1BC`, muted `#65738E`.
- Aurora: cyan `#3FE7FF`, azure `#6E8BFF`, lavender `#B28CFF`, hot `#FF5FD2`, cyan-deep `#1FA9DC`.
- State: green `#4CF0AE`, amber `#FFC96E`, rose `#FF6E90`.

## Provenance

- The S mark, tile and aurora rim are original artwork drawn procedurally in `tools\make-brand-assets.ps1`; the same
  geometry is painted at runtime by `Brand.DrawMark` / `Brand.DrawAppMark` and by the engine's `logo.rs`.
- No GTA 6 key art, package logo or third-party icon is used for the Suspicion VI brand.
- `C:\Games\GTA6` is read-only and untouched by the asset script.
