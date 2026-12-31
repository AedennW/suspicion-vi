//! Seasonal menu theming over the real painter: every season gets its own frame, the toggle off is the baseline
//! obsidian menu, the boot card follows the same theme, and the HUD / gameplay overlays never change.

use std::collections::BTreeSet;
use std::sync::atomic::{AtomicU64, Ordering};

use suspect_ingame_ui::line::Line;
use suspect_ingame_ui::paint::{BOX_MARGIN, View, box_width, overlay};
use suspect_ingame_ui::prewarm::PrewarmView;
use suspect_ingame_ui::season::{MenuTheme, Season};
use suspect_ingame_ui::settings::{SettingId, Settings, value};
use suspect_ingame_ui::showcase::{RecordingHost, display_4k};
use suspect_ingame_ui::{
    AchievementNotice, AchievementTier, AchievementToastPosition, OverlayShell, PrewarmLook, PrewarmReport, Tab,
    ToastKind, ViewMode,
};
use suspect_ui::primitives::{FramePacket, OutputSpec, SLOT_MIDDLE};
use suspect_ui::raster::{Image, render};
use suspect_ui::shade::UiParams;
use suspect_ui::text::{ATLAS_SIZE, TextSystem};
use suspect_ui::views::Painter;

const W: u32 = 1920;
const H: u32 = 1080;

fn solid(rgb: [u8; 3]) -> Image {
    let rgba = (0..W * H).flat_map(|_| [rgb[0], rgb[1], rgb[2], 255]).collect();
    Image { width: W, height: H, rgba }
}

fn quiet() -> Settings {
    Settings::defaults()
        .with(SettingId::BootHint, value::OFF)
        .with(SettingId::PerfHud, value::HUD_OFF)
}

fn render_view(v: &View, backdrop: &Image) -> Image {
    let mut text = TextSystem::new();
    let mut packet = FramePacket::with_capacity();
    packet.reset(OutputSpec::new(W, H, 1), 1);
    let mut p = Painter::new(&mut packet, &mut text);
    overlay(&mut p, v);
    assert!(p.error().is_none(), "painter error: {:?}", p.error());
    packet.finish();
    render(&packet, backdrop, text.atlas().pixels(), ATLAS_SIZE, UiParams::default())
}

fn themed_shell(theme: MenuTheme) -> OverlayShell {
    let mut shell = OverlayShell::new(quiet(), display_4k(), 0.0);
    shell.set_season(theme);
    shell
}

fn sheet_view(theme: MenuTheme, tab: Tab) -> View {
    let mut v = themed_shell(theme).view();
    v.sheet = 1.0;
    v.sheet_open = true;
    v.tab = tab;
    v.tab_pos = Tab::ALL.iter().position(|t| *t == tab).unwrap() as f32;
    v.mode = ViewMode::Simple;
    v.mode_pos = 0.0;
    v
}

fn hash(img: &Image) -> u64 {
    // FNV-1a over the RGBA bytes; enough to tell frames apart without pulling sha2 into this test.
    let mut h: u64 = 0xcbf2_9ce4_8422_2325;
    for &b in &img.rgba {
        h ^= u64::from(b);
        h = h.wrapping_mul(0x0000_0100_0000_01b3);
    }
    h
}

fn changed(a: &Image, b: &Image) -> usize {
    a.rgba.chunks_exact(4).zip(b.rgba.chunks_exact(4)).filter(|(x, y)| x != y).count()
}

/// What the sheet itself paints, ignoring the dark backdrop that fills the rest of the frame.
#[derive(Debug)]
struct SheetTone {
    mean: [f64; 3],
    /// Saturated pixels (chroma >= 16, value >= 32) bucketed by hue angle.
    red: usize,
    blue: usize,
    purple: usize,
    pink: usize,
    /// Bright, strongly coloured warm pixels: the season's lit accent rather than the ground.
    bright_warm: usize,
}

fn hue_deg(r: f64, g: f64, b: f64) -> f64 {
    let max = r.max(g).max(b);
    let min = r.min(g).min(b);
    let c = max - min;
    let h = if max == r {
        60.0 * (((g - b) / c) % 6.0)
    } else if max == g {
        60.0 * ((b - r) / c + 2.0)
    } else {
        60.0 * ((r - g) / c + 4.0)
    };
    if h < 0.0 { h + 360.0 } else { h }
}

