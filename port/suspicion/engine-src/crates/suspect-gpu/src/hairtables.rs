//! The hair tables, read when the title records their copy: two colour tables
//! and one strand-width table (upstream VODKA Continued b6f2bd9 / Tequila 31adb2df6).
//!
//! The title fills two small textures from a buffer every frame, with a few
//! rows of colours for each character's hair. The rows move as characters
//! come and go, and at a low frame rate the title can write the next frame's
//! into the same buffer before this frame's list is submitted. A copy from a
//! buffer reads it at the submission (`HostList::defer_fill`), so the hair
//! of one frame could take the rows of the next, and flash grey.
//!
//! The pass that puts hair into the G-buffer names both colour textures in its
//! table of views ([`note`]); the program that builds the strands names the
//! width texture in its own ([`note_entries`]). From then on a copy into one
//! of them reads the buffer where the title records it (`crate::list`). Where
//! that cannot be done the copy reads it at the submission, as every other one
//! does. `SUSPECT_HAIR_TABLES=0` leaves them all there.
//!
//! After VODKA v0.9.2 (GPL-3.0-or-later: its issue 4932 and its pull request
//! 1881, by sanleesam, pedrovl97-netizen, fromthemoonx and 1tsethan), adapted
//! by hand on 2026-12-24: what was changed is in `NOTICE.md`.

use std::sync::Mutex;
use std::sync::atomic::{
    AtomicU64, AtomicUsize,
    Ordering::{Acquire, Relaxed, Release},
};

use crate::descriptor::View;

/// The programs of the pass (`CS_ResolveToGBufferTiled`, eight variants).
const RESOLVE: [&str; 8] = [
    "1c8165626a581de4",
    "0ccc14877cbec21e",
    "a83a0864ccef9b67",
    "738350c1a01b713a",
    "d240837d597ce9d1",
    "f7fecc64e2b98ed5",
    "0c0380d9ec648626",
    "54bcc8478432ba15",
];

/// The three tables: two for strand colours and one for strand widths.
const TABLE_COUNT: usize = 3;

/// The program that builds hair strands from the width table.
pub(crate) const STRAND_WIDTH: &str = "72f552f4553fb5f9";

/// Where the pass has their views: the first root table, 248 and 256 dwords
/// (992 and 1024 bytes) in. Both the programs and these places are as VODKA
/// found them. Were they others, no copy would go into what is named here,
/// and every one would be left to the submission.
pub(crate) const VIEWS_AT: (usize, [u64; 2]) = (0, [31 * 8, 32 * 8]);

/// `(table index, dword offset in root table 0)` read by compute program `hash`.
/// Colour tables are slots 0 and 1 at dwords 248/256; the width table is slot
/// 2 at dword 240 (byte 960), as upstream found it.
pub(crate) fn views(hash: &str) -> &'static [(usize, u64)] {
    if RESOLVE.contains(&hash) {
        &[(0, 31 * 8), (1, 32 * 8)]
    } else if hash == STRAND_WIDTH {
        &[(2, 30 * 8)]
    } else {
        &[]
    }
}

/// The most bytes a table's copy is read of where it is recorded: the tables
/// are small, a larger copy is not what this is for.
const MOST: u64 = 16 << 20;

/// The three textures, as the passes last named them (0: not known).
///
/// [`Tables::holds`], asked at every texture copy of the title's, takes no
/// lock. A naming and a release exclude each other, and a naming that a
/// release came between is looked up again: a resource let go of while its
/// view was being read is never named after it is gone.
struct Tables {
    at: [AtomicUsize; TABLE_COUNT],
    released: AtomicU64,
    lock: Mutex<()>,
}

static TABLES: Tables = Tables::new();

impl Tables {
    const fn new() -> Self {
        Self {
            at: [const { AtomicUsize::new(0) }; TABLE_COUNT],
            released: AtomicU64::new(0),
            lock: Mutex::new(()),
        }
    }

    /// `read_view` is asked for each entry with no lock of ours held (it takes
    /// the views' own), and once more if a resource was let go of meanwhile.
    /// After a second one the pass's next dispatch names them. A view that is
    /// missing or no shader resource's leaves the one known. (A buffer's would
    /// be named: harmless, no copy into a buffer is a table's, and it is
    /// forgotten when it goes, as a texture is.)
    fn note_entries(&self, entries: &[(usize, u64)], mut read_view: impl FnMut(u64) -> Option<View>) {
        if entries.is_empty() {
            return;
        }
        for _ in 0..2 {
            let released = self.released.load(Acquire);
            let mut found = [None; TABLE_COUNT];
            let mut same = true;
            for &(table, at) in entries {
                if table < TABLE_COUNT {
                    if let Some(View::Shader(texture, _)) = read_view(at) {
                        found[table] = Some(texture);
                        if self.at[table].load(Acquire) != texture {
                            same = false;
                        }
                    }
                }
            }
            // Steady state: every listed slot already holds the same resource
            // and no release interleaved; skip the lock.
            if same && self.released.load(Acquire) == released {
                return;
            }
            let _naming = self.lock.lock().unwrap_or_else(|e| e.into_inner());
            if self.released.load(Acquire) != released {
                continue;
            }
            for (at, texture) in self.at.iter().zip(found) {
                if let Some(texture) = texture {
                    at.store(texture, Release);
                }
            }
            return;
        }
    }

