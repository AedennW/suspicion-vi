//! The Suspicion VI mark: a thick geometric S with soft cut terminals on the upper-right and lower-left, drawn
//! with the painter's rectangles: the painter has no picture and no free shape. Each pixel row of the output is
//! worked out from the mark's outline, so its edges are as fine as the screen's pixels at any size. Nothing is
//! allocated.

use suspect_ui::primitives::Rect;
use suspect_ui::theme::Rgba;
use suspect_ui::views::Painter;

/// Cold white: the mark's one colour up to 24 units tall.
pub const INK: Rgba = Rgba::hex(0xF5F9FF);
/// The mark's gradient from 32 units up, along its diagonal: ion cyan, cold white, lavender. [`paint_silver`] draws it.
pub const SILVER: [Rgba; 3] = [Rgba::hex(0x35E0FF), Rgba::hex(0xEAF7FF), Rgba::hex(0xB49BFF)];
/// The drawing's own size, the mark's view box; [`paint`] scales it.
pub const WIDE: f32 = 42.0;
pub const HIGH: f32 = 46.0;

/// The S band, its arcs flattened to 7.5 degree steps: a 9.6-unit band on two 9.0-radius arcs centred at (21, 14)
/// and (21, 32), tangent at the middle (21, 23), with the upper terminal cut at -40 degrees and the lower at 140
/// degrees. The outline is point-symmetric about (21, 23).
const S: [(f32, f32); 126] = [
    (31.57, 5.13), (30.34, 3.84), (28.95, 2.72), (27.42, 1.79), (25.79, 1.06), (24.08, 0.55),
    (22.32, 0.26), (20.53, 0.21), (18.76, 0.38), (17.02, 0.79), (15.34, 1.41), (13.77, 2.25),
    (12.31, 3.28), (11.00, 4.49), (9.85, 5.86), (8.90, 7.37), (8.14, 8.99), (7.60, 10.69),
    (7.29, 12.45), (7.20, 14.23), (7.35, 16.01), (7.72, 17.76), (8.32, 19.44), (9.13, 21.03),
    (10.14, 22.51), (11.32, 23.84), (12.68, 25.01), (14.17, 25.99), (15.77, 26.77), (17.47, 27.34),
    (19.22, 27.68), (21.00, 27.80), (21.54, 27.84), (22.08, 27.94), (22.59, 28.11), (23.08, 28.35),
    (23.53, 28.65), (23.94, 29.01), (24.31, 29.41), (24.61, 29.86), (24.86, 30.34), (25.04, 30.86),
    (25.16, 31.39), (25.20, 31.93), (25.17, 32.47), (25.08, 33.01), (24.91, 33.52), (24.68, 34.02),
    (24.39, 34.48), (24.04, 34.89), (23.64, 35.26), (23.20, 35.58), (22.72, 35.83), (22.21, 36.02),
    (21.68, 36.14), (21.14, 36.20), (20.60, 36.18), (20.06, 36.09), (19.54, 35.94), (19.04, 35.72),
    (18.58, 35.43), (18.16, 35.09), (17.78, 34.70), (10.43, 40.87), (11.66, 42.16), (13.05, 43.28),
    (14.58, 44.21), (16.21, 44.94), (17.92, 45.45), (19.68, 45.74), (21.47, 45.79), (23.24, 45.62),
    (24.98, 45.21), (26.66, 44.59), (28.23, 43.75), (29.69, 42.72), (31.00, 41.51), (32.15, 40.14),
    (33.10, 38.63), (33.86, 37.01), (34.40, 35.31), (34.71, 33.55), (34.80, 31.77), (34.65, 29.99),
    (34.28, 28.24), (33.68, 26.56), (32.87, 24.97), (31.86, 23.49), (30.68, 22.16), (29.32, 20.99),
    (27.83, 20.01), (26.23, 19.23), (24.53, 18.66), (22.78, 18.32), (21.00, 18.20), (20.46, 18.16),
    (19.92, 18.06), (19.41, 17.89), (18.92, 17.65), (18.47, 17.35), (18.06, 16.99), (17.69, 16.59),
    (17.39, 16.14), (17.14, 15.66), (16.96, 15.14), (16.84, 14.61), (16.80, 14.07), (16.83, 13.53),
    (16.92, 12.99), (17.09, 12.48), (17.32, 11.98), (17.61, 11.52), (17.96, 11.11), (18.36, 10.74),
    (18.80, 10.42), (19.28, 10.17), (19.79, 9.98), (20.32, 9.86), (20.86, 9.80), (21.40, 9.82),
    (21.94, 9.91), (22.46, 10.06), (22.96, 10.28), (23.42, 10.57), (23.84, 10.91), (24.22, 11.30),
];