/// The settings sheet rectangle at 1080p, using the painter's own geometry.
fn sheet_bounds() -> (u32, u32, u32, u32) {
    let sw = box_width(W as f32) as u32;
    let x0 = W - BOX_MARGIN as u32 - sw;
    let y0 = BOX_MARGIN as u32;
    (x0, y0, x0 + sw, H - y0)
}

fn in_sheet(x: u32, y: u32) -> bool {
    let (x0, y0, x1, y1) = sheet_bounds();
    x >= x0 && x < x1 && y >= y0 && y < y1
}

/// The sheet plus a 24 px pad covering its seasonal border glow (measured bleed ~16 px): seasonal decoration belongs to the sheet, not the overlays.
fn in_sheet_or_glow(x: u32, y: u32) -> bool {
    let (x0, y0, x1, y1) = sheet_bounds();
    let pad = 24;
    x >= x0.saturating_sub(pad) && x < x1 + pad && y >= y0.saturating_sub(pad) && y < y1 + pad
}

fn sheet_tone(img: &Image) -> SheetTone {
    let (x0, y0, x1, y1) = sheet_bounds();
    let mut sum = [0u64; 3];
    let mut count = 0u64;
    let mut tone = SheetTone { mean: [0.0; 3], red: 0, blue: 0, purple: 0, pink: 0, bright_warm: 0 };
    for y in y0..y1 {
        for x in x0..x1 {
            let i = ((y * W + x) * 4) as usize;
            let (r, g, b) = (f64::from(img.rgba[i]), f64::from(img.rgba[i + 1]), f64::from(img.rgba[i + 2]));
            sum[0] += r as u64;
            sum[1] += g as u64;
            sum[2] += b as u64;
            count += 1;
            let max = r.max(g).max(b);
            let chroma = max - r.min(g).min(b);
            if chroma < 16.0 || max < 32.0 {
                continue;
            }
            let h = hue_deg(r, g, b);
            if h < 60.0 || h >= 350.0 {
                tone.red += 1;
                if max > 160.0 && chroma > 60.0 {
                    tone.bright_warm += 1;
                }
            } else if h < 260.0 {
                if h >= 150.0 {
                    tone.blue += 1;
                }
            } else if h < 300.0 {
                tone.purple += 1;
            } else if h < 350.0 {
                tone.pink += 1;
            }
        }
    }
    let n = count as f64;
    tone.mean = [sum[0] as f64 / n, sum[1] as f64 / n, sum[2] as f64 / n];
    tone
}

#[test]
fn the_shell_carries_the_palette_only_while_the_toggle_is_on() {
    for season in Season::ALL {
        let on = themed_shell(MenuTheme::enabled(season)).view();
        assert_eq!(on.season, Some(season.palette()), "{season:?} enabled");
        let off = themed_shell(MenuTheme::off(season)).view();
        assert_eq!(off.season, None, "{season:?} disabled");
    }
    // Switching at runtime updates the next view.
    let mut shell = themed_shell(MenuTheme::enabled(Season::Summer));
    assert_eq!(shell.view().season, Some(Season::Summer.palette()));
    shell.set_season(MenuTheme::enabled(Season::Autumn));
    assert_eq!(shell.view().season, Some(Season::Autumn.palette()));
    shell.set_season(MenuTheme::off(Season::Autumn));
    assert_eq!(shell.view().season, None);
}

#[test]
fn every_season_paints_a_distinct_menu_and_toggle_off_is_the_baseline() {
    let backdrop = solid([0x0B, 0x0D, 0x12]);
    for tab in [Tab::Graphics, Tab::Achievements] {
        let baseline_a = render_view(&sheet_view(MenuTheme::off(Season::Winter), tab), &backdrop);
        let baseline_b = render_view(&sheet_view(MenuTheme::off(Season::Summer), tab), &backdrop);
        assert_eq!(hash(&baseline_a), hash(&baseline_b), "{tab:?}: off must not depend on the season");

        let mut hashes = BTreeSet::new();
        hashes.insert(hash(&baseline_a));
        for season in Season::ALL {
            let img = render_view(&sheet_view(MenuTheme::enabled(season), tab), &backdrop);
            let h = hash(&img);
            assert!(hashes.insert(h), "{tab:?}: {season:?} frame is not distinct");
            let diff = changed(&img, &baseline_a);
            assert!(diff > 150_000, "{tab:?} {season:?}: only {diff} pixels differ from the baseline menu");
        }
        assert_eq!(hashes.len(), 5, "{tab:?}: baseline plus four seasons");
    }
}

