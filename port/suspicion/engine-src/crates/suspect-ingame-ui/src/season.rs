//! Seasonal menu theming: the four palettes the launcher uses, carried into the in-game menu.
//!
//! The launcher passes `SUSPICION_SEASON` (winter/spring/summer/autumn) and `SUSPICION_SEASONAL_FX` (1/0) in the
//! engine's environment. Launched on its own, the engine reads the same variables and falls back to the current month.
//! With the toggle off, [`MenuTheme::palette`] is `None` and every painter keeps the baseline obsidian styling.

use std::time::{SystemTime, UNIX_EPOCH};

use suspect_ui::theme::Rgba;

/// Calendar season. Mirrors the launcher's `Season` enum and `SeasonalFx.DetectSeason`.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Season {
    Winter,
    Spring,
    Summer,
    Autumn,
}

impl Season {
    pub const ALL: [Season; 4] = [Season::Winter, Season::Spring, Season::Summer, Season::Autumn];

    pub const fn key(self) -> &'static str {
        match self {
            Season::Winter => "winter",
            Season::Spring => "spring",
            Season::Summer => "summer",
            Season::Autumn => "autumn",
        }
    }

    pub const fn label(self) -> &'static str {
        match self {
            Season::Winter => "WINTER",
            Season::Spring => "SPRING",
            Season::Summer => "SUMMER",
            Season::Autumn => "AUTUMN",
        }
    }

    /// Season name, month abbreviations/full names and nicknames; kept in sync with launcher
    /// `SeasonalFx.DetectSeason` (the launcher always forwards the canonical key).
    pub fn from_key(raw: &str) -> Option<Season> {
        let key = raw.trim().to_ascii_lowercase();
        match key.as_str() {
            "winter" | "dec" | "december" | "jan" | "january" | "feb" | "february" | "snow" => Some(Season::Winter),
            "spring" | "mar" | "march" | "apr" | "april" | "may" | "petals" => Some(Season::Spring),
            "summer" | "jun" | "june" | "jul" | "july" | "aug" | "august" | "rain" => Some(Season::Summer),
            "autumn" | "fall" | "sep" | "september" | "oct" | "october" | "nov" | "november" | "leaves" => {
                Some(Season::Autumn)
            }
            _ => None,
        }
    }

    /// Dec–Feb winter, Mar–May spring, Jun–Aug summer, Sep–Nov autumn.
    pub const fn from_month(month: u32) -> Season {
        match month {
            3..=5 => Season::Spring,
            6..=8 => Season::Summer,
            9..=11 => Season::Autumn,
            _ => Season::Winter,
        }
    }

    /// The month right now in UTC, 1..=12. Falls back to December (winter) if the clock is unreadable.
    /// UTC vs the launcher's local `DateTime.Now.Month`: only differs for standalone launches on a month boundary.
    pub fn current_month() -> u32 {
        let days = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map(|d| (d.as_secs() / 86_400) as i64)
            .unwrap_or(0);
        days_to_ymd(days).1
    }

    pub fn current() -> Season {
        Season::from_month(Season::current_month())
    }

    pub const fn palette(self) -> SeasonPalette {
        match self {
            // Launcher: top #1D2F5C, bottom #0A1426, accent #BFE9FF, accent2 #FF7A7A, glow #8FE3FF.
            Season::Winter => SeasonPalette {
                season: Season::Winter,
                top: Rgba::hex(0x1D2F5C),
                bottom: Rgba::hex(0x0A1426),
                panel: Rgba::hex(0x0C1830),
                accent: Rgba::hex(0xBFE9FF),
                accent2: Rgba::hex(0xFF7A7A),
                accent3: Rgba::hex(0x7FA2FF),
                glow: Rgba::hex(0x8FE3FF),
                ink: Rgba::hex(0x08101C),
                hover: Rgba::hex(0x1B2C4A),
            },
            // Launcher: top #382146, bottom #142420, accent #FFB4DC, accent2 #8CF7C9.
            Season::Spring => SeasonPalette {
                season: Season::Spring,
                top: Rgba::hex(0x382146),
                bottom: Rgba::hex(0x142420),
                panel: Rgba::hex(0x1A1424),
                accent: Rgba::hex(0xFFB4DC),
                accent2: Rgba::hex(0x8CF7C9),
                accent3: Rgba::hex(0xFFE3F2),
                glow: Rgba::hex(0xFFA8D0),
                ink: Rgba::hex(0x140C16),
                hover: Rgba::hex(0x2C2038),
            },
            // Launcher: top #0B3B5A, bottom #062035, accent #FFD87A, accent2 #3FE7FF.
            Season::Summer => SeasonPalette {
                season: Season::Summer,
                top: Rgba::hex(0x0B3B5A),
                bottom: Rgba::hex(0x062035),
                panel: Rgba::hex(0x072234),
                accent: Rgba::hex(0xFFD87A),
                accent2: Rgba::hex(0x3FE7FF),
                accent3: Rgba::hex(0xFFE48F),
                glow: Rgba::hex(0xFFD87A),
                ink: Rgba::hex(0x0A1620),
                hover: Rgba::hex(0x0F324A),
            },
            // Launcher: top #4A241A, bottom #1B101A, accent #FFB05A, accent2 #FF8A4C.
            Season::Autumn => SeasonPalette {
                season: Season::Autumn,
                top: Rgba::hex(0x4A241A),
                bottom: Rgba::hex(0x1B101A),
                panel: Rgba::hex(0x1E1118),
                accent: Rgba::hex(0xFFB05A),
                accent2: Rgba::hex(0xFF8A4C),
                accent3: Rgba::hex(0xFFC06E),
                glow: Rgba::hex(0xFF9E4A),
                ink: Rgba::hex(0x1A0E0C),
                hover: Rgba::hex(0x33201E),
            },
        }
    }
}