/// The mark's outline, in the drawing's units.
pub const OUTLINES: [&[(f32, f32)]; 1] = [&S];

/// The winter Santa hat, as (u0, v0, u1, v1, white) rectangles in the drawing's 42 x 46 units. The brim bottom
/// (v 5.2) and the pom's right edge (u 31.6) sit on the S's upper-right terminal corner at (31.57, 5.13), so the
/// hat ends with the S instead of hanging past it. The cap rises above the view box (v -7.0) like a hat on the
/// mark's top; the launcher's `Brand.DrawSeasonalAppMark` draws this same table.
pub const WINTER_HAT: [(f32, f32, f32, f32, bool); 5] = [
    (21.2, -1.6, 30.6, 1.6, false),
    (23.6, -4.2, 31.0, -1.2, false),
    (26.6, -6.6, 31.4, -3.8, false),
    (19.6, 1.2, 31.6, 5.2, true),
    (28.4, -7.0, 31.6, -3.8, true),
];

/// The most pixels a row may have.
const MOST: usize = 640;
/// The lines each pixel row is measured on, and the steps its edges fade in.
const LINES: usize = 4;
const STEPS: f32 = 16.0;

/// Adds the part of each pixel that `from..to` covers, times `share`.
fn cover(row: &mut [f32; MOST], from: f32, to: f32, share: f32) {
    let (from, to) = (from.clamp(0.0, MOST as f32), to.clamp(0.0, MOST as f32));
    let mut x = from;
    while x < to {
        let pixel = x as usize;
        let end = to.min((pixel + 1) as f32);
        if let Some(c) = row.get_mut(pixel) {
            *c += (end - x) * share;
        }
        x = end;
    }
}

/// The spans of the line `y` inside an outline, in the drawing's units.
fn spans(outline: &[(f32, f32)], y: f32, mut span: impl FnMut(f32, f32)) {
    let mut at = [0.0f32; 8];
    let mut n = 0;
    for (i, &(x0, y0)) in outline.iter().enumerate() {
        let (x1, y1) = outline[(i + 1) % outline.len()];
        if (y0 <= y) != (y1 <= y) && n < at.len() {
            at[n] = x0 + (y - y0) / (y1 - y0) * (x1 - x0);
            n += 1;
        }
    }
    at[..n].sort_unstable_by(f32::total_cmp);
    for pair in at[..n].chunks_exact(2) {
        span(pair[0], pair[1]);
    }
}

/// The colour `t` of the way along `stops`.
fn along(stops: [Rgba; 3], t: f32) -> Rgba {
    if t < 0.5 { stops[0].mix_srgb(stops[1], t * 2.0) } else { stops[1].mix_srgb(stops[2], t * 2.0 - 1.0) }
}

/// The logo `high` tall, its left top corner at `x`, `y`.
pub fn paint(p: &mut Painter, x: f32, y: f32, high: f32, color: Rgba) {
    draw(p, x, y, high, [color; 3]);
}

/// The logo in its gradient, for 32 units of height and up.
pub fn paint_silver(p: &mut Painter, x: f32, y: f32, high: f32) {
    draw(p, x, y, high, SILVER);
}

/// The seasonal mark: the S in the season's three-stop gradient with a pixel motif on its open side —
/// a Santa hat and snow for winter, blossoms for spring, a sun and waves for summer, leaves for autumn.
/// The S keeps the same bounding box as [`paint`] / [`paint_silver`]; only the winter hat's cap rises a little
/// above the box's top edge (to v -7.0), and every season's motif stays within its width.
pub fn paint_season(p: &mut Painter, x: f32, y: f32, high: f32, season: crate::season::Season) {
    let pal = season.palette();
    draw(p, x, y, high, pal.stops());
    paint_motif(p, x, y, high, pal);
}