#[test]
fn seasonal_menus_carry_the_season_s_colour_temperature() {
    let backdrop = solid([0x0B, 0x0D, 0x12]);
    let mut tones = Vec::new();
    for season in Season::ALL {
        let img = render_view(&sheet_view(MenuTheme::enabled(season), Tab::Graphics), &backdrop);
        tones.push((season, sheet_tone(&img)));
    }
    let tone = |s: Season| &tones.iter().find(|(season, _)| *season == s).unwrap().1;

    // Winter: a deep blue night. Blue-hue pixels dominate the saturated sheet, and the mean leans blue.
    let winter = tone(Season::Winter);
    assert!(winter.blue > 500_000, "winter sheet should be a blue night: {winter:?}");
    assert!(winter.blue > 4 * (winter.red + winter.purple + winter.pink), "winter should read cool blue: {winter:?}");
    assert!(winter.mean[2] > winter.mean[0] && winter.mean[2] > winter.mean[1], "winter mean should sit blue: {winter:?}");

    // Spring: plum ground with a strong pink/magenta accent wash and no warm red ground.
    let spring = tone(Season::Spring);
    assert!(spring.pink > 40_000, "spring sheet should carry its pink accent: {spring:?}");
    assert!(spring.purple > spring.blue, "spring ground should read plum over blue: {spring:?}");
    assert!(spring.mean[0] > spring.mean[1], "spring's pink should lift red over green: {spring:?}");

    // Summer: cool blue night ground lit by warm gold accents (the lit warm pixels sit over a cool frame).
    let summer = tone(Season::Summer);
    assert!(summer.red > 30_000, "summer sheet should carry warm gold accents: {summer:?}");
    assert!(summer.blue > 4 * summer.red, "summer ground should stay cool under the warm accents: {summer:?}");
    assert!(summer.bright_warm > 5_000, "summer accents should be bright warm lights: {summer:?}");
    assert!(summer.mean[2] > summer.mean[1] && summer.mean[1] > summer.mean[0], "summer mean should stay cool with a warm lift: {summer:?}");

    // Autumn: warm amber/red ground dominates, lifting red over both green and blue in the mean.
    let autumn = tone(Season::Autumn);
    assert!(autumn.red > 100_000, "autumn sheet should be warm-dominant: {autumn:?}");
    assert!(autumn.red > autumn.blue, "autumn should read warm over cool: {autumn:?}");
    assert!(autumn.mean[0] > autumn.mean[1] && autumn.mean[0] > autumn.mean[2], "autumn mean should sit warm: {autumn:?}");

    // Each season's sheet mean colour differs from every other season's.
    for i in 0..tones.len() {
        for j in i + 1..tones.len() {
            let (a, b) = (tones[i].1.mean, tones[j].1.mean);
            let delta = (a[0] - b[0]).abs() + (a[1] - b[1]).abs() + (a[2] - b[2]).abs();
            assert!(delta > 5.0, "{:?} and {:?} render nearly the same sheet colour: {a:?} vs {b:?}", tones[i].0, tones[j].0);
        }
    }
}

fn boot_shot(theme: MenuTheme) -> Image {
    let backdrop = solid([0x35, 0x36, 0x43]);
    let spec = OutputSpec::new(W, H, 1);
    let mut shell = themed_shell(theme);
    let mut host = RecordingHost::default();
    let mut text = TextSystem::new();
    let mut packet = FramePacket::with_capacity();
    let report = PrewarmReport::active(58_565, 60_620, false, PrewarmLook::Boot);
    shell.set_prewarm(report, 0.1);
    shell.set_prewarm(report, 1.5);
    shell.tick(1.5, &mut host);
    assert_ne!(shell.build(&mut packet, &mut text, spec, 1).unwrap(), 0);
    let img = render(&packet, &backdrop, text.atlas().pixels(), ATLAS_SIZE, UiParams::default());
    assert_eq!(packet.slot_mask() & SLOT_MIDDLE, SLOT_MIDDLE, "boot screen stays in the middle lane");
    img
}