/// The four menu colours for one season. Opaque RGB values; painters apply alpha per surface.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct SeasonPalette {
    pub season: Season,
    pub top: Rgba,
    pub bottom: Rgba,
    /// The settings sheet's glass ground when seasonal (winter navy, spring plum, …).
    pub panel: Rgba,
    /// Primary accent: headings, active tab gradient start, slider fill, focus ring.
    pub accent: Rgba,
    /// Secondary accent: warm/cool counterpoint at the end of gradients.
    pub accent2: Rgba,
    /// Middle stop of the three-colour accent gradient.
    pub accent3: Rgba,
    pub glow: Rgba,
    /// Text drawn on top of the bright accent gradient.
    pub ink: Rgba,
    /// Row / active filter hover fill.
    pub hover: Rgba,
}

impl SeasonPalette {
    pub const fn stops(self) -> [Rgba; 3] {
        [self.accent, self.accent3, self.accent2]
    }
}

/// The launcher's seasonal switch as the engine sees it.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct MenuTheme {
    season: Season,
    enabled: bool,
}

impl MenuTheme {
    pub const fn enabled(season: Season) -> Self {
        Self { season, enabled: true }
    }

    pub const fn off(season: Season) -> Self {
        Self { season, enabled: false }
    }

    pub const fn is_enabled(self) -> bool {
        self.enabled
    }

    pub const fn season(self) -> Season {
        self.season
    }

    pub const fn palette(self) -> Option<SeasonPalette> {
        if self.enabled {
            Some(self.season.palette())
        } else {
            None
        }
    }

    /// `SUSPICION_SEASONAL_FX` turns the theme off when it is 0/off/false/no; anything else (or unset) keeps it on,
    /// matching the launcher's default. `SUSPICION_SEASON` picks the season; unset falls back to the current month.
    pub fn from_env() -> Self {
        let enabled = match std::env::var("SUSPICION_SEASONAL_FX") {
            Ok(v) => !matches!(v.trim().to_ascii_lowercase().as_str(), "0" | "off" | "false" | "no" | "disabled"),
            Err(_) => true,
        };
        let season = std::env::var("SUSPICION_SEASON")
            .ok()
            .and_then(|v| Season::from_key(&v))
            .unwrap_or_else(Season::current);
        Self { season, enabled }
    }
}

/// Days since 1970-01-01 to (year, month, day). Howard Hinnant's civil-from-days algorithm.
fn days_to_ymd(days: i64) -> (i64, u32, u32) {
    let z = days + 719_468;
    let era = if z >= 0 { z } else { z - 146_096 } / 146_097;
    let doe = (z - era * 146_097) as i64;
    let yoe = (doe - doe / 1_460 + doe / 36_524 - doe / 146_096) / 365;
    let y = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let m = if mp < 10 { mp + 3 } else { mp - 9 } as u32;
    (if m <= 2 { y + 1 } else { y }, m, d)
}