fn paint_motif(p: &mut Painter, x: f32, y: f32, high: f32, pal: crate::season::SeasonPalette) {
    let s = p.s;
    let (left, top) = ((x * s).round(), (y * s).round());
    let scale = (high * s / HIGH).min(MOST as f32 / WIDE);
    if scale <= 0.0 {
        return;
    }
    let (w, h) = (WIDE * scale, HIGH * scale);
    // Rects are placed in the mark's own drawing units so the motif scales with it.
    let unit = |u: f32, v: f32, rw: f32, rh: f32| {
        Rect::new(
            (left + u * w) / s,
            (top + v * h) / s,
            rw * w / s,
            rh * h / s,
        )
    };
    let dot = |p: &mut Painter, u: f32, v: f32, size: f32, c: Rgba| {
        p.rect(unit(u, v, size * HIGH / WIDE, size), c, 0.0);
    };
    let white = Rgba::hex(0xF8FBFF);
    match pal.season {
        crate::season::Season::Winter => {
            // Santa hat seated on the S's upper-right terminal; see WINTER_HAT.
            let red = Rgba::hex(0xE23B4C);
            for &(u0, v0, u1, v1, pale) in &WINTER_HAT {
                p.rect(unit(u0 / WIDE, v0 / HIGH, (u1 - u0) / WIDE, (v1 - v0) / HIGH), if pale { white } else { red }, 0.0);
            }
            // Pixel snowflakes drifting around the S.
            dot(p, 0.055, 0.115, 0.050, white);
            dot(p, 0.125, 0.115, 0.050, white);
            dot(p, 0.090, 0.070, 0.050, white);
            dot(p, 0.090, 0.160, 0.050, white);
            dot(p, 0.075, 0.850, 0.040, pal.accent);
            dot(p, 0.040, 0.890, 0.040, pal.accent);
            dot(p, 0.110, 0.890, 0.040, pal.accent);
            dot(p, 0.950, 0.690, 0.035, white);
        }
        crate::season::Season::Spring => {
            // Two pixel blossoms with a mint centre and loose petals.
            let flower = |p: &mut Painter, u: f32, v: f32, r: f32, petal: Rgba, heart: Rgba| {
                p.rect(unit(u - r * 0.45, v - r * 1.55, r * 0.9, r * 0.9), petal, 0.0);
                p.rect(unit(u - r * 0.45, v + r * 0.55, r * 0.9, r * 0.9), petal, 0.0);
                p.rect(unit(u - r * 1.55, v - r * 0.45, r * 0.9, r * 0.9), petal, 0.0);
                p.rect(unit(u + r * 0.55, v - r * 0.45, r * 0.9, r * 0.9), petal, 0.0);
                p.rect(unit(u - r * 0.42, v - r * 0.42, r * 0.84, r * 0.84), heart, 0.0);
            };
            flower(p, 0.845, 0.130, 0.070, pal.accent, pal.accent2);
            flower(p, 0.115, 0.810, 0.055, white, pal.accent2);
            dot(p, 0.640, 0.060, 0.040, pal.accent2);
            dot(p, 0.930, 0.300, 0.040, pal.accent);
            dot(p, 0.060, 0.200, 0.035, pal.accent);
        }
        crate::season::Season::Summer => {
            // A pixel sun by the S's upper-right terminal and two cyan waves under it.
            let (u, v) = (0.845, 0.130);
            p.rect(unit(u - 0.055, v - 0.055, 0.11, 0.11), pal.accent, 0.0);
            p.rect(unit(u - 0.016, v - 0.170, 0.032, 0.085), pal.accent, 0.0);
            p.rect(unit(u - 0.016, v + 0.085, 0.032, 0.085), pal.accent, 0.0);
            p.rect(unit(u - 0.185, v - 0.018, 0.095, 0.036), pal.accent, 0.0);
            p.rect(unit(u + 0.070, v - 0.018, 0.085, 0.036), pal.accent, 0.0);
            p.rect(unit(0.68, 0.250, 0.18, 0.030), pal.accent2, 0.0);
            p.rect(unit(0.045, 0.720, 0.070, 0.030), pal.accent2, 0.0);
            p.rect(unit(0.115, 0.720, 0.060, 0.030), pal.accent2, 0.0);
            p.rect(unit(0.055, 0.780, 0.14, 0.030), pal.accent2, 0.0);
            dot(p, 0.945, 0.690, 0.045, pal.accent3);
        }
        crate::season::Season::Autumn => {
            // Two stepped pixel leaves, one warm orange, one amber, with drifting specks.
            p.rect(unit(0.800, 0.060, 0.075, 0.050), pal.accent, 0.0);
            p.rect(unit(0.830, 0.105, 0.075, 0.050), pal.accent, 0.0);
            p.rect(unit(0.860, 0.150, 0.075, 0.050), pal.accent, 0.0);
            p.rect(unit(0.900, 0.190, 0.050, 0.030), pal.accent2, 0.0);
            p.rect(unit(0.065, 0.760, 0.060, 0.040), pal.accent2, 0.0);
            p.rect(unit(0.095, 0.800, 0.060, 0.040), pal.accent2, 0.0);
            p.rect(unit(0.125, 0.840, 0.060, 0.040), pal.accent2, 0.0);
            dot(p, 0.660, 0.050, 0.040, pal.accent2);
            dot(p, 0.935, 0.560, 0.040, pal.accent);
            dot(p, 0.060, 0.230, 0.035, pal.accent);
        }
    }
}