#[test]
fn the_boot_card_follows_the_season_and_off_is_the_slate_boot() {
    let off_a = boot_shot(MenuTheme::off(Season::Winter));
    let off_b = boot_shot(MenuTheme::off(Season::Summer));
    assert_eq!(hash(&off_a), hash(&off_b), "boot with the toggle off must be the baseline slate card");

    let mut hashes = BTreeSet::new();
    hashes.insert(hash(&off_a));
    for season in Season::ALL {
        let img = boot_shot(MenuTheme::enabled(season));
        assert!(hashes.insert(hash(&img)), "boot {season:?} is not distinct");
        assert!(changed(&img, &off_a) > 40_000, "boot {season:?} barely differs from baseline");
    }
    // Winter's card ground leans blue, autumn's leans warm.
    let card = suspect_ingame_ui::prewarm::boot_card(W as f32, H as f32);
    let probe = |img: &Image| {
        let i = (((card.y as u32 + 22) * W + card.x as u32 + 22) * 4) as usize;
        [img.rgba[i], img.rgba[i + 1], img.rgba[i + 2]]
    };
    let winter = probe(&boot_shot(MenuTheme::enabled(Season::Winter)));
    let autumn = probe(&boot_shot(MenuTheme::enabled(Season::Autumn)));
    assert!(winter[2] > winter[0], "winter card ground should be blue: {winter:?}");
    assert!(autumn[0] > autumn[2], "autumn card ground should be warm: {autumn:?}");
}

#[test]
fn the_hud_and_toasts_are_untouched_by_the_seasonal_menu_theme() {
    let backdrop = solid([0x0B, 0x0D, 0x12]);
    let mut imgs = Vec::new();
    for theme in [
        MenuTheme::off(Season::Winter),
        MenuTheme::enabled(Season::Winter),
        MenuTheme::enabled(Season::Spring),
        MenuTheme::enabled(Season::Summer),
        MenuTheme::enabled(Season::Autumn),
    ] {
        let settings = Settings::defaults().with(SettingId::BootHint, value::OFF);
        let mut shell = OverlayShell::new(settings, display_4k(), 0.0);
        shell.set_season(theme);
        let mut v = shell.view();
        assert!(!v.sheet_open, "sheet must be closed for the HUD-only frame");
        v.hud_vis = 1.0;
        v.hud_morph = 1.0;
        v.hint = 1.0;
        v.notice = 1.0;
        v.stats = suspect_ingame_ui::telemetry::PerfStats {
            samples: 60,
            fps: 240.0,
            frame_ms: 4.16,
            gpu_ms: Some(6.2),
            cpu_ms: 3.4,
            low1_fps: 200.0,
            jitter_ms: 0.2,
        };
        v.status = suspect_ingame_ui::telemetry::PerfStatus {
            fg: suspect_ingame_ui::telemetry::FgHealth::Active,
            fg_factor: 4,
            fg_name: "Skodar",
            upscaler: "DLSS",
            specs: suspect_ingame_ui::line::Line::format(format_args!("RTX 5090 | v0.7.0 | 3840x2160")),
            ..Default::default()
        };
        let img = render_view(&v, &backdrop);
        let changed_px = changed(&img, &backdrop);
        assert!(changed_px > 500, "{theme:?}: the HUD/toasts did not draw ({changed_px} px)");
        imgs.push(hash(&img));
    }
    assert!(imgs.iter().all(|h| *h == imgs[0]), "gameplay HUD/toasts/banner changed with the menu season: {imgs:?}");
}

fn combined_view(theme: MenuTheme, hud: bool, notice: bool, ach: bool, banner: bool) -> View {
    let settings = Settings::defaults().with(SettingId::BootHint, value::OFF);
    let mut shell = OverlayShell::new(settings, display_4k(), 0.0);
    shell.set_season(theme);
    let mut v = shell.view();
    v.sheet = 1.0;
    v.sheet_open = true;
    v.tab = Tab::Graphics;
    v.tab_pos = Tab::ALL.iter().position(|t| *t == Tab::Graphics).unwrap() as f32;
    v.mode = ViewMode::Simple;
    v.mode_pos = 0.0;
    if hud {
        v.hud_vis = 1.0;
        v.hud_morph = 1.0;
        v.stats = suspect_ingame_ui::telemetry::PerfStats {
            samples: 60,
            fps: 240.0,
            frame_ms: 4.16,
            gpu_ms: Some(6.2),
            cpu_ms: 3.4,
            low1_fps: 200.0,
            jitter_ms: 0.2,
        };
        v.status = suspect_ingame_ui::telemetry::PerfStatus {
            fg: suspect_ingame_ui::telemetry::FgHealth::Active,
            fg_factor: 4,
            fg_name: "Skodar",
            upscaler: "DLSS",
            specs: Line::format(format_args!("RTX 5090 | v0.7.0 | 3840x2160")),
            ..Default::default()
        };
    }
    if notice {
        v.notice = 1.0;
        v.notice_kind = ToastKind::AutoFixed;
    }
    if ach {
        v.ach_toast = Some(AchievementNotice {
            id: 7,
            title: Line::format(format_args!("Seasoned Hand")),
            subtitle: Line::format(format_args!("Finish the build clean")),
            gamerscore: 50,
            tier: AchievementTier::Gold,
            secret: false,
            progress_only: false,
            position: AchievementToastPosition::TopCenter,
        });
        v.ach_toast_level = 1.0;
    }
    if banner {
        v.prewarm = Some(PrewarmView {
            t: 1.5,
            level: 1.0,
            look: PrewarmLook::Banner,
            made: 58_565,
            of: 60_620,
            fill: 0.6,
            title: Line::format(format_args!("Compiling shaders")),
            reduce_motion: false,
        });
    }
    v
}