    /// The two colour views as one call: kept for tests and the old shape.
    fn note(&self, mut views: impl FnMut() -> [Option<View>; 2]) {
        let (_, at) = VIEWS_AT;
        let mut held: [Option<View>; 2] = [None, None];
        self.note_entries(&[(0, at[0]), (1, at[1])], |dwords| {
            if dwords == at[0] {
                held = views();
                held[0].take()
            } else if dwords == at[1] {
                held[1].take()
            } else {
                None
            }
        });
    }

    #[inline]
    fn holds(&self, texture: usize) -> bool {
        texture != 0 && self.at.iter().any(|at| at.load(Relaxed) == texture)
    }

    /// Both colour slots hold a texture.
    fn both(&self) -> bool {
        self.at[0].load(Relaxed) != 0 && self.at[1].load(Relaxed) != 0
    }

    /// The width slot holds a texture.
    fn width(&self) -> bool {
        self.at[2].load(Relaxed) != 0
    }

    fn forget(&self, texture: usize) {
        let _releasing = self.lock.lock().unwrap_or_else(|e| e.into_inner());
        self.released.fetch_add(1, Release);
        for at in &self.at {
            if at.load(Relaxed) == texture {
                at.store(0, Release);
            }
        }
    }
}

/// Whether the program `hash` is one of the passes': asked once, when a
/// pipeline is made. Never with `SUSPECT_HAIR_TABLES=0`, and then no texture
/// is ever named.
pub(crate) fn resolves(hash: &str) -> bool {
    !views(hash).is_empty() && crate::perf_flags::hair_tables()
}

fn said() {
    static COLOURS: std::sync::Once = std::sync::Once::new();
    if !COLOURS.is_completed() && TABLES.both() {
        COLOURS.call_once(|| tracing::info!("hair: the pass that draws it named its two colour tables"));
    }
    static WIDTH: std::sync::Once = std::sync::Once::new();
    if !WIDTH.is_completed() && TABLES.width() {
        WIDTH.call_once(|| tracing::info!("hair: the pass that builds strands named the width table"));
    }
}

/// A hair pass lists its `(table index, dword offset)` views in `entries`;
/// `read_view` must resolve the bound root table 0.
pub(crate) fn note_entries(entries: &[(usize, u64)], read_view: impl FnMut(u64) -> Option<View>) {
    #[cfg(test)]
    tests::count(&tests::LOOKED);
    TABLES.note_entries(entries, read_view);
    said();
}

/// The colour pass is dispatched with the views that `views` finds at [`VIEWS_AT`].
pub(crate) fn note(views: impl FnMut() -> [Option<View>; 2]) {
    #[cfg(test)]
    tests::count(&tests::LOOKED);
    TABLES.note(views);
    said();
}

/// The title let go of the resource object `texture`: another one at its
/// address is no table until the pass names it.
pub(crate) fn forget(texture: usize) {
    TABLES.forget(texture);
}

/// Whether a copy into title resource `to` fills a colour table. Two loads
/// for any other texture; a footprint is a place in a buffer, never a table.
#[inline]
pub(crate) fn fills(footprint: bool, to: usize) -> bool {
    !footprint && TABLES.holds(to)
}

/// Puts the `len` bytes at `from`, title memory a table's copy reads, into
/// `to`, memory of ours, as they are now. False where that cannot be (more
/// than [`MOST`], or a page that is not there): `to` may then hold a part of
/// them, and the copy is left to the submission.
pub(crate) fn read(to: *mut u8, from: *const u8, len: usize) -> bool {
    #[cfg(test)]
    tests::count(&tests::READ);
    let whole = len as u64 <= MOST && crate::host::fill_at_recording(to, from, len);
    static SAID: [std::sync::Once; 2] = [const { std::sync::Once::new() }; 2];
    SAID[usize::from(whole)].call_once(|| {
        if whole {
            tracing::info!(len, "hair: its colour tables are read where the title records their copy (SUSPECT_HAIR_TABLES)");
        } else {
            tracing::warn!(len, "hair: a colour table could not be read where its copy is recorded, left to the submission (said once)");
        }
    });
    whole
}