/// The logo in `stops`, from its left top corner to its right bottom one.
fn draw(p: &mut Painter, x: f32, y: f32, high: f32, stops: [Rgba; 3]) {
    let s = p.s;
    let (left, top) = ((x * s).round(), (y * s).round());
    let scale = (high * s / HIGH).min(MOST as f32 / WIDE);
    if scale <= 0.0 {
        return;
    }
    let flat = stops[0] == stops[1] && stops[1] == stops[2];
    let (wide, tall) = (WIDE * scale, HIGH * scale);
    let step = STEPS as u8;
    for line in 0..tall.ceil() as usize {
        let mut row = [0.0f32; MOST];
        for k in 0..LINES {
            let y = (line as f32 + (k as f32 + 0.5) / LINES as f32) / scale;
            for outline in OUTLINES {
                spans(outline, y, |a, b| cover(&mut row, a * scale, b * scale, 1.0 / LINES as f32));
            }
        }
        let level = |x: usize| row.get(x).map_or(0, |c| (c * STEPS).round().min(STEPS) as u8);
        let mut start = 0;
        while start < MOST {
            let l = level(start);
            let mut end = start + 1;
            while end < MOST && level(end) == l {
                end += 1;
            }
            if l > 0 {
                let r = Rect::new((left + start as f32) / s, (top + line as f32) / s, (end - start) as f32 / s, 1.0 / s);
                let ink = |at: f32| {
                    let c = along(stops, ((at / wide + line as f32 / tall) * 0.5).clamp(0.0, 1.0));
                    c.with_alpha((u16::from(c.a) * u16::from(l) / u16::from(step)) as u8)
                };
                if flat {
                    p.rect(r, ink(0.0), 0.0);
                } else {
                    let (a, b) = (start as f32, end as f32);
                    p.gradient(r, [ink(a), ink((a + b) * 0.5), ink(b)], 90.0, 0.0);
                }
            }
            start = end;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn area(outline: &[(f32, f32)]) -> f32 {
        let twice: f32 = (0..outline.len())
            .map(|i| {
                let ((x0, y0), (x1, y1)) = (outline[i], outline[(i + 1) % outline.len()]);
                x0 * y1 - x1 * y0
            })
            .sum();
        twice.abs() * 0.5
    }

    #[test]
    fn the_rows_cover_the_area_of_the_outline() {
        for outline in OUTLINES {
            let (scale, mut sum) = (2.0, 0.0);
            for line in 0..(HIGH * scale).ceil() as usize {
                let mut row = [0.0f32; MOST];
                for k in 0..LINES {
                    let y = (line as f32 + (k as f32 + 0.5) / LINES as f32) / scale;
                    spans(outline, y, |a, b| cover(&mut row, a * scale, b * scale, 1.0 / LINES as f32));
                }
                assert!(row.iter().all(|&c| c <= 1.001));
                sum += row.iter().sum::<f32>() / (scale * scale);
            }
            assert!((sum - area(outline)).abs() < area(outline) * 0.01, "{sum} for {}", area(outline));
        }
    }

    #[test]
    fn the_outlines_stay_inside_the_drawing() {
        for &(x, y) in OUTLINES.into_iter().flatten() {
            assert!((0.0..=WIDE).contains(&x) && (0.0..=HIGH).contains(&y), "{x}, {y}");
        }
    }

    /// The Suspicion mark: a thick S band, point-symmetric about its middle, open upper-right and lower-left.
    #[test]
    fn the_mark_is_the_suspicion_s() {
        assert_eq!((WIDE, HIGH), (42.0, 46.0));
        let band = area(OUTLINES[0]);
        assert!((band - 691.7).abs() < 6.0, "{band}");
        // Point symmetry about (21, 23): every point has its counterpart across the centre.
        for &(x, y) in OUTLINES[0] {
            let twin = (WIDE - x, HIGH - y);
            assert!(
                OUTLINES[0].iter().any(|&(a, b)| (a - twin.0).abs() < 0.02 && (b - twin.1).abs() < 0.02),
                "{twin:?}"
            );
        }
        // Bounds: 7.20..34.80 across and 0.21..45.79 down.
        let (mut min_x, mut max_x, mut min_y, mut max_y) = (f32::MAX, f32::MIN, f32::MAX, f32::MIN);
        for &(x, y) in OUTLINES[0] {
            min_x = min_x.min(x);
            max_x = max_x.max(x);
            min_y = min_y.min(y);
            max_y = max_y.max(y);
        }
        assert!((min_x - 7.20).abs() < 0.02 && (max_x - 34.80).abs() < 0.02, "{min_x} {max_x}");
        assert!((min_y - 0.21).abs() < 0.02 && (max_y - 45.79).abs() < 0.02, "{min_y} {max_y}");
        // Open terminals: the upper-right end starts at (31.57, 5.13); the lower-left end mirrors it.
        assert_eq!(OUTLINES[0][0], (31.57, 5.13));
        assert_eq!(OUTLINES[0][63], (10.43, 40.87));
        assert_eq!(along(SILVER, 0.0), SILVER[0]);
        assert_eq!(along(SILVER, 0.5), SILVER[1]);
        assert_eq!(along(SILVER, 1.0), SILVER[2]);
    }

    /// The winter Santa hat ends where the S ends: its right edge (pom and brim at u 31.6) sits on the upper-right
    /// terminal's outer corner (31.57, 5.13), nothing reaches the mark's right edge, and the cap stands above the
    /// top; the pom is the top-right tile over the stepped cap.
    #[test]
    fn the_winter_hat_ends_with_the_s_terminal() {
        let (terminal_u, terminal_v) = OUTLINES[0][0];
        let (mut right, mut bottom) = (f32::MIN, f32::MIN);
        for &(u0, v0, u1, v1, _) in &WINTER_HAT {
            assert!(u0 >= 0.0 && u1 <= WIDE && u0 < u1 && v0 < v1, "{u0} {v0} {u1} {v1}");
            assert!(v1 <= HIGH && v0 >= -7.0, "{v0} {v1}");
            right = right.max(u1);
            bottom = bottom.max(v1);
        }
        assert!((right - terminal_u).abs() <= 0.05, "hat right edge {right} vs terminal {terminal_u}");
        assert!((bottom - terminal_v).abs() <= 0.1, "hat bottom {bottom} vs terminal {terminal_v}");
        // Brim: the white band on the terminal. Pom: the white tile above it, flush right.
        let pale: Vec<_> = WINTER_HAT.iter().filter(|r| r.4).collect();
        let brim = pale.iter().find(|r| r.3 > 0.0).expect("brim");
        let pom = pale.iter().find(|r| r.3 < 0.0).expect("pom");
        assert_eq!((brim.0, brim.2, brim.3), (19.6, 31.6, 5.2));
        assert_eq!((pom.0, pom.2, pom.3), (28.4, 31.6, -3.8));
        assert!(pom.1 < brim.1 && pom.2 == brim.2);
    }

    /// One hat, two renderers: the launcher's `Brand.DrawSeasonalAppMark` carries the same five rectangles as
    /// [`WINTER_HAT`] so the seasonal tile and the in-game menu mark cannot drift apart.
    #[test]
    fn the_winter_hat_matches_the_launcher_mark() {
        let cs = include_str!("../../../../launcher-src/SuspicionLauncher/Brand.cs");
        let mut rows: Vec<(f32, f32, f32, f32)> = Vec::new();
        for line in cs.lines() {
            let Some(rest) = line.trim().strip_prefix("Hat(") else { continue };
            let Some(args) = rest.strip_suffix(");") else { continue };
            let nums: Vec<f32> = args
                .split(',')
                .take(4)
                .map(|a| a.trim().trim_end_matches('f').parse::<f32>().unwrap_or_else(|_| panic!("Hat args: {line}")))
                .collect();
            rows.push((nums[0], nums[1], nums[2], nums[3]));
        }
        let ours: Vec<(f32, f32, f32, f32)> = WINTER_HAT.iter().map(|&(u0, v0, u1, v1, _)| (u0, v0, u1, v1)).collect();
        assert_eq!(rows.len(), ours.len(), "Brand.cs Hat rows: {rows:?}");
        assert_eq!(rows, ours);
    }
}