fn changed_in_sheet(a: &Image, b: &Image) -> usize {
    a.rgba
        .chunks_exact(4)
        .zip(b.rgba.chunks_exact(4))
        .enumerate()
        .filter(|(i, (x, y))| x != y && in_sheet(*i as u32 % W, *i as u32 / W))
        .count()
}

fn changed_outside_sheet(a: &Image, b: &Image) -> usize {
    a.rgba
        .chunks_exact(4)
        .zip(b.rgba.chunks_exact(4))
        .enumerate()
        .filter(|(i, (x, y))| x != y && !in_sheet_or_glow(*i as u32 % W, *i as u32 / W))
        .count()
}

#[test]
fn seasonal_pixel_face_never_leaks_into_hud_toasts_or_banner() {
    let backdrop = solid([0x0B, 0x0D, 0x12]);
    let full = |theme: MenuTheme| render_view(&combined_view(theme, true, true, true, true), &backdrop);

    // One combined frame: sheet + HUD + notice toast + achievement toast + shader banner.
    let baseline = full(MenuTheme::off(Season::Winter));
    let mut frames = vec![baseline.clone()];
    for season in Season::ALL {
        let img = full(MenuTheme::enabled(season));
        // The sheet itself must clearly change with the season.
        let inside = changed_in_sheet(&img, &baseline);
        assert!(inside > 150_000, "{season:?}: combined frame sheet changed only {inside} px");
        // Everything outside the sheet (HUD, notice, achievement toast, banner) must be byte-identical to the
        // toggle-off baseline: no seasonal palette and no seasonal Pixel face may leak into those slots.
        let outside = changed_outside_sheet(&img, &baseline);
        assert_eq!(outside, 0, "{season:?}: seasonal frame changed {outside} px outside the sheet (HUD/toast/banner leak)");
        frames.push(img);
    }
    // Seasonal frames differ from each other inside the sheet.
    for i in 1..frames.len() {
        for j in i + 1..frames.len() {
            assert!(changed_in_sheet(&frames[i], &frames[j]) > 0, "seasonal combined frames {i} and {j} look identical in the sheet");
        }
    }

    // Sanity check that each overlay actually drew outside the sheet by dropping one component at a time.
    let winter = full(MenuTheme::enabled(Season::Winter));
    for (name, view) in [
        ("hud", combined_view(MenuTheme::enabled(Season::Winter), false, true, true, true)),
        ("notice", combined_view(MenuTheme::enabled(Season::Winter), true, false, true, true)),
        ("achievement toast", combined_view(MenuTheme::enabled(Season::Winter), true, true, false, true)),
        ("banner", combined_view(MenuTheme::enabled(Season::Winter), true, true, true, false)),
    ] {
        let without = render_view(&view, &backdrop);
        let drawn = changed_outside_sheet(&winter, &without);
        assert!(drawn > 100, "{name} did not draw outside the sheet in the combined frame ({drawn} px)");
    }
}

// ---------------------------------------------------------------------------
// Forced season through the launcher -> engine environment contract.
//
// `MenuTheme::from_env()` reads SUSPICION_SEASON / SUSPICION_SEASONAL_FX, so mutating the process environment
// in-process would race the other tests in this binary. Each case instead spawns this test binary with the
// environment set and lets the child report what the shell actually adopted.
// ---------------------------------------------------------------------------

static PROBE_SEQ: AtomicU64 = AtomicU64::new(0);