/// A table's copy is left to the submission because its own list writes the
/// rows before it: said once, so that a log shows why nothing was read.
pub(crate) fn written_first() {
    static SAID: std::sync::Once = std::sync::Once::new();
    SAID.call_once(|| {
        tracing::info!("hair: a colour table's rows are written by the list that copies them, left to the submission (said once)");
    });
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    type Count = std::thread::LocalKey<std::cell::Cell<u32>>;

    thread_local! {
        /// How often this thread looked the pass's views up, and read a
        /// copy's source where it was recorded.
        pub(super) static LOOKED: std::cell::Cell<u32> = const { std::cell::Cell::new(0) };
        pub(super) static READ: std::cell::Cell<u32> = const { std::cell::Cell::new(0) };
    }

    pub(super) fn count(what: &'static Count) {
        what.set(what.get() + 1);
    }

    pub(crate) fn looked() -> u32 {
        LOOKED.get()
    }

    pub(crate) fn reads() -> u32 {
        READ.get()
    }

    fn texture(at: usize) -> Option<View> {
        Some(View::Shader(at, None))
    }

    /// The pass names `at`. (Again if textures that tests beside this one
    /// let go of came between.)
    pub(crate) fn name(at: [usize; 2]) {
        while !at.iter().all(|&at| fills(false, at)) {
            TABLES.note(|| at.map(texture));
        }
    }

    /// The colour passes name `at[0]`, `at[1]` and the width pass `at[2]`.
    pub(crate) fn name3(at: [usize; 3]) {
        while !at.iter().all(|&at| fills(false, at)) {
            TABLES.note_entries(&[(0, 31 * 8), (1, 32 * 8), (2, 30 * 8)], |dwords| match dwords {
                248 => texture(at[0]),
                256 => texture(at[1]),
                240 => texture(at[2]),
                _ => None,
            });
        }
    }

    #[test]
    fn only_the_textures_the_pass_last_named_are_tables() {
        let tables = Tables::new();
        assert!(!tables.holds(0) && !tables.holds(0x10));
        tables.note(|| [texture(0x10), texture(0x20)]);
        assert!(tables.holds(0x10) && tables.holds(0x20) && !tables.holds(0x30));
        // Missing, or of another kind: the one known stays.
        tables.note(|| [None, Some(View::Constant(0x30, 256))]);
        assert!(tables.holds(0x10) && tables.holds(0x20) && !tables.holds(0x30));
        // Made again by the title: the new one, and no longer the old.
        tables.note(|| [texture(0x40), None]);
        assert!(tables.holds(0x40) && tables.holds(0x20) && !tables.holds(0x10));
    }

    #[test]
    fn a_table_let_go_of_is_forgotten_until_it_is_named_again() {
        let tables = Tables::new();
        tables.note(|| [texture(0x10), texture(0x20)]);
        tables.forget(0x10);
        assert!(!tables.holds(0x10) && tables.holds(0x20));
        tables.forget(0x30);
        assert!(tables.holds(0x20), "another texture's release leaves the tables");
        tables.note(|| [texture(0x10), None]);
        assert!(tables.holds(0x10) && tables.holds(0x20));
    }

    #[test]
    fn a_texture_let_go_of_while_its_view_is_read_is_not_named() {
        let tables = Tables::new();
        let mut asked = 0;
        tables.note(|| {
            asked += 1;
            if asked == 1 {
                // Released right after its view was found: gone from the
                // views the second time.
                tables.forget(0x90);
                [texture(0x90), texture(0xa0)]
            } else {
                [None, texture(0xa0)]
            }
        });
        assert_eq!(asked, 2);
        assert!(!tables.holds(0x90) && tables.holds(0xa0));
        // A release both times: nothing is named.
        tables.note(|| {
            tables.forget(0xb0);
            [texture(0xb0), None]
        });
        assert!(!tables.holds(0xb0) && tables.holds(0xa0));
    }

    #[test]
    fn a_copy_into_a_buffer_or_another_texture_is_none_of_theirs() {
        name([0x7a10, 0x7a20]);
        assert!(fills(false, 0x7a10) && fills(false, 0x7a20));
        assert!(!fills(true, 0x7a10), "a footprint is a place in a buffer");
        assert!(!fills(false, 0x7a30) && !fills(false, 0));
        forget(0x7a10);
        assert!(!fills(false, 0x7a10) && fills(false, 0x7a20));
        forget(0x7a20);
        assert!(!fills(false, 0x7a20));
    }

    #[test]
    fn the_pass_is_told_by_its_whole_hash_and_by_none_with_the_switch_off() {
        crate::perf_flags::with_forced(crate::perf_flags::HAIR_TABLES, true, || {
            assert!(RESOLVE.iter().all(|hash| resolves(hash)));
            assert!(resolves(STRAND_WIDTH), "the strand-width builder is a hair pass too");
            assert!(!resolves("1c81") && !resolves("") && !resolves("9a33a94e28209a2f"));
            assert_eq!(views("1c8165626a581de4"), &[(0, 31 * 8), (1, 32 * 8)]);
            assert_eq!(views(STRAND_WIDTH), &[(2, 30 * 8)]);
            assert!(views("72f552f4553fb5f").is_empty() && views("72F552F4553FB5F9").is_empty());
            assert!(views("1c81").is_empty() && views("9a33a94e28209a2f").is_empty());
        });
        crate::perf_flags::with_forced(crate::perf_flags::HAIR_TABLES, false, || {
            assert!(!RESOLVE.iter().any(|hash| resolves(hash)));
            assert!(!resolves(STRAND_WIDTH));
        });
    }

    #[test]
    fn the_width_table_is_named_beside_the_two_colour_tables() {
        let tables = Tables::new();
        let colour = [(0, 31 * 8), (1, 32 * 8)];
        let width = [(2, 30 * 8)];
        // A lookup that does not know the width offset yet leaves slot 2 unset.
        tables.note_entries(&colour, |at| match at {
            248 => texture(0x10),
            256 => texture(0x20),
            _ => None,
        });
        assert!(tables.both() && !tables.width());
        // The width pass fills slot 2 without clobbering the colours.
        tables.note_entries(&width, |at| if at == 240 { texture(0x30) } else { None });
        assert!(tables.holds(0x10) && tables.holds(0x20) && tables.holds(0x30) && tables.width());
        // A later colour naming leaves the width slot alone.
        tables.note_entries(&colour, |at| match at {
            248 => texture(0x40),
            256 => texture(0x50),
            _ => None,
        });
        assert!(tables.holds(0x40) && tables.holds(0x50) && tables.holds(0x30) && !tables.holds(0x10));
        // Letting go of the width texture clears only slot 2.
        tables.forget(0x30);
        assert!(tables.both() && !tables.width() && !tables.holds(0x30));
        assert!(tables.holds(0x40) && tables.holds(0x50));
        // A release interleaved with the width lookup is retried; what was
        // released meanwhile is never published.
        let mut asked = 0;
        tables.note_entries(&width, |at| {
            asked += 1;
            if asked == 1 {
                tables.forget(0x60);
                texture(0x60)
            } else {
                texture(0x70)
            }
        });
        assert_eq!(asked, 2);
        assert!(tables.holds(0x70) && !tables.holds(0x60) && tables.width());
        // Another program's entries are harmless.
        tables.note_entries(&[], |_| unreachable!());
    }

    #[test]
    fn a_table_is_read_whole_or_left_to_the_submission() {
        use windows_sys::Win32::System::Memory::{
            MEM_COMMIT, MEM_RELEASE, MEM_RESERVE, PAGE_READWRITE, VirtualAlloc, VirtualFree,
        };
        for len in [1, 31, 256, 4096, 64 * 4 * 150] {
            let mut rows = vec![0x11u8; len];
            let mut to = vec![0xa5u8; len + 2];
            assert!(read(to[1..].as_mut_ptr(), rows.as_ptr(), len));
            // The next frame's rows, before the submission.
            rows.fill(0x22);
            assert!(to[1..=len].iter().all(|&b| b == 0x11), "{len}");
            assert_eq!((to[0], to[len + 1]), (0xa5, 0xa5), "{len}");
        }
        // SAFETY: two pages reserved, the first given memory, let go of below.
        let pages = unsafe {
            let at = VirtualAlloc(std::ptr::null(), 0x2000, MEM_RESERVE, PAGE_READWRITE).cast::<u8>();
            assert!(!at.is_null());
            assert!(!VirtualAlloc(at.cast(), 0x1000, MEM_COMMIT, PAGE_READWRITE).is_null());
            at
        };
        let mut to = vec![0u8; 0x2000];
        assert!(read(to.as_mut_ptr(), pages, 0x1000));
        assert!(!read(to.as_mut_ptr(), pages, 0x2000), "its second page is not there");
        // SAFETY: reserved above.
        unsafe { VirtualFree(pages.cast(), 0, MEM_RELEASE) };
        // Refused by its size alone: nothing is read or written.
        assert!(!read(std::ptr::null_mut(), std::ptr::null(), MOST as usize + 1));
    }
}