#[cfg(test)]
mod tests {
    use super::*;
    use suspect_ui::theme::{Rgba as C, contrast_ratio, vd};

    #[test]
    fn months_map_to_the_launcher_seasons() {
        for m in [12, 1, 2] {
            assert_eq!(Season::from_month(m), Season::Winter, "month {m}");
        }
        for m in [3, 4, 5] {
            assert_eq!(Season::from_month(m), Season::Spring, "month {m}");
        }
        for m in [6, 7, 8] {
            assert_eq!(Season::from_month(m), Season::Summer, "month {m}");
        }
        for m in [9, 10, 11] {
            assert_eq!(Season::from_month(m), Season::Autumn, "month {m}");
        }
        assert_eq!(days_to_ymd(0), (1970, 1, 1));
        assert_eq!(days_to_ymd(20_454), (2026, 1, 1));
        assert_eq!(days_to_ymd(20_818), (2026, 12, 31));
        assert!((1..=12).contains(&Season::current_month()));
    }

    #[test]
    fn season_aliases_match_the_launcher() {
        assert_eq!(Season::from_key("winter"), Some(Season::Winter));
        assert_eq!(Season::from_key("DEC"), Some(Season::Winter));
        assert_eq!(Season::from_key(" snow "), Some(Season::Winter));
        assert_eq!(Season::from_key("petals"), Some(Season::Spring));
        assert_eq!(Season::from_key("jun"), Some(Season::Summer));
        assert_eq!(Season::from_key("rain"), Some(Season::Summer));
        assert_eq!(Season::from_key("fall"), Some(Season::Autumn));
        assert_eq!(Season::from_key("leaves"), Some(Season::Autumn));
        assert_eq!(Season::from_key("monsoon"), None);
    }

    #[test]
    fn the_four_palettes_are_distinct_and_every_accent_reads_on_its_ground() {
        let mut seen = std::collections::BTreeSet::new();
        for season in Season::ALL {
            let p = season.palette();
            assert_eq!(p.season, season);
            assert!(seen.insert((p.top.pack(), p.bottom.pack(), p.panel.pack(), p.accent.pack(), p.accent2.pack())));
            for (name, c) in [
                ("top", p.top),
                ("bottom", p.bottom),
                ("panel", p.panel),
                ("accent", p.accent),
                ("accent2", p.accent2),
                ("accent3", p.accent3),
                ("ink", p.ink),
            ] {
                assert_eq!(c.a, 255, "{season:?} {name} must be opaque");
            }
            // Body text keeps 7:1 on the sheet ground, accents and ink-on-accent meet 4.5:1.
            let panel = p.panel;
            assert!(contrast_ratio(vd::TEXT_PRIMARY, panel) >= 7.0, "{season:?} primary text on panel");
            assert!(contrast_ratio(vd::TEXT_SECONDARY, panel) >= 4.5, "{season:?} secondary text on panel");
            for (name, c) in [("accent", p.accent), ("accent2", p.accent2), ("accent3", p.accent3)] {
                assert!(contrast_ratio(c, panel) >= 4.5, "{season:?} {name} on panel");
                assert!(contrast_ratio(p.ink, c) >= 4.5, "{season:?} ink on {name}");
                assert!(contrast_ratio(c, p.hover) >= 4.5, "{season:?} {name} on hover");
                assert!(contrast_ratio(vd::TEXT_PRIMARY, p.hover) >= 7.0, "{season:?} primary text on hover");
            }
            assert!(
                contrast_ratio(p.accent, C::hex(0x05070B)) >= 4.5,
                "{season:?} accent on the void backdrop"
            );
        }
    }

    #[test]
    fn the_toggle_off_yields_no_palette() {
        let on = MenuTheme::enabled(Season::Winter);
        let off = MenuTheme::off(Season::Winter);
        assert!(on.is_enabled() && on.palette() == Some(Season::Winter.palette()));
        assert!(!off.is_enabled() && off.palette().is_none());
        assert_eq!(off.season(), Season::Winter);
    }
}