/// Child probe: writes `on:<season>` or `off:<season>` for what `MenuTheme::from_env()` resolved and proves the
/// shell constructed from the same environment adopted it. Ignored in the normal run; spawned by the test below.
#[test]
#[ignore = "spawned by forced_season_environment_overrides_the_calendar"]
fn forced_season_env_probe() {
    let Ok(out) = std::env::var("SEASONAL_PROBE_OUT") else {
        return;
    };
    let theme = MenuTheme::from_env();
    let shell = OverlayShell::new(quiet(), display_4k(), 0.0);
    let expected = if theme.is_enabled() { Some(theme.season().palette()) } else { None };
    assert_eq!(shell.view().season, expected, "the shell must adopt MenuTheme::from_env() at startup");
    let state = if theme.is_enabled() { "on" } else { "off" };
    std::fs::write(out, format!("{state}:{}", theme.season().key())).expect("probe output");
}

fn probe_env(season: Option<&str>, fx: Option<&str>) -> String {
    let exe = std::env::current_exe().expect("current test executable");
    let seq = PROBE_SEQ.fetch_add(1, Ordering::Relaxed);
    let out = std::env::temp_dir().join(format!("suspicion-seasonal-probe-{}-{seq}.txt", std::process::id()));
    let _ = std::fs::remove_file(&out);
    let mut cmd = std::process::Command::new(exe);
    cmd.args(["--exact", "forced_season_env_probe", "--ignored", "--test-threads=1", "--quiet"]);
    cmd.env_remove("SUSPICION_SEASON")
        .env_remove("SUSPICION_SEASONAL_FX")
        .env_remove("SEASONAL_PROBE_OUT")
        .env("SEASONAL_PROBE_OUT", &out);
    if let Some(value) = season {
        cmd.env("SUSPICION_SEASON", value);
    }
    if let Some(value) = fx {
        cmd.env("SUSPICION_SEASONAL_FX", value);
    }
    let output = cmd.output().expect("spawn the seasonal env probe");
    assert!(
        output.status.success(),
        "seasonal env probe failed for season={season:?} fx={fx:?}: {}\n{}",
        output.status,
        String::from_utf8_lossy(&output.stderr)
    );
    let report = std::fs::read_to_string(&out).expect("seasonal env probe wrote no result");
    let _ = std::fs::remove_file(&out);
    report
}

#[test]
fn forced_season_environment_overrides_the_calendar() {
    for season in Season::ALL {
        let key = season.key();
        // Canonical key, uppercase label and surrounding whitespace all force the same season; unset FX means on.
        assert_eq!(probe_env(Some(key), None), format!("on:{key}"), "{season:?} canonical key");
        assert_eq!(probe_env(Some(&format!("  {}  ", season.label())), None), format!("on:{key}"), "{season:?} label");
        // Explicitly-on FX values keep the theme enabled for the forced season.
        for on in ["1", "on", "TRUE", "yes", "anything"] {
            assert_eq!(probe_env(Some(key), Some(on)), format!("on:{key}"), "{season:?} fx={on:?}");
        }
        // Every off spelling disables the theme while still resolving the forced season.
        for off in ["0", "off", "FALSE", "no", " disabled ", "DISABLED"] {
            assert_eq!(probe_env(Some(key), Some(off)), format!("off:{key}"), "{season:?} fx={off:?}");
        }
    }

    // Month names and aliases force the season they name, in any case.
    for (alias, season) in [
        ("jan", Season::Winter),
        ("DECEMBER", Season::Winter),
        ("snow", Season::Winter),
        ("mar", Season::Spring),
        ("may", Season::Spring),
        ("petals", Season::Spring),
        ("jun", Season::Summer),
        ("AUGUST", Season::Summer),
        ("rain", Season::Summer),
        ("sep", Season::Autumn),
        ("October", Season::Autumn),
        ("fall", Season::Autumn),
        ("leaves", Season::Autumn),
    ] {
        assert_eq!(probe_env(Some(alias), Some("1")), format!("on:{}", season.key()), "alias {alias:?}");
    }

    // Unknown or blank names fall back to the calendar season, not a hard-coded default.
    let current = Season::current().key();
    assert_eq!(probe_env(None, None), format!("on:{current}"), "unset season falls back to the calendar");
    assert_eq!(probe_env(Some("nonsense"), None), format!("on:{current}"), "unknown season falls back to the calendar");
    assert_eq!(probe_env(Some("   "), Some("0")), format!("off:{current}"), "blank season with fx off");
}
