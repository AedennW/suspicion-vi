<#
  ui-click-test.ps1 - WinForms UI click-test harness for SuspicionLauncher.exe

  Drives the launcher's custom-drawn ShellView with PostMessage clicks (no
  cursor automation) and captures PrintWindow screenshots.

  Layout constants mirrored from launcher source (ShellView.cs, ModsUi.cs,
  PagesCore.cs, PagesData.cs) for the default 1360x880 borderless window at
  96 DPI (100% scaling):
      sidebar 228, top bar 64, status bar 34
      content origin (254, 82), content size 1080 x 748

  Scenarios:
    mods-remove  seed tracked dummy mod; click old shifted hit position and
                 assert it is inert; click drawn Remove position and assert a
                 #32770 confirm dialog appears; accept it (Enter / Yes); verify
                 dummy file moved under backups\mods-* and data\mods.json == [];
                 click drawn position after removal and assert inert.
    nav          click every sidebar group header and every sub-page; verify
                 config\launcher.json LastPage and screenshot change; capture
                 one PNG per page.
    controls     Home Benchmark navigates to Performance; Settings SeedCache
                 toggle round-trips through launcher.json; Graphics Ray
                 Reconstruction toggle writes config\custom.toml and flips
                 UseCustomConfig, then reverts cleanly.
    models       Models page sliders and blends: drag car/tree sliders, click
                 Showcase / Max polygons / 30 FPS safe; verify engine-valid
                 keys in config\custom.toml, frame_rate stays 30, preset file
                 untouched, UseCustomConfig flips and custom.toml is removed
                 when the safe blend matches fidelity30.
    extras       Settings -> Extras: sweep the pointer to pop snow (FX event
                 log via SUSPICION_FX_LOG); toggle seasonal off and compare
                 bottom-edge luma; tint swatch; drag slime and verify saved
                 normalised position; 6 shake reversals do not explode; 10
                 reversals (9 pips) -> explode + respawn; throw across the
                 window -> wall collision, splat, respawn back at pre-grab
                 home; gentle 60 px flick -> throw + wall hit + respawn at
                 home; double-click -> explode + respawn; right-click ->
                 explode + respawn; slime off makes drag/right-click inert;
                 both off yields identical idle screenshots; minimum
                 1240x850 layout; restart persists settings and disabled
                 state; re-enable both.
    seasons      Launch once per SUSPICION_SEASON override (winter, spring,
                 summer, autumn), measure bottom-edge trim luma against a
                 seasonal-off baseline and assert four distinct frames.
    season-selector  Settings -> Extras season selector: segment clicks persist
                 SeasonMode, four distinct frames, restart persistence, and
                 --plan --json propagates SUSPICION_SEASON/SUSPICION_SEASONAL_FX.
    scanner      Saves page File scanner: Quick on seeded store, Full over 30k
                 fixtures, Clear, Cancel mid-Full, Open folder (seeded + empty),
                 Open zip (ZIP rows, no extraction) and corrupt zip -> FAILED;
                 asserts the store/folder/archive stay byte-identical.
    music        Offline online-music UI: cold start with MusicSource=local
                 creates no music\webview2 and spawns no msedgewebview2; music
                 key opens the box, three source chips (Local | SoundCloud |
                 Spotify) are drawn and clickable and persist MusicSource;
                 URL field uses the real child TextBox: invalid URLs rejected
                 with status + no persisted URL, valid SoundCloud link offline
                 ends in a graceful error status, Escape restores text, outside
                 click closes the box and hides the field, Clear link resets
                 the persisted URL; Spotify chip persists and paints; local
                 volume/auto/start controls and auto-start unaffected.
    music-account  Offline Spotify account card (SUSPICION_MUSIC_HOST=off,
                 SUSPICION_SPOTIFY_AUTH_STUB): account card drawn with no
                 Client ID, disabled Connect inert, invalid Client ID rejected
                 with amber status + text kept, Escape restores and keeps the
                 box open, Enter/Save-button Client ID persistence, premium and
                 free stub Connect/Disconnect + token file + pill colours,
                 denied/clear/corrupt-token recovery, min-window 1240x850 fit,
                 Escape closes the box with no field focused and reopen keeps
                 the saved Client ID.
    preflight    L1: --preflight --json/text on a valid store (exit 0, item ids
                 game-exe/custom-toml/mods-json/disk-free/store-writable) and a
                 broken store (invalid GameDir + UseCustomConfig missing file +
                 corrupt mods.json -> exit 1, blockers=1 game-exe, warnings=2
                 custom-toml/mods-json), warnings-only store -> exit 0 amber,
                 --game-dir overrides GameDir for the check only, and Home
                 paints the preflight line in green / amber / rose.
    sessions     L2: --sessions --json/text over 3 valid entries + a corrupt
                 line (sessions=3, playSeconds=5400, benchSeconds=60, recent=3,
                 "Played 1h 30m · 3 sessions"), Home session line painted and
                 differing from an empty store, missing/corrupt-only file ->
                 zeros, 12 entries -> recent capped at 10 in append order,
                 single 42s play -> singular "1 session".
    log-digest   L3: --log-digest --json/text over the known fixture with a
                 newer *.stdout.log (errors=3, warnings=2, shaderFailures=2,
                 modLines=1, topFindings exact), empty/missing/stdout-only ->
                 zeros + "Log: no log loaded"; Diagnostics paints the grey
                 digest before Load latest log, then rose digest + rose/amber
                 log lines after clicking it.
    mods-conflicts L4: --mods-conflicts --json/text for alpha/beta sharing
                 scripts\a.lua and update\update.rpf (modIds [alpha, beta],
                 "path  <-  Alpha Mod, Beta Mod"), disjoint mods -> files []
                 and "No mod conflicts."; Mods page paints the amber
                 "2 SHARED FILES · CONFLICT" hero pill plus amber CONFLICT row
                 pills and conflict meta, disjoint page has no amber, no
                 dialogs throughout.
    settings-backup L5: Settings backup band: Save click creates
                 config\backups\launcher-<timestamp>.json equal to launcher.json
                 and changes the status line; Discord toggle flips JSON and
                 paints the toggle; restore click arms ("Restore? Click again",
                 JSON untouched), the arm expires after 5 s (post-expiry click
                 re-arms instead of restoring), the next click skips the corrupt
                 newest backup and restores the valid seed (SeedCache=false,
                 DiscordPresence=true, toggles + status repaint); restore is
                 inert with no backups; 12 old backups + Save prunes to the
                 newest 10 (new file + 9 newest old).
    play-options Home/Play gutter with a fake temp Suspect Native root (env
                 SUSPICION_NATIVE_ROOT; fake starter text file never executed):
                 legacy store defaults to Classic/frame-gen off; --plan classic
                 stays on SuspicionVI.exe + suspect.toml with null native fields;
                 classic --frame-gen on writes fg_backend=dlss_ngx + multiplier 2x
                 (off restores, overrides never persist); invalid flag values exit
                 1 with exact errors; native --plan targets the starter with
                 run <game exe> --console series-x, native env/paths/notes,
                 --no-mods, and writes nothing; missing starter/profile exit 1
with exact errors; native writer sets [picture] + 41 [untested]
                 Fidelity30 keys, preserves BOM/CRLF/comments/unrelated keys,
                 backs up both INIs (second run byte-identical, no extra backup),
                 frame gen on writes frame_generation=2x/frame_generator and off
                 restores; UI at 1360x880 clicks Native (319.5,302), Classic
                 (400.5,302) and frame-gen (360,362), asserts gutter/row repaint,
                 inert clicks outside the hit rects, Benchmark disabled in Native
                 (still works in Classic), persistence across restart, --plan from
                 store reflects native/on, min window 1240x850 repeats every hit
                 target, UI switches write no native INI/backups, and a missing
                 native root keeps the switch selectable and Classic persisted;
                 GUI PLAY with a missing Native starter paints the visible
                 preflight error (Native engine not found + suspect-native.exe +
                 Install Suspect Native once or choose Classic.) with no crash and
                 home:play usable again; --native-runtime-selftest passes the
                 upstream preparing/native-later parent-helper tuples; closing the
                 launcher during an active fake Native session (compiled temp
                 starter spawning a dummy runtime) stops both process trees.
 is wiped and re-seeded at the start of each scenario.
  Never launches the real game: PLAY is clicked only against an empty Native
  root (preflight error) and a temp fake Native starter/runtime (close test).
#>
[CmdletBinding()]
param(
    [string]$Exe = '',
    [string]$Store = '',
    [string]$OutDir = '',
    [string]$Page = 'mods',
    [string[]]$Scenario = @('all')
)

$ErrorActionPreference = 'Stop'
$suspicionRoot = Split-Path -Parent $PSScriptRoot
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) 'suspicion-ui-test'
if (-not $Exe) { $Exe = Join-Path $suspicionRoot 'SuspicionLauncher.exe' }
if (-not $Store) { $Store = Join-Path $tempRoot 'store' }
if (-not $OutDir) { $OutDir = Join-Path $tempRoot 'shots' }
Add-Type -AssemblyName System.Drawing

if (-not ('SClick' -as [type])) {
    Add-Type @'
using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

public static class SClick
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int L, T, R, B; }

    public delegate bool EnumProc(IntPtr h, IntPtr p);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageText(IntPtr h, uint msg, IntPtr w, string l);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageBuf(IntPtr h, uint msg, IntPtr w, StringBuilder l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [StructLayout(LayoutKind.Sequential)]
    public struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);

    public static IntPtr FocusOf(IntPtr h)
    {
        uint pid;
        uint tid = GetWindowThreadProcessId(h, out pid);
        var info = new GUITHREADINFO();
        info.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
        return GetGUIThreadInfo(tid, ref info) ? info.hwndFocus : IntPtr.Zero;
    }

    public static IntPtr CaptureOf(IntPtr h)
    {
        uint pid;
        uint tid = GetWindowThreadProcessId(h, out pid);
        var info = new GUITHREADINFO();
        info.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
        return GetGUIThreadInfo(tid, ref info) ? info.hwndCapture : IntPtr.Zero;
    }

    // The harness drives the window with posted messages; child TextBox focus and
    // slime mouse capture only stick while the launcher owns the foreground queue.
    public static bool ForceForeground(IntPtr h)
    {
        if (h == IntPtr.Zero) return false;
        var root = GetAncestor(h, 2); // GA_ROOT
        if (root != IntPtr.Zero) h = root;
        if (GetForegroundWindow() == h) return true;
        uint fgPid;
        uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out fgPid);
        uint me = GetCurrentThreadId();
        bool attached = false;
        try
        {
            if (fgThread != 0 && fgThread != me)
                attached = AttachThreadInput(me, fgThread, true);
            // An injected ALT tap satisfies the foreground-lock input rule so
            // SetForegroundWindow succeeds while another app (browser/terminal) is active.
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            return GetForegroundWindow() == h;
        }
        finally
        {
            if (attached) AttachThreadInput(me, fgThread, false);
        }
    }

    public static IntPtr FindMain(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        long bestArea = 0;
        EnumWindows((h, l) =>
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h))
            {
                var c = new StringBuilder(256);
                GetClassName(h, c, 256);
                if (c.ToString().StartsWith("WindowsForms10.Window"))
                {
                    RECT r;
                    GetWindowRect(h, out r);
                    long area = (long)(r.R - r.L) * (r.B - r.T);
                    if (area > bestArea) { bestArea = area; found = h; }
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr FindShell(IntPtr main)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        EnumChildWindows(main, (h, l) =>
        {
            var c = new StringBuilder(256);
            GetClassName(h, c, 256);
            if (c.ToString().StartsWith("WindowsForms10.Window"))
            {
                RECT r;
                GetWindowRect(h, out r);
                long area = (long)(r.R - r.L) * (r.B - r.T);
                if (area > bestArea) { bestArea = area; best = h; }
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static IntPtr FindDialog(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h))
            {
                var c = new StringBuilder(64);
                GetClassName(h, c, 64);
                if (c.ToString() == "#32770") { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static string[] TopWindows(uint pid)
    {
        var list = new System.Collections.Generic.List<string>();
        EnumWindows((h, l) =>
        {
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h))
            {
                var c = new StringBuilder(256);
                GetClassName(h, c, 256);
                var t = new StringBuilder(256);
                GetWindowText(h, t, 256);
                RECT r;
                GetWindowRect(h, out r);
                list.Add(h + "|" + c + "|" + t + "|" + r.L + "," + r.T + "," + (r.R - r.L) + "x" + (r.B - r.T));
            }
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static string WindowText(IntPtr h)
    {
        var t = new StringBuilder(512);
        GetWindowText(h, t, 512);
        return t.ToString();
    }

    // Cross-process edit text: GetWindowText cannot read a control owned by another
    // process, so ask the edit directly with WM_GETTEXT.
    public static string EditText(IntPtr h)
    {
        int len = (int)SendMessage(h, 0x000E, IntPtr.Zero, IntPtr.Zero); // WM_GETTEXTLENGTH
        if (len <= 0) return string.Empty;
        var sb = new StringBuilder(len + 2);
        SendMessageBuf(h, 0x000D, (IntPtr)(len + 1), sb);                 // WM_GETTEXT
        return sb.ToString();
    }

    // Visible child EDIT controls (WinForms TextBox overlays) under a shell/parent.
    public static IntPtr[] ChildEdits(IntPtr parent, bool visibleOnly)
    {
        var list = new System.Collections.Generic.List<IntPtr>();
        EnumChildWindows(parent, (h, l) =>
        {
            var c = new StringBuilder(128);
            GetClassName(h, c, 128);
            if (c.ToString().IndexOf("EDIT", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (!visibleOnly || IsWindowVisible(h)) list.Add(h);
            }
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr FindVisibleEdit(IntPtr parent)
    {
        var edits = ChildEdits(parent, true);
        return edits.Length > 0 ? edits[0] : IntPtr.Zero;
    }

    // "h=..;vis=1;l,t,w,h;text" per edit child, for debugging / bounds assertions.
    public static string EditInfo(IntPtr parent)
    {
        var edits = ChildEdits(parent, false);
        var sb = new StringBuilder();
        foreach (var h in edits)
        {
            if (sb.Length > 0) sb.Append(" || ");
            RECT r;
            GetWindowRect(h, out r);
            sb.Append(h).Append(";vis=").Append(IsWindowVisible(h) ? 1 : 0)
              .Append(';').Append(r.L).Append(',').Append(r.T).Append(',').Append(r.R - r.L).Append('x').Append(r.B - r.T)
              .Append(';').Append(EditText(h));
        }
        return sb.ToString();
    }

    public static void SetEditText(IntPtr h, string text)
    {
        SendMessageText(h, 0x000C, IntPtr.Zero, text); // WM_SETTEXT
    }

    // Visible child EDIT whose window rect contains the given shell-client point.
    public static IntPtr EditAtPoint(IntPtr parent, int clientX, int clientY)
    {
        RECT pr;
        if (!GetWindowRect(parent, out pr)) return IntPtr.Zero;
        int sx = pr.L + clientX, sy = pr.T + clientY;
        foreach (var h in ChildEdits(parent, true))
        {
            RECT r;
            if (GetWindowRect(h, out r) && sx >= r.L && sx < r.R && sy >= r.T && sy < r.B) return h;
        }
        return IntPtr.Zero;
    }

    public static void KeyDownUp(IntPtr h, int vk)
    {
        PostMessage(h, 0x0100, (IntPtr)vk, IntPtr.Zero);
        Thread.Sleep(50);
        PostMessage(h, 0x0101, (IntPtr)vk, IntPtr.Zero);
    }

    public static bool ClickButton(IntPtr parent, string text)
    {
        bool clicked = false;
        EnumChildWindows(parent, (h, l) =>
        {
            var c = new StringBuilder(64);
            GetClassName(h, c, 64);
            if (c.ToString().Equals("Button", StringComparison.OrdinalIgnoreCase))
            {
                var t = new StringBuilder(128);
                GetWindowText(h, t, 128);
                if (t.ToString().Replace("&", "").Trim().Equals(text, StringComparison.OrdinalIgnoreCase))
                {
                    PostMessage(h, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
                    clicked = true;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return clicked;
    }

    public static void Click(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp);         // WM_MOUSEMOVE
        Thread.Sleep(70);
        PostMessage(h, 0x0201, (IntPtr)1, lp);           // WM_LBUTTONDOWN (MK_LBUTTON)
        Thread.Sleep(70);
        PostMessage(h, 0x0202, IntPtr.Zero, lp);         // WM_LBUTTONUP
    }

    // Fast tap for race-sensitive clicks (e.g. Cancel while a scan is running).
    // Posts move/down/up back to back so the click lands before the worker finishes.
    public static void Tap(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp);         // WM_MOUSEMOVE
        PostMessage(h, 0x0201, (IntPtr)1, lp);           // WM_LBUTTONDOWN (MK_LBUTTON)
        PostMessage(h, 0x0202, IntPtr.Zero, lp);         // WM_LBUTTONUP
    }

    public static void Drag(IntPtr h, int x1, int y1, int x2, int y2, int steps, int settleMs = 0)
    {
        int n = Math.Max(1, steps);
        IntPtr p1 = (IntPtr)((y1 << 16) | (x1 & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, p1);
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, p1);           // WM_LBUTTONDOWN
        Thread.Sleep(60);
        for (int i = 1; i <= n; i++)
        {
            int x = x1 + (x2 - x1) * i / n;
            int y = y1 + (y2 - y1) * i / n;
            IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
            PostMessage(h, 0x0200, (IntPtr)1, lp);       // WM_MOUSEMOVE while MK_LBUTTON
            Thread.Sleep(30);
        }
        if (settleMs > 0)
            Thread.Sleep(settleMs);                      // hold still before release: place, do not throw
        IntPtr p2 = (IntPtr)((y2 << 16) | (x2 & 0xFFFF));
        PostMessage(h, 0x0202, IntPtr.Zero, p2);         // WM_LBUTTONUP
    }

    public static void DragTimed(IntPtr h, int x1, int y1, int x2, int y2, int steps, int stepMs)
    {
        int n = Math.Max(1, steps);
        IntPtr p1 = (IntPtr)((y1 << 16) | (x1 & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, p1);
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, p1);           // WM_LBUTTONDOWN
        Thread.Sleep(60);
        for (int i = 1; i <= n; i++)
        {
            int x = x1 + (x2 - x1) * i / n;
            int y = y1 + (y2 - y1) * i / n;
            IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
            PostMessage(h, 0x0200, (IntPtr)1, lp);       // WM_MOUSEMOVE while MK_LBUTTON
            if (i < n)
                Thread.Sleep(Math.Max(0, stepMs));
        }
        // Release immediately after the last move so the release-window check sees the flick speed.
        IntPtr p2 = (IntPtr)((y2 << 16) | (x2 & 0xFFFF));
        PostMessage(h, 0x0202, IntPtr.Zero, p2);         // WM_LBUTTONUP
    }

    public static void DragHold(IntPtr h, int x1, int y1, int x2, int y2, int steps)
    {
        int n = Math.Max(1, steps);
        IntPtr p1 = (IntPtr)((y1 << 16) | (x1 & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, p1);
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, p1);           // WM_LBUTTONDOWN
        Thread.Sleep(60);
        for (int i = 1; i <= n; i++)
        {
            int x = x1 + (x2 - x1) * i / n;
            int y = y1 + (y2 - y1) * i / n;
            IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
            PostMessage(h, 0x0200, (IntPtr)1, lp);       // WM_MOUSEMOVE while MK_LBUTTON held
            Thread.Sleep(30);
        }
    }

    public static void ReleaseLeft(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0202, IntPtr.Zero, lp);         // WM_LBUTTONUP
    }

    public static void Move(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp);         // WM_MOUSEMOVE (no buttons)
    }

    public static void RightClick(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp);
        Thread.Sleep(60);
        PostMessage(h, 0x0204, (IntPtr)2, lp);           // WM_RBUTTONDOWN (MK_RBUTTON)
        Thread.Sleep(70);
        PostMessage(h, 0x0205, IntPtr.Zero, lp);         // WM_RBUTTONUP
    }

    public static void DoubleClick(IntPtr h, int x, int y)
    {
        IntPtr lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp);         // WM_MOUSEMOVE
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, lp);           // WM_LBUTTONDOWN
        Thread.Sleep(40);
        PostMessage(h, 0x0202, IntPtr.Zero, lp);         // WM_LBUTTONUP
        Thread.Sleep(40);
        PostMessage(h, 0x0203, (IntPtr)1, lp);           // WM_LBUTTONDBLCLK (Clicks=2)
        Thread.Sleep(40);
        PostMessage(h, 0x0202, IntPtr.Zero, lp);         // WM_LBUTTONUP
    }

    // One continuous left-button drag that reverses horizontally every leg.
    public static void Shake(IntPtr h, int cx, int cy, int legPx, int legs, int stepsPerLeg, int pauseMs)
    {
        IntPtr p0 = (IntPtr)((cy << 16) | (cx & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, p0);
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, p0);           // WM_LBUTTONDOWN
        Thread.Sleep(60);
        int cur = cx;
        int step = Math.Max(1, legPx / Math.Max(1, stepsPerLeg));
        for (int legIdx = 0; legIdx < legs; legIdx++)
        {
            int dir = (legIdx % 2 == 0) ? -1 : 1;
            for (int s = 0; s < stepsPerLeg; s++)
            {
                cur += dir * step;
                IntPtr lp = (IntPtr)((cy << 16) | (cur & 0xFFFF));
                PostMessage(h, 0x0200, (IntPtr)1, lp);   // WM_MOUSEMOVE while MK_LBUTTON
                Thread.Sleep(pauseMs);
            }
        }
        IntPtr p1 = (IntPtr)((cy << 16) | (cur & 0xFFFF));
        PostMessage(h, 0x0202, IntPtr.Zero, p1);         // WM_LBUTTONUP
    }

    // Same reversal wave as Shake but keeps the left button held down (no WM_LBUTTONUP).
    public static void ShakeHold(IntPtr h, int cx, int cy, int legPx, int legs, int stepsPerLeg, int pauseMs)
    {
        IntPtr p0 = (IntPtr)((cy << 16) | (cx & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, p0);
        Thread.Sleep(60);
        PostMessage(h, 0x0201, (IntPtr)1, p0);           // WM_LBUTTONDOWN
        Thread.Sleep(60);
        int cur = cx;
        int step = Math.Max(1, legPx / Math.Max(1, stepsPerLeg));
        for (int legIdx = 0; legIdx < legs; legIdx++)
        {
            int dir = (legIdx % 2 == 0) ? -1 : 1;
            for (int s = 0; s < stepsPerLeg; s++)
            {
                cur += dir * step;
                IntPtr lp = (IntPtr)((cy << 16) | (cur & 0xFFFF));
                PostMessage(h, 0x0200, (IntPtr)1, lp);   // WM_MOUSEMOVE while MK_LBUTTON
                Thread.Sleep(pauseMs);
            }
        }
    }

    public static void Enter(IntPtr h)
    {
        Key(h, 0x0D);
    }

    public static void Key(IntPtr h, int vk)
    {
        PostMessage(h, 0x0100, (IntPtr)vk, IntPtr.Zero); // WM_KEYDOWN
        Thread.Sleep(50);
        PostMessage(h, 0x0101, (IntPtr)vk, IntPtr.Zero); // WM_KEYUP
    }

    public static string DialogText(IntPtr dlg)
    {
        var sb = new StringBuilder();
        EnumChildWindows(dlg, (h, l) =>
        {
            var c = new StringBuilder(64);
            GetClassName(h, c, 64);
            if (c.ToString().Equals("Static", StringComparison.OrdinalIgnoreCase))
            {
                var t = new StringBuilder(1024);
                GetWindowText(h, t, 1024);
                if (t.Length > 0)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append(t.ToString());
                }
            }
            return true;
        }, IntPtr.Zero);
        return sb.ToString();
    }
}
'@
}

# ---------------------------------------------------------------------------
# bookkeeping
# ---------------------------------------------------------------------------
$script:PassCount = 0
$script:FailCount = 0
$script:SeededModHash = $null
$script:ShotPaths = New-Object System.Collections.Generic.List[string]

function Pass([string]$Name) {
    $script:PassCount++
    Write-Host "PASS $Name"
}

function Fail([string]$Name, [string]$Detail = '') {
    $script:FailCount++
    if ($Detail) { Write-Host "FAIL $Name -- $Detail" } else { Write-Host "FAIL $Name" }
}

function Assert-True([bool]$Condition, [string]$Name, [string]$Detail = '') {
    if ($Condition) { Pass $Name } else { Fail $Name $Detail }
}

# ---------------------------------------------------------------------------
# store fixture
# ---------------------------------------------------------------------------
$script:LauncherJsonTemplate = @'
{
  "GameDir": "C:\\Games\\GTA6",
  "Preset": "fidelity30",
  "SeedCache": true,
  "ModsEnabled": true,
  "UseCustomConfig": false,
  "Callsign": "Player",
  "LastPage": "home",
  "DiscordPresence": true,
  "BenchmarkSeconds": 60,
  "LastAvgFps": null,
  "LastLow1PctFps": null,
  "LastRunSeconds": null,
  "LastBenchmarkUtc": null,
  "LastRunUtc": null,
  "LastExitCode": null,
  "MusicVolume": 0.12,
  "MusicAutoStart": false,
  "MusicSource": "local",
  "MusicExternalUrlSoundCloud": null,
  "MusicExternalUrlSpotify": null,
  "SpotifyClientId": null,
  "SpotifyDisplayName": null,
  "SpotifyPremium": false,
  "SeasonalFx": true,
  "SeasonMode": "auto",
  "SlimePet": true,
  "SlimeColor": 0,
  "SlimeExplosions": 0,
  "SlimeEaten": 0
}
'@

$script:ModsJsonSeed = @'
[
  {
    "Id": "ui-dummy-0001",
    "Name": "UI Dummy Mod",
    "AddedUtc": "2026-12-30T00:00:00.0000000Z",
    "Files": [
      "ui-dummy-mod/dummy_mod.dll"
    ]
  }
]
'@

$script:ModRelPath = 'ui-dummy-mod\dummy_mod.dll'

function Reset-Store([string]$Root, [string]$LastPage = 'home', [switch]$SeedMods, [switch]$Static) {
    if (Test-Path -LiteralPath $Root) {
        # WebView2 children can linger a moment after kill; retry the wipe instead of aborting the run.
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($true) {
            try { Remove-Item -LiteralPath $Root -Recurse -Force -ErrorAction Stop; break }
            catch {
                if ($sw.ElapsedMilliseconds -gt 8000) { throw }
                Start-Sleep -Milliseconds 220
            }
        }
    }
    foreach ($d in @('config', 'data', 'mods', 'backups', 'cache', 'logs', 'music', 'reports', 'screenshots', 'state')) {
        $null = New-Item -ItemType Directory -Force -Path (Join-Path $Root $d)
    }
    $json = $script:LauncherJsonTemplate.Replace('"LastPage": "home"', ('"LastPage": "' + $LastPage + '"'))
    if ($Static) {
        $json = $json.Replace('"SeasonalFx": true', '"SeasonalFx": false').Replace('"SlimePet": true', '"SlimePet": false')
    }
    [System.IO.File]::WriteAllText((Join-Path $Root 'config\launcher.json'), $json, (New-Object System.Text.UTF8Encoding($false)))

    $presetSrc = Join-Path (Split-Path $Exe -Parent) 'fidelity30.toml'
    if (Test-Path -LiteralPath $presetSrc) {
        Copy-Item -LiteralPath $presetSrc -Destination (Join-Path $Root 'config\suspect.toml') -Force
    } else {
        [System.IO.File]::WriteAllText((Join-Path $Root 'config\suspect.toml'), "[display]`nframe_rate = 30`n", (New-Object System.Text.UTF8Encoding($false)))
    }

    $script:SeededModHash = $null
    if ($SeedMods) {
        $modPath = Join-Path $Root ('mods\' + $script:ModRelPath)
        $null = New-Item -ItemType Directory -Force -Path (Split-Path $modPath -Parent)
        $bytes = [System.Text.Encoding]::ASCII.GetBytes("SUSPICION UI CLICK TEST DUMMY MOD v1`n")
        [System.IO.File]::WriteAllBytes($modPath, $bytes)
        $script:SeededModHash = (Get-FileHash -LiteralPath $modPath -Algorithm SHA256).Hash
        [System.IO.File]::WriteAllText((Join-Path $Root 'data\mods.json'), $script:ModsJsonSeed, (New-Object System.Text.UTF8Encoding($false)))
    } else {
        [System.IO.File]::WriteAllText((Join-Path $Root 'data\mods.json'), "[]", (New-Object System.Text.UTF8Encoding($false)))
    }
    [System.IO.File]::WriteAllText((Join-Path $Root 'backups\.keep'), '', (New-Object System.Text.UTF8Encoding($false)))
    Remove-Item -LiteralPath (Join-Path $Root 'backups\.keep') -Force
}

# ---------------------------------------------------------------------------
# scanner fixtures (Saves page scanner; read-only fixtures under the temp store)
# ---------------------------------------------------------------------------
function New-ScannerFixtures([string]$Root) {
    $title = Join-Path $Root 'data\7952987A'
    $guid = '00000000-0000-0000-0000-00007952987a'
    $slot = '0009000000000001'
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    function Write-Fixture([string]$Path, [string]$Body) {
        $null = New-Item -ItemType Directory -Force -Path (Split-Path $Path -Parent)
        [System.IO.File]::WriteAllText($Path, $Body, $utf8)
    }
    # Active title dir: saves, backups, storage, achievements, temp.
    $unit = Join-Path $title "saves\$slot\$guid\Player~00000001\v73"
    Write-Fixture (Join-Path $unit '0') ("SAVE-CHUNK-0`n" * 16)
    Write-Fixture (Join-Path $unit '1') ("SAVE-CHUNK-1`n" * 8)
    Write-Fixture (Join-Path $unit 'manifest') '{"chunk":0}'
    Write-Fixture (Join-Path (Join-Path $title "saves\$slot\$guid") 'SARC0000~00000001\v73\blobs') ("SARC-BLOB`n" * 12)
    Write-Fixture (Join-Path $title 'achievements.json') '{"achievements":[]}'
    Write-Fixture (Join-Path $title 'achievements.txt') 'achievements'
    Write-Fixture (Join-Path $title 'settings.ini') "[settings]`n"
    Write-Fixture (Join-Path $title 'storage\GA411_settings\settings.xml') '<settings/>'
    Write-Fixture (Join-Path $title 'temp\telemetrycache.dat') ("TELEMETRY`n" * 24)
    Write-Fixture (Join-Path $title "saves-backup-v1-20261230\backup.json") '{"version":1}'
    Write-Fixture (Join-Path $title "saves-backup-v1-20261230\saves\$slot\$guid\Player~00000001\v73\0") ("BACKUP-CHUNK`n" * 8)
    Write-Fixture (Join-Path $title "save-backups\pre-mods-20261230\backup.json") '{"pre":"mods"}'

    $fxRoot = Join-Path (Split-Path $Root -Parent) 'scanner-fixtures'
    if (Test-Path -LiteralPath $fxRoot) { Remove-Item -LiteralPath $fxRoot -Recurse -Force }
    $null = New-Item -ItemType Directory -Force -Path $fxRoot

    # Folder scan target (outside the store): saves\<slot>\...
    $folder = Join-Path $fxRoot 'folder'
    $fUnit = Join-Path $folder "saves\$slot\$guid\Player~00000001\v73"
    Write-Fixture (Join-Path $fUnit '0') ("FOLDER-CHUNK`n" * 10)
    Write-Fixture (Join-Path $fUnit 'manifest') '{"chunk":0}'
    Write-Fixture (Join-Path $folder 'notes.txt') 'not a save'

    # Empty folder target.
    $empty = Join-Path $fxRoot 'empty'
    $null = New-Item -ItemType Directory -Force -Path $empty

    # Zip target: read-only zip with save entries (forward-slash entry paths).
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $fxRoot 'saves-sample.zip'
    $fs = [System.IO.File]::Create($zip)
    $arch = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $entries = @{
            "saves/$slot/$guid/Player~00000001/v73/0" = ("ZIP-CHUNK-0`n" * 12)
            "saves/$slot/$guid/Player~00000001/v73/manifest" = '{"chunk":0}'
            'backup.json' = '{"version":1}'
        }
        foreach ($name in $entries.Keys) {
            $e = $arch.CreateEntry($name)
            $sw = New-Object System.IO.StreamWriter($e.Open(), $utf8)
            try { $sw.Write($entries[$name]) } finally { $sw.Dispose() }
        }
    } finally {
        $arch.Dispose()
        $fs.Dispose()
    }

    $badZip = Join-Path $fxRoot 'not-a-zip.zip'
    [System.IO.File]::WriteAllText($badZip, 'this is not a zip archive', $utf8)

    return [pscustomobject]@{
        TitleDir = $title
        Slot     = $slot
        Folder   = $folder
        Empty    = $empty
        Zip      = $zip
        BadZip   = $badZip
    }
}

function New-ScannerBulk([string]$DataDir, [int]$Dirs = 450, [int]$FilesPerDir = 100) {
    $bulk = Join-Path $DataDir 'bulk-scan'
    $null = New-Item -ItemType Directory -Force -Path $bulk
    $bytes = New-Object byte[] 64
    for ($i = 0; $i -lt $bytes.Length; $i++) { $bytes[$i] = [byte](($i * 7 + 3) % 251) }
    for ($d = 0; $d -lt $Dirs; $d++) {
        $dir = Join-Path $bulk ('d{0:000}' -f $d)
        $null = New-Item -ItemType Directory -Force -Path $dir
        for ($f = 0; $f -lt $FilesPerDir; $f++) {
            [System.IO.File]::WriteAllBytes((Join-Path $dir ('f{0:000}.dat' -f $f)), $bytes)
        }
    }
    return $bulk
}

function Get-TreeSnapshot([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($f in (Get-ChildItem -LiteralPath $Path -Recurse -File | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($Path.Length).TrimStart('\')
        $lines.Add("$rel|$($f.Length)|$((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash)")
    }
    return ($lines -join "`n")
}

function Get-ShotColorCount([string]$Path, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$R, [int]$G, [int]$B, [int]$Tol = 45) {
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    try {
        $n = 0
        for ($x = $X0; $x -le $X1; $x++) {
            for ($y = $Y0; $y -le $Y1; $y++) {
                $c = $bmp.GetPixel($x, $y)
                if ([Math]::Abs($c.R - $R) -le $Tol -and [Math]::Abs($c.G - $G) -le $Tol -and [Math]::Abs($c.B - $B) -le $Tol) { $n++ }
            }
        }
        return $n
    } finally {
        $bmp.Dispose()
    }
}

# Rows in a screenshot rect that contain at least MinCount pixels brighter than Lum (text/glyph probe).
function Get-ShotBrightRowInfo([string]$Path, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$Lum = 110, [int]$MinCount = 2) {
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    try {
        $rows = @()
        $pixels = 0
        for ($y = $Y0; $y -le $Y1; $y++) {
            $rowCount = 0
            for ($x = $X0; $x -le $X1; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $l = 0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B
                if ($l -ge $Lum) { $rowCount++; $pixels++ }
            }
            if ($rowCount -ge $MinCount) { $rows += $y }
        }
        $first = if ($rows.Count -gt 0) { $rows[0] } else { 0 }
        $last = if ($rows.Count -gt 0) { $rows[-1] } else { 0 }
        $height = if ($rows.Count -gt 0) { $last - $first + 1 } else { 0 }
        return [pscustomobject]@{ Pixels = $pixels; Rows = $rows.Count; First = $first; Last = $last; Height = $height }
    } finally {
        $bmp.Dispose()
    }
}

# Status pill colors from the scanner card header (CardHeader right label, xi.Y=418).
# Static store (SeasonalFx off) => Running uses Brand.Cyan; Idle Text3; Done Green; Cancelled Amber; Failed Rose.
function Get-ScanStatusFromShot([string]$Path) {
    $x0 = 1030; $x1 = 1322; $y0 = 412; $y1 = 436
    $green = Get-ShotColorCount $Path $x0 $y0 $x1 $y1 0x4C 0xF0 0xAE
    $amber = Get-ShotColorCount $Path $x0 $y0 $x1 $y1 0xFF 0xC9 0x6E
    $rose  = Get-ShotColorCount $Path $x0 $y0 $x1 $y1 0xFF 0x6E 0x90
    $idle  = Get-ShotColorCount $Path $x0 $y0 $x1 $y1 0x93 0xA1 0xBC
    $cyan  = Get-ShotColorCount $Path $x0 $y0 $x1 $y1 0x3F 0xE7 0xFF
    $best = @(
        @{ Name = 'done';      N = $green },
        @{ Name = 'cancelled'; N = $amber },
        @{ Name = 'failed';    N = $rose },
        @{ Name = 'idle';      N = $idle },
        @{ Name = 'running';   N = $cyan }
    ) | Sort-Object { $_.N } -Descending | Select-Object -First 1
    if ($best.N -le 4) { return 'unknown' }
    return $best.Name
}

function Get-LiveScanStatus([IntPtr]$Handle) {
    $shot = Save-Shot $Handle '_live-scan-status.png'
    $null = $script:ShotPaths.Remove($shot.Path)
    $st = Get-ScanStatusFromShot $shot.Path
    Remove-Item -LiteralPath $shot.Path -Force -ErrorAction SilentlyContinue
    return $st
}

function Wait-ScanStatus([IntPtr]$Handle, [string]$Expected, [int]$TimeoutMs = 8000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $st = Get-LiveScanStatus $Handle
        if ($st -eq $Expected) { return $true }
        Start-Sleep -Milliseconds 60
    }
    return $false
}

function Wait-ScanFinal([IntPtr]$Handle, [int]$TimeoutMs = 12000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $seen = $false
    $last = 'idle'
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $last = Get-LiveScanStatus $Handle
        if ($last -in @('running', 'done', 'cancelled', 'failed')) { $seen = $true }
        if ($seen -and $last -in @('done', 'cancelled', 'failed')) { return $last }
        Start-Sleep -Milliseconds 50
    }
    return $last
}

function Get-ScanRowAccentCount([string]$Path) {
    # Result-row pill strip (rr.Right-64 .. rr.Right, first five rows at y 530+44*i).
    return (Get-ShotColorCount $Path 1244 526 1316 752 0x3F 0xE7 0xFF 45)
}

# ---------------------------------------------------------------------------
# file helpers
# ---------------------------------------------------------------------------
function Read-TextRetry([string]$Path) {
    $script:LastReadErr = ''
    for ($i = 0; $i -lt 25; $i++) {
        try {
            if (Test-Path -LiteralPath $Path) {
                # Share ReadWrite|Delete: the launcher saves via temp + File.Move(overwrite),
                # which fails with a sharing violation if we hold the file open exclusively.
                $share = [System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete
                $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $share)
                try {
                    $sr = New-Object System.IO.StreamReader($fs)
                    try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
                } finally { $fs.Dispose() }
            } else {
                $script:LastReadErr = 'missing'
            }
        } catch { $script:LastReadErr = $_.Exception.GetType().Name + ': ' + $_.Exception.Message }
        Start-Sleep -Milliseconds 40
    }
    return $null
}

function Read-JsonRetry([string]$Path) {
    $text = Read-TextRetry $Path
    if ($null -eq $text) { return $null }
    for ($i = 0; $i -lt 5; $i++) {
        try { return ($text | ConvertFrom-Json) } catch {
            Start-Sleep -Milliseconds 40
            $text = Read-TextRetry $Path
            if ($null -eq $text) { return $null }
        }
    }
    return $null
}

function Get-FileStamp([string]$Path) {
    try {
        $fi = New-Object System.IO.FileInfo($Path)
        if ($fi.Exists) { return ("{0}:{1}" -f $fi.LastWriteTimeUtc.Ticks, $fi.Length) }
    } catch { }
    return ''
}

# The launcher saves JSON via temp file + File.Move(overwrite). Any process that
# has the target open (even with FileShare.Delete) makes that Move fail with an
# access error, which the launcher swallows. So polls watch the file stamp only
# and open the file just once per observed change.
function Wait-JsonField([string]$Path, [string]$Field, $Expected, [int]$TimeoutMs = 3000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    # Let an in-flight save land first, then take the stamp and do one read.
    Start-Sleep -Milliseconds 160
    $stamp = Get-FileStamp $Path
    $j = Read-JsonRetry $Path
    if ($null -ne $j -and $j.$Field -eq $Expected) { return $true }
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        Start-Sleep -Milliseconds 90
        $now = Get-FileStamp $Path
        if ($now -eq '' -or $now -eq $stamp) { continue }
        $stamp = $now
        $j = Read-JsonRetry $Path
        if ($null -ne $j -and $j.$Field -eq $Expected) { return $true }
    }
    return $false
}

function Get-LastPage([string]$Path) {
    $j = Read-JsonRetry $Path
    if ($null -eq $j) { return '<unreadable>' }
    return [string]$j.LastPage
}

function Wait-TextRegex([string]$Path, [string]$Pattern, [int]$TimeoutMs = 3000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $text = Read-TextRetry $Path
        if ($null -ne $text -and $text -match $Pattern) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Wait-FileGone([string]$Path, [int]$TimeoutMs = 3000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        if (-not (Test-Path -LiteralPath $Path)) { return $true }
        Start-Sleep -Milliseconds 80
    }
    return (-not (Test-Path -LiteralPath $Path))
}

function Get-FxEvents([string]$Path, [string]$Prefix) {
    $text = Read-TextRetry $Path
    if ($null -eq $text) { return 0 }
    $n = 0
    foreach ($line in ($text -split "`r?`n")) {
        if ($line -eq $Prefix -or $line.StartsWith($Prefix + ':')) { $n++ }
    }
    return $n
}

function Wait-FxEvents([string]$Path, [string]$Prefix, [int]$Min, [int]$TimeoutMs = 5000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        if ((Get-FxEvents $Path $Prefix) -ge $Min) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return ((Get-FxEvents $Path $Prefix) -ge $Min)
}

function Invoke-PointerSweep([IntPtr]$Handle, [double[]]$Ys) {
    foreach ($y in $Ys) {
        for ($x = 300; $x -le 1260; $x += 12) {
            [SClick]::Move($Handle, [int]$x, [int]$y)
            Start-Sleep -Milliseconds 15
        }
    }
}

# ---------------------------------------------------------------------------
# process / click / screenshot helpers
# ---------------------------------------------------------------------------
function Start-Launcher([string]$ExePath, [string]$StoreRoot, [string]$StartPage, [hashtable]$ExtraEnv = @{}) {
    $old = @{ SUSPICION_STORE = $env:SUSPICION_STORE; SUSPICION_START_PAGE = $env:SUSPICION_START_PAGE }
    $keys = @('SUSPICION_STORE', 'SUSPICION_START_PAGE', 'SUSPICION_UPDATE_FEED', 'SUSPICION_UPDATE_DISABLE', 'SUSPICION_UPDATE_AUTOCHECK', 'SUSPICION_UPDATE_NO_RELAUNCH', 'SUSPICION_UPDATE_DIR', 'SUSPICION_UPDATE_CHECK_TTL_MIN') + @($ExtraEnv.Keys)
    foreach ($k in $keys) { $old[$k] = [Environment]::GetEnvironmentVariable($k) }
    try {
        [Environment]::SetEnvironmentVariable('SUSPICION_STORE', $StoreRoot, 'Process')
        [Environment]::SetEnvironmentVariable('SUSPICION_START_PAGE', $StartPage, 'Process')
        # Default every scenario to the offline updater feed so no run can reach GitHub.
        [Environment]::SetEnvironmentVariable('SUSPICION_UPDATE_FEED', 'off', 'Process')
        foreach ($k in @('SUSPICION_UPDATE_DISABLE', 'SUSPICION_UPDATE_AUTOCHECK', 'SUSPICION_UPDATE_NO_RELAUNCH', 'SUSPICION_UPDATE_DIR', 'SUSPICION_UPDATE_CHECK_TTL_MIN')) { [Environment]::SetEnvironmentVariable($k, $null, 'Process') }
        foreach ($k in $ExtraEnv.Keys) { [Environment]::SetEnvironmentVariable($k, [string]$ExtraEnv[$k], 'Process') }
        $proc = Start-Process -FilePath $ExePath -WorkingDirectory (Split-Path $ExePath -Parent) -PassThru
    } finally {
        foreach ($k in $keys) { [Environment]::SetEnvironmentVariable($k, $old[$k], 'Process') }
    }

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $main = [IntPtr]::Zero
    while ($sw.ElapsedMilliseconds -lt 20000) {
        if ($proc.HasExited) { break }
        $main = [SClick]::FindMain([uint32]$proc.Id)
        if ($main -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 150
    }
    if ($main -eq [IntPtr]::Zero) {
        try { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue } } catch { }
        return $null
    }

    Start-Sleep -Milliseconds 700
    # Normalise window geometry so the deterministic layout constants apply.
    [SClick]::SetWindowPos($main, [IntPtr]::Zero, 40, 30, 1360, 880, 0x0014) | Out-Null
    Start-Sleep -Milliseconds 450

    $shell = [SClick]::FindShell($main)
    if ($shell -eq [IntPtr]::Zero) { $shell = $main }
    # Background Start-Process cannot activate over another foreground app (e.g. a
    # browser). Pull the launcher forward so TextBox focus and mouse capture stick.
    [SClick]::ForceForeground($main) | Out-Null

    $cr = New-Object SClick+RECT
    [SClick]::GetClientRect($shell, [ref]$cr) | Out-Null
    $dpi = [SClick]::GetDpiForWindow($shell)

    return [pscustomobject]@{
        Process = $proc
        Pid     = [int]$proc.Id
        Main    = $main
        Shell   = $shell
        Dpi     = $dpi
        ClientW = ($cr.R - $cr.L)
        ClientH = ($cr.B - $cr.T)
    }
}

function Stop-Launcher($Proc) {
    if ($null -eq $Proc) { return }
    # Kill the whole tree: WebView2 children hold files under music\webview2 and
    # would otherwise race the next Reset-Store.
    try { & taskkill.exe /PID $Proc.Pid /T /F *> $null } catch { }
    try { $Proc.Process.WaitForExit(4000) | Out-Null } catch { }
    try { if (-not $Proc.Process.HasExited) { Stop-Process -Id $Proc.Pid -Force -ErrorAction SilentlyContinue } } catch { }
    try {
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt 2500) {
            $kids = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($Proc.Pid)" -ErrorAction SilentlyContinue)
            if ($kids.Count -eq 0) { break }
            foreach ($k in $kids) { try { Stop-Process -Id $k.ProcessId -Force -ErrorAction SilentlyContinue } catch { } }
            Start-Sleep -Milliseconds 120
        }
    } catch { }
    Start-Sleep -Milliseconds 150
}

# Runs the launcher CLI in plan mode and parses the JSON LaunchPlan (Env carries the
# engine contract: SUSPICION_SEASON / SUSPICION_SEASONAL_FX). Parent SUSPICION_SEASON*
# variables are stripped unless passed through ExtraEnv so each call is isolated.
function Get-LauncherPlanJson([string]$ExePath, [string]$StoreRoot, [hashtable]$ExtraEnv = @{}) {
    # --plan resolves SuspicionVI.exe beside the launcher. build\publish holds only the
    # published launcher + WebView2 docs; the engine sits in the port root (build-suspicion.ps1
    # copies it to port\suspicion\SuspicionVI.exe), so fall back to that pair via --engine.
    $planArgs = "--plan --json --store `"$StoreRoot`""
    $sibling = Join-Path (Split-Path $ExePath -Parent) 'SuspicionVI.exe'
    if (-not (Test-Path -LiteralPath $sibling)) {
        foreach ($cand in @((Join-Path $script:suspicionRoot 'SuspicionVI.exe'), (Join-Path $script:suspicionRoot 'dist\suspicion\SuspicionVI.exe'))) {
            if (Test-Path -LiteralPath $cand) { $planArgs += " --engine `"$cand`""; break }
        }
    }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    $psi.Arguments = $planArgs
    $psi.WorkingDirectory = Split-Path $ExePath -Parent
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    foreach ($k in @('SUSPICION_SEASON', 'SUSPICION_SEASONAL_FX')) {
        if ($psi.EnvironmentVariables.ContainsKey($k)) { $psi.EnvironmentVariables.Remove($k) }
    }
    foreach ($k in $ExtraEnv.Keys) { $psi.EnvironmentVariables[$k] = [string]$ExtraEnv[$k] }
    $p = [System.Diagnostics.Process]::Start($psi)
    $stdout = $p.StandardOutput.ReadToEnd()
    $stderr = $p.StandardError.ReadToEnd()
    $p.WaitForExit(15000) | Out-Null
    if ($stdout) {
        try { return ($stdout | ConvertFrom-Json) } catch { }
    }
    Write-Host "plan-json: exit=$($p.ExitCode) stderr=$($stderr.Trim())"
    return $null
}

function Get-ExpectedAutoSeasonKey {
    $m = (Get-Date).Month
    if ($m -in 12, 1, 2) { return 'winter' }
    if ($m -in 3, 4, 5) { return 'spring' }
    if ($m -in 6, 7, 8) { return 'summer' }
    return 'autumn'
}

# Reads the right-column Settings card heights from PagesData.cs so the Extras
# coordinates follow the live layout (live fallback 16/184/188/198, target 12/172/180/206).
function Get-ExtrasGeometry {
    $rGap = 16.0; $profH = 184.0; $maintH = 188.0; $extrasH = 198.0
    $src = Join-Path $suspicionRoot 'launcher-src\SuspicionLauncher\PagesData.cs'
    if (Test-Path -LiteralPath $src) {
        $text = [System.IO.File]::ReadAllText($src)
        $m = [regex]::Match($text, 'var\s+rGap\s*=\s*([0-9.]+)f\s*;')
        if ($m.Success) { $rGap = [double]$m.Groups[1].Value }
        $m = [regex]::Match($text, 'profCard\s*=\s*new RectangleF\(rx,\s*c\.Y,\s*rightW,\s*([0-9.]+)\)')
        if ($m.Success) { $profH = [double]$m.Groups[1].Value }
        $m = [regex]::Match($text, 'maintCard\s*=\s*new RectangleF\(rx,\s*profCard\.Bottom\s*\+\s*rGap,\s*rightW,\s*([0-9.]+)\)')
        if ($m.Success) { $maintH = [double]$m.Groups[1].Value }
        $m = [regex]::Match($text, 'extrasCard\s*=\s*new RectangleF\(rx,\s*maintCard\.Bottom\s*\+\s*rGap,\s*rightW,\s*([0-9.]+)\)')
        if ($m.Success) { $extrasH = [double]$m.Groups[1].Value }
    }
    $contentY = 82.0
    $extrasY = $contentY + $profH + $rGap + $maintH + $rGap
    $xiY = $extrasY + 16.0
    $xy = $xiY + 24.0
    $seasonY = $xy + 21.0
    $seasonalToggleY = $xy + 44.0 + 19.0
    $slimeToggleY = $xy + 44.0 + 38.0 + 19.0
    $swatchY = $xy + 44.0 + 38.0 + 38.0 + 8.0
    return [pscustomobject]@{
        Rgap            = $rGap
        ProfH           = $profH
        MaintH          = $maintH
        ExtrasH         = $extrasH
        ExtrasY         = $extrasY
        XiY             = $xiY
        SeasonY         = $seasonY
        SegAutoX        = 1095.25
        SegWinterX      = 1142.75
        SegSpringX      = 1190.25
        SegSummerX      = 1237.75
        SegAutumnX      = 1285.25
        SeasonalToggleX = 1281.0
        SeasonalToggleY = $seasonalToggleY
        SlimeToggleX    = 1281.0
        SlimeToggleY    = $slimeToggleY
        Swatch2X        = 1282.0
        SwatchY         = $swatchY
    }
}

function Click-At([IntPtr]$Handle, [double]$X, [double]$Y) {
    [SClick]::Click($Handle, [int][Math]::Round($X), [int][Math]::Round($Y))
}

function Save-Shot([IntPtr]$Handle, [string]$FileName) {
    $path = Join-Path $OutDir $FileName
    $r = New-Object SClick+RECT
    [SClick]::GetWindowRect($Handle, [ref]$r) | Out-Null
    $w = $r.R - $r.L
    $h = $r.B - $r.T
    if ($w -le 0 -or $h -le 0) { throw "bad window rect for $FileName" }
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $hdc = $g.GetHdc()
            try { [SClick]::PrintWindow($Handle, $hdc, 2) | Out-Null } finally { $g.ReleaseHdc($hdc) }
        } finally { $g.Dispose() }

        # Sample a 20x20 grid so an all-black / unpainted capture is obvious.
        $colors = New-Object 'System.Collections.Generic.HashSet[int]'
        $sx = [Math]::Max(1, [int]($w / 20))
        $sy = [Math]::Max(1, [int]($h / 20))
        for ($px = 0; $px -lt $w; $px += $sx) {
            for ($py = 0; $py -lt $h; $py += $sy) {
                $null = $colors.Add($bmp.GetPixel($px, $py).ToArgb())
            }
        }
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $bmp.Dispose()
    }
    $script:ShotPaths.Add($path)
    return [pscustomobject]@{
        Path   = $path
        Hash   = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        Colors = $colors.Count
    }
}

# Mean luma of a horizontal strip along the bottom window edge (seasonal bank/trim).
function Get-ShotEdgeLuma([string]$Path, [int]$Y0 = 870, [int]$Y1 = 878) {
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    try {
        $sum = 0.0
        $n = 0
        for ($x = 280; $x -lt 1280; $x += 20) {
            for ($y = $Y0; $y -le $Y1; $y++) {
                $c = $bmp.GetPixel($x, $y)
                $sum += 0.2126 * $c.R + 0.7152 * $c.G + 0.0722 * $c.B
                $n++
            }
        }
        return [Math]::Round($sum / [Math]::Max(1, $n), 2)
    } finally {
        $bmp.Dispose()
    }
}

function Test-Alive($Proc) {
    if ($null -eq $Proc) { return $false }
    try { return ((-not $Proc.Process.HasExited) -and [SClick]::IsWindow($Proc.Main)) } catch { return $false }
}

# ---------------------------------------------------------------------------
# online music helpers (MusicBox contract: logs\online-music-contract.md)
# ---------------------------------------------------------------------------
function Wait-JsonCustom([string]$Path, [scriptblock]$Check, [int]$TimeoutMs = 3000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    do {
        $j = Read-JsonRetry $Path
        if ($null -ne $j) {
            try { if (& $Check $j) { return $true } } catch { }
        }
        Start-Sleep -Milliseconds 80
    } while ($sw.ElapsedMilliseconds -lt $TimeoutMs)
    return $false
}

function Get-ShotPanelAmberCount([string]$Path, [int]$Y0 = 90, [int]$Y1 = 420) {
    return Get-ShotColorCount $Path 26 $Y0 320 $Y1 0xFF 0xC9 0x6E 40
}

function Wait-ShotPanelAmber([IntPtr]$Handle, [int]$Y0, [int]$Y1, [int]$TimeoutMs = 25000, [int]$Min = 4) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $best = 0
    while ($true) {
        $shot = Save-Shot $Handle '_music-status-probe.png'
        $null = $script:ShotPaths.Remove($shot.Path)
        $n = Get-ShotPanelAmberCount $shot.Path $Y0 $Y1
        Remove-Item -LiteralPath $shot.Path -Force -ErrorAction SilentlyContinue
        if ($n -gt $best) { $best = $n }
        if ($n -ge $Min) { return [pscustomobject]@{ Found = $true; Count = $n } }
        if ($sw.ElapsedMilliseconds -ge $TimeoutMs) { break }
        Start-Sleep -Milliseconds 400
    }
    return [pscustomobject]@{ Found = $false; Count = $best }
}

function Get-ShotRectDiffCount([string]$PathA, [string]$PathB, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$Threshold = 24) {
    $a = [System.Drawing.Bitmap]::FromFile($PathA)
    $b = [System.Drawing.Bitmap]::FromFile($PathB)
    try {
        $n = 0
        for ($x = $X0; $x -le $X1; $x++) {
            for ($y = $Y0; $y -le $Y1; $y++) {
                $ca = $a.GetPixel($x, $y); $cb = $b.GetPixel($x, $y)
                if (([Math]::Abs($ca.R - $cb.R) + [Math]::Abs($ca.G - $cb.G) + [Math]::Abs($ca.B - $cb.B)) -ge $Threshold) { $n++ }
            }
        }
        return $n
    } finally {
        $a.Dispose(); $b.Dispose()
    }
}

function Get-ChildProcessNames([int]$ParentPid) {
    try {
        return @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $ParentPid" -ErrorAction Stop |
            ForEach-Object { [string]$_.Name })
    } catch {
        return @()
    }
}

function Test-WebView2Child([int]$ParentPid) {
    $names = Get-ChildProcessNames $ParentPid
    return [bool](@($names | Where-Object { $_ -match 'msedgewebview2' }).Count -gt 0)
}

function New-UnitWav([string]$Path) {
    # 4 s at 8 kHz mono 8-bit: long enough that Start-at 0:01 is before Duration - 1 s.
    $rate = 8000; $samples = 32000
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    try {
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('RIFF'))
        $bw.Write([int](36 + $samples))
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('WAVE'))
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('fmt '))
        $bw.Write([int]16); $bw.Write([int16]1); $bw.Write([int16]1)
        $bw.Write([int]$rate); $bw.Write([int]$rate)
        $bw.Write([int16]1); $bw.Write([int16]8)
        $bw.Write([System.Text.Encoding]::ASCII.GetBytes('data'))
        $bw.Write([int]$samples)
        $pcm = New-Object byte[] $samples
        for ($i = 0; $i -lt $samples; $i++) { $pcm[$i] = 128 }
        $bw.Write($pcm)
        $bw.Flush()
        [System.IO.File]::WriteAllBytes($Path, $ms.ToArray())
    } finally {
        $bw.Dispose(); $ms.Dispose()
    }
}

# MusicBox layout at 1360x880 (slimepad-play-spotify-design.md §C5/C7 rev2).
# Panel is bottom-anchored: toggle.Y = h - StatusH(34) - 86 - 44 = 716,
# panel bottom = toggle.Y - 8 = 708. Row order top-down:
#   header 22 | chips 26+8 | [online: URL row 30+8] |
#   [Spotify: SPOTIFY ACCOUNT card 130 collapsed / 166 expanded (+8)] | [status 18+6] |
#   track card 64+10 | waveform 46+10 | transport 50 |
#   volume (HasTrack) 34 | start-at (Local song, not fixed) 34 |
#   auto (HasTrack) 36 | actions (Local !fixed, or online with URL) 42 |
#   playlist 18+44+30 | pad 12
# Account card: a=(28, y, 288, cardH); ix=38, iw=268.
#   Action row (38, a.Y+32, 268, 30) centre (172, a.Y+47): Connect / Disconnect.
#   Expanded only: Client ID field (38, a.Y+68, 200, 30) centre (138, a.Y+83);
#   Save (244, a.Y+68, 62, 30) centre (275, a.Y+83).
#   Help yHelp = a.Y+70 collapsed / a.Y+106 expanded, lines 9.2px lh 13.04.
#   Toggle link rect (38, yHelp+38, 268, 14) centre (172, yHelp+45).
function Get-MusicLayout {
    param(
        [switch]$Online,
        [switch]$Spotify,
        [switch]$SpotifyExpanded,
        [switch]$HasTrack,
        [switch]$LocalSong,
        [switch]$FixedSong,
        [switch]$HasStatus
    )
    $toggleY = 880.0 - 34.0 - 86.0 - 44.0
    $hasVolume = [bool]$HasTrack
    $hasStart = (-not $Online) -and $LocalSong -and (-not $FixedSong)
    $hasAuto = [bool]$HasTrack
    $hasActions = (-not $FixedSong) -and ((-not $Online) -or [bool]$HasTrack)
    $cardH = if ($SpotifyExpanded) { 166.0 } else { 130.0 }
    $ph = 14.0 + 22.0 + 34.0
    if ($Online) { $ph += 38.0 }
    if ($Spotify) { $ph += ($cardH + 8.0) }
    if ($HasStatus) { $ph += 24.0 }
    $ph += 74.0 + 56.0 + 50.0
    if ($hasVolume) { $ph += 34.0 }
    if ($hasStart) { $ph += 34.0 }
    if ($hasAuto) { $ph += 36.0 }
    if ($hasActions) { $ph += 42.0 }
    $ph += 18.0 + 44.0 + 30.0 + 12.0
    $panelY = [Math]::Max(8.0, $toggleY - 8.0 - $ph)
    $px = 14.0; $pw = 316.0
    $x = $px + 18.0
    $y = $panelY + 14.0 + 22.0
    $chipsY = $y
    $chipLocalX = $x + 44.5
    $chipScX = $x + 95.0 + 44.5
    $chipSpotifyX = $x + 190.0 + 44.5
    $chipCenterY = $chipsY + 13.0
    $y += 34.0
    $urlY = $y
    $urlCenterX = $x + 103.0
    $urlCenterY = $urlY + 15.0
    $loadCenterX = $x + 214.0 + 33.0
    if ($Online) { $y += 38.0 }
    $cardY = $null
    $clientFieldCx = $null
    $clientFieldCy = $null
    $clientSaveCx = $null
    $clientSaveCy = $null
    $accountActionCx = $null
    $accountActionCy = $null
    if ($Spotify) {
        $cardY = $y
        $clientFieldCx = 138.0
        $clientFieldCy = $cardY + 83.0
        $clientSaveCx = 275.0
        $clientSaveCy = $cardY + 83.0
        $accountActionCx = 172.0
        $accountActionCy = $cardY + 47.0
        $y += ($cardH + 8.0)
    }
    $statusY = $y
    $statusCenterY = $statusY + 9.0
    if ($HasStatus) { $y += 24.0 }
    $trackY = $y
    $helpY = if ($null -ne $cardY) { $cardY + $(if ($SpotifyExpanded) { 106.0 } else { 70.0 }) } else { $null }
    $toggleLinkY = if ($null -ne $helpY) { $helpY + 38.0 } else { $null }
    # Bottom-anchored rows: below actions = playlist title 18 + row 44 + paragraph 30 + pad 12.
    $panelBottom = $panelY + $ph
    $actionsY = $panelBottom - (42.0 + 18.0 + 44.0 + 30.0 + 12.0)
    $clearCenterX = $x + 140.0
    $clearCenterY = $actionsY + 5.0 + 16.0
    $autoRowY = $null
    $startRowY = $null
    $volumeRowY = $null
    if ($hasActions) {
        $cursor = $actionsY
        if ($hasAuto) { $autoRowY = $cursor - 36.0; $cursor = $autoRowY }
        if ($hasStart) { $startRowY = $cursor - 34.0; $cursor = $startRowY }
        if ($hasVolume) { $volumeRowY = $cursor - 34.0; $cursor = $volumeRowY }
    }
    return [pscustomobject]@{
        PanelX              = $px
        PanelY              = $panelY
        PanelW              = $pw
        Ph                  = $ph
        PanelBottom         = $panelBottom
        ChipLocalX          = $chipLocalX
        ChipScX             = $chipScX
        ChipSpotifyX        = $chipSpotifyX
        ChipLocalY          = $chipCenterY
        ChipScY             = $chipCenterY
        ChipSpotifyY        = $chipCenterY
        ChipsRectY          = $chipsY
        UrlCenterX          = $urlCenterX
        UrlCenterY          = $urlCenterY
        UrlRectY            = $urlY
        LoadCenterX         = $loadCenterX
        LoadCenterY         = $urlCenterY
        CardX               = if ($null -ne $cardY) { 28.0 } else { $null }
        CardY               = $cardY
        CardW               = if ($null -ne $cardY) { 288.0 } else { $null }
        CardH               = if ($null -ne $cardY) { $cardH } else { $null }
        CardBottom          = if ($null -ne $cardY) { $cardY + $cardH } else { $null }
        ClientFieldCx       = $clientFieldCx
        ClientFieldCy       = $clientFieldCy
        ClientSaveCx        = $clientSaveCx
        ClientSaveCy        = $clientSaveCy
        AccountActionCx     = $accountActionCx
        AccountActionCy     = $accountActionCy
        HelpY               = $helpY
        HelpLineH           = 13.04
        ToggleLinkY         = $toggleLinkY
        ToggleCenterX       = 172.0
        ToggleCenterY       = if ($null -ne $toggleLinkY) { $toggleLinkY + 7.0 } else { $null }
        PillY               = if ($null -ne $cardY) { $cardY + 8.0 } else { $null }
        PillRightX          = 306.0
        StatusY             = $statusY
        StatusCenterY       = $statusCenterY
        TrackY              = $trackY
        ActionsY            = $actionsY
        ClearCenterX        = $clearCenterX
        ClearCenterY        = $clearCenterY
        AutoCenterX         = 289.0
        AutoCenterY         = if ($null -ne $autoRowY) { $autoRowY + 18.0 } else { $null }
        StartFieldX         = 130.0
        StartFieldY         = if ($null -ne $startRowY) { $startRowY + 14.0 } else { $null }
        VolumePlusX         = 242.0
        VolumePlusY         = if ($null -ne $volumeRowY) { $volumeRowY + 14.0 } else { $null }
        VolumeMinusX        = 96.0
        VolumeMinusY        = if ($null -ne $volumeRowY) { $volumeRowY + 14.0 } else { $null }
    }
}

# Two edits are visible at once on Spotify (URL box + Client ID box); pick by logical point.
function Find-VisibleEditAt([IntPtr]$Shell, [double]$LogicalX, [double]$LogicalY, [double]$Dpi = 1.0, [double]$Tol = 6.0) {
    $sr = New-Object SClick+RECT
    [SClick]::GetWindowRect($Shell, [ref]$sr) | Out-Null
    $cx = $sr.L + $LogicalX * $Dpi
    $cy = $sr.T + $LogicalY * $Dpi
    foreach ($h in [SClick]::ChildEdits($Shell, $true)) {
        $r = New-Object SClick+RECT
        [SClick]::GetWindowRect($h, [ref]$r) | Out-Null
        if ($cx -ge ($r.L - $Tol) -and $cx -le ($r.R + $Tol) -and $cy -ge ($r.T - $Tol) -and $cy -le ($r.B + $Tol)) { return $h }
    }
    return [IntPtr]::Zero
}

# Visible child edits with centre points relative to the shell client, sorted top-down.
function Get-VisibleEditCenters([IntPtr]$Shell) {
    $sr = New-Object SClick+RECT
    [SClick]::GetWindowRect($Shell, [ref]$sr) | Out-Null
    $list = @()
    foreach ($h in [SClick]::ChildEdits($Shell, $true)) {
        $r = New-Object SClick+RECT
        [SClick]::GetWindowRect($h, [ref]$r) | Out-Null
        $list += [pscustomobject]@{
            Handle = $h
            X      = [int][Math]::Round((($r.L + $r.R) / 2.0) - $sr.L)
            Y      = [int][Math]::Round((($r.T + $r.B) / 2.0) - $sr.T)
            Top    = $r.T - $sr.T
            Text   = [SClick]::EditText($h)
        }
    }
    return @($list | Sort-Object Top)
}

# Returns a copy of the seeded launcher.json with selected properties overridden.
function Set-LauncherJson([string]$StoreRoot, [hashtable]$Values) {
    $path = Join-Path $StoreRoot 'config\launcher.json'
    $j = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    foreach ($k in $Values.Keys) {
        if ($null -eq $j.PSObject.Properties[$k]) { $j | Add-Member -NotePropertyName $k -NotePropertyValue $Values[$k] }
        else { $j.$k = $Values[$k] }
    }
    [System.IO.File]::WriteAllText($path, ($j | ConvertTo-Json -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
}

# ---------------------------------------------------------------------------
# sidebar geometry (ShellView.DrawSidebar)
# ---------------------------------------------------------------------------
# Page/group list is read from the launcher source so the nav scenario tracks
# the Pages list (new Models page, groups added or reordered) without edits.
$script:FallbackNavGroups = @(
    [pscustomobject]@{ Id = 'play';        Pages = @('home') },
    [pscustomobject]@{ Id = 'graphics';    Pages = @('graphics', 'display', 'nvidia') },
    [pscustomobject]@{ Id = 'performance'; Pages = @('performance', 'boost', 'bench') },
    [pscustomobject]@{ Id = 'mods';        Pages = @('mods') },
    [pscustomobject]@{ Id = 'library';     Pages = @('saves', 'achievements', 'storage', 'versions') },
    [pscustomobject]@{ Id = 'diagnostics'; Pages = @('diagnostics', 'pc', 'news', 'community') },
    [pscustomobject]@{ Id = 'settings';    Pages = @('settings', 'controls', 'overlay', 'options', 'presets') }
)

function Get-NavGroupsFromSource([string]$SourceFile) {
    if (-not (Test-Path -LiteralPath $SourceFile)) { return $null }
    $text = [System.IO.File]::ReadAllText($SourceFile)

    $consts = @{}
    foreach ($m in [regex]::Matches($text, 'public\s+const\s+string\s+(\w+)\s*=\s*"([^"]+)"\s*;')) {
        $consts[$m.Groups[1].Value] = $m.Groups[2].Value
    }
    $gm = [regex]::Match($text, 'IReadOnlyList<Group>\s+Groups\s*=\s*\[(.*?)\];', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    if (-not $gm.Success) { return $null }
    $groups = @()
    foreach ($m in [regex]::Matches($gm.Groups[1].Value, 'new\("([^"]+)",\s*"[^"]*",\s*"[^"]*",\s*\[([^\]]*)\]\)')) {
        $pages = @()
        foreach ($tok in ($m.Groups[2].Value -split ',')) {
            $t = $tok.Trim()
            if (-not $t) { continue }
            if ($t.StartsWith('"')) { $pages += $t.Trim('"') }
            elseif ($consts.ContainsKey($t)) { $pages += $consts[$t] }
            else { return $null }
        }
        if ($pages.Count -eq 0) { return $null }
        $groups += [pscustomobject]@{ Id = $m.Groups[1].Value; Pages = $pages }
    }
    if ($groups.Count -eq 0) { return $null }
    return $groups
}

$script:NavSourceFile = Join-Path (Split-Path $PSScriptRoot -Parent) 'launcher-src\SuspicionLauncher\LauncherSettings.cs'
$script:NavGroups = Get-NavGroupsFromSource $script:NavSourceFile
$script:NavGroupsFromSource = ($null -ne $script:NavGroups)
if (-not $script:NavGroupsFromSource) { $script:NavGroups = $script:FallbackNavGroups }

function Get-ActiveGroup([string]$PageId) {
    foreach ($g in $script:NavGroups) {
        if ($g.Pages -contains $PageId) { return $g.Id }
    }
    return 'play'
}

function Get-SidebarHits([string]$ActiveGroup) {
    $hits = @{}
    [double]$y = 90.0   # ShellView.DrawSidebar current: var y = 90f
    foreach ($g in $script:NavGroups) {
        $hits["nav:$($g.Id)"] = @(114.0, ($y + 21.0))   # r = (12, y, 204, 42)
        $y += 46.0
        if ($g.Id -eq $ActiveGroup -and $g.Pages.Count -gt 1) {
            foreach ($p in $g.Pages) {
                $hits["sub:$($p)"] = @(122.0, ($y + 15.0))  # sr = (28, y, 188, 30)
                $y += 32.0
            }
            $y += 6.0
        }
    }
    return $hits
}

# ---------------------------------------------------------------------------
# launcher feature helpers (L1-L5 CLI runs, fixtures, pixel probes)
# ---------------------------------------------------------------------------
# Runs SuspicionLauncher.exe as a CLI child with redirected UTF-8 stdout/stderr.
# The exe is GUI-subsystem, so PowerShell's & operator returns no captured output.
function Invoke-LauncherCli([string]$ExePath, [string[]]$Arguments, [hashtable]$ExtraEnv = @{}, [int]$TimeoutMs = 20000) {
    $args2 = @($Arguments)
    # --plan resolves SuspicionVI.exe beside the launcher. A published exe under
    # build\publish has no engine beside it; point --plan at the port-root copy.
    if (($args2 -contains '--plan') -and -not ($args2 -contains '--engine')) {
        $sibling = Join-Path (Split-Path -Path $ExePath -Parent) 'SuspicionVI.exe'
        if (-not (Test-Path -LiteralPath $sibling)) {
            foreach ($cand in @((Join-Path $suspicionRoot 'SuspicionVI.exe'), (Join-Path $suspicionRoot 'dist\suspicion\SuspicionVI.exe'))) {
                if (Test-Path -LiteralPath $cand) { $args2 += @('--engine', $cand); break }
            }
        }
    }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    foreach ($a in @($args2)) { $psi.ArgumentList.Add([string]$a) }
    $psi.WorkingDirectory = Split-Path -Path $ExePath -Parent
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    foreach ($k in $ExtraEnv.Keys) { $psi.EnvironmentVariables[$k] = [string]$ExtraEnv[$k] }
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    $exited = $p.WaitForExit($TimeoutMs)
    if (-not $exited) { try { $p.Kill() } catch { } }
    $exit = if ($exited) { $p.ExitCode } else { -1 }
    $stdout = ''
    $stderr = ''
    try { $stdout = $outTask.GetAwaiter().GetResult() } catch { }
    try { $stderr = $errTask.GetAwaiter().GetResult() } catch { }
    try { $p.Dispose() } catch { }
    return [pscustomobject]@{ ExitCode = $exit; StdOut = $stdout; StdErr = $stderr }
}

function Invoke-LauncherCliJson([string]$ExePath, [string[]]$Arguments, [hashtable]$ExtraEnv = @{}) {
    $r = Invoke-LauncherCli -ExePath $ExePath -Arguments (@($Arguments) + @('--json')) -ExtraEnv $ExtraEnv
    $j = $null
    if ($r.StdOut -and $r.StdOut.Trim()) {
        try { $j = $r.StdOut | ConvertFrom-Json -DateKind String } catch { }
    }
    return [pscustomobject]@{ ExitCode = $r.ExitCode; StdOut = $r.StdOut; StdErr = $r.StdErr; Json = $j }
}

function Split-OutputLines([string]$Text) {
    if ($null -eq $Text) { return @() }
    return @($Text.TrimEnd("`r", "`n") -split "`r?`n")
}

# Writes UTF-8 without BOM, creating parent directories. Matches launcher file encoding.
function Write-Utf8Text([string]$Path, [string]$Text) {
    $dir = Split-Path -Path $Path -Parent
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

# Saves screenshots until the probe reports Ok (max TimeoutMs). Retried shots reuse one path.
function Wait-ShotProbe([IntPtr]$Handle, [string]$FileName, [scriptblock]$Probe, [int]$TimeoutMs = 5000, [int]$IntervalMs = 220) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $shot = $null
    $val = $null
    while ($true) {
        if ($shot) { $null = $script:ShotPaths.Remove($shot.Path) }
        $shot = Save-Shot $Handle $FileName
        $val = & $Probe $shot
        if ($val.Ok -or $sw.ElapsedMilliseconds -ge $TimeoutMs) {
            return [pscustomobject]@{ Shot = $shot; Ok = [bool]$val.Ok; Value = $val }
        }
        Start-Sleep -Milliseconds $IntervalMs
    }
}

# ---------------------------------------------------------------------------
# scenario: mods-remove
# ---------------------------------------------------------------------------
function Invoke-ModsRemove([string]$StartPage) {
    Write-Host '--- scenario: mods-remove ---'
    Reset-Store -Root $Store -LastPage 'home' -SeedMods
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage $StartPage
        if ($null -eq $proc) { Fail 'mods-remove: launcher window starts' 'no main window within 20s'; return }
        Pass 'mods-remove: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'mods-remove: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'mods-remove: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $jsonPath = Join-Path $Store 'config\launcher.json'
        $modsJsonPath = Join-Path $Store 'data\mods.json'
        $modPath = Join-Path $Store ('mods\' + $script:ModRelPath)
        $backupRoot = Join-Path $Store 'backups'

        Assert-True (Test-Path -LiteralPath $modPath) 'mods-remove: seeded tracked mod file present'
        Assert-True ((Get-FileHash -LiteralPath $modPath -Algorithm SHA256).Hash -eq $script:SeededModHash) 'mods-remove: seeded mod hash recorded'

        # Geometry from ModsUi.DrawModsPage + DrawModsList + DrawModRow for
        # c=(254,82,1080,748) in the current build:
        #   hero=(c.X,c.Y,c.Width,108); bodyY=hero.Bottom+18; addH=134 (no pending/results)
        #   listY=addCard.Bottom+18; listCard=(c.X,listY,leftW,max(150,c.Bottom-listY))
        #   li=Inflate(listCard,-20,-16); ly=li.Y+32; rh=54; row rect height 48
        #   Remove rect=(row.Right-80, row.Y+10, 80, 28)
        $contentX = 228.0 + 26.0
        $contentY = 64.0 + 18.0
        $contentW = 1360.0 - 228.0 - 52.0
        $contentH = 880.0 - 64.0 - 34.0 - 34.0
        $gap = 18.0
        $leftW = ($contentW - $gap) * 0.57
        $heroH = 108.0
        $bodyY = $contentY + $heroH + $gap
        $addH = 134.0
        $listY = $bodyY + $addH + $gap
        $listCardH = [Math]::Max(150.0, ($contentY + $contentH) - $listY)
        $liX = $contentX + 20.0
        $liY = $listY + 16.0
        $liW = $leftW - 40.0
        $rowX = $liX
        $rowY = $liY + 32.0
        $rowRight = $rowX + $liW
        $removeCenterX = $rowRight - 40.0   # Rect: Right-80, width 80
        $removeCenterY = $rowY + 24.0       # Rect: Y+10, height 28 -> center Y+24

        $shot0 = Save-Shot $proc.Main 'mods-00-before-remove.png'
        Assert-True ($shot0.Colors -gt 8) 'mods-remove: Mods page painted (non-blank screenshot)' "colors=$($shot0.Colors)"

        # 1) Old hit-offset position (content origin 254,82 added to drawn rect) must be inert.
        Click-At $proc.Shell ($removeCenterX + 254.0) ($removeCenterY + 82.0)
        Start-Sleep -Milliseconds 650
        $dlgShift = [SClick]::FindDialog([uint32]$proc.Pid)
        $stateShift = (Read-JsonRetry $modsJsonPath)
        $shiftOk = ($dlgShift -eq [IntPtr]::Zero) -and (Test-Path -LiteralPath $modPath) -and ($null -ne $stateShift) -and (@($stateShift).Count -eq 1)
        Assert-True $shiftOk 'mods-remove: old shifted hit position (drawn + 254,82) is inert' ("dialog=" + $dlgShift + " modExists=" + (Test-Path -LiteralPath $modPath) + " records=" + @($stateShift).Count)
        $shot1 = Save-Shot $proc.Main 'mods-01-after-shifted-click.png'
        Assert-True ($shot1.Colors -gt 8) 'mods-remove: page intact after shifted click' "colors=$($shot1.Colors)"

        # 2) Drawn (unshifted) Remove position must open the #32770 confirmation.
        Click-At $proc.Shell $removeCenterX $removeCenterY
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $dlg = [IntPtr]::Zero
        while ($sw.ElapsedMilliseconds -lt 3000) {
            $dlg = [SClick]::FindDialog([uint32]$proc.Pid)
            if ($dlg -ne [IntPtr]::Zero) { break }
            Start-Sleep -Milliseconds 80
        }
        $dialogOpened = ($dlg -ne [IntPtr]::Zero)
        Assert-True $dialogOpened 'mods-remove: drawn Remove button opens #32770 confirm dialog' ("drawn=" + [Math]::Round($removeCenterX, 1) + "," + [Math]::Round($removeCenterY, 1) + " dialog=" + $dlg)
        if ($dialogOpened) {
            $dlgTitle = [SClick]::WindowText($dlg)
            Assert-True ($dlgTitle.Length -gt 0) 'mods-remove: confirm dialog has a title' "title='$dlgTitle'"
            $dlgText = [SClick]::DialogText($dlg)
            Assert-True (($dlgText -match 'UI Dummy Mod') -and ($dlgText -match 'Remove')) 'mods-remove: confirm dialog names the dummy mod' "text='$dlgText'"
            $stateDuringDialog = Read-JsonRetry $modsJsonPath
            Assert-True ((Test-Path -LiteralPath $modPath) -and ($null -ne $stateDuringDialog) -and (@($stateDuringDialog).Count -eq 1)) 'mods-remove: nothing changed before confirmation'
            $shotDlg = Save-Shot $dlg 'mods-02-confirm-dialog.png'
            Assert-True ($shotDlg.Colors -gt 1) 'mods-remove: confirm dialog screenshot captured' "colors=$($shotDlg.Colors)"

            # Accept with Enter (default Yes); fall back to clicking the Yes button.
            [SClick]::Enter($dlg)
            $sw.Restart()
            while ($sw.ElapsedMilliseconds -lt 1800) {
                if ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) { break }
                Start-Sleep -Milliseconds 80
            }
            if ([SClick]::FindDialog([uint32]$proc.Pid) -ne [IntPtr]::Zero) {
                [SClick]::ClickButton($dlg, 'Yes') | Out-Null
                $sw.Restart()
                while ($sw.ElapsedMilliseconds -lt 1800) {
                    if ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) { break }
                    Start-Sleep -Milliseconds 80
                }
            }
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'mods-remove: confirm dialog accepted (Enter/Yes) and closed'
        }

        # 3) Verify mod removal: data\mods.json == [], file moved under backups\mods-*.
        $sw.Restart()
        $modsStamp = Get-FileStamp $modsJsonPath
        while ($sw.ElapsedMilliseconds -lt 3000) {
            Start-Sleep -Milliseconds 90
            $nowStamp = Get-FileStamp $modsJsonPath
            if ($nowStamp -eq $modsStamp) { continue }
            $modsStamp = $nowStamp
            $rawProbe = Read-TextRetry $modsJsonPath
            if ($null -ne $rawProbe -and $rawProbe.Trim() -match '^\[\s*\]$') { break }
        }
        $rawMods = Read-TextRetry $modsJsonPath
        $modsJsonEmpty = ($null -ne $rawMods) -and ($rawMods.Trim() -match '^\[\s*\]$')
        Assert-True $modsJsonEmpty 'mods-remove: data\mods.json is now []' ("raw='" + $rawMods + "'")

        $backupDirs = @(Get-ChildItem -LiteralPath $backupRoot -Directory -Filter 'mods-*' -ErrorAction SilentlyContinue)
        Assert-True ($backupDirs.Count -eq 1) 'mods-remove: exactly one backups\mods-* folder created' ("count=" + $backupDirs.Count)
        $movedFile = $null
        if ($backupDirs.Count -ge 1) {
            $movedFile = Join-Path $backupDirs[0].FullName $script:ModRelPath
        }
        $movedExists = ($null -ne $movedFile) -and (Test-Path -LiteralPath $movedFile)
        Assert-True $movedExists 'mods-remove: dummy mod moved into backups\mods-*\ui-dummy-mod\dummy_mod.dll' ("path=" + $movedFile)
        if ($movedExists) {
            $movedHash = (Get-FileHash -LiteralPath $movedFile -Algorithm SHA256).Hash
            Assert-True ($movedHash -eq $script:SeededModHash) 'mods-remove: backed-up mod bytes unchanged' "hash=$movedHash"
        }
        Assert-True (-not (Test-Path -LiteralPath $modPath)) 'mods-remove: dummy mod file removed from mods folder'
        Assert-True (Test-Alive $proc) 'mods-remove: launcher alive after removal'

        Start-Sleep -Milliseconds 500
        $shot2 = Save-Shot $proc.Main 'mods-03-after-remove.png'
        Assert-True ($shot2.Colors -gt 8) 'mods-remove: Mods page repainted after removal' "colors=$($shot2.Colors)"
        Assert-True ($shot2.Hash -ne $shot0.Hash) 'mods-remove: screenshot changed after removal' "before=$($shot0.Hash.Substring(0,12)) after=$($shot2.Hash.Substring(0,12))"

        # 4) Clicking the same drawn position after removal. RemoveMod moves the
        #    mod's files but leaves the empty mods\ui-dummy-mod folder behind,
        #    which the page lists as an untracked folder row; it reflows into the
        #    same drawn position with its own Remove button. If a confirm opens it
        #    must be for that folder; cancel it. Either way: no state change, no crash.
        Start-Sleep -Milliseconds 700
        Click-At $proc.Shell $removeCenterX $removeCenterY
        Start-Sleep -Milliseconds 500
        $dlgAfter = [SClick]::FindDialog([uint32]$proc.Pid)
        $rawAfter = Read-TextRetry $modsJsonPath
        $backupsAfter = @(Get-ChildItem -LiteralPath $backupRoot -Directory -Filter 'mods-*' -ErrorAction SilentlyContinue)
        $folderPath = Join-Path $Store 'mods\ui-dummy-mod'
        $inert = $false
        if ($dlgAfter -ne [IntPtr]::Zero) {
            $afterText = [SClick]::DialogText($dlgAfter)
            Assert-True ($afterText -match 'ui-dummy-mod') 'mods-remove: post-removal drawn click only offers empty folder removal' "text='$afterText'"
            Assert-True (($null -ne $rawAfter) -and ($rawAfter.Trim() -match '^\[\s*\]$') -and ($backupsAfter.Count -eq 1) -and (Test-Path -LiteralPath $folderPath)) 'mods-remove: nothing changed while folder confirm is open'
            $shotFolderDlg = Save-Shot $dlgAfter 'mods-04b-empty-folder-confirm.png'
            Assert-True ($shotFolderDlg.Colors -gt 1) 'mods-remove: empty-folder confirm screenshot captured' "colors=$($shotFolderDlg.Colors)"
            if (-not [SClick]::ClickButton($dlgAfter, 'No')) { [SClick]::Key($dlgAfter, 0x1B) }
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            while ($sw.ElapsedMilliseconds -lt 1800) {
                if ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) { break }
                Start-Sleep -Milliseconds 80
            }
            if ([SClick]::FindDialog([uint32]$proc.Pid) -ne [IntPtr]::Zero) {
                [SClick]::Key($dlgAfter, 0x1B)
                Start-Sleep -Milliseconds 500
            }
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'mods-remove: empty-folder confirm cancelled and closed'
            $inert = $true
        } else {
            Assert-True $true 'mods-remove: post-removal click at drawn position is inert (no dialog)' ''
            $inert = $true
        }
        $rawFinal = Read-TextRetry $modsJsonPath
        $backupsFinal = @(Get-ChildItem -LiteralPath $backupRoot -Directory -Filter 'mods-*' -ErrorAction SilentlyContinue)
        $noSideEffects = ($null -ne $rawFinal) -and ($rawFinal.Trim() -match '^\[\s*\]$') -and ($backupsFinal.Count -eq 1) -and (-not (Test-Path -LiteralPath $modPath)) -and (Test-Alive $proc)
        Assert-True ($inert -and $noSideEffects) 'mods-remove: stray click at drawn position after removal leaves state unchanged and launcher alive' ("dialog=$dlgAfter backups=" + $backupsFinal.Count)
        $shot3 = Save-Shot $proc.Main 'mods-04-after-stray-click.png'
        Assert-True ($shot3.Colors -gt 8) 'mods-remove: page still painted after stray click' "colors=$($shot3.Colors)"
    } catch {
        Fail 'mods-remove: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: nav
# ---------------------------------------------------------------------------
function Invoke-Nav {
    Write-Host '--- scenario: nav ---'
    Reset-Store -Root $Store -LastPage 'home'
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'nav: launcher window starts' 'no main window within 20s'; return }
        Pass 'nav: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'nav: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'nav: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $jsonPath = Join-Path $Store 'config\launcher.json'
        $active = 'home'
        $pageIndex = 0
        $previousHash = $null
        $seenHashes = @{}

        foreach ($g in $script:NavGroups) {
            # Click the group header at its drawn position.
            $hits = Get-SidebarHits $active
            $pt = $hits["nav:$($g.Id)"]
            Click-At $proc.Shell $pt[0] $pt[1]
            $active = $g.Id
            $first = $g.Pages[0]
            $ok = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected $first -TimeoutMs 2500
            Assert-True $ok ("nav: group header '$($g.Id)' at $([Math]::Round($pt[0])),$([Math]::Round($pt[1])) -> LastPage '$first'") ("actual='" + (Get-LastPage $jsonPath) + "'")
            Start-Sleep -Milliseconds 550
            $pageIndex++
            $name = ('nav-{0:00}-{1}.png' -f $pageIndex, $first)
            $shot = Save-Shot $proc.Main $name
            $pageOk = ($shot.Colors -gt 8) -and (Test-Alive $proc) -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero)
            Assert-True $pageOk "nav: page '$first' painted, screenshot $name" ("colors=$($shot.Colors) alive=" + (Test-Alive $proc))
            if ($null -ne $previousHash) {
                Assert-True ($shot.Hash -ne $previousHash) "nav: screenshot changed entering '$first'" 'hash identical to previous page'
            }
            if ($seenHashes.ContainsKey($shot.Hash)) {
                Fail "nav: page '$first' screenshot unique" ("duplicate of page '" + $seenHashes[$shot.Hash] + "'")
            } else {
                Pass "nav: page '$first' screenshot unique"
                $seenHashes[$shot.Hash] = $first
            }
            $previousHash = $shot.Hash

            # Click each sub-page at its drawn position.
            for ($i = 1; $i -lt $g.Pages.Count; $i++) {
                $sub = $g.Pages[$i]
                $hits = Get-SidebarHits $active
                $pt = $hits["sub:$sub"]
                Click-At $proc.Shell $pt[0] $pt[1]
                $ok = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected $sub -TimeoutMs 2500
                Assert-True $ok ("nav: sub-page '$sub' at $([Math]::Round($pt[0])),$([Math]::Round($pt[1])) -> LastPage '$sub'") ("actual='" + (Get-LastPage $jsonPath) + "'")
                Start-Sleep -Milliseconds 550
                $pageIndex++
                $name = ('nav-{0:00}-{1}.png' -f $pageIndex, $sub)
                $shot = Save-Shot $proc.Main $name
                $pageOk = ($shot.Colors -gt 8) -and (Test-Alive $proc) -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero)
                Assert-True $pageOk "nav: page '$sub' painted, screenshot $name" ("colors=$($shot.Colors) alive=" + (Test-Alive $proc))
                Assert-True ($shot.Hash -ne $previousHash) "nav: screenshot changed entering '$sub'" 'hash identical to previous page'
                if ($seenHashes.ContainsKey($shot.Hash)) {
                    Fail "nav: page '$sub' screenshot unique" ("duplicate of page '" + $seenHashes[$shot.Hash] + "'")
                } else {
                    Pass "nav: page '$sub' screenshot unique"
                    $seenHashes[$shot.Hash] = $sub
                }
                $previousHash = $shot.Hash
            }
        }
        $expectedPages = @($script:NavGroups | ForEach-Object { $_.Pages } | ForEach-Object { $_ }).Count
        Assert-True ($pageIndex -eq $expectedPages) "nav: all $expectedPages sidebar pages visited" "visited=$pageIndex expected=$expectedPages"
        if (($script:NavGroups | Where-Object { $_.Pages -contains 'models' }).Count -gt 0) {
            Assert-True ($seenHashes.ContainsValue('models')) 'nav: Models page screenshot captured from Pages list' 'models page not captured'
        }
        Assert-True (Test-Alive $proc) 'nav: launcher alive after visiting every page'
    } catch {
        Fail 'nav: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: controls
# ---------------------------------------------------------------------------
function Invoke-Controls {
    Write-Host '--- scenario: controls ---'
    Reset-Store -Root $Store -LastPage 'home'
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'controls: launcher window starts' 'no main window within 20s'; return }
        Pass 'controls: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'controls: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'controls: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $jsonPath = Join-Path $Store 'config\launcher.json'
        $customToml = Join-Path $Store 'config\custom.toml'
        $contentX = 254.0
        $contentY = 82.0

        $shotHome = Save-Shot $proc.Main 'controls-00-home.png'
        Assert-True ($shotHome.Colors -gt 8) 'controls: Home page painted' "colors=$($shotHome.Colors)"

        # 1) Home "Benchmark" button -> Performance page.
        #    playRect = (c.X+200, c.Y+214, 248, 54); bench rect = (playRect.Right+12, c.Y+222, 150, 38)
        $benchX = $contentX + 200.0 + 248.0 + 12.0 + 75.0
        $benchY = $contentY + 222.0 + 19.0
        Click-At $proc.Shell $benchX $benchY
        $ok = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'performance' -TimeoutMs 2500
        Assert-True $ok 'controls: Home Benchmark button navigates to Performance' ("LastPage='" + (Get-LastPage $jsonPath) + "'")
        Start-Sleep -Milliseconds 550
        $shotPerf = Save-Shot $proc.Main 'controls-01-after-benchmark.png'
        Assert-True ($shotPerf.Hash -ne $shotHome.Hash) 'controls: screenshot changed after Benchmark navigation'
        Assert-True (Test-Alive $proc) 'controls: launcher alive after Benchmark click'

        # 2) Sidebar -> Settings page (active group is now performance).
        $hits = Get-SidebarHits 'performance'
        $pt = $hits['nav:settings']
        Click-At $proc.Shell $pt[0] $pt[1]
        $ok = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'settings' -TimeoutMs 2500
        Assert-True $ok 'controls: sidebar Settings group opens Settings' ("LastPage='" + (Get-LastPage $jsonPath) + "'")
        Start-Sleep -Milliseconds 550
        $shotSet = Save-Shot $proc.Main 'controls-02-settings.png'
        Assert-True ($shotSet.Colors -gt 8) 'controls: Settings page painted' "colors=$($shotSet.Colors)"

        # 3) Settings -> Seed shader cache toggle round-trip (launcher.json SeedCache).
        #    bechCard=(254,396,531,434), bi=(276,414,487,398); toggle x = bi.Right-52 = 711, w 42; row1 y=442 h46 -> center (732,465)
        $toggleX = 276.0 + 487.0 - 52.0 + 21.0
        $seedToggleY = 414.0 + 28.0 + 23.0
        $before = Read-JsonRetry $jsonPath
        $beforeSeed = [bool]$before.SeedCache
        Assert-True ($beforeSeed -eq $true) 'controls: seeded SeedCache is true' "value=$beforeSeed"
        Assert-True ([bool]$before.DiscordPresence -eq $true) 'controls: seeded DiscordPresence is true'

        Click-At $proc.Shell $toggleX $seedToggleY
        $flipped = Wait-JsonField -Path $jsonPath -Field 'SeedCache' -Expected (-not $beforeSeed) -TimeoutMs 2500
        $after1 = Read-JsonRetry $jsonPath
        Assert-True $flipped 'controls: Seed shader cache toggle persists false to launcher.json' ("SeedCache=$($after1.SeedCache)")
        Assert-True ([bool]$after1.DiscordPresence -eq $true) 'controls: other settings untouched by SeedCache toggle'
        Start-Sleep -Milliseconds 350
        $shotSeed = Save-Shot $proc.Main 'controls-03-seed-toggled.png'
        Assert-True ($shotSeed.Hash -ne $shotSet.Hash) 'controls: screenshot changed after toggle'

        Click-At $proc.Shell $toggleX $seedToggleY
        $flippedBack = Wait-JsonField -Path $jsonPath -Field 'SeedCache' -Expected $beforeSeed -TimeoutMs 2500
        $after2 = Read-JsonRetry $jsonPath
        Assert-True $flippedBack 'controls: Seed shader cache toggle round-trips back to true' ("SeedCache=$($after2.SeedCache)")

        # 4) Sidebar -> Graphics page, toggle Ray Reconstruction (persists custom.toml + UseCustomConfig).
        $hits = Get-SidebarHits 'settings'
        $pt = $hits['nav:graphics']
        Click-At $proc.Shell $pt[0] $pt[1]
        $ok = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'graphics' -TimeoutMs 2500
        Assert-True $ok 'controls: sidebar Graphics group opens Graphics' ("LastPage='" + (Get-LastPage $jsonPath) + "'")
        Start-Sleep -Milliseconds 550
        $shotGfx = Save-Shot $proc.Main 'controls-04-graphics.png'
        Assert-True ($shotGfx.Colors -gt 8) 'controls: Graphics page painted' "colors=$($shotGfx.Colors)"

        $gfxBefore = Read-JsonRetry $jsonPath
        Assert-True ([bool]$gfxBefore.UseCustomConfig -eq $false) 'controls: UseCustomConfig starts false'

        # Graphics upCard=(254,82,562.86,344), ui=(276,100,518.86,308); row 4 (Ray Reconstruction) y = 100+30+3*44 = 262; toggle center x = ui.Right-52+21 = 763.86, y = 262+22 = 284
        $uiRight = 276.0 + 518.86
        $rrX = $uiRight - 52.0 + 21.0
        $rrY = 100.0 + 30.0 + 3.0 * 44.0 + 22.0
        Click-At $proc.Shell $rrX $rrY
        $waitGfx = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $true -TimeoutMs 2500
        Start-Sleep -Milliseconds 150
        $gfxAfter = Read-JsonRetry $jsonPath
        $customExists = Test-Path -LiteralPath $customToml
        $customText = if ($customExists) { Read-TextRetry $customToml } else { '' }
        Assert-True (($null -ne $gfxAfter) -and ([bool]$gfxAfter.UseCustomConfig -eq $true)) 'controls: Ray Reconstruction toggle sets UseCustomConfig true' ("UseCustomConfig=$($gfxAfter.UseCustomConfig)")
        Assert-True $customExists 'controls: Ray Reconstruction toggle writes config\custom.toml'
        Assert-True (($customText -match '(?m)^\s*ray_reconstruction\s*=\s*false\s*$')) 'controls: custom.toml has ray_reconstruction = false' 'pattern not found'
        Start-Sleep -Milliseconds 350
        $shotEdit = Save-Shot $proc.Main 'controls-05-graphics-edited.png'
        Assert-True ($shotEdit.Hash -ne $shotGfx.Hash) 'controls: screenshot changed after Graphics toggle'

        # Toggle again -> back to preset: UseCustomConfig false, custom.toml removed.
        Click-At $proc.Shell $rrX $rrY
        $waitRevert = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $false -TimeoutMs 2500
        Start-Sleep -Milliseconds 200
        $gfxRevert = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $gfxRevert) -and ([bool]$gfxRevert.UseCustomConfig -eq $false)) 'controls: second Ray Reconstruction click restores UseCustomConfig false' ("UseCustomConfig=$($gfxRevert.UseCustomConfig)")
        Assert-True (-not (Test-Path -LiteralPath $customToml)) 'controls: second Ray Reconstruction click removes custom.toml'
        Assert-True (Test-Alive $proc) 'controls: launcher alive after control round-trips'
    } catch {
        Fail 'controls: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: models
# ---------------------------------------------------------------------------
function Invoke-Models {
    Write-Host '--- scenario: models ---'
    Reset-Store -Root $Store -LastPage 'models'
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'models' -ExtraEnv @{ SUSPICION_SEASON = 'winter' }
        if ($null -eq $proc) { Fail 'models: launcher window starts' 'no main window within 20s'; return }
        Pass 'models: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'models: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'models: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $jsonPath = Join-Path $Store 'config\launcher.json'
        $customToml = Join-Path $Store 'config\custom.toml'
        $presetToml = Join-Path $Store 'config\suspect.toml'
        $presetHashBefore = (Get-FileHash -LiteralPath $presetToml -Algorithm SHA256).Hash

        Start-Sleep -Milliseconds 500
        $shot0 = Save-Shot $proc.Main 'models-00-default.png'
        Assert-True ($shot0.Colors -gt 8) 'models: Models page painted' "colors=$($shot0.Colors)"
        Assert-True (-not (Test-Path -LiteralPath $customToml)) 'models: starts on preset with no custom.toml'

        # Geometry from PagesModels.DrawModels at 1360x880 (content 254,82,1080,748):
        # hero 94 -> bodyY 188; gap 12; leftW 608.76; vehicles card (254,188,608.76,234);
        # inner (272,206,572.76,198); header 30; row0 y=236; track = (row.X+5,row.Y+42,row.Width-10,6).
        $sliderY0 = 206.0 + 30.0 + 42.0 + 3.0
        [SClick]::Drag($proc.Shell, 280, [int]$sliderY0, 836, [int]$sliderY0, 8)
        $okDrag = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $true -TimeoutMs 3000
        $textDrag = if (Test-Path -LiteralPath $customToml) { Read-TextRetry $customToml } else { '' }
        Assert-True ($okDrag -and ($textDrag -match '(?m)^vehicle_lod_bias = "1"$')) 'models: dragging Car mesh detail slider to max writes vehicle_lod_bias = "1" and enables custom profile' ("UseCustomConfig=" + (Read-JsonRetry $jsonPath).UseCustomConfig + " textMatch=" + [bool]($textDrag -match 'vehicle_lod_bias'))
        Assert-True ($textDrag -match '(?m)^frame_rate = 30$') 'models: slider edit keeps [display] frame_rate = 30' 'frame_rate not 30'
        Start-Sleep -Milliseconds 300
        $shot1 = Save-Shot $proc.Main 'models-01-slider-max.png'
        Assert-True ($shot1.Hash -ne $shot0.Hash) 'models: slider drag repaints Models page'

        # world card y=434, inner y=452, row0 (Tree & foliage) y=482 -> track center y=527
        $treeY = 452.0 + 30.0 + 42.0 + 3.0
        [SClick]::Drag($proc.Shell, 280, [int]$treeY, 836, [int]$treeY, 8)
        $okTree = Wait-TextRegex -Path $customToml -Pattern '(?m)^tree_quality = "ultra"$' -TimeoutMs 3000
        Assert-True $okTree 'models: dragging Tree & foliage slider to max writes tree_quality = "ultra"' 'tree_quality not ultra'

        # surfaceCard 234 -> gauge y=434 h142 -> blendCard y=588; inner y=606; buttons y=636/680/724 h36
        $blendX = 874.76 + 459.24 / 2.0
        $safeY = 606.0 + 30.0 + 18.0
        $showcaseY = $safeY + 44.0
        $maxY = $showcaseY + 44.0
        [SClick]::Click($proc.Shell, [int]$blendX, [int]$showcaseY)
        $okShow = Wait-TextRegex -Path $customToml -Pattern '(?m)^vehicle_lod_bias = "0\.5"$' -TimeoutMs 3000
        $textShow = if (Test-Path -LiteralPath $customToml) { Read-TextRetry $customToml } else { '' }
        $showAll = $okShow -and ($textShow -match '(?m)^vehicle_hd_count = "6"$') -and ($textShow -match '(?m)^small_cull_threshold = "0\.5"$') -and ($textShow -match '(?m)^tree_quality = "high"$') -and ($textShow -match '(?m)^imposter_quality = "high"$') -and ($textShow -match '(?m)^lod_scale = "1"$') -and ($textShow -match '(?m)^grass_lod = "1"$') -and ($textShow -match '(?m)^tessellation = "high"$') -and ($textShow -match '(?m)^fur_display_quality = "high"$') -and ($textShow -match '(?m)^water_tessellation_quality = "high"$')
        Assert-True $showAll 'models: Showcase blend writes all 10 model keys' 'one or more showcase keys missing'
        Start-Sleep -Milliseconds 300
        $shotShow = Save-Shot $proc.Main 'models-02-showcase.png'
        Assert-True ($shotShow.Hash -ne $shot1.Hash) 'models: Showcase blend repaints Models page'

        [SClick]::Click($proc.Shell, [int]$blendX, [int]$maxY)
        $okMax = Wait-TextRegex -Path $customToml -Pattern '(?m)^vehicle_hd_count = "8"$' -TimeoutMs 3000
        $textMax = if (Test-Path -LiteralPath $customToml) { Read-TextRetry $customToml } else { '' }
        $maxAll = $okMax -and ($textMax -match '(?m)^vehicle_lod_bias = "1"$') -and ($textMax -match '(?m)^small_cull_threshold = "0"$') -and ($textMax -match '(?m)^tree_quality = "ultra"$') -and ($textMax -match '(?m)^imposter_quality = "ultra"$') -and ($textMax -match '(?m)^lod_scale = "2"$') -and ($textMax -match '(?m)^grass_lod = "2"$') -and ($textMax -match '(?m)^tessellation = "ultra"$') -and ($textMax -match '(?m)^fur_display_quality = "ultra"$') -and ($textMax -match '(?m)^water_tessellation_quality = "ultra"$') -and ($textMax -match '(?m)^frame_rate = 30$')
        Assert-True $maxAll 'models: Max polygons blend writes all 10 model keys and leaves frame_rate = 30' 'one or more max keys missing or frame_rate changed'
        Start-Sleep -Milliseconds 300
        $shotMax = Save-Shot $proc.Main 'models-03-max.png'
        Assert-True ($shotMax.Hash -ne $shotShow.Hash) 'models: Max polygons blend repaints Models page'

        [SClick]::Click($proc.Shell, [int]$blendX, [int]$safeY)
        $okRevert = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $false -TimeoutMs 3000
        $gone = Wait-FileGone -Path $customToml -TimeoutMs 3000
        Assert-True ($okRevert -and $gone) 'models: 30 FPS safe blend restores preset and removes custom.toml' ("UseCustomConfig=" + (Read-JsonRetry $jsonPath).UseCustomConfig + " exists=" + (Test-Path -LiteralPath $customToml))

        $presetHashAfter = (Get-FileHash -LiteralPath $presetToml -Algorithm SHA256).Hash
        Assert-True ($presetHashAfter -eq $presetHashBefore) 'models: preset config\suspect.toml untouched by sliders and blends'
        Assert-True (Test-Alive $proc) 'models: launcher alive after slider and blend round-trips'
    } catch {
        Fail 'models: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: extras
# ---------------------------------------------------------------------------
function Invoke-Extras {
    Write-Host '--- scenario: extras ---'
    Reset-Store -Root $Store -LastPage 'settings'
    # Seed stale persisted slime coordinates (old bottom-right default) to prove the tray home ignores them.
    $seedJsonPath = Join-Path $Store 'config\launcher.json'
    $seedText = [System.IO.File]::ReadAllText($seedJsonPath)
    $seedText = $seedText.Replace('"SlimeExplosions": 0,', '"SlimeExplosions": 0,' + "`n  `"SlimeX`": 0.955,`n  `"SlimeY`": 0.93,")
    [System.IO.File]::WriteAllText($seedJsonPath, $seedText, (New-Object System.Text.UTF8Encoding($false)))
    $outLog = Join-Path $OutDir 'extras-fx.log'
    if (Test-Path -LiteralPath $outLog) { Remove-Item -LiteralPath $outLog -Force }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings' -ExtraEnv @{ SUSPICION_SEASON = 'winter'; SUSPICION_FX_LOG = $outLog }
        if ($null -eq $proc) { Fail 'extras: launcher window starts' 'no main window within 20s'; return }
        Pass 'extras: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'extras: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'extras: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $jsonPath = Join-Path $Store 'config\launcher.json'
        # Settings -> Extras geometry read from PagesData.cs (right column cards).
        $geom = Get-ExtrasGeometry
        $toggleX = $geom.SeasonalToggleX
        $seasonalY = $geom.SeasonalToggleY
        $slimeToggleY = $geom.SlimeToggleY
        $swatch2X = $geom.Swatch2X
        $swatchY = $geom.SwatchY

        Start-Sleep -Milliseconds 700
        $shotOn = Save-Shot $proc.Main 'extras-00-winter-on.png'
        Assert-True ($shotOn.Colors -gt 8) 'extras: Settings page painted with winter extras' "colors=$($shotOn.Colors)"
        $lumaOn = Get-ShotEdgeLuma $shotOn.Path

        # 1) Pointer sweep across the window: snowflakes touching the cursor pop.
        Invoke-PointerSweep $proc.Shell @(150.0, 330.0, 520.0, 720.0)
        [SClick]::Move($proc.Shell, 620, 40)
        $pops = Get-FxEvents $outLog 'pop:0'
        Assert-True ($pops -ge 1) 'extras: snow particles pop when the pointer sweeps through them' ("pops=$pops")

        # 2) Seasonal effects off: JSON flips, snow edge disappears.
        [SClick]::Click($proc.Shell, [int]$toggleX, [int]$seasonalY)
        $seasonalOff = Wait-JsonField -Path $jsonPath -Field 'SeasonalFx' -Expected $false -TimeoutMs 2500
        Assert-True $seasonalOff 'extras: Seasonal effects toggle writes SeasonalFx=false' ("SeasonalFx=" + (Read-JsonRetry $jsonPath).SeasonalFx)
        Start-Sleep -Milliseconds 350
        $shotSeasonOff = Save-Shot $proc.Main 'extras-01-seasonal-off.png'
        $lumaOff = Get-ShotEdgeLuma $shotSeasonOff.Path
        Assert-True ($shotSeasonOff.Hash -ne $shotOn.Hash) 'extras: seasonal toggle off changes the window'
        Assert-True (($lumaOn - $lumaOff) -gt 10.0) 'extras: winter snow edge disappears when seasonal effects are off' ("lumaOn=$lumaOn lumaOff=$lumaOff")

        # 3) Slime tint swatch -> SlimeColor=2.
        [SClick]::Click($proc.Shell, [int]$swatch2X, [int]$swatchY)
        $tintOk = Wait-JsonField -Path $jsonPath -Field 'SlimeColor' -Expected 2 -TimeoutMs 2500
        Assert-True $tintOk 'extras: slime tint swatch writes SlimeColor=2' ("SlimeColor=" + (Read-JsonRetry $jsonPath).SlimeColor)

        # 4) Slimepad tray: SeasonalFx.cs geometry at 1360x880 (SidebarW=228, TopH=64,
        # StatusH=34, SlimeBoxW=124, SlimeBoxH=104, margin=10, home offY=62):
        # box x=238..362, y=732..836; home anchor (300, 794).
        # Reset-Store seeded stale persisted SlimeX/SlimeY (0.955, 0.93); the product ignores
        # them and always paints the slime in the bottom-left tray.
        $boxLeft = 238; $boxTop = 732; $boxW = 124; $boxH = 104
        $homeX = 300; $homeY = 794
        $homeNX = [Math]::Round($homeX / 1360.0, 6)
        $homeNY = [Math]::Round($homeY / 880.0, 6)
        Start-Sleep -Milliseconds 500
        $shotTray = Save-Shot $proc.Main 'extras-02-slime-tray.png'
        $trayRim = Get-ShotColorCount -Path $shotTray.Path -X0 $boxLeft -Y0 $boxTop -X1 ($boxLeft + $boxW) -Y1 ($boxTop + $boxH) -R 82 -G 98 -B 124 -Tol 10
        # Frame/scrollbar greys in the far right column can sit near the rim colour; tight
        # tolerance keeps only the box's actual 4 px steel rim (~1760 px in the tray box).
        $farRim = Get-ShotColorCount -Path $shotTray.Path -X0 1200 -Y0 760 -X1 1352 -Y1 870 -R 82 -G 98 -B 124 -Tol 10
        Assert-True ($trayRim -gt 500) 'extras: slime tray box is painted at the bottom-left (238,732,124x104)' ("rimPixels=$trayRim farRim=$farRim")
        Assert-True ($farRim -lt 60) 'extras: no slime tray box at the old bottom-right spot' ("farRim=$farRim")
        $jsonStale = Read-JsonRetry $jsonPath
        $staleKept = ($null -ne $jsonStale) -and ([Math]::Abs([double]$jsonStale.SlimeX - 0.955) -lt 0.002) -and ([Math]::Abs([double]$jsonStale.SlimeY - 0.93) -lt 0.002) -and ([int]$jsonStale.SlimeExplosions -eq 0)
        Assert-True $staleKept 'extras: stale persisted SlimeX/SlimeY are left untouched at launch (ignored, home is the tray)' ("SlimeX=$($jsonStale.SlimeX) SlimeY=$($jsonStale.SlimeY)")

        # 5a) Gentle shake while held: 6 reversals (5 pips) must not pop or drop while the
        # slime is still grabbed; releasing after the hold falls straight down.
        $respawnBeforeShake = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::ShakeHold($proc.Shell, $homeX, $homeY, 40, 6, 4, 40)
        Start-Sleep -Milliseconds 700
        $jsonPartial = Read-JsonRetry $jsonPath
        $partialOk = ($null -ne $jsonPartial) -and ([int]$jsonPartial.SlimeExplosions -eq 0) -and ((Get-FxEvents $outLog 'drop') -eq 0) -and ((Get-FxEvents $outLog 'throw') -eq 0)
        Assert-True $partialOk 'extras: 6 shake reversals while held are tolerated (no explosion, no drop, no throw)' ("explosions=$($jsonPartial.SlimeExplosions) drop=$(Get-FxEvents $outLog 'drop') throw=$(Get-FxEvents $outLog 'throw')")
        $partialPips = Get-FxEvents $outLog 'shake'
        Assert-True ($partialPips -ge 4) 'extras: shake pips count up during a partial shake' ("shake events=$partialPips")
        # Hold still long enough to stale the raw pointer velocity, then release: always falls.
        Start-Sleep -Milliseconds 300
        [SClick]::ReleaseLeft($proc.Shell, $homeX, $homeY)
        $boomHold = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected 1 -TimeoutMs 2500
        $dropHold = Get-FxEvents $outLog 'drop'
        $throwHold = Get-FxEvents $outLog 'throw'
        Assert-True ($boomHold -and ($dropHold -eq 1) -and ($throwHold -eq 0)) 'extras: release after holding still falls immediately (drop, no throw)' ("explosions=$((Read-JsonRetry $jsonPath).SlimeExplosions) drop=$dropHold throw=$throwHold wall=$(Get-FxEvents $outLog 'wall')")
        $respawn1 = Wait-FxEvents $outLog 'respawn' ($respawnBeforeShake + 1) 5500
        Assert-True $respawn1 'extras: slime respawns in the tray after the held-release drop (~3.8s)' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))
        $jsonHome1 = Read-JsonRetry $jsonPath
        $staleKept1 = ($null -ne $jsonHome1) -and ([Math]::Abs([double]$jsonHome1.SlimeX - 0.955) -lt 0.002) -and ([Math]::Abs([double]$jsonHome1.SlimeY - 0.93) -lt 0.002)
        Assert-True $staleKept1 'extras: respawn leaves stale persisted SlimeX/SlimeY untouched (home is always the tray)' ("SlimeX=$($jsonHome1.SlimeX) SlimeY=$($jsonHome1.SlimeY)")

        # 5b) Full shake: 10 reversals -> 9 pips -> burst explosion 2 (from the tray).
        Start-Sleep -Milliseconds 250
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::Shake($proc.Shell, $homeX, $homeY, 40, 10, 4, 30)
        $boom1 = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected 2 -TimeoutMs 2500
        Assert-True $boom1 'extras: 9 shake reversals explode it (SlimeExplosions=2)' ("SlimeExplosions=" + (Read-JsonRetry $jsonPath).SlimeExplosions)
        $explodeEvents = Get-FxEvents $outLog 'explode'
        Assert-True ($explodeEvents -eq 2) 'extras: one explosion per death (explode events=2)' ("explode events=$explodeEvents")
        $burstEvents = Get-FxEvents $outLog 'burst'
        Assert-True ($burstEvents -eq 1) 'extras: heavy shake logs a full-window slime burst' ("burst events=$burstEvents")
        $shakeEvents = Get-FxEvents $outLog 'shake'
        Assert-True ($shakeEvents -ge 13) 'extras: shake pips are logged up to 9 before the pop' ("shake events=$shakeEvents")
        Start-Sleep -Milliseconds 150
        $shotBoom = Save-Shot $proc.Main 'extras-03-exploded.png'
        Assert-True ($shotBoom.Hash -ne $shotTray.Hash) 'extras: explosion repaints the window'
        $respawn2 = Wait-FxEvents $outLog 'respawn' ($respawnBeforeShake + 2) 5500
        Assert-True $respawn2 'extras: slime respawns after ~4s' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))

        # 5c) Touch / click-release with no drag falls immediately: drop -> floor -> explode -> tray.
        Start-Sleep -Milliseconds 250
        $dropBefore = Get-FxEvents $outLog 'drop'
        $throwBefore = Get-FxEvents $outLog 'throw'
        $wallBefore = Get-FxEvents $outLog 'wall'
        $respawnBefore = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::Click($proc.Shell, $homeX, $homeY)
        $boomClick = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected 3 -TimeoutMs 2500
        Assert-True $boomClick 'extras: touch/click-release with no drag falls immediately (SlimeExplosions=3)' ("SlimeExplosions=" + (Read-JsonRetry $jsonPath).SlimeExplosions)
        $clickDropOk = ((Get-FxEvents $outLog 'drop') -eq ($dropBefore + 1)) -and ((Get-FxEvents $outLog 'throw') -eq $throwBefore) -and ((Get-FxEvents $outLog 'wall') -ge ($wallBefore + 1))
        Assert-True $clickDropOk 'extras: click-release logs a drop and a floor wall hit, never a throw' ("drop=$(Get-FxEvents $outLog 'drop')/$($dropBefore + 1) throw=$(Get-FxEvents $outLog 'throw')/$throwBefore wall=$(Get-FxEvents $outLog 'wall')")
        $respawnClick = Wait-FxEvents $outLog 'respawn' ($respawnBefore + 1) 5500
        Assert-True $respawnClick 'extras: slime respawns after the click-release drop' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))

        # 5d) Small slow drag (30 px) while holding does not launch; release falls immediately.
        Start-Sleep -Milliseconds 250
        $dropBefore = Get-FxEvents $outLog 'drop'
        $throwBefore = Get-FxEvents $outLog 'throw'
        $respawnBefore = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::DragHold($proc.Shell, $homeX, $homeY, ($homeX + 30), ($homeY - 20), 4)
        Start-Sleep -Milliseconds 300
        $heldStable = ([int](Read-JsonRetry $jsonPath).SlimeExplosions -eq 3) -and ((Get-FxEvents $outLog 'drop') -eq $dropBefore) -and ((Get-FxEvents $outLog 'throw') -eq $throwBefore)
        Assert-True $heldStable 'extras: fast yank while held does not throw, drop or explode' ("drop=$(Get-FxEvents $outLog 'drop') throw=$(Get-FxEvents $outLog 'throw') explosions=$((Read-JsonRetry $jsonPath).SlimeExplosions)")
        [SClick]::ReleaseLeft($proc.Shell, ($homeX + 30), ($homeY - 20))
        $boomSmall = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected 4 -TimeoutMs 2500
        $smallOk = $boomSmall -and ((Get-FxEvents $outLog 'drop') -eq ($dropBefore + 1)) -and ((Get-FxEvents $outLog 'throw') -eq $throwBefore)
        Assert-True $smallOk 'extras: small drag release falls immediately (drop, no throw, SlimeExplosions=4)' ("explosions=$((Read-JsonRetry $jsonPath).SlimeExplosions) drop=$(Get-FxEvents $outLog 'drop') throw=$(Get-FxEvents $outLog 'throw')")
        $respawnSmall = Wait-FxEvents $outLog 'respawn' ($respawnBefore + 1) 5500
        Assert-True $respawnSmall 'extras: slime respawns in the tray after the small-drag fall' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))

        # 5e) Flick throw: 60 px timed flick (3 steps of 20 px / 45 ms) still launches and
        # dies on a wall, then respawns in the tray.
        Start-Sleep -Milliseconds 250
        $throwBeforeF = Get-FxEvents $outLog 'throw'
        $wallBeforeF = Get-FxEvents $outLog 'wall'
        $respawnBeforeF = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::DragTimed($proc.Shell, $homeX, $homeY, ($homeX + 60), $homeY, 3, 45)
        $expFlick = 5
        $flickOk = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected $expFlick -TimeoutMs 3000
        if ((-not $flickOk) -or ((Get-FxEvents $outLog 'throw') -eq $throwBeforeF)) {
            # UI-thread stall turned the flick into a drop (already exploded). Wait for the
            # tray respawn, then flick again; the assertions still require a real throw.
            $null = Wait-FxEvents $outLog 'respawn' ($respawnBeforeF + 1) 5500
            Start-Sleep -Milliseconds 250
            [SClick]::ForceForeground($proc.Main) | Out-Null
            [SClick]::DragTimed($proc.Shell, $homeX, $homeY, ($homeX + 60), $homeY, 3, 45)
            $expFlick = [int](Read-JsonRetry $jsonPath).SlimeExplosions + 1
            $flickOk = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected $expFlick -TimeoutMs 3000
        }
        Assert-True $flickOk "extras: flick throw kills the slime on a wall (SlimeExplosions=$expFlick)" ("SlimeExplosions=" + (Read-JsonRetry $jsonPath).SlimeExplosions)
        Assert-True ((Get-FxEvents $outLog 'throw') -eq ($throwBeforeF + 1)) 'extras: flick logs exactly one throw' ("throw events=$((Get-FxEvents $outLog 'throw')) before=$throwBeforeF")
        Assert-True ((Get-FxEvents $outLog 'wall') -ge ($wallBeforeF + 1)) 'extras: flick throw collides with a wall and logs the hit' ("wall events=$((Get-FxEvents $outLog 'wall')) before=$wallBeforeF")
        $respawnFlick = Wait-FxEvents $outLog 'respawn' ($respawnBeforeF + 1) 5500
        Assert-True $respawnFlick 'extras: slime respawns in the tray after the flick throw (~3.8s)' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))
        $jsonFlick = Read-JsonRetry $jsonPath
        $flickHome = ($null -ne $jsonFlick) -and ([Math]::Abs([double]$jsonFlick.SlimeX - 0.955) -lt 0.002) -and ([Math]::Abs([double]$jsonFlick.SlimeY - 0.93) -lt 0.002)
        Assert-True $flickHome 'extras: flick-throw respawn leaves stale SlimeX/SlimeY untouched (home is the tray)' ("SlimeX=$($jsonFlick.SlimeX) SlimeY=$($jsonFlick.SlimeY)")
        Start-Sleep -Milliseconds 250
        $shotRegen = Save-Shot $proc.Main 'extras-03c-regenerated.png'
        Assert-True ($shotRegen.Hash -ne $shotBoom.Hash) 'extras: regenerated slime at home redraws over the splat'

        # 5f) Double-click pops the respawned slime mid-air: first click arms the 0.38 s drop
        # timer, the second click (Clicks=2) pops it before the timer fires -> explosion +1,
        # no drop logged, respawns in the tray.
        Start-Sleep -Milliseconds 250
        $dropBeforeD = Get-FxEvents $outLog 'drop'
        $respawnBeforeD = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::DoubleClick($proc.Shell, $homeX, $homeY)
        $expDouble = $expFlick + 1
        $boom2 = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected $expDouble -TimeoutMs 2500
        Assert-True $boom2 "extras: double-click explodes the respawned slime (SlimeExplosions=$expDouble)" ("SlimeExplosions=" + (Read-JsonRetry $jsonPath).SlimeExplosions)
        Assert-True ((Get-FxEvents $outLog 'drop') -eq $dropBeforeD) 'extras: double-click pops mid-air on the second click (no drop fall logged)' ("drop events=$((Get-FxEvents $outLog 'drop')) before=$dropBeforeD burst=$(Get-FxEvents $outLog 'burst')")
        $respawn2d = Wait-FxEvents $outLog 'respawn' ($respawnBeforeD + 1) 5500
        Assert-True $respawn2d 'extras: slime respawns after the double-click pop' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))

        # 5g) Right-click kills the respawned slime in the tray -> explosion +1.
        Start-Sleep -Milliseconds 250
        $dropBeforeR = Get-FxEvents $outLog 'drop'
        $respawnBeforeR = Get-FxEvents $outLog 'respawn'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::RightClick($proc.Shell, $homeX, $homeY)
        $expRight = $expDouble + 1
        $boom3 = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected $expRight -TimeoutMs 2500
        Assert-True $boom3 "extras: right-click kills the respawned slime (SlimeExplosions=$expRight)" ("SlimeExplosions=" + (Read-JsonRetry $jsonPath).SlimeExplosions)
        Assert-True ((Get-FxEvents $outLog 'drop') -eq $dropBeforeR) 'extras: right-click kill does not log a drop' ("drop events=$((Get-FxEvents $outLog 'drop')) before=$dropBeforeR")
        $respawn3 = Wait-FxEvents $outLog 'respawn' ($respawnBeforeR + 1) 5500
        Assert-True $respawn3 'extras: slime respawns after the right-click pop' ("respawn events=" + (Get-FxEvents $outLog 'respawn'))

        # 5h) Resize to 1240x850 anchors the tray bottom-left again: box top = 850-34-10-104 =
        # 702..806, home anchor (300, 764). Clicking the new home drops the slime; respawn
        # saves the resized home.
        Start-Sleep -Milliseconds 250
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 800
        $shotMinTray = Save-Shot $proc.Main 'extras-06-slime-resize-1240x850.png'
        $minRim = Get-ShotColorCount -Path $shotMinTray.Path -X0 $boxLeft -Y0 702 -X1 ($boxLeft + $boxW) -Y1 806 -R 82 -G 98 -B 124 -Tol 10
        $oldBottomRim = Get-ShotColorCount -Path $shotMinTray.Path -X0 $boxLeft -Y0 807 -X1 ($boxLeft + $boxW) -Y1 836 -R 82 -G 98 -B 124 -Tol 10
        Assert-True ($minRim -gt 500) 'extras: resizing to 1240x850 anchors the slime tray box at y=702..806' ("rimPixels=$minRim")
        Assert-True ($oldBottomRim -lt 20) 'extras: resized tray no longer paints the 1360x880 bottom strip' ("oldBottomRim=$oldBottomRim")
        $expBeforeResize = [int](Read-JsonRetry $jsonPath).SlimeExplosions
        $dropBeforeZ = Get-FxEvents $outLog 'drop'
        [SClick]::ForceForeground($proc.Main) | Out-Null
        [SClick]::Click($proc.Shell, 300, 764)
        $boomResize = Wait-JsonField -Path $jsonPath -Field 'SlimeExplosions' -Expected ($expBeforeResize + 1) -TimeoutMs 2500
        $resizeClickOk = $boomResize -and ((Get-FxEvents $outLog 'drop') -eq ($dropBeforeZ + 1))
        Assert-True $resizeClickOk 'extras: resized tray anchors the slime home at (300,764) — click-release drops it' ("explosions=$((Read-JsonRetry $jsonPath).SlimeExplosions)")
        $respawnResize = Wait-FxEvents $outLog 'respawn' ($respawnBeforeR + 2) 5500
        $jsonResize = Read-JsonRetry $jsonPath
        $resizeHomeOk = $respawnResize -and ($null -ne $jsonResize) -and ([Math]::Abs([double]$jsonResize.SlimeX - 0.955) -lt 0.002) -and ([Math]::Abs([double]$jsonResize.SlimeY - 0.93) -lt 0.002) -and ([int]$jsonResize.SlimeExplosions -eq ($expBeforeResize + 1))
        Assert-True $resizeHomeOk 'extras: after resize the click at (300,764) drops the re-anchored tray slime; stale SlimeX/SlimeY stay untouched' ("respawn=$respawnResize explosions=$($jsonResize.SlimeExplosions) expected=$($expBeforeResize + 1) SlimeX=$($jsonResize.SlimeX) SlimeY=$($jsonResize.SlimeY)")
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1360, 880, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 800
        $shotBackTray = Save-Shot $proc.Main 'extras-06b-slime-resize-back-1360x880.png'
        $backRim = Get-ShotColorCount -Path $shotBackTray.Path -X0 $boxLeft -Y0 $boxTop -X1 ($boxLeft + $boxW) -Y1 ($boxTop + $boxH) -R 82 -G 98 -B 124 -Tol 10
        Assert-True ($backRim -gt 500) 'extras: resizing back to 1360x880 restores the bottom-left tray at y=732..836' ("rimPixels=$backRim")
        $expTotal = [int](Read-JsonRetry $jsonPath).SlimeExplosions

        # 8) Slime off: drag/right-click at its spot are inert, idle window is static.
        [SClick]::Click($proc.Shell, [int]$toggleX, [int]$slimeToggleY)
        $slimeOff = Wait-JsonField -Path $jsonPath -Field 'SlimePet' -Expected $false -TimeoutMs 2500
        Assert-True $slimeOff 'extras: Slime pet toggle writes SlimePet=false' ("SlimePet=" + (Read-JsonRetry $jsonPath).SlimePet)
        $jsonBefore = Read-JsonRetry $jsonPath
        [SClick]::Drag($proc.Shell, $homeX, $homeY, 940, 530, 6)
        [SClick]::RightClick($proc.Shell, 940, 530)
        Start-Sleep -Milliseconds 300
        $jsonAfterAttempt = Read-JsonRetry $jsonPath
        $inert = ($null -ne $jsonAfterAttempt) -and ([double]$jsonAfterAttempt.SlimeX -eq [double]$jsonBefore.SlimeX) -and ([double]$jsonAfterAttempt.SlimeY -eq [double]$jsonBefore.SlimeY) -and ([int]$jsonAfterAttempt.SlimeExplosions -eq $expTotal)
        Assert-True $inert 'extras: with slime off, drag and right-click at its spot change nothing' ("SlimeX=$($jsonAfterAttempt.SlimeX) SlimeY=$($jsonAfterAttempt.SlimeY) explosions=$($jsonAfterAttempt.SlimeExplosions) expected=$expTotal")

        [SClick]::Move($proc.Shell, 620, 40)
        Start-Sleep -Milliseconds 800
        $shotOffA = Save-Shot $proc.Main 'extras-04-both-off-a.png'
        Start-Sleep -Milliseconds 700
        $shotOffB = Save-Shot $proc.Main 'extras-05-both-off-b.png'
        Assert-True ($shotOffA.Hash -eq $shotOffB.Hash) 'extras: with both extras off the window is static (no extras animation)' 'screenshots differ while idle'
        $lumaBothOff = Get-ShotEdgeLuma $shotOffA.Path
        Assert-True ([Math]::Abs($lumaBothOff - $lumaOff) -lt 1.0) 'extras: bottom edge stays snow-free with both extras off' ("luma=$lumaBothOff baseline=$lumaOff")

        # 9) Minimum window size: Settings layout still paints.
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 700
        $shotMin = Save-Shot $proc.Main 'extras-06-settings-min-1240x850.png'
        Assert-True (($shotMin.Colors -gt 8) -and (Test-Alive $proc)) 'extras: Settings page paints at minimum window size 1240x850' ("colors=$($shotMin.Colors)")

        # 10) Restart: settings persist, disabled extras stay off and static.
        Stop-Launcher $proc
        $proc = $null
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings' -ExtraEnv @{ SUSPICION_SEASON = 'winter' }
        if ($null -eq $proc) { Fail 'extras: launcher restarts for persistence check' 'no window within 20s'; return }
        Pass 'extras: launcher restarts for persistence check'
        Start-Sleep -Milliseconds 900
        $jsonRestart = Read-JsonRetry $jsonPath
        $persisted = ($null -ne $jsonRestart) -and ([bool]$jsonRestart.SeasonalFx -eq $false) -and ([bool]$jsonRestart.SlimePet -eq $false) -and ([int]$jsonRestart.SlimeColor -eq 2) -and ([int]$jsonRestart.SlimeExplosions -eq $expTotal)
        Assert-True $persisted "extras: settings persist across restart (SeasonalFx=false, SlimePet=false, SlimeColor=2, SlimeExplosions=$expTotal)" ("SeasonalFx=$($jsonRestart.SeasonalFx) SlimePet=$($jsonRestart.SlimePet) SlimeColor=$($jsonRestart.SlimeColor) SlimeExplosions=$($jsonRestart.SlimeExplosions) expected=$expTotal")
        [SClick]::Move($proc.Shell, 620, 40)
        Start-Sleep -Milliseconds 300
        $shotReA = Save-Shot $proc.Main 'extras-07-restart-off-a.png'
        Start-Sleep -Milliseconds 700
        $shotReB = Save-Shot $proc.Main 'extras-08-restart-off-b.png'
        Assert-True ($shotReA.Hash -eq $shotReB.Hash) 'extras: disabled extras stay static after restart' 'screenshots differ while idle after restart'
        $lumaRestart = Get-ShotEdgeLuma $shotReA.Path
        Assert-True ([Math]::Abs($lumaRestart - $lumaOff) -lt 1.0) 'extras: no seasonal edge after restart while disabled' ("luma=$lumaRestart baseline=$lumaOff")

        # 11) Re-enable both through the UI.
        [SClick]::Click($proc.Shell, [int]$toggleX, [int]$seasonalY)
        $reSeasonal = Wait-JsonField -Path $jsonPath -Field 'SeasonalFx' -Expected $true -TimeoutMs 2500
        [SClick]::Click($proc.Shell, [int]$toggleX, [int]$slimeToggleY)
        $reSlime = Wait-JsonField -Path $jsonPath -Field 'SlimePet' -Expected $true -TimeoutMs 2500
        Start-Sleep -Milliseconds 500
        $shotReOn = Save-Shot $proc.Main 'extras-09-reenabled.png'
        $lumaReOn = Get-ShotEdgeLuma $shotReOn.Path
        Assert-True ($reSeasonal -and $reSlime) 'extras: toggles re-enable both extras' ("SeasonalFx=$reSeasonal SlimePet=$reSlime")
        Assert-True (($shotReOn.Hash -ne $shotReB.Hash) -and ($lumaReOn -gt ($lumaOff + 5.0))) 'extras: re-enabled seasonal effect redraws the snow edge' ("luma=$lumaReOn baseline=$lumaOff")
        Assert-True (Test-Alive $proc) 'extras: launcher alive after extras scenario'
    } catch {
        Fail 'extras: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: seasons
# ---------------------------------------------------------------------------
function Invoke-Seasons {
    Write-Host '--- scenario: seasons ---'
    $seen = @{}
    $lum = @{}
    $lumaOff = $null
    foreach ($s in @('winter', 'spring', 'summer', 'autumn')) {
        Reset-Store -Root $Store -LastPage 'settings'
        $proc = $null
        try {
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings' -ExtraEnv @{ SUSPICION_SEASON = $s }
            if ($null -eq $proc) { Fail "seasons: $s launcher starts" 'no main window within 20s'; continue }
            Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) "seasons: $s shell client is 1360x880" "client=$($proc.ClientW)x$($proc.ClientH)"
            Start-Sleep -Milliseconds 700
            $shot = Save-Shot $proc.Main "seasons-$s.png"
            $painted = ($shot.Colors -gt 8) -and (Test-Alive $proc) -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero)
            Assert-True $painted "seasons: $s settings page painted" ("colors=$($shot.Colors)")
            $seen[$s] = $shot.Hash
            $lum[$s] = Get-ShotEdgeLuma $shot.Path
            Write-Host "seasons: $s edge luma = $($lum[$s])"
            if ($s -eq 'winter') {
                # Toggle seasonal off to measure the undecorated bottom-edge baseline.
                $jsonPath = Join-Path $Store 'config\launcher.json'
                $geom = Get-ExtrasGeometry
                [SClick]::Click($proc.Shell, [int]$geom.SeasonalToggleX, [int]$geom.SeasonalToggleY)
                $off = Wait-JsonField -Path $jsonPath -Field 'SeasonalFx' -Expected $false -TimeoutMs 2500
                Start-Sleep -Milliseconds 350
                $shotOff = Save-Shot $proc.Main 'seasons-off-baseline.png'
                $lumaOff = Get-ShotEdgeLuma $shotOff.Path
                Write-Host "seasons: off baseline edge luma = $lumaOff"
                Assert-True $off 'seasons: seasonal toggle off for baseline' 'SeasonalFx did not flip'
            }
        } catch {
            Fail "seasons: $s unexpected exception" $_.Exception.Message
        } finally {
            Stop-Launcher $proc
        }
    }
    if ($null -ne $lumaOff) {
        foreach ($s in @('winter', 'spring', 'summer', 'autumn')) {
            if ($lum.ContainsKey($s)) {
                Assert-True (($lum[$s] - $lumaOff) -gt 3.0) "seasons: $s edge trim is brighter than the undecorated edge" ("luma=$($lum[$s]) baseline=$lumaOff")
            }
        }
    }
    $hashes = @($seen.Values)
    $unique = ($hashes.Count -eq 4) -and (($hashes | Select-Object -Unique).Count -eq 4)
    Assert-True $unique 'seasons: winter, spring, summer and autumn render distinct frames' ("hashes=" + $hashes.Count + " unique=" + @($hashes | Select-Object -Unique).Count)
}

# ---------------------------------------------------------------------------
# scenario: season-selector (Settings > Extras custom season + CLI plan env)
# ---------------------------------------------------------------------------
function Invoke-SeasonSelector {
    Write-Host '--- scenario: season-selector ---'
    Reset-Store -Root $Store -LastPage 'settings'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings'
        if ($null -eq $proc) { Fail 'season-selector: launcher starts' 'no main window within 20s'; return }
        Pass 'season-selector: launcher starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'season-selector: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'season-selector: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"

        $j0 = Read-JsonRetry $jsonPath
        Assert-True ($null -ne $j0 -and ([string]$j0.SeasonMode -eq 'auto')) 'season-selector: default SeasonMode is auto' ("SeasonMode=" + $j0.SeasonMode)

        # Settings -> Extras geometry read from PagesData.cs (card heights decide y).
        $geom = Get-ExtrasGeometry
        $segY = [int][Math]::Round($geom.SeasonY)
        $seasonSegs = @(
            @{ Key = 'winter'; X = [int][Math]::Round($geom.SegWinterX) },
            @{ Key = 'spring'; X = [int][Math]::Round($geom.SegSpringX) },
            @{ Key = 'summer'; X = [int][Math]::Round($geom.SegSummerX) },
            @{ Key = 'autumn'; X = [int][Math]::Round($geom.SegAutumnX) }
        )
        $hashes = @{}
        foreach ($s in $seasonSegs) {
            Click-At $proc.Shell $s.X $segY
            $ok = Wait-JsonField -Path $jsonPath -Field 'SeasonMode' -Expected $s.Key -TimeoutMs 2500
            Assert-True $ok "season-selector: clicking $($s.Key) writes SeasonMode=$($s.Key)" ("SeasonMode=" + (Read-JsonRetry $jsonPath).SeasonMode)
            Start-Sleep -Milliseconds 450
            $shot = Save-Shot $proc.Main "season-selector-$($s.Key).png"
            $hashes[$s.Key] = $shot.Hash
            Assert-True (($shot.Colors -gt 8) -and (Test-Alive $proc)) "season-selector: $($s.Key) frame painted" ("colors=$($shot.Colors)")
        }
        $unique = @($hashes.Values | Select-Object -Unique).Count
        Assert-True ($unique -eq 4) 'season-selector: winter, spring, summer and autumn render distinct launcher frames' ("unique=$unique")

        # Persistence: autumn is selected; restart without env and confirm the setting sticks.
        Stop-Launcher $proc
        $proc = $null
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings'
        if ($null -eq $proc) { Fail 'season-selector: launcher restarts for persistence check' 'no window within 20s'; return }
        Pass 'season-selector: launcher restarts for persistence check'
        Start-Sleep -Milliseconds 700
        $jRestart = Read-JsonRetry $jsonPath
        Assert-True ($null -ne $jRestart -and ([string]$jRestart.SeasonMode -eq 'autumn')) 'season-selector: selected season persists across restart' ("SeasonMode=" + $jRestart.SeasonMode)

        # CLI --plan --json --store must mirror the stored settings into the engine env.
        $planAutumn = Get-LauncherPlanJson -ExePath $Exe -StoreRoot $Store
        $autumnEnvOk = ($null -ne $planAutumn) -and ($planAutumn.Env.SUSPICION_SEASON -eq 'autumn') -and ($planAutumn.Env.SUSPICION_SEASONAL_FX -eq '1')
        Assert-True $autumnEnvOk 'season-selector: --plan --json propagates SeasonMode=autumn as SUSPICION_SEASON=autumn and SUSPICION_SEASONAL_FX=1' ("season=$($planAutumn.Env.SUSPICION_SEASON) fx=$($planAutumn.Env.SUSPICION_SEASONAL_FX)")

        # Explicit process env overrides the pinned launcher season (DetectSeason precedence).
        $planOverride = Get-LauncherPlanJson -ExePath $Exe -StoreRoot $Store -ExtraEnv @{ SUSPICION_SEASON = 'winter' }
        $overrideOk = ($null -ne $planOverride) -and ($planOverride.Env.SUSPICION_SEASON -eq 'winter')
        Assert-True $overrideOk 'season-selector: SUSPICION_SEASON env overrides the pinned season in --plan' ("season=$($planOverride.Env.SUSPICION_SEASON)")

        # Auto mode: --plan resolves the calendar month to the canonical lowercase key.
        Click-At $proc.Shell $geom.SegAutoX $segY
        $autoOk = Wait-JsonField -Path $jsonPath -Field 'SeasonMode' -Expected 'auto' -TimeoutMs 2500
        Assert-True $autoOk 'season-selector: clicking auto writes SeasonMode=auto' ("SeasonMode=" + (Read-JsonRetry $jsonPath).SeasonMode)
        $expectedAuto = Get-ExpectedAutoSeasonKey
        $planAuto = Get-LauncherPlanJson -ExePath $Exe -StoreRoot $Store
        $autoEnvOk = ($null -ne $planAuto) -and ($planAuto.Env.SUSPICION_SEASON -eq $expectedAuto)
        Assert-True $autoEnvOk "season-selector: auto mode resolves the calendar month to SUSPICION_SEASON=$expectedAuto" ("season=$($planAuto.Env.SUSPICION_SEASON) expected=$expectedAuto")

        # Toggle off both extras so the undecorated window is static, then flip seasons.
        Click-At $proc.Shell $geom.SeasonalToggleX $geom.SeasonalToggleY
        $fxOff = Wait-JsonField -Path $jsonPath -Field 'SeasonalFx' -Expected $false -TimeoutMs 2500
        Click-At $proc.Shell $geom.SlimeToggleX $geom.SlimeToggleY
        $slimeOff = Wait-JsonField -Path $jsonPath -Field 'SlimePet' -Expected $false -TimeoutMs 2500
        Assert-True ($fxOff -and $slimeOff) 'season-selector: extras toggles write SeasonalFx=false and SlimePet=false' ("SeasonalFx=$fxOff SlimePet=$slimeOff")
        Start-Sleep -Milliseconds 800
        $shotOffA = Save-Shot $proc.Main 'season-selector-off-a.png'
        Start-Sleep -Milliseconds 650
        $shotOffB = Save-Shot $proc.Main 'season-selector-off-b.png'
        Assert-True ($shotOffA.Hash -eq $shotOffB.Hash) 'season-selector: with seasonal effects and slime off the window is static' 'screenshots differ while idle'
        $lumaOff = Get-ShotEdgeLuma $shotOffA.Path

        # Selecting spring while seasonal effects are off changes only the control state; edge stays undecorated.
        Click-At $proc.Shell $geom.SegSpringX $segY
        $springOffOk = Wait-JsonField -Path $jsonPath -Field 'SeasonMode' -Expected 'spring' -TimeoutMs 2500
        Assert-True $springOffOk 'season-selector: season segment still updates SeasonMode while seasonal effects are off' ("SeasonMode=" + (Read-JsonRetry $jsonPath).SeasonMode)
        Start-Sleep -Milliseconds 450
        $shotOffSpring = Save-Shot $proc.Main 'season-selector-off-spring.png'
        $lumaOffSpring = Get-ShotEdgeLuma $shotOffSpring.Path
        Assert-True ([Math]::Abs($lumaOffSpring - $lumaOff) -lt 1.0) 'season-selector: no seasonal backdrop is drawn while seasonal effects are off' ("luma=$lumaOffSpring baseline=$lumaOff")

        $planFxOff = Get-LauncherPlanJson -ExePath $Exe -StoreRoot $Store
        $fxOffEnvOk = ($null -ne $planFxOff) -and ($planFxOff.Env.SUSPICION_SEASONAL_FX -eq '0') -and ($planFxOff.Env.SUSPICION_SEASON -eq 'spring')
        Assert-True $fxOffEnvOk 'season-selector: --plan --json propagates SeasonalFx=false as SUSPICION_SEASONAL_FX=0 with pinned spring' ("season=$($planFxOff.Env.SUSPICION_SEASON) fx=$($planFxOff.Env.SUSPICION_SEASONAL_FX)")

        # Re-enable seasonal effects: the pinned spring palette and trim come back.
        Click-At $proc.Shell $geom.SeasonalToggleX $geom.SeasonalToggleY
        $fxOn = Wait-JsonField -Path $jsonPath -Field 'SeasonalFx' -Expected $true -TimeoutMs 2500
        Assert-True $fxOn 'season-selector: seasonal toggle re-enables SeasonalFx=true' ("SeasonalFx=" + (Read-JsonRetry $jsonPath).SeasonalFx)
        Start-Sleep -Milliseconds 600
        $shotOnSpring = Save-Shot $proc.Main 'season-selector-on-spring.png'
        $lumaOnSpring = Get-ShotEdgeLuma $shotOnSpring.Path
        Assert-True (($shotOnSpring.Hash -ne $shotOffB.Hash) -and ($lumaOnSpring -gt ($lumaOff + 3.0))) 'season-selector: re-enabled seasonal effects restore the pinned spring trim' ("luma=$lumaOnSpring baseline=$lumaOff")
        Assert-True (Test-Alive $proc) 'season-selector: launcher alive after season-selector scenario'
    } catch {
        Fail 'season-selector: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: scanner (Saves page File scanner: Quick / Full / Open folder / Open zip / Cancel / Clear)
# ---------------------------------------------------------------------------
function Invoke-Scanner {
    Write-Host '--- scenario: scanner ---'
    $jsonPath = $null
    # Saves page geometry at 1360x880 (PagesLibrary.DrawSaves):
    # right card File scanner: xi=(878.1,418,433.9,394); buttons y=464 h=34 w=102.475
    #   quick centre (929.3,481), full (1031.8,481), folder (1134.3,481), zip (1236.8,481)
    #   clear rect (1248.1,503,64,24) -> centre (1280,515)
    $quickX = 929; $fullX = 1032; $folderX = 1134; $zipX = 1237; $btnY = 481
    $clearX = 1280; $clearY = 515

    # ---- Process 1: store scans (Quick, Clear, Full cancel, Full done) ----
    Reset-Store -Root $Store -LastPage 'saves' -Static
    $fx = New-ScannerFixtures $Store
    $bulk = New-ScannerBulk (Join-Path $Store 'data')
    $titleBefore = Get-TreeSnapshot $fx.TitleDir
    $bulkCountBefore = @(Get-ChildItem -LiteralPath $bulk -Recurse -File).Count
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'saves'
        if ($null -eq $proc) { Fail 'scanner: launcher starts on Saves' 'no main window within 20s'; return }
        Pass 'scanner: launcher starts on Saves'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'scanner: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'scanner: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"
        Start-Sleep -Milliseconds 650
        $shotIdle = Save-Shot $proc.Main 'scanner-idle.png'
        Assert-True ((Test-Alive $proc) -and ($shotIdle.Colors -gt 8)) 'scanner: Saves page paints the File scanner card' ("colors=$($shotIdle.Colors)")
        Assert-True ((Get-ScanStatusFromShot $shotIdle.Path) -eq 'idle') 'scanner: card header starts IDLE' ("status=$(Get-ScanStatusFromShot $shotIdle.Path)")

        # Quick scan on the seeded store (slot 0009000000000001).
        Click-At $proc.Shell $quickX $btnY
        $stQuick = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotQuick = Save-Shot $proc.Main 'scanner-quick.png'
        Assert-True ($stQuick -eq 'done') 'scanner: Quick scan reaches DONE · QUICK' "status=$stQuick"
        Assert-True ($shotQuick.Hash -ne $shotIdle.Hash) 'scanner: Quick scan results repaint the Saves page' 'screenshot unchanged after quick scan'
        Assert-True ((Get-ScanStatusFromShot $shotQuick.Path) -eq 'done') 'scanner: DONE pill is green after Quick scan' ("status=$(Get-ScanStatusFromShot $shotQuick.Path)")
        Assert-True ((Get-ScanRowAccentCount $shotQuick.Path) -gt 4) 'scanner: Quick scan lists save rows in the store' ("accentPixels=$(Get-ScanRowAccentCount $shotQuick.Path)")
        $titleAfterQuick = Get-TreeSnapshot $fx.TitleDir
        Assert-True ($titleAfterQuick -eq $titleBefore) 'scanner: Quick scan leaves the store data byte-identical' 'store data changed during quick scan'

        # Clear -> back to Idle with the same static frame. Wait past the 0.52 s
        # click ripple so the comparison is against the settled idle paint.
        Click-At $proc.Shell $clearX $clearY
        Start-Sleep -Milliseconds 950
        $shotClear = Save-Shot $proc.Main 'scanner-clear.png'
        Assert-True ((Get-ScanStatusFromShot $shotClear.Path) -eq 'idle') 'scanner: Clear returns the card to IDLE' ("status=$(Get-ScanStatusFromShot $shotClear.Path)")
        Assert-True ($shotClear.Hash -eq $shotIdle.Hash) 'scanner: Clear restores the empty IDLE frame' 'frame differs from initial idle capture'

        # Cancel during Full: Full kicks off over the 30k bulk fixtures, Cancel takes the
        # first button slot while running (same rect as Quick).
        Click-At $proc.Shell $fullX $btnY
        # Tap lands in the message queue right behind the Full click's mouse-up,
        # before the worker's progress posts pile up, so Cancel hits the running map.
        [SClick]::Tap($proc.Shell, $quickX, $btnY)
        $stCancel = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotCancel = Save-Shot $proc.Main 'scanner-cancel.png'
        Assert-True ($stCancel -eq 'cancelled') 'scanner: Cancel during Full ends CANCELLED' "status=$stCancel"
        Assert-True ((Get-ScanStatusFromShot $shotCancel.Path) -eq 'cancelled') 'scanner: CANCELLED pill is amber' ("status=$(Get-ScanStatusFromShot $shotCancel.Path)")
        Assert-True ($shotCancel.Hash -ne $shotIdle.Hash) 'scanner: cancelled scan keeps its partial view' 'cancelled frame identical to idle'
        Assert-True (Test-Alive $proc) 'scanner: launcher alive after cancelling a Full scan'
        $titleAfterCancel = Get-TreeSnapshot $fx.TitleDir
        Assert-True ($titleAfterCancel -eq $titleBefore) 'scanner: cancelled Full scan leaves the store data byte-identical' 'store data changed during cancelled scan'

        # Clear, then a complete Full scan.
        Click-At $proc.Shell $clearX $clearY
        Start-Sleep -Milliseconds 300
        Click-At $proc.Shell $fullX $btnY
        $stFull = Wait-ScanFinal $proc.Shell 15000
        Start-Sleep -Milliseconds 200
        $shotFull = Save-Shot $proc.Main 'scanner-full.png'
        Assert-True ($stFull -eq 'done') 'scanner: Full scan reaches DONE · FULL' "status=$stFull"
        Assert-True ((Get-ScanStatusFromShot $shotFull.Path) -eq 'done') 'scanner: DONE pill is green after Full scan' ("status=$(Get-ScanStatusFromShot $shotFull.Path)")
        Assert-True ($shotFull.Hash -ne $shotQuick.Hash) 'scanner: Full scan covers more than Quick (distinct result frame)' 'full frame identical to quick frame'
        $titleAfterFull = Get-TreeSnapshot $fx.TitleDir
        $bulkCountAfter = @(Get-ChildItem -LiteralPath $bulk -Recurse -File).Count
        Assert-True ($titleAfterFull -eq $titleBefore -and $bulkCountAfter -eq $bulkCountBefore) 'scanner: Full scan is read-only across store data and bulk fixtures' "titleSame=$($titleAfterFull -eq $titleBefore) bulk=$bulkCountAfter/$bulkCountBefore"
        Assert-True (Test-Alive $proc) 'scanner: launcher alive after full scan scenario'
    } catch {
        Fail 'scanner: store scans unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 2: Open folder via SUSPICION_SCAN_DIALOG_PATH ----
    Reset-Store -Root $Store -LastPage 'saves' -Static
    $fx = New-ScannerFixtures $Store
    $folderBefore = Get-TreeSnapshot $fx.Folder
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'saves' -ExtraEnv @{ SUSPICION_SCAN_DIALOG_PATH = $fx.Folder }
        if ($null -eq $proc) { Fail 'scanner: launcher starts for folder scan' 'no window within 20s'; return }
        Start-Sleep -Milliseconds 650
        $shotFolderIdle = Save-Shot $proc.Main 'scanner-folder-idle.png'
        Click-At $proc.Shell $folderX $btnY
        $stFolder = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotFolder = Save-Shot $proc.Main 'scanner-folder.png'
        Assert-True ($stFolder -eq 'done') 'scanner: Open folder scan reaches DONE · FOLDER' "status=$stFolder"
        Assert-True ($shotFolder.Hash -ne $shotFolderIdle.Hash) 'scanner: folder scan results repaint the Saves page' 'screenshot unchanged after folder scan'
        Assert-True ((Get-ScanStatusFromShot $shotFolder.Path) -eq 'done') 'scanner: DONE pill is green after folder scan' ("status=$(Get-ScanStatusFromShot $shotFolder.Path)")
        Assert-True ((Get-TreeSnapshot $fx.Folder) -eq $folderBefore) 'scanner: folder scan leaves the picked folder byte-identical' 'picked folder changed during scan'
        Click-At $proc.Shell $clearX $clearY
        Start-Sleep -Milliseconds 300
        Assert-True ((Get-ScanStatusFromShot (Save-Shot $proc.Main 'scanner-folder-clear.png').Path) -eq 'idle') 'scanner: Clear resets after folder scan' 'status not idle after clear'
    } catch {
        Fail 'scanner: folder scan unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 3: Open folder on an empty directory ----
    Reset-Store -Root $Store -LastPage 'saves' -Static
    $fx = New-ScannerFixtures $Store
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'saves' -ExtraEnv @{ SUSPICION_SCAN_DIALOG_PATH = $fx.Empty }
        if ($null -eq $proc) { Fail 'scanner: launcher starts for empty folder scan' 'no window within 20s'; return }
        Start-Sleep -Milliseconds 650
        $shotEmptyIdle = Save-Shot $proc.Main 'scanner-empty-idle.png'
        Click-At $proc.Shell $folderX $btnY
        $stEmpty = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotEmpty = Save-Shot $proc.Main 'scanner-empty.png'
        Assert-True ($stEmpty -eq 'done') 'scanner: empty folder scan reaches DONE with 0 saves and no crash' "status=$stEmpty"
        Assert-True ($shotEmpty.Hash -ne $shotEmptyIdle.Hash) 'scanner: empty folder scan repaints the result summary' 'screenshot unchanged after empty folder scan'
        Assert-True ((Test-Alive $proc) -and (@(Get-ChildItem -LiteralPath $fx.Empty -Recurse -Force).Count -eq 0)) 'scanner: empty folder scan writes nothing into the empty folder' 'empty folder no longer empty'
    } catch {
        Fail 'scanner: empty folder scan unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 4: Open zip via SUSPICION_SCAN_DIALOG_PATH ----
    Reset-Store -Root $Store -LastPage 'saves' -Static
    $fx = New-ScannerFixtures $Store
    $zipHashBefore = (Get-FileHash -LiteralPath $fx.Zip -Algorithm SHA256).Hash
    $fxRoot = Split-Path $fx.Zip -Parent
    $fxCountBefore = @(Get-ChildItem -LiteralPath $fxRoot -Recurse -Force).Count
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'saves' -ExtraEnv @{ SUSPICION_SCAN_DIALOG_PATH = $fx.Zip }
        if ($null -eq $proc) { Fail 'scanner: launcher starts for zip scan' 'no window within 20s'; return }
        Start-Sleep -Milliseconds 650
        $shotZipIdle = Save-Shot $proc.Main 'scanner-zip-idle.png'
        Click-At $proc.Shell $zipX $btnY
        $stZip = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotZip = Save-Shot $proc.Main 'scanner-zip.png'
        Assert-True ($stZip -eq 'done') 'scanner: Open zip scan reaches DONE · ZIP' "status=$stZip"
        Assert-True ((Get-ScanStatusFromShot $shotZip.Path) -eq 'done') 'scanner: DONE pill is green after zip scan' ("status=$(Get-ScanStatusFromShot $shotZip.Path)")
        Assert-True ($shotZip.Hash -ne $shotZipIdle.Hash) 'scanner: zip scan repaints the Saves page' 'screenshot unchanged after zip scan'
        Assert-True ((Get-ScanRowAccentCount $shotZip.Path) -gt 4) 'scanner: zip scan lists ZIP-tagged rows' ("accentPixels=$(Get-ScanRowAccentCount $shotZip.Path)")
        $fxCountAfter = @(Get-ChildItem -LiteralPath $fxRoot -Recurse -Force).Count
        $zipHashAfter = (Get-FileHash -LiteralPath $fx.Zip -Algorithm SHA256).Hash
        Assert-True (($fxCountAfter -eq $fxCountBefore) -and ($zipHashAfter -eq $zipHashBefore)) 'scanner: zip scan extracts nothing and leaves the archive untouched' "entries=$fxCountAfter/$fxCountBefore zipSame=$($zipHashAfter -eq $zipHashBefore)"
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $fxRoot 'saves'))) 'scanner: no saves directory is extracted beside the zip' 'found extracted saves directory'
    } catch {
        Fail 'scanner: zip scan unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 5: corrupt zip -> FAILED, no crash ----
    Reset-Store -Root $Store -LastPage 'saves' -Static
    $fx = New-ScannerFixtures $Store
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'saves' -ExtraEnv @{ SUSPICION_SCAN_DIALOG_PATH = $fx.BadZip }
        if ($null -eq $proc) { Fail 'scanner: launcher starts for corrupt zip scan' 'no window within 20s'; return }
        Start-Sleep -Milliseconds 650
        $shotBadIdle = Save-Shot $proc.Main 'scanner-badzip-idle.png'
        Click-At $proc.Shell $zipX $btnY
        $stBad = Wait-ScanFinal $proc.Shell 8000
        Start-Sleep -Milliseconds 200
        $shotBad = Save-Shot $proc.Main 'scanner-badzip.png'
        Assert-True ($stBad -eq 'failed') 'scanner: corrupt zip ends FAILED' "status=$stBad"
        Assert-True ((Get-ScanStatusFromShot $shotBad.Path) -eq 'failed') 'scanner: FAILED pill is rose' ("status=$(Get-ScanStatusFromShot $shotBad.Path)")
        Assert-True (($shotBad.Hash -ne $shotBadIdle.Hash) -and (Test-Alive $proc)) 'scanner: corrupt zip shows the error state and keeps the launcher alive' 'launcher crashed or frame unchanged'
        Click-At $proc.Shell $clearX $clearY
        Start-Sleep -Milliseconds 300
        $shotBadClear = Save-Shot $proc.Main 'scanner-badzip-clear.png'
        Assert-True ((Get-ScanStatusFromShot $shotBadClear.Path) -eq 'idle') 'scanner: Clear resets after a failed scan' ("status=$(Get-ScanStatusFromShot $shotBadClear.Path)")
    } catch {
        Fail 'scanner: corrupt zip scan unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: music (offline online-music UI: source chips, URL field, status,
# Spotify account/Client ID, local playback unaffected, lazy WebView2 host)
# ---------------------------------------------------------------------------
function Invoke-Music {
    Write-Host '--- scenario: music ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $webviewDir = Join-Path $Store 'music\webview2'
    $webDir = Join-Path $Store 'music\web'

    # ---- Process 1: cold start with MusicSource=local (B1) + source chips ----
    Reset-Store -Root $Store -LastPage 'home' -Static
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'music: launcher starts on Home (local cold start)' 'no main window within 20s'; return }
        Pass 'music: launcher starts on Home (local cold start)'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'music: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'music: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"
        Start-Sleep -Milliseconds 900

        # B1: MusicSource=local cold start must not touch WebView2 or copy web assets.
        Assert-True (-not (Test-Path -LiteralPath $webviewDir)) 'music: cold start with MusicSource=local does not create music\webview2' 'webview2 directory exists after cold start'
        Assert-True (-not (Test-Path -LiteralPath $webDir)) 'music: cold start with MusicSource=local does not create music\web' 'music\web exists after cold start'
        $kids = Get-ChildProcessNames $proc.Pid
        Assert-True (-not (Test-WebView2Child $proc.Pid)) 'music: cold start with MusicSource=local spawns no msedgewebview2 child process' ("children=" + ($kids -join ','))

        $shotClosed = Save-Shot $proc.Main 'music-00-local-closed.png'
        Assert-True ((Test-Alive $proc) -and ($shotClosed.Colors -gt 8)) 'music: Home page painted before opening the music box' ("colors=$($shotClosed.Colors)")

        # Open the music box from the sidebar music key (music:key rect (14,716,200,36)).
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 600
        $shotOpen = Save-Shot $proc.Main 'music-01-local-open.png'
        Assert-True ($shotOpen.Hash -ne $shotClosed.Hash) 'music: sidebar music key opens the music box' 'screenshot unchanged after music key click'
        $layLocal = Get-MusicLayout
        $chipsTop = [int][Math]::Round($layLocal.ChipsRectY)
        $chipsBottom = $chipsTop + 25
        $dLocal = Get-ShotRectDiffCount $shotClosed.Path $shotOpen.Path 32 $chipsTop 120 $chipsBottom
        $dSc = Get-ShotRectDiffCount $shotClosed.Path $shotOpen.Path 127 $chipsTop 215 $chipsBottom
        $dSp = Get-ShotRectDiffCount $shotClosed.Path $shotOpen.Path 222 $chipsTop 310 $chipsBottom
        Assert-True (($dLocal -gt 24) -and ($dSc -gt 24) -and ($dSp -gt 24)) 'music: three source chips (Local | SoundCloud | Spotify) are drawn in the open box' "diff local=$dLocal sc=$dSc spotify=$dSp chipsY=$chipsTop"
        Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-WebView2Child $proc.Pid))) 'music: opening the box on Local keeps the WebView2 host unmade' 'webview2 appeared when opening the box on Local'

        # music:panel swallow: a blank pixel inside the panel must not dismiss the box or navigate.
        $blankX = 300
        $blankY = [int][Math]::Round($layLocal.PanelBottom - 6)
        Click-At $proc.Shell $blankX $blankY
        Start-Sleep -Milliseconds 950
        $shotBlank = Save-Shot $proc.Main 'music-02-local-blank.png'
        Assert-True ($shotBlank.Hash -eq $shotOpen.Hash) 'music: clicking blank panel padding is swallowed and leaves the box open' 'frame changed after blank panel click'
        Assert-True ((Get-LastPage $jsonPath) -eq 'home') 'music: blank panel click does not fall through to sidebar/page' ("LastPage='$(Get-LastPage $jsonPath)'")

        # Local "Choose song" opens the native picker; cancel it cleanly.
        Click-At $proc.Shell 172 ([int][Math]::Round($layLocal.ClearCenterY))
        $dlg = [IntPtr]::Zero
        $swDlg = [System.Diagnostics.Stopwatch]::StartNew()
        while ($swDlg.ElapsedMilliseconds -lt 4000) {
            $dlg = [SClick]::FindDialog([uint32]$proc.Pid)
            if ($dlg -ne [IntPtr]::Zero) { break }
            Start-Sleep -Milliseconds 120
        }
        Assert-True ($dlg -ne [IntPtr]::Zero) 'music: Local Choose song opens the native picker' 'no #32770 dialog within 4s'
        if ($dlg -ne [IntPtr]::Zero) {
            [SClick]::PostMessage($dlg, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
            $gone = $false
            $swGone = [System.Diagnostics.Stopwatch]::StartNew()
            while ($swGone.ElapsedMilliseconds -lt 3000) {
                if ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) { $gone = $true; break }
                Start-Sleep -Milliseconds 100
            }
            Assert-True $gone 'music: cancelling the Local picker (WM_CLOSE) returns to the launcher' 'dialog still open'
        }
        # The #32770 window can vanish before ShowDialog returns and re-enables the owner;
        # wait for the main window to accept input again before the next click.
        $swEnable = [System.Diagnostics.Stopwatch]::StartNew()
        while ($swEnable.ElapsedMilliseconds -lt 2500 -and (-not [SClick]::IsWindowEnabled($proc.Main))) { Start-Sleep -Milliseconds 60 }
        Start-Sleep -Milliseconds 220
        Assert-True (Test-Alive $proc) 'music: launcher alive after Local picker cancel'

        # Toggle the box closed again via the music key and confirm the frame settles back.
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 950
        $shotClosedAgain = Save-Shot $proc.Main 'music-03-local-closed-again.png'
        $panelGoneDiff = Get-ShotRectDiffCount $shotClosed.Path $shotClosedAgain.Path 40 100 320 700
        Assert-True ($panelGoneDiff -lt 40) 'music: music key toggles the box closed again' "diff=$panelGoneDiff"
        Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-WebView2Child $proc.Pid))) 'music: Local session never creates music\webview2' 'webview2 appeared in Local session'
    } catch {
        Fail 'music: local cold-start phase unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 2: Local song + auto-start + Local controls ----
    Reset-Store -Root $Store -LastPage 'home' -Static
    $jsonSeed = [System.IO.File]::ReadAllText($jsonPath)
    [System.IO.File]::WriteAllText($jsonPath, $jsonSeed.Replace('"MusicAutoStart": false', '"MusicAutoStart": true'), (New-Object System.Text.UTF8Encoding($false)))
    New-UnitWav (Join-Path $Store 'music\ui-local-test.wav')
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'music: launcher starts with local song + MusicAutoStart=true' 'no main window within 20s'; return }
        Start-Sleep -Milliseconds 1500
        Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-WebView2Child $proc.Pid)) -and (Test-Alive $proc)) 'music: local auto-start does not create music\webview2 or spawn msedgewebview2' 'webview2 started on local auto-start'
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 700
        $laySong = Get-MusicLayout -LocalSong -HasTrack
        $shotSong = Save-Shot $proc.Main 'music-04-local-song-open.png'
        Assert-True ((Test-Alive $proc) -and ($shotSong.Colors -gt 8)) 'music: Local song music box paints' ("colors=$($shotSong.Colors)")

        # Volume + control.
        $volBefore = [double](Read-JsonRetry $jsonPath).MusicVolume
        Click-At $proc.Shell $laySong.VolumePlusX ([int][Math]::Round($laySong.VolumePlusY))
        $volOk = Wait-JsonCustom $jsonPath { param($j) [double]$j.MusicVolume -gt ($volBefore + 0.03) } 2500
        Assert-True $volOk 'music: local Volume + control increases MusicVolume in launcher.json' ("before=$volBefore after=$((Read-JsonRetry $jsonPath).MusicVolume)")

        # Auto-start toggle (flip back to false).
        Click-At $proc.Shell $laySong.AutoCenterX ([int][Math]::Round($laySong.AutoCenterY))
        $autoOk = Wait-JsonField -Path $jsonPath -Field 'MusicAutoStart' -Expected $false -TimeoutMs 2500
        Assert-True $autoOk 'music: local Auto-start toggle persists MusicAutoStart=false' ("MusicAutoStart=$((Read-JsonRetry $jsonPath).MusicAutoStart)")

        # Start-at overlay TextBox commits to music\start.txt.
        Click-At $proc.Shell $laySong.StartFieldX ([int][Math]::Round($laySong.StartFieldY))
        Start-Sleep -Milliseconds 250
        $startEdit = [SClick]::FindVisibleEdit($proc.Shell)
        Assert-True ($startEdit -ne [IntPtr]::Zero) 'music: Local Start-at overlay TextBox appears on click' ("edits=" + [SClick]::EditInfo($proc.Shell))
        if ($startEdit -ne [IntPtr]::Zero) {
            # The overlay TextBox is a real child window; click it directly so it takes focus.
            [SClick]::Click($startEdit, 12, 10)
            Start-Sleep -Milliseconds 180
            [SClick]::SetEditText($startEdit, '0:01')
            Start-Sleep -Milliseconds 100
            [SClick]::KeyDownUp($startEdit, 0x0D)
            $startOk = Wait-TextRegex (Join-Path $Store 'music\start.txt') '^\s*1\s*$' 3000
            Assert-True $startOk 'music: Local Start-at 0:01 writes 1 to music\start.txt' 'start.txt missing or not 1'
        }
        Assert-True (Test-Alive $proc) 'music: launcher alive after Local controls'
    } catch {
        Fail 'music: local controls phase unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # ---- Process 3: online chips, URL field, validation, offline load, Escape, outside click, Clear link ----
    Reset-Store -Root $Store -LastPage 'home' -Static
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'music: launcher starts for online-source phase' 'no main window within 20s'; return }
        Start-Sleep -Milliseconds 650
        Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-WebView2Child $proc.Pid))) 'music: online-source phase starts cold with no webview2' 'webview2 present before opening box'

        # Open box, click SoundCloud chip by drawn coordinates.
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 600
        $layLocal = Get-MusicLayout
        Click-At $proc.Shell ([int][Math]::Round($layLocal.ChipScX)) ([int][Math]::Round($layLocal.ChipScY))
        $scOk = Wait-JsonField -Path $jsonPath -Field 'MusicSource' -Expected 'soundcloud' -TimeoutMs 3000
        Assert-True $scOk 'music: clicking the SoundCloud chip persists MusicSource=soundcloud' ("MusicSource=$((Read-JsonRetry $jsonPath).MusicSource)")
        Assert-True (Test-Alive $proc) 'music: launcher alive after selecting SoundCloud'

        # First online selection lazily creates the host (webview2 profile + web assets) or shows the runtime error status.
        $hostSeen = $false
        $runtimeError = $false
        $swHost = [System.Diagnostics.Stopwatch]::StartNew()
        while ($swHost.ElapsedMilliseconds -lt 15000) {
            if (Test-Path -LiteralPath $webviewDir) { $hostSeen = $true; break }
            $probe = Save-Shot $proc.Main '_music-host-probe.png'
            $null = $script:ShotPaths.Remove($probe.Path)
            $amber = Get-ShotPanelAmberCount $probe.Path 230 420
            Remove-Item -LiteralPath $probe.Path -Force -ErrorAction SilentlyContinue
            if ($amber -gt 4) { $runtimeError = $true; break }
            if (-not (Test-Alive $proc)) { break }
            Start-Sleep -Milliseconds 350
        }
        Assert-True (Test-Alive $proc) 'music: launcher alive after first online chip selection'
        Assert-True ($hostSeen -or $runtimeError) 'music: first online selection either creates music\webview2 or shows a graceful runtime status' "hostSeen=$hostSeen runtimeError=$runtimeError"
        if ($hostSeen) {
            $htmlOk = Test-Path -LiteralPath (Join-Path $webDir 'music.html')
            $jsOk = Test-Path -LiteralPath (Join-Path $webDir 'music.js')
            Assert-True ($htmlOk -and $jsOk) 'music: first host creation copies music\web\music.html and music.js' "html=$htmlOk js=$jsOk"
        }

        # Click Local chip: y=353 lies inside the chip row whether or not a status row is present
        # (status row shifts the bottom-anchored panel up 24px; chip rows are 328..354 and 352..378).
        Click-At $proc.Shell ([int][Math]::Round($layLocal.ChipLocalX)) 353
        $localBackOk = Wait-JsonField -Path $jsonPath -Field 'MusicSource' -Expected 'local' -TimeoutMs 3000
        Assert-True $localBackOk 'music: clicking the Local chip switches back and persists MusicSource=local' ("MusicSource=$((Read-JsonRetry $jsonPath).MusicSource)")

        # Back to SoundCloud for the URL field flow. Retry clicks if the hit map has not
        # rebuilt yet after Local (the panel grows and chips move down 44px when status clears).
        $scOk2 = $false
        for ($scTry = 0; $scTry -lt 6 -and -not $scOk2; $scTry++) {
            Click-At $proc.Shell ([int][Math]::Round($layLocal.ChipScX)) ([int][Math]::Round($layLocal.ChipScY))
            $scOk2 = Wait-JsonField -Path $jsonPath -Field 'MusicSource' -Expected 'soundcloud' -TimeoutMs 700
        }
        Assert-True $scOk2 'music: SoundCloud chip selectable again after Local' ("MusicSource=$((Read-JsonRetry $jsonPath).MusicSource)")
        Start-Sleep -Milliseconds 500
        $shotOnline = Save-Shot $proc.Main 'music-10-soundcloud-online.png'
        Assert-True ((Test-Alive $proc) -and ($shotOnline.Colors -gt 8)) 'music: SoundCloud online box paints' ("colors=$($shotOnline.Colors)")

        # URL field: the real child TextBox sits inside the field in every status layout; derive
        # click points from the live edit rect so status-row shifts cannot desync the harness.
        $urlEdits = @(Get-VisibleEditCenters $proc.Shell)
        if ($urlEdits.Count -eq 0) {
            $laySc = Get-MusicLayout -Online
            Click-At $proc.Shell ([int][Math]::Round($laySc.UrlCenterX)) ([int][Math]::Round($laySc.UrlCenterY))
            Start-Sleep -Milliseconds 250
            $urlEdits = @(Get-VisibleEditCenters $proc.Shell)
        }
        Assert-True ($urlEdits.Count -ge 1) 'music: SoundCloud online box shows the real URL child TextBox' ("edits=" + [SClick]::EditInfo($proc.Shell))
        if ($urlEdits.Count -ge 1) {
            Click-At $proc.Shell $urlEdits[0].X $urlEdits[0].Y
            Start-Sleep -Milliseconds 180
        }
        $urlEdit = [SClick]::FindVisibleEdit($proc.Shell)

        $invalidUrls = @('not a url', 'javascript:alert(1)', 'http://soundcloud.com/x', 'https://evil.example/track/abc')
        $invalidIdx = 0
        foreach ($bad in $invalidUrls) {
            if ($urlEdit -eq [IntPtr]::Zero) { break }
            if ($invalidIdx -gt 0) {
                # Re-click the URL field at its live position after the status row shifted the panel.
                $curEdits = @(Get-VisibleEditCenters $proc.Shell)
                if ($curEdits.Count -ge 1) {
                    Click-At $proc.Shell $curEdits[0].X $curEdits[0].Y
                    Start-Sleep -Milliseconds 160
                    $urlEdit = [SClick]::FindVisibleEdit($proc.Shell)
                }
            }
            [SClick]::SetEditText($urlEdit, $bad)
            Start-Sleep -Milliseconds 100
            [SClick]::KeyDownUp($urlEdit, 0x0D)
            Start-Sleep -Milliseconds 420
            $jBad = Read-JsonRetry $jsonPath
            $rawBad = Read-TextRetry $jsonPath
            $badDiag = "url='$($jBad.MusicExternalUrlSoundCloud)' source='$($jBad.MusicSource)' jsonNull=$($null -eq $jBad) readErr='$script:LastReadErr' rawLen=$(if ($null -ne $rawBad) { $rawBad.Length } else { -1 }) raw='$(if ($null -ne $rawBad) { $rawBad.Substring(0, [Math]::Min(90, $rawBad.Length)).Replace("`r", ' ').Replace("`n", ' ') } else { '<null>' })'"
            $urlStillNull = ($null -ne $jBad) -and ([string]$jBad.MusicExternalUrlSoundCloud -eq '') -and ([string]$jBad.MusicSource -eq 'soundcloud')
            Assert-True $urlStillNull "music: invalid URL '$bad' rejected without persisting" $badDiag
            $shotBad = Save-Shot $proc.Main ("music-11-invalid-{0}.png" -f $invalidIdx)
            $amberBad = Get-ShotPanelAmberCount $shotBad.Path 230 420
            Assert-True ($amberBad -gt 4) "music: invalid URL '$bad' shows the amber error status line" ("amberPixels=$amberBad")
            Assert-True (Test-Alive $proc) "music: launcher alive after invalid URL '$bad'"
            $invalidIdx++
        }

        # Valid SoundCloud URL offline: persists, host attempts load, status shows a graceful error, no crash.
        $validUrl = 'https://soundcloud.com/artist/track'
        $curEdits = @(Get-VisibleEditCenters $proc.Shell)
        if ($curEdits.Count -ge 1) {
            Click-At $proc.Shell $curEdits[0].X $curEdits[0].Y
            Start-Sleep -Milliseconds 160
        }
        $urlEdit = [SClick]::FindVisibleEdit($proc.Shell)
        Assert-True ($urlEdit -ne [IntPtr]::Zero) 'music: URL TextBox still visible after rejected inputs' ("edits=" + [SClick]::EditInfo($proc.Shell))
        if ($urlEdit -ne [IntPtr]::Zero) {
            [SClick]::SetEditText($urlEdit, $validUrl)
            Start-Sleep -Milliseconds 100
            [SClick]::KeyDownUp($urlEdit, 0x0D)
        }
        $persistOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.MusicExternalUrlSoundCloud) -match 'soundcloud\.com/artist/track' } 3000
        Assert-True $persistOk 'music: valid SoundCloud URL persists to MusicExternalUrlSoundCloud' ("url='$((Read-JsonRetry $jsonPath).MusicExternalUrlSoundCloud)'")
        $persistedUrl = [string](Read-JsonRetry $jsonPath).MusicExternalUrlSoundCloud

        # Status row for the loaded URL sits at y 292..310 (panel top 184 with status). Poll that band for amber.
        $statusSeen = Wait-ShotPanelAmber $proc.Main 286 314 5000 4
        if (-not $statusSeen.Found) {
            $statusSeen = Wait-ShotPanelAmber $proc.Main 286 314 25000 4
        }
        Assert-True $statusSeen.Found 'music: valid SoundCloud URL offline ends in a visible error status line' ("amberPixels=$($statusSeen.Count)")
        Assert-True (Test-Alive $proc) 'music: launcher alive after offline SoundCloud load attempt'
        Start-Sleep -Milliseconds 600
        $shotLoaded = Save-Shot $proc.Main 'music-12-soundcloud-loaded.png'

        # Escape restores the persisted URL text without changing the store.
        $layLoaded = Get-MusicLayout -Online -HasTrack -HasStatus
        $curEdits = @(Get-VisibleEditCenters $proc.Shell)
        if ($curEdits.Count -ge 1) {
            Click-At $proc.Shell $curEdits[0].X $curEdits[0].Y
            Start-Sleep -Milliseconds 200
        }
        $urlEdit = [SClick]::FindVisibleEdit($proc.Shell)
        Assert-True ($urlEdit -ne [IntPtr]::Zero) 'music: URL TextBox re-focuses after load' ("edits=" + [SClick]::EditInfo($proc.Shell))
        if ($urlEdit -ne [IntPtr]::Zero) {
            [SClick]::SetEditText($urlEdit, 'https://soundcloud.com/other/edited')
            Start-Sleep -Milliseconds 100
            $typedBack = [SClick]::EditText($urlEdit)
            Assert-True ($typedBack -eq 'https://soundcloud.com/other/edited') 'music: URL TextBox accepts typed text' ("text='$typedBack'")
            [SClick]::KeyDownUp($urlEdit, 0x1B)
            Start-Sleep -Milliseconds 280
            $afterEsc = [SClick]::EditText($urlEdit)
            Assert-True ($afterEsc -eq $persistedUrl) 'music: Escape restores the persisted URL text in the field' ("text='$afterEsc' expected='$persistedUrl'")
            $jEsc = Read-JsonRetry $jsonPath
            Assert-True ([string]$jEsc.MusicExternalUrlSoundCloud -eq $persistedUrl) 'music: Escape leaves the persisted URL unchanged' ("url='$($jEsc.MusicExternalUrlSoundCloud)'")
            Assert-True ([SClick]::IsWindowVisible($urlEdit)) 'music: Escape keeps the URL TextBox visible' 'edit hidden after Escape'
        }

        # Outside click dismisses the box and hides the URL TextBox (no ghost focus).
        Click-At $proc.Shell 700 300
        Start-Sleep -Milliseconds 500
        Assert-True ([SClick]::FindVisibleEdit($proc.Shell) -eq [IntPtr]::Zero) 'music: outside click closes the music box and hides the URL TextBox' ("edits=" + [SClick]::EditInfo($proc.Shell))
        $shotOutside = Save-Shot $proc.Main 'music-13-outside-closed.png'
        Assert-True ((Get-ShotRectDiffCount $shotLoaded.Path $shotOutside.Path 20 120 324 700) -gt 200) 'music: outside click removes the music box from the frame' 'panel region unchanged after outside click'
        $jOut = Read-JsonRetry $jsonPath
        Assert-True (([string]$jOut.MusicSource -eq 'soundcloud') -and ([string]$jOut.MusicExternalUrlSoundCloud -eq $persistedUrl)) 'music: outside click keeps MusicSource and persisted URL' ("source='$($jOut.MusicSource)' url='$($jOut.MusicExternalUrlSoundCloud)'")

        # Reopen: same source/URL restored, URL TextBox visible again.
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 650
        $urlEditReopen = [SClick]::FindVisibleEdit($proc.Shell)
        Assert-True ($urlEditReopen -ne [IntPtr]::Zero) 'music: reopening the box restores the online URL field for SoundCloud' ("edits=" + [SClick]::EditInfo($proc.Shell))
        if ($urlEditReopen -ne [IntPtr]::Zero) {
            $reopenText = [SClick]::EditText($urlEditReopen)
            Assert-True ($reopenText -eq $persistedUrl) 'music: reopening restores the persisted URL in the field' ("text='$reopenText' expected='$persistedUrl'")
        }
        $shotReopen = Save-Shot $proc.Main 'music-14-reopened.png'

        # Clear link resets the persisted URL (button is bottom-anchored: centre (172, 583)).
        $clearCx = [int][Math]::Round($layLoaded.ClearCenterX)
        $clearCy = [int][Math]::Round($layLoaded.ClearCenterY)
        Click-At $proc.Shell $clearCx $clearCy
        $clearOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.MusicExternalUrlSoundCloud -eq '') -and ([string]$j.MusicSource -eq 'soundcloud') } 3000
        Assert-True $clearOk 'music: Clear link resets MusicExternalUrlSoundCloud and keeps MusicSource=soundcloud' ("url='$((Read-JsonRetry $jsonPath).MusicExternalUrlSoundCloud)' source='$((Read-JsonRetry $jsonPath).MusicSource)'")
        Start-Sleep -Milliseconds 550
        $shotCleared = Save-Shot $proc.Main 'music-15-cleared.png'
        Assert-True ((Get-ShotRectDiffCount $shotReopen.Path $shotCleared.Path 20 100 324 700) -gt 150) 'music: Clear link repaints the box back to the empty online state' 'frame unchanged after Clear link'
        Assert-True (Test-Alive $proc) 'music: launcher alive after Clear link'

        # Spotify chip persists MusicSource=spotify.
        $layCleared = Get-MusicLayout -Online
        Click-At $proc.Shell ([int][Math]::Round($layCleared.ChipSpotifyX)) ([int][Math]::Round($layCleared.ChipSpotifyY))
        $spOk = Wait-JsonField -Path $jsonPath -Field 'MusicSource' -Expected 'spotify' -TimeoutMs 3000
        Assert-True $spOk 'music: clicking the Spotify chip persists MusicSource=spotify' ("MusicSource=$((Read-JsonRetry $jsonPath).MusicSource)")
        Start-Sleep -Milliseconds 700
        $shotSpotify = Save-Shot $proc.Main 'music-16-spotify.png'
        Assert-True ((Test-Alive $proc) -and ($shotSpotify.Colors -gt 8)) 'music: Spotify online box paints' ("colors=$($shotSpotify.Colors)")
    } catch {
        Fail 'music: online-source phase unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# Music account card (slimepad-play-spotify-design.md §C1/C5/C7 rev2) test helpers.
function New-MusicEnv {
    param([string]$Stub = 'premium', [string]$ClientId = '', [string]$HostMode = 'off')
    return @{
        SUSPICION_MUSIC_HOST = $HostMode
        SUSPICION_SPOTIFY_AUTH_STUB = $Stub
        SUSPICION_SPOTIFY_CLIENT_ID = $ClientId
    }
}

function Open-SpotifyBox {
    param([object]$Proc, [switch]$SeededSpotify, [switch]$Expanded)
    # Retry the whole open sequence: the first posted click can miss while the shell is still warming up,
    # and a foreground app can swallow the music key. A successful attempt ends with a visible TextBox.
    for ($try = 0; $try -lt 4; $try++) {
        [SClick]::ForceForeground($Proc.Main) | Out-Null
        Start-Sleep -Milliseconds 120
        Click-At $Proc.Shell 114 734
        Start-Sleep -Milliseconds 750
        if (-not $SeededSpotify) {
            $layLocal = Get-MusicLayout
            Click-At $Proc.Shell ([int][Math]::Round($layLocal.ChipSpotifyX)) ([int][Math]::Round($layLocal.ChipSpotifyY))
            Start-Sleep -Milliseconds 800
        }
        if (@([SClick]::ChildEdits($Proc.Shell, $true)).Count -gt 0) { break }
    }
    return (Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded:$Expanded)
}

function Ensure-MusicBoxOpen {
    param([object]$Proc, [switch]$SeededSpotify, [switch]$Expanded)
    # A posted click that lands outside the panel closes the box; reopen it via the music key
    # before acting on the card so a lost foreground beat never cascades into a fake state failure.
    if (@([SClick]::ChildEdits($Proc.Shell, $true)).Count -eq 0) {
        [SClick]::ForceForeground($Proc.Main) | Out-Null
        Start-Sleep -Milliseconds 120
        Open-SpotifyBox -Proc $Proc -SeededSpotify:$SeededSpotify -Expanded:$Expanded | Out-Null
    }
    return (Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded:$Expanded)
}

function Get-ShotBrightCount {
    param([string]$Path, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$MinLum = 140)
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    try {
        $n = 0
        for ($y = $Y0; $y -le $Y1; $y++) {
            for ($x = $X0; $x -le $X1; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $lum = 0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B
                if ($lum -ge $MinLum) { $n++ }
            }
        }
        return $n
    } finally {
        $bmp.Dispose()
    }
}

function Get-ShotCardLineRowCounts {
    param([string]$Path, [int[]]$Rows)
    $bmp = [System.Drawing.Bitmap]::FromFile($Path)
    try {
        $out = @{}
        foreach ($y in $Rows) {
            if ($y -lt 0 -or $y -ge $bmp.Height) { continue }
            $n = 0
            for ($x = 45; $x -le 300; $x++) {
                $c = $bmp.GetPixel($x, $y)
                if ($c.R -ge 14 -and $c.R -le 44 -and $c.G -ge 24 -and $c.G -le 58 -and $c.B -ge 42 -and $c.B -le 86 -and $c.B -gt $c.G -and $c.G -gt $c.R) { $n++ }
            }
            $out[$y] = $n
        }
        return $out
    } finally {
        $bmp.Dispose()
    }
}

function Assert-CardGeometry {
    param([string]$Shot, [double]$CardY, [int]$ExpectedH, [string]$Label)
    $cy = [int][Math]::Round($CardY)
    $wrongH = if ($ExpectedH -eq 130) { 166 } else { 130 }
    $topRows = @(($cy - 2)..($cy + 2))
    $botRows = @(($cy + $ExpectedH - 2)..($cy + $ExpectedH + 2))
    $wrongRows = @(($cy + $wrongH - 2)..($cy + $wrongH + 2))
    $all = @($topRows + $botRows + $wrongRows)
    $counts = Get-ShotCardLineRowCounts -Path $Shot -Rows $all
    $topMax = [int](($topRows | ForEach-Object { [int]$counts[$_] } | Measure-Object -Maximum).Maximum)
    $botMax = [int](($botRows | ForEach-Object { [int]$counts[$_] } | Measure-Object -Maximum).Maximum)
    $wrongMax = [int](($wrongRows | ForEach-Object { [int]$counts[$_] } | Measure-Object -Maximum).Maximum)
    Assert-True ($topMax -ge 200) "$Label card top border at y~$cy" "maxRowMatch=$topMax"
    Assert-True ($botMax -ge 200) "$Label card bottom border at y~$($cy + $ExpectedH) (h=$ExpectedH)" "maxRowMatch=$botMax"
    Assert-True ($wrongMax -lt 100) "$Label card has no border at alternate h=$wrongH" "maxRowMatch=$wrongMax"
}

$script:PillSpecs = @{
    'READY'        = @{ X0 = 272; X1 = 304; Wrong = 'CONNECTED';   R = 0x3F; G = 0xE7; B = 0xFF; Green = $false }
    'CONNECTED'    = @{ X0 = 253; X1 = 304; Wrong = 'READY';       R = 0x4C; G = 0xF0; B = 0xAE; Green = $true  }
    'CONNECTING'   = @{ X0 = 250; X1 = 304; Wrong = 'CONNECTED';   R = 0x3F; G = 0xE7; B = 0xFF; Green = $false }
    'LIMITED'      = @{ X0 = 264; X1 = 304; Wrong = 'CONNECTED';   R = 0xFF; G = 0xC9; B = 0x6E; Green = $false }
    'NO CLIENT ID' = @{ X0 = 247; X1 = 304; Wrong = 'READY';       R = 0xFF; G = 0xC9; B = 0x6E; Green = $false }
}

function Assert-PillCopy {
    param([string]$Shot, [double]$CardY, [string]$Pill, [string]$Label)
    $spec = $script:PillSpecs[$Pill]
    $cy = [int][Math]::Round($CardY)
    $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Pill -Wrong $spec.Wrong -X0 $spec.X0 -Y0 ($cy + 10) -X1 $spec.X1 -Y1 ($cy + 21) -Px 8 -Bold -Threshold 110
    $margin = if ($Pill -eq 'CONNECTING') { 0.04 } else { 0.06 }
    $iouOk = ($null -ne $m) -and ($m.ExpectedIou -ge 0.34) -and ($m.ExpectedIou -gt ($m.WrongIou + $margin))
    $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) ink=$($m.InkWidth)x$($m.InkHeight)" }
    Assert-True $iouOk "$Label pill copy reads '$Pill'" $detail
    $cnt = Get-ShotColorCount $Shot 210 ($cy + 6) 306 ($cy + 22) $spec.R $spec.G $spec.B 45
    $green = Get-ShotColorCount $Shot 210 ($cy + 6) 306 ($cy + 22) 0x4C 0xF0 0xAE 45
    if ($Pill -eq 'CONNECTED') {
        Assert-True ($cnt -gt 4) "$Label pill color is green" "count=$cnt"
    } else {
        $colorName = if ($Pill -eq 'READY' -or $Pill -eq 'CONNECTING') { 'cyan' } else { 'amber' }
        Assert-True (($cnt -gt 4) -and ($green -eq 0)) "$Label pill color is $colorName with no green" "count=$cnt green=$green"
    }
}

function Assert-ActionPrimary {
    param([string]$Shot, [double]$CardY, [string]$Text, [string]$Wrong, [bool]$Enabled, [string]$Label)
    $cy = [int][Math]::Round($CardY)
    $bright = Get-ShotBrightCount -Path $Shot -X0 60 -Y0 ($cy + 39) -X1 284 -Y1 ($cy + 55) -MinLum 140
    if ($Enabled) {
        $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Text -Wrong $Wrong -X0 60 -Y0 ($cy + 39) -X1 284 -Y1 ($cy + 55) -Px 11.5 -Bold -Invert -Threshold 140
        $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.60) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.08))
        $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) bright=$bright" }
        Assert-True ($ok -and ($bright -ge 1500)) "$Label primary action is enabled '$Text'" $detail
    } else {
        $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Text -Wrong $Wrong -X0 60 -Y0 ($cy + 39) -X1 284 -Y1 ($cy + 55) -Px 11.5 -Bold -Threshold 90
        $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.50) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.08))
        $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) bright=$bright" }
        Assert-True ($ok -and ($bright -le 300)) "$Label primary action is disabled '$Text'" $detail
    }
}

function Assert-ActionCard {
    param([string]$Shot, [double]$CardY, [string]$Text, [string]$Wrong, [string]$Label)
    $cy = [int][Math]::Round($CardY)
    $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Text -Wrong $Wrong -X0 48 -Y0 ($cy + 39) -X1 296 -Y1 ($cy + 55) -Px 11.5 -Threshold 60
    $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.55) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.08))
    $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) ink=$($m.InkWidth)x$($m.InkHeight)" }
    Assert-True $ok "$Label action card label '$Text'" $detail
}

$script:HelpCopySpecs = @{
    BuiltIn = @{
        Lines = @("One-click sign-in uses Spotify's public", 'desktop Client ID. Add your own ID for', 'full in-app playback.')
        Wrong = @('Signs in with your own Spotify Client ID.', 'Dashboard redirect: 127.0.0.1:8000/callback', '(127.0.0.1 literal, no trailing slash).')
    }
    Custom = @{
        Lines = @('Signs in with your own Spotify Client ID.', 'Dashboard redirect: 127.0.0.1:8000/callback', '(127.0.0.1 literal, no trailing slash).')
        Wrong = @("One-click sign-in uses Spotify's public", 'desktop Client ID. Add your own ID for', 'full in-app playback.')
    }
    NoClient = @{
        Lines = @('Built-in one-click sign-in is off.', 'Paste your own Spotify Client ID above,', 'Save, then Connect.')
        Wrong = @("One-click sign-in uses Spotify's public", 'desktop Client ID. Add your own ID for', 'full in-app playback.')
    }
    Connecting = @{
        Lines = @('Waiting for Spotify sign-in in your browser...', 'Finish in the opened tab; the card updates', 'when you return.')
        Wrong = @("One-click sign-in uses Spotify's public", 'desktop Client ID. Add your own ID for', 'full in-app playback.')
    }
    Connected = @{
        Lines = @('Signed in as Stub Listener. Plays through the in-app', 'Spotify SDK when Premium; free accounts', 'get 30-second previews.')
        Wrong = @("One-click sign-in uses Spotify's public", 'desktop Client ID. Add your own ID for', 'full in-app playback.')
    }
    LimitedBuiltIn = @{
        Lines = @('Spotify limited the built-in Client ID for', 'in-app playback. Paste your own Client ID', 'to use the Web Playback SDK; embed still plays.')
        Wrong = @('Spotify is rate-limiting this Client ID.', 'Wait a moment or use your own Client ID;', 'embed previews still play.')
    }
    LimitedCustom = @{
        Lines = @('Spotify is rate-limiting this Client ID.', 'Wait a moment or use your own Client ID;', 'embed previews still play.')
        Wrong = @('Spotify limited the built-in Client ID for', 'in-app playback. Paste your own Client ID', 'to use the Web Playback SDK; embed still plays.')
    }
}

function Assert-HelpCopy {
    param([string]$Shot, [double]$HelpY, [string]$Kind, [string]$Label)
    $spec = $script:HelpCopySpecs[$Kind]
    $hy = [int][Math]::Round($HelpY)
    $offsets = @(@(0, 12), @(13, 26), @(26, 38))
    for ($i = 0; $i -lt 3; $i++) {
        $m = Get-TextTemplateMatch -ShotPath $Shot -Text $spec.Lines[$i] -Wrong $spec.Wrong[$i] -X0 36 -Y0 ($hy + $offsets[$i][0]) -X1 310 -Y1 ($hy + $offsets[$i][1]) -Px 9.2 -Threshold 60
        $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.42) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.06))
        $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) ink=$($m.InkWidth)x$($m.InkHeight)" }
        Assert-True $ok "$Label help L$($i + 1) ($Kind)" $detail
    }
}

function Assert-ToggleCopy {
    param([string]$Shot, [double]$ToggleY, [string]$Expected, [string]$Wrong, [string]$Label)
    $ty = [int][Math]::Round($ToggleY)
    $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Expected -Wrong $Wrong -X0 36 -Y0 $ty -X1 310 -Y1 ($ty + 15) -Px 9.2 -Bold -Threshold 60
    $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.50) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.08))
    $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) ink=$($m.InkWidth)x$($m.InkHeight)" }
    Assert-True $ok "$Label toggle copy '$Expected'" $detail
}

function Assert-ToggleAbsent {
    param([string]$Shot, [double]$ToggleY, [string]$Label)
    $ty = [int][Math]::Round($ToggleY)
    $m = Get-TextTemplateMatch -ShotPath $Shot -Text 'Use your own Client ID' -Wrong 'Hide Client ID' -X0 36 -Y0 $ty -X1 310 -Y1 ($ty + 15) -Px 9.2 -Bold -Threshold 60
    $ink = if ($null -eq $m) { -1 } else { $m.InkWidth }
    Assert-True ($null -ne $m -and $m.InkWidth -le 4) "$Label toggle is hidden (no link ink)" "inkWidth=$ink"
}

function Assert-StatusCopy {
    param([string]$Shot, [double]$StatusY, [string]$Expected, [string]$Wrong, [bool]$Amber, [string]$Label)
    $sy = [int][Math]::Round($StatusY)
    $m = Get-TextTemplateMatch -ShotPath $Shot -Text $Expected -Wrong $Wrong -X0 32 -Y0 ($sy + 1) -X1 312 -Y1 ($sy + 14) -Px 9.6 -Threshold 60
    $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.50) -and ($m.ExpectedIou -gt ($m.WrongIou + 0.06))
    $detail = if ($null -eq $m) { 'template null' } else { "exp=$('{0:F3}' -f $m.ExpectedIou) wrong=$('{0:F3}' -f $m.WrongIou) ink=$($m.InkWidth)x$($m.InkHeight)" }
    Assert-True $ok "$Label status copy '$Expected'" $detail
    $amberCount = Get-ShotColorCount $Shot 32 ($sy + 1) 312 ($sy + 16) 0xFF 0xC9 0x6E 45
    if ($Amber) {
        Assert-True ($amberCount -gt 4) "$Label status line is amber (error)" "amber=$amberCount"
    } else {
        Assert-True ($amberCount -le 2) "$Label status line is not amber" "amber=$amberCount"
    }
}

function Submit-ClientId {
    param([object]$Proc, [object]$Lay, [string]$Text, [string]$How = 'enter')
    $edit = [IntPtr]::Zero
    for ($try = 0; $try -lt 3; $try++) {
        [SClick]::ForceForeground($Proc.Main) | Out-Null
        Click-At $Proc.Shell ([int][Math]::Round($Lay.ClientFieldCx)) ([int][Math]::Round($Lay.ClientFieldCy))
        Start-Sleep -Milliseconds 240
        $edit = Find-VisibleEditAt $Proc.Shell $Lay.ClientFieldCx $Lay.ClientFieldCy
        if ($edit -ne [IntPtr]::Zero -and ([SClick]::FocusOf($Proc.Main) -eq $edit)) { break }
    }
    if ($edit -eq [IntPtr]::Zero) { return [IntPtr]::Zero }
    [SClick]::SetEditText($edit, $Text)
    Start-Sleep -Milliseconds 100
    if ($How -eq 'save') {
        Click-At $Proc.Shell ([int][Math]::Round($Lay.ClientSaveCx)) ([int][Math]::Round($Lay.ClientSaveCy))
    } else {
        [SClick]::KeyDownUp($edit, 0x0D)
    }
    return $edit
}

function Get-TokenLength {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    try { return [int](Get-Item -LiteralPath $Path).Length } catch { return 0 }
}
# ---------------------------------------------------------------------------
# scenario: music-account (Spotify account card §C1/C5/C7 rev2, offline via
# SUSPICION_MUSIC_HOST=off + SUSPICION_SPOTIFY_AUTH_STUB; Client ID env explicit)
# ---------------------------------------------------------------------------
function Invoke-MusicAccount {
    Write-Host '--- scenario: music-account ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $webviewDir = Join-Path $Store 'music\webview2'
    $webDir = Join-Path $Store 'music\web'
    $tokenFile = Join-Path $Store 'music\spotify-token.dat'
    $goodClientId = '1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d'
    $secondClientId = '2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e'
    $builtInId = '65b708073fc0480ea92a077233ca87bd'
    $em = [string][char]0x2014
    $mid = [string][char]0xB7
    $ell = [string][char]0x2026

    $actConnect = 'Connect Spotify'
    $actConnecting = 'Connecting...'
    $actConnected = "Connected $mid Stub Listener  $em  Disconnect"
    $actLimited = "Limited  $em  Disconnect"
    $togOwn = 'Use your own Client ID'
    $togBuiltIn = 'Use built-in one-click ID'
    $togHide = 'Hide Client ID'
    $errRuntime = 'Online sources need the Microsoft Edge WebView2 Runtime.'
    $errDisconnected = 'Disconnected from Spotify.'
    $errConnected = 'Connected as Stub Listener.'
    $errWaiting = 'Waiting for Spotify sign-in in your browser...'
    $errSaved = "Client ID saved $em press Connect Spotify."
    $errClearedBuiltIn = "Client ID cleared $em using built-in one-click sign-in."
    $errClearedOff = "Client ID cleared $em paste a Client ID to connect."
    $errInvalidId = 'Client ID should be 1-64 letters or digits.'
    $errCancelled = 'Spotify sign-in was cancelled.'
    $errNetwork = "Can't reach Spotify $em check your connection."
    $errTimeoutFit = "Spotify sign-in timed out $em if Spotify showed an error pag$ell"
    $errInvalidClient = "Spotify rejected the Client ID $em use your own Client ID."
    $errLimitedBuiltInFit = "Spotify limited the built-in Client ID $em paste your own Clien$ell"
    $errRateLimitedFit = "Spotify is rate-limiting this Client ID $em wait a moment or p$ell"

    # =======================================================================
    # A: fresh store, env empty, premium stub, local start
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: A launcher starts (env empty, premium stub)' 'no main window within 20s'; return }
        Pass 'music-account: A launcher starts (env empty, premium stub)'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'music-account: A shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'music-account: A display DPI is 96 (100%)' "dpi=$($proc.Dpi)"
        Start-Sleep -Milliseconds 550

        $lay = Open-SpotifyBox -Proc $proc
        $spOk = Wait-JsonCustom $jsonPath { param($j) [string]$j.MusicSource -eq 'spotify' } 3000
        Assert-True $spOk 'music-account: A clicking the Spotify chip persists MusicSource=spotify' ("MusicSource=$((Read-JsonRetry $jsonPath).MusicSource)")
        Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-Path -LiteralPath $webDir)) -and (-not (Test-WebView2Child $proc.Pid))) 'music-account: A host off creates no webview2/web and spawns no msedgewebview2' ("webview2=$(Test-Path $webviewDir) web=$(Test-Path $webDir) children=" + ((Get-ChildProcessNames $proc.Pid) -join ','))
        $lay = Get-MusicLayout -Online -Spotify -HasStatus
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A collapsed fresh Spotify shows only the URL TextBox (no Client ID box)' "visibleEdits=$ec info=" + [SClick]::EditInfo($proc.Shell)
        $idAt = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
        Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: A no Client ID edit hit/box on the default collapsed card' "field=($($lay.ClientFieldCx),$($lay.ClientFieldCy)) edits=" + [SClick]::EditInfo($proc.Shell)
        $shot = Save-Shot $proc.Main 'music-account-01-fresh-collapsed.png'
        Assert-CardGeometry $shot.Path $lay.CardY 130 'music-account: A fresh'
        Assert-PillCopy $shot.Path $lay.CardY 'READY' 'music-account: A fresh'
        Assert-ActionPrimary $shot.Path $lay.CardY $actConnect $actConnecting $true 'music-account: A fresh'
        Assert-HelpCopy $shot.Path $lay.HelpY 'BuiltIn' 'music-account: A fresh'
        Assert-ToggleCopy $shot.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: A fresh'
        Assert-StatusCopy $shot.Path $lay.StatusY $errRuntime $errDisconnected $true 'music-account: A fresh'

        # Clicking the (absent) Client ID field spot is inert.
        [SClick]::ForceForeground($proc.Main) | Out-Null
        Click-At $proc.Shell ([int][Math]::Round($lay.ClientFieldCx)) ([int][Math]::Round($lay.ClientFieldCy))
        Start-Sleep -Milliseconds 300
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A clicking the collapsed field spot stays collapsed (1 edit)' "visibleEdits=$ec"
        $idAt = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
        Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: A clicking the collapsed field spot opens no Client ID edit' "edits=" + [SClick]::EditInfo($proc.Shell)

        # Toggle expands to 166: Client ID field + Save + Hide Client ID.
        Click-At $proc.Shell ([int][Math]::Round($lay.ToggleCenterX)) ([int][Math]::Round($lay.ToggleCenterY))
        Start-Sleep -Milliseconds 450
        $layE = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 2) 'music-account: A toggle expands the card and shows URL + Client ID TextBoxes' "visibleEdits=$ec info=" + [SClick]::EditInfo($proc.Shell)
        $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
        Assert-True ($idEdit -ne [IntPtr]::Zero) 'music-account: A Client ID TextBox is at the expanded field centre' "at=($($layE.ClientFieldCx),$($layE.ClientFieldCy)) edits=" + [SClick]::EditInfo($proc.Shell)
        $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
        Assert-True ($idText -eq '') 'music-account: A expanded Client ID field starts empty with no saved custom ID' "text='$idText'"
        $shotE = Save-Shot $proc.Main 'music-account-02-fresh-expanded.png'
        Assert-CardGeometry $shotE.Path $layE.CardY 166 'music-account: A expanded built-in'
        Assert-ToggleCopy $shotE.Path $layE.ToggleLinkY $togHide $togOwn 'music-account: A expanded built-in'
        Assert-HelpCopy $shotE.Path $layE.HelpY 'BuiltIn' 'music-account: A expanded built-in'
        Assert-PillCopy $shotE.Path $layE.CardY 'READY' 'music-account: A expanded built-in'

        # Invalid ID is rejected; text stays; Escape restores persisted empty text.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text 'bad id!' -How enter
        Start-Sleep -Milliseconds 480
        $jBad = Read-JsonRetry $jsonPath
        Assert-True ([string]$jBad.SpotifyClientId -eq '') "music-account: A invalid Client ID 'bad id!' is rejected without saving" ("SpotifyClientId='$($jBad.SpotifyClientId)'")
        $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
        $kept = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
        Assert-True ($kept -eq 'bad id!') 'music-account: A invalid Client ID text stays in the field for correction' "text='$kept'"
        $shotBad = Save-Shot $proc.Main 'music-account-03-invalid-status.png'
        Assert-StatusCopy $shotBad.Path $layE.StatusY $errInvalidId $errDisconnected $true 'music-account: A invalid ID'
        Assert-PillCopy $shotBad.Path $layE.CardY 'READY' 'music-account: A invalid ID'
        Assert-ActionPrimary $shotBad.Path $layE.CardY $actConnect $actConnecting $true 'music-account: A invalid ID'
        if ($idEdit -ne [IntPtr]::Zero) {
            # Re-focus the field right before Escape: another foreground app can steal focus between checks.
            $escFocused = $false
            for ($try = 0; $try -lt 3 -and -not $escFocused; $try++) {
                [SClick]::ForceForeground($proc.Main) | Out-Null
                Click-At $proc.Shell ([int][Math]::Round($layE.ClientFieldCx)) ([int][Math]::Round($layE.ClientFieldCy))
                Start-Sleep -Milliseconds 180
                $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
                if ($idEdit -ne [IntPtr]::Zero -and ([SClick]::FocusOf($proc.Main) -eq $idEdit)) { $escFocused = $true }
            }
            if ($escFocused) {
                [SClick]::SetEditText($idEdit, 'draft garbage')
                Start-Sleep -Milliseconds 90
                if ([SClick]::FocusOf($proc.Main) -eq $idEdit) {
                    [SClick]::KeyDownUp($idEdit, 0x1B)
                    Start-Sleep -Milliseconds 320
                }
            }
        }
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 2) 'music-account: A Escape in the Client ID field keeps the box open with both edits' "visibleEdits=$ec"
        $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
        $restored = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
        Assert-True ($restored -eq '') 'music-account: A Escape restores the persisted (empty) Client ID text' "text='$restored'"

        # Valid custom saved via Enter: settings custom, expanded, saved copy, token stays absent.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $goodClientId -How enter
        $saved1 = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $goodClientId } 3000
        Assert-True $saved1 'music-account: A Enter saves a valid custom Client ID to launcher.json' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 380
        $shotSaved = Save-Shot $proc.Main 'music-account-04-custom-saved.png'
        Assert-CardGeometry $shotSaved.Path $layE.CardY 166 'music-account: A custom saved'
        Assert-PillCopy $shotSaved.Path $layE.CardY 'READY' 'music-account: A custom saved'
        Assert-ActionPrimary $shotSaved.Path $layE.CardY $actConnect $actConnecting $true 'music-account: A custom saved'
        Assert-HelpCopy $shotSaved.Path $layE.HelpY 'Custom' 'music-account: A custom saved'
        Assert-ToggleCopy $shotSaved.Path $layE.ToggleLinkY $togBuiltIn $togOwn 'music-account: A custom saved'
        Assert-StatusCopy $shotSaved.Path $layE.StatusY $errSaved $errDisconnected $false 'music-account: A custom saved'
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 2) 'music-account: A saving custom ID keeps both TextBoxes (expanded 166)' "visibleEdits=$ec"
        $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
        $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
        Assert-True ($idText -eq $goodClientId) 'music-account: A saved custom ID is shown in the field' "text='$idText'"
        Assert-True (-not (Test-Path -LiteralPath $tokenFile)) 'music-account: A saving a Client ID writes no token' 'spotify-token.dat exists'

        # Type second ID and click Save (no Enter) -> saved, text survives.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $secondClientId -How save
        $saved2 = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $secondClientId } 3000
        Assert-True $saved2 'music-account: A clicking Save persists freshly typed Client ID (no reseed-on-paint loss)' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)' expected='$secondClientId'")
        Start-Sleep -Milliseconds 300
        $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
        $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
        Assert-True ($idText -eq $secondClientId) 'music-account: A Save button keeps the saved ID in the field' "text='$idText'"

        # Restore good via Enter.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $goodClientId -How enter
        $goodAgain = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $goodClientId } 3000
        Assert-True $goodAgain 'music-account: A Enter path saves the good custom ID again' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 300

        # Toggle while SettingsCustom expanded -> clears custom, collapses built-in Ready.
        Click-At $proc.Shell ([int][Math]::Round($layE.ToggleCenterX)) ([int][Math]::Round($layE.ToggleCenterY))
        $clrOk = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
        Assert-True $clrOk 'music-account: A Use built-in one-click ID clears the saved custom ID' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 420
        $lay = Get-MusicLayout -Online -Spotify -HasStatus
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A cleared built-in card collapses to 1 edit (URL only)' "visibleEdits=$ec info=" + [SClick]::EditInfo($proc.Shell)
        $idAt = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
        Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: A collapsed built-in after clear has no Client ID box' "edits=" + [SClick]::EditInfo($proc.Shell)
        $shotBI = Save-Shot $proc.Main 'music-account-05-back-builtin.png'
        Assert-CardGeometry $shotBI.Path $lay.CardY 130 'music-account: A back to built-in'
        Assert-PillCopy $shotBI.Path $lay.CardY 'READY' 'music-account: A back to built-in'
        Assert-ActionPrimary $shotBI.Path $lay.CardY $actConnect $actConnecting $true 'music-account: A back to built-in'
        Assert-HelpCopy $shotBI.Path $lay.HelpY 'BuiltIn' 'music-account: A back to built-in'
        Assert-ToggleCopy $shotBI.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: A back to built-in'
        Assert-StatusCopy $shotBI.Path $lay.StatusY $errClearedBuiltIn $errDisconnected $false 'music-account: A back to built-in'

        # Expand built-in again, save custom good, then connect custom while expanded.
        Click-At $proc.Shell ([int][Math]::Round($lay.ToggleCenterX)) ([int][Math]::Round($lay.ToggleCenterY))
        Start-Sleep -Milliseconds 420
        $layE = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 2) 'music-account: A expanding built-in again shows both TextBoxes' "visibleEdits=$ec"
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $goodClientId -How enter
        $good3 = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $goodClientId } 3000
        Assert-True $good3 'music-account: A custom good ID saved before connect' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 360

        # Connect with custom expanded; capture CONNECTING within the 250 ms stub window (retry if missed).
        $connectingShot = $null
        for ($try = 1; $try -le 4 -and $null -eq $connectingShot; $try++) {
            $layNow = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
            Click-At $proc.Shell ([int][Math]::Round($layNow.AccountActionCx)) ([int][Math]::Round($layNow.AccountActionCy))
            $cand = Save-Shot $proc.Main ("music-account-06-connecting-try{0}.png" -f $try)
            Start-Sleep -Milliseconds 460
            $jm = Read-JsonRetry $jsonPath
            if (($null -ne $jm) -and ([string]$jm.SpotifyDisplayName -eq 'Stub Listener')) {
                $cm = Get-TextTemplateMatch -ShotPath $cand.Path -Text 'CONNECTING' -Wrong 'CONNECTED' -X0 250 -Y0 ([int][Math]::Round($layNow.CardY) + 10) -X1 304 -Y1 ([int][Math]::Round($layNow.CardY) + 21) -Px 8 -Bold -Threshold 110
                if (($null -ne $cm) -and ($cm.ExpectedIou -ge 0.34) -and ($cm.ExpectedIou -gt ($cm.WrongIou + 0.05))) {
                    $connectingShot = $cand
                } else {
                    Click-At $proc.Shell ([int][Math]::Round($layNow.AccountActionCx)) ([int][Math]::Round($layNow.AccountActionCy))
                    $null = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyDisplayName -eq '' } 3000
                    $null = Wait-FileGone $tokenFile 2000
                    Start-Sleep -Milliseconds 350
                }
            }
        }
        if ($null -eq $connectingShot) {
            Fail 'music-account: A CONNECTING state captured during stub connect' 'no printed shot matched CONNECTING pill in 4 tries'
        } else {
            Pass 'music-account: A CONNECTING state captured during stub connect'
            Assert-CardGeometry $connectingShot.Path $layE.CardY 166 'music-account: A connecting'
            Assert-PillCopy $connectingShot.Path $layE.CardY 'CONNECTING' 'music-account: A connecting'
            Assert-ActionPrimary $connectingShot.Path $layE.CardY $actConnecting $actConnect $false 'music-account: A connecting'
            Assert-HelpCopy $connectingShot.Path $layE.HelpY 'Connecting' 'music-account: A connecting'
            Assert-StatusCopy $connectingShot.Path $layE.StatusY $errWaiting $errDisconnected $false 'music-account: A connecting'
        }
        $connOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
        Assert-True $connOk 'music-account: A premium stub Connect saves Stub Listener + SpotifyPremium=true + custom ClientId' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        $tokLen = Get-TokenLength $tokenFile
        Assert-True ($tokLen -gt 0) 'music-account: A premium stub Connect writes the DPAPI token file' "len=$tokLen"
        Start-Sleep -Milliseconds 280
        $shotConn = Save-Shot $proc.Main 'music-account-07-connected-custom-expanded.png'
        Assert-CardGeometry $shotConn.Path $layE.CardY 166 'music-account: A connected custom expanded'
        Assert-PillCopy $shotConn.Path $layE.CardY 'CONNECTED' 'music-account: A connected custom expanded'
        Assert-ActionCard $shotConn.Path $layE.CardY $actConnected $actLimited 'music-account: A connected custom expanded'
        Assert-HelpCopy $shotConn.Path $layE.HelpY 'Connected' 'music-account: A connected custom expanded'
        Assert-StatusCopy $shotConn.Path $layE.StatusY $errConnected $errDisconnected $false 'music-account: A connected custom expanded'
        Assert-ToggleCopy $shotConn.Path $layE.ToggleLinkY $togBuiltIn $togOwn 'music-account: A connected custom expanded'

        # Saving a different ID while connected clears token + profile, returns to READY.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $secondClientId -How enter
        $chgOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyClientId -eq $secondClientId) -and ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) } 4000
        Assert-True $chgOk 'music-account: A saving a new ID while connected clears display name + premium + saves new ID' ("clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)' name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
        $gone = Wait-FileGone $tokenFile 2500
        Assert-True $gone 'music-account: A changing the Client ID deletes the saved token' 'spotify-token.dat still exists'
        Start-Sleep -Milliseconds 350
        $shotChg = Save-Shot $proc.Main 'music-account-08-changed-while-connected.png'
        Assert-CardGeometry $shotChg.Path $layE.CardY 166 'music-account: A changed while connected'
        Assert-PillCopy $shotChg.Path $layE.CardY 'READY' 'music-account: A changed while connected'
        Assert-ActionPrimary $shotChg.Path $layE.CardY $actConnect $actConnecting $true 'music-account: A changed while connected'
        Assert-HelpCopy $shotChg.Path $layE.HelpY 'Custom' 'music-account: A changed while connected'
        Assert-ToggleCopy $shotChg.Path $layE.ToggleLinkY $togBuiltIn $togOwn 'music-account: A changed while connected'
        Assert-StatusCopy $shotChg.Path $layE.StatusY $errSaved $errDisconnected $false 'music-account: A changed while connected'
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 2) 'music-account: A card stays expanded (2 edits) after saving new ID while connected' "visibleEdits=$ec"

        # Restore good, clear to built-in, connect built-in collapsed.
        $null = Submit-ClientId -Proc $proc -Lay $layE -Text $goodClientId -How enter
        $restOk = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $goodClientId } 3000
        Assert-True $restOk 'music-account: A restoring good custom ID before built-in connect' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 300
        $layE = Ensure-MusicBoxOpen -Proc $proc -SeededSpotify -Expanded
        Click-At $proc.Shell ([int][Math]::Round($layE.ToggleCenterX)) ([int][Math]::Round($layE.ToggleCenterY))
        $clr2 = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
        Assert-True $clr2 'music-account: A Use built-in one-click ID clears custom before built-in connect' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        Start-Sleep -Milliseconds 420
        $lay = Get-MusicLayout -Online -Spotify -HasStatus
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A cleared built-in collapses to 1 edit before connect' "visibleEdits=$ec"
        Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
        $biConn = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
        Assert-True $biConn 'music-account: A built-in one-click stub Connect saves Stub Listener + premium and leaves SpotifyClientId empty/null' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        $tokLen = Get-TokenLength $tokenFile
        Assert-True ($tokLen -gt 0) 'music-account: A built-in one-click Connect writes the token file' "len=$tokLen"
        Start-Sleep -Milliseconds 300
        $shotBiConn = Save-Shot $proc.Main 'music-account-09-connected-builtin-collapsed.png'
        Assert-CardGeometry $shotBiConn.Path $lay.CardY 130 'music-account: A connected built-in collapsed'
        Assert-PillCopy $shotBiConn.Path $lay.CardY 'CONNECTED' 'music-account: A connected built-in collapsed'
        Assert-ActionCard $shotBiConn.Path $lay.CardY $actConnected $actLimited 'music-account: A connected built-in collapsed'
        Assert-HelpCopy $shotBiConn.Path $lay.HelpY 'Connected' 'music-account: A connected built-in collapsed'
        Assert-StatusCopy $shotBiConn.Path $lay.StatusY $errConnected $errDisconnected $false 'music-account: A connected built-in collapsed'
        Assert-ToggleCopy $shotBiConn.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: A connected built-in collapsed'
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A connected built-in collapsed keeps 1 edit (URL only)' "visibleEdits=$ec"

        # Disconnect clears token + profile, returns READY enabled.
        Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
        $discOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
        Assert-True $discOk 'music-account: A Disconnect clears display name + premium + ClientId stays empty' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
        $gone = Wait-FileGone $tokenFile 2500
        Assert-True $gone 'music-account: A Disconnect deletes the token file' 'spotify-token.dat still exists'
        Start-Sleep -Milliseconds 350
        $shotDisc = Save-Shot $proc.Main 'music-account-10-disconnected.png'
        Assert-CardGeometry $shotDisc.Path $lay.CardY 130 'music-account: A disconnected'
        Assert-PillCopy $shotDisc.Path $lay.CardY 'READY' 'music-account: A disconnected'
        Assert-ActionPrimary $shotDisc.Path $lay.CardY $actConnect $actConnecting $true 'music-account: A disconnected'
        Assert-HelpCopy $shotDisc.Path $lay.HelpY 'BuiltIn' 'music-account: A disconnected'
        Assert-StatusCopy $shotDisc.Path $lay.StatusY $errDisconnected $errRuntime $false 'music-account: A disconnected'

        # Blank click then Escape closes the box; reopen shows collapsed 1 edit.
        [SClick]::ForceForeground($proc.Main) | Out-Null
        Click-At $proc.Shell ([int][Math]::Round($lay.PanelX + 180)) ([int][Math]::Round($lay.PanelY + 14))
        Start-Sleep -Milliseconds 220
        [SClick]::KeyDownUp($proc.Shell, 0x1B)
        Start-Sleep -Milliseconds 480
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 0) 'music-account: A Escape with no field focused closes the box and hides all TextBoxes' "visibleEdits=$ec info=" + [SClick]::EditInfo($proc.Shell)
        Click-At $proc.Shell 114 734
        Start-Sleep -Milliseconds 750
        $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
        Assert-True ($ec -eq 1) 'music-account: A reopening shows Spotify built-in collapsed with 1 edit' "visibleEdits=$ec"
        $idAt = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
        Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: A reopened collapsed built-in has no Client ID box' "edits=" + [SClick]::EditInfo($proc.Shell)
        Assert-True (Test-Alive $proc) 'music-account: A launcher alive after Escape reopen'
    } catch {
        Fail 'music-account: A unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # B: saved custom, env empty, free stub -> CONNECTED, premium=false
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'free' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: B launcher starts (saved custom, free stub)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: B saved custom opens collapsed with 1 edit' "visibleEdits=$ec"
            $shotB = Save-Shot $proc.Main 'music-account-11-free-ready.png'
            Assert-CardGeometry $shotB.Path $lay.CardY 130 'music-account: B ready'
            Assert-PillCopy $shotB.Path $lay.CardY 'READY' 'music-account: B ready'
            Assert-ActionPrimary $shotB.Path $lay.CardY $actConnect $actConnecting $true 'music-account: B ready'
            Assert-HelpCopy $shotB.Path $lay.HelpY 'Custom' 'music-account: B ready'
            Assert-ToggleCopy $shotB.Path $lay.ToggleLinkY $togBuiltIn $togOwn 'music-account: B ready'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $freeOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $freeOk 'music-account: B free stub Connect saves Stub Listener + SpotifyPremium=false + keeps custom ClientId' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: B free stub Connect writes the token file' "len=$tokLen"
            Start-Sleep -Milliseconds 300
            $shotBc = Save-Shot $proc.Main 'music-account-12-free-connected.png'
            Assert-CardGeometry $shotBc.Path $lay.CardY 130 'music-account: B connected free'
            Assert-PillCopy $shotBc.Path $lay.CardY 'CONNECTED' 'music-account: B connected free'
            Assert-ActionCard $shotBc.Path $lay.CardY $actConnected $actLimited 'music-account: B connected free'
            Assert-HelpCopy $shotBc.Path $lay.HelpY 'Connected' 'music-account: B connected free'
            Assert-StatusCopy $shotBc.Path $lay.StatusY $errConnected $errDisconnected $false 'music-account: B connected free'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $freeDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $freeDisc 'music-account: B Disconnect clears display + premium and keeps custom ClientId' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: B Disconnect deletes the token file' 'spotify-token.dat still exists'
            Assert-True (Test-Alive $proc) 'music-account: B launcher alive after free stub'
        }
    } catch {
        Fail 'music-account: B unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # C: relaunch keeps token (built-in connect, stop, relaunch -> CONNECTED)
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: C launcher starts (token persist, first launch)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $cConn = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $cConn 'music-account: C first launch built-in stub Connect saves Stub Listener + premium' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: C token exists before stopping launcher' "len=$tokLen"
            Start-Sleep -Milliseconds 320
        }
    } catch {
        Fail 'music-account: C first launch unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
    $tokLen = Get-TokenLength $tokenFile
    Assert-True ($tokLen -gt 0) 'music-account: C token persists on disk after stopping launcher' "len=$tokLen"
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: C launcher starts (token persist, relaunch)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 700
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: C token survives relaunch startup reconcile' "len=$tokLen"
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $shotCr = Save-Shot $proc.Main 'music-account-13-relaunch-connected.png'
            Assert-CardGeometry $shotCr.Path $lay.CardY 130 'music-account: C relaunch connected'
            Assert-PillCopy $shotCr.Path $lay.CardY 'CONNECTED' 'music-account: C relaunch connected'
            Assert-ActionCard $shotCr.Path $lay.CardY $actConnected $actLimited 'music-account: C relaunch connected'
            Assert-HelpCopy $shotCr.Path $lay.HelpY 'Connected' 'music-account: C relaunch connected'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $crDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $crDisc 'music-account: C Disconnect on relaunch clears display + premium' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: C Disconnect on relaunch deletes token' 'spotify-token.dat still exists'
            Start-Sleep -Milliseconds 320
            $shotCd = Save-Shot $proc.Main 'music-account-14-relaunch-disconnected.png'
            Assert-PillCopy $shotCd.Path $lay.CardY 'READY' 'music-account: C relaunch disconnected'
            Assert-ActionPrimary $shotCd.Path $lay.CardY $actConnect $actConnecting $true 'music-account: C relaunch disconnected'
            Assert-True (Test-Alive $proc) 'music-account: C launcher alive after relaunch disconnect'
        }
    } catch {
        Fail 'music-account: C relaunch unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # D-H: connect error stubs with saved custom ID (denied/fail/network/timeout/invalid_client)
    # =======================================================================
    $errSpecs = @(
        @{ Stub = 'denied';         Copy = $errCancelled;     Name = 'denied' },
        @{ Stub = 'fail';           Copy = $errNetwork;       Name = 'fail' },
        @{ Stub = 'network';        Copy = $errNetwork;       Name = 'network' },
        @{ Stub = 'timeout';        Copy = $errTimeoutFit;    Name = 'timeout' },
        @{ Stub = 'invalid_client'; Copy = $errInvalidClient; Name = 'invalid_client' }
    )
    foreach ($spec in $errSpecs) {
        Reset-Store -Root $Store -LastPage 'home' -Static
        Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
        $proc = $null
        try {
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub $spec.Stub -ClientId '')
            if ($null -eq $proc) { Fail ("music-account: stub $($spec.Name) launcher starts") 'no main window within 20s' }
            else {
                Start-Sleep -Milliseconds 600
                $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
                Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
                Start-Sleep -Milliseconds 950
                $j = Read-JsonRetry $jsonPath
                Assert-True (($null -ne $j) -and ([string]$j.SpotifyClientId -eq $goodClientId) -and ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium)) ("music-account: stub $($spec.Name) leaves launcher.json unchanged") ("clientId='$($j.SpotifyClientId)' name='$($j.SpotifyDisplayName)' premium=$($j.SpotifyPremium)")
                Assert-True (-not (Test-Path -LiteralPath $tokenFile)) ("music-account: stub $($spec.Name) writes no token") 'spotify-token.dat exists'
                $shotErr = Save-Shot $proc.Main ("music-account-15-err-{0}.png" -f $spec.Name)
                Assert-CardGeometry $shotErr.Path $lay.CardY 130 ("music-account: stub $($spec.Name)")
                Assert-PillCopy $shotErr.Path $lay.CardY 'READY' ("music-account: stub $($spec.Name)")
                Assert-ActionPrimary $shotErr.Path $lay.CardY $actConnect $actConnecting $true ("music-account: stub $($spec.Name)")
                Assert-StatusCopy $shotErr.Path $lay.StatusY $spec.Copy $errDisconnected $true ("music-account: stub $($spec.Name)")
                Assert-ToggleCopy $shotErr.Path $lay.ToggleLinkY $togBuiltIn $togOwn ("music-account: stub $($spec.Name)")
                Assert-True (Test-Alive $proc) ("music-account: stub $($spec.Name) launcher alive")
            }
        } catch {
            Fail ("music-account: stub $($spec.Name) unexpected exception") $_.Exception.Message
        } finally {
            Stop-Launcher $proc
        }
    }

    # =======================================================================
    # I: built-in limited stub (rate-limited alias) -> LIMITED pill + disconnect card
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'rate-limited' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: I launcher starts (built-in rate-limited stub)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $limOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $limOk 'music-account: I built-in limited stub saves Stub Listener + premium + empty ClientId' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: I built-in limited stub writes the token file' "len=$tokLen"
            Start-Sleep -Milliseconds 380
            $shotLi = Save-Shot $proc.Main 'music-account-16-limited-builtin.png'
            Assert-CardGeometry $shotLi.Path $lay.CardY 130 'music-account: I limited built-in'
            Assert-PillCopy $shotLi.Path $lay.CardY 'LIMITED' 'music-account: I limited built-in'
            Assert-ActionCard $shotLi.Path $lay.CardY $actLimited $actConnected 'music-account: I limited built-in'
            Assert-HelpCopy $shotLi.Path $lay.HelpY 'LimitedBuiltIn' 'music-account: I limited built-in'
            Assert-StatusCopy $shotLi.Path $lay.StatusY $errLimitedBuiltInFit $errRateLimitedFit $false 'music-account: I limited built-in'
            Assert-ToggleCopy $shotLi.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: I limited built-in'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $limDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $limDisc 'music-account: I Limited Disconnect clears display + premium' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: I Limited Disconnect deletes token' 'spotify-token.dat still exists'
            Start-Sleep -Milliseconds 350
            $shotLid = Save-Shot $proc.Main 'music-account-17-limited-builtin-disconnected.png'
            Assert-PillCopy $shotLid.Path $lay.CardY 'READY' 'music-account: I limited disconnected'
            Assert-ActionPrimary $shotLid.Path $lay.CardY $actConnect $actConnecting $true 'music-account: I limited disconnected'
            Assert-True (Test-Alive $proc) 'music-account: I launcher alive after limited disconnect'
        }
    } catch {
        Fail 'music-account: I unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # J: saved custom limited stub ('limited' alias) -> LIMITED + rate-limit copy
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'limited' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: J launcher starts (custom limited stub)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $jOk = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $jOk 'music-account: J custom limited stub saves Stub Listener + premium + custom ClientId' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: J custom limited stub writes token file' "len=$tokLen"
            Start-Sleep -Milliseconds 380
            $shotLj = Save-Shot $proc.Main 'music-account-18-limited-custom.png'
            Assert-CardGeometry $shotLj.Path $lay.CardY 130 'music-account: J limited custom'
            Assert-PillCopy $shotLj.Path $lay.CardY 'LIMITED' 'music-account: J limited custom'
            Assert-ActionCard $shotLj.Path $lay.CardY $actLimited $actConnected 'music-account: J limited custom'
            Assert-HelpCopy $shotLj.Path $lay.HelpY 'LimitedCustom' 'music-account: J limited custom'
            Assert-StatusCopy $shotLj.Path $lay.StatusY $errRateLimitedFit $errLimitedBuiltInFit $false 'music-account: J limited custom'
            Assert-ToggleCopy $shotLj.Path $lay.ToggleLinkY $togBuiltIn $togOwn 'music-account: J limited custom'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $jDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $jDisc 'music-account: J Limited Disconnect clears display + premium and keeps custom ID' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: J Limited Disconnect deletes token' 'spotify-token.dat still exists'
            Assert-True (Test-Alive $proc) 'music-account: J launcher alive after custom limited disconnect'
        }
    } catch {
        Fail 'music-account: J unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # K: env off + empty settings -> NO CLIENT ID expanded 166, disabled Connect,
    #    field editable: save custom -> READY custom; clear -> NO CLIENT ID
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId 'off')
        if ($null -eq $proc) { Fail 'music-account: K launcher starts (env off, empty settings)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify -Expanded
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: K env off + empty settings expands card with URL + Client ID TextBoxes' "visibleEdits=$ec info=" + [SClick]::EditInfo($proc.Shell)
            $idEdit = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
            Assert-True ($idEdit -ne [IntPtr]::Zero) 'music-account: K Client ID TextBox visible at expanded field centre' "at=($($lay.ClientFieldCx),$($lay.ClientFieldCy)) edits=" + [SClick]::EditInfo($proc.Shell)
            $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
            Assert-True ($idText -eq '') 'music-account: K Client ID TextBox starts empty with env off' "text='$idText'"
            $shotK = Save-Shot $proc.Main 'music-account-19-envoff-noclient.png'
            Assert-CardGeometry $shotK.Path $lay.CardY 166 'music-account: K env off'
            Assert-PillCopy $shotK.Path $lay.CardY 'NO CLIENT ID' 'music-account: K env off'
            Assert-ActionPrimary $shotK.Path $lay.CardY $actConnect $actConnecting $false 'music-account: K env off'
            Assert-HelpCopy $shotK.Path $lay.HelpY 'NoClient' 'music-account: K env off'
            Assert-ToggleAbsent $shotK.Path $lay.ToggleLinkY 'music-account: K env off'
            Assert-StatusCopy $shotK.Path $lay.StatusY $errRuntime $errDisconnected $true 'music-account: K env off'
            # Disabled Connect is inert.
            [SClick]::ForceForeground($proc.Main) | Out-Null
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            Start-Sleep -Milliseconds 550
            $jK = Read-JsonRetry $jsonPath
            Assert-True (($null -ne $jK) -and ([string]$jK.SpotifyClientId -eq '') -and ([string]$jK.SpotifyDisplayName -eq '') -and (-not [bool]$jK.SpotifyPremium)) 'music-account: K clicking disabled Connect Spotify with no Client ID is inert' ("clientId='$($jK.SpotifyClientId)' name='$($jK.SpotifyDisplayName)' premium=$($jK.SpotifyPremium)")
            Assert-True (-not (Test-Path -LiteralPath $tokenFile)) 'music-account: K disabled Connect row writes no token' 'spotify-token.dat exists'
            # Save custom while env off -> READY custom expanded, field stays editable.
            $null = Submit-ClientId -Proc $proc -Lay $lay -Text $goodClientId -How enter
            $kSave = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $goodClientId } 3000
            Assert-True $kSave 'music-account: K saving custom ID with env off persists it to launcher.json' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            Start-Sleep -Milliseconds 380
            $lay = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
            $shotK2 = Save-Shot $proc.Main 'music-account-20-envoff-custom-ready.png'
            Assert-CardGeometry $shotK2.Path $lay.CardY 166 'music-account: K env off saved custom'
            Assert-PillCopy $shotK2.Path $lay.CardY 'READY' 'music-account: K env off saved custom'
            Assert-ActionPrimary $shotK2.Path $lay.CardY $actConnect $actConnecting $true 'music-account: K env off saved custom'
            Assert-HelpCopy $shotK2.Path $lay.HelpY 'Custom' 'music-account: K env off saved custom'
            Assert-ToggleAbsent $shotK2.Path $lay.ToggleLinkY 'music-account: K env off saved custom'
            Assert-StatusCopy $shotK2.Path $lay.StatusY $errSaved $errDisconnected $false 'music-account: K env off saved custom'
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: K env off saved custom stays expanded with 2 edits' "visibleEdits=$ec"
            # Clear field with env off -> NO CLIENT ID, Connect disabled again.
            $null = Submit-ClientId -Proc $proc -Lay $lay -Text '' -How enter
            $kClear = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
            Assert-True $kClear 'music-account: K clearing the field with env off clears saved custom ID' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            Start-Sleep -Milliseconds 400
            $lay = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
            $shotK3 = Save-Shot $proc.Main 'music-account-21-envoff-cleared.png'
            Assert-CardGeometry $shotK3.Path $lay.CardY 166 'music-account: K env off cleared'
            Assert-PillCopy $shotK3.Path $lay.CardY 'NO CLIENT ID' 'music-account: K env off cleared'
            Assert-ActionPrimary $shotK3.Path $lay.CardY $actConnect $actConnecting $false 'music-account: K env off cleared'
            Assert-HelpCopy $shotK3.Path $lay.HelpY 'NoClient' 'music-account: K env off cleared'
            Assert-ToggleAbsent $shotK3.Path $lay.ToggleLinkY 'music-account: K env off cleared'
            Assert-StatusCopy $shotK3.Path $lay.StatusY $errClearedOff $errDisconnected $false 'music-account: K env off cleared'
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: K env off cleared stays expanded with 2 edits' "visibleEdits=$ec"
            Assert-True (Test-Alive $proc) 'music-account: K launcher alive after env off save/clear'
        }
    } catch {
        Fail 'music-account: K unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # L: env off + saved custom -> READY custom expanded; Connect works; clear -> NO CLIENT ID
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId 'off')
        if ($null -eq $proc) { Fail 'music-account: L launcher starts (env off, saved custom)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify -Expanded
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: L env off + saved custom opens expanded with 2 edits' "visibleEdits=$ec"
            $idEdit = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
            $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
            Assert-True ($idText -eq $goodClientId) 'music-account: L saved custom ID seeds the expanded field' "text='$idText' expected='$goodClientId'"
            $shotL = Save-Shot $proc.Main 'music-account-22-envoff-saved-ready.png'
            Assert-CardGeometry $shotL.Path $lay.CardY 166 'music-account: L env off saved ready'
            Assert-PillCopy $shotL.Path $lay.CardY 'READY' 'music-account: L env off saved ready'
            Assert-ActionPrimary $shotL.Path $lay.CardY $actConnect $actConnecting $true 'music-account: L env off saved ready'
            Assert-HelpCopy $shotL.Path $lay.HelpY 'Custom' 'music-account: L env off saved ready'
            Assert-ToggleAbsent $shotL.Path $lay.ToggleLinkY 'music-account: L env off saved ready'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $lConn = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $lConn 'music-account: L env off saved custom Connect saves Stub Listener + premium' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: L env off saved custom Connect writes token' "len=$tokLen"
            Start-Sleep -Milliseconds 320
            $shotLc = Save-Shot $proc.Main 'music-account-23-envoff-connected.png'
            Assert-CardGeometry $shotLc.Path $lay.CardY 166 'music-account: L env off connected'
            Assert-PillCopy $shotLc.Path $lay.CardY 'CONNECTED' 'music-account: L env off connected'
            Assert-ActionCard $shotLc.Path $lay.CardY $actConnected $actLimited 'music-account: L env off connected'
            Assert-HelpCopy $shotLc.Path $lay.HelpY 'Connected' 'music-account: L env off connected'
            Assert-StatusCopy $shotLc.Path $lay.StatusY $errConnected $errDisconnected $false 'music-account: L env off connected'
            # Clear field -> NO CLIENT ID, token/profile gone.
            $null = Submit-ClientId -Proc $proc -Lay $lay -Text '' -How enter
            $lClear = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyClientId -eq '') -and ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) } 4000
            Assert-True $lClear 'music-account: L clearing field with env off clears ClientId + display + premium' ("clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)' name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: L clearing field with env off deletes token' 'spotify-token.dat still exists'
            Start-Sleep -Milliseconds 400
            $shotLd = Save-Shot $proc.Main 'music-account-24-envoff-cleared-after-connect.png'
            Assert-CardGeometry $shotLd.Path $lay.CardY 166 'music-account: L env off cleared after connect'
            Assert-PillCopy $shotLd.Path $lay.CardY 'NO CLIENT ID' 'music-account: L env off cleared after connect'
            Assert-ActionPrimary $shotLd.Path $lay.CardY $actConnect $actConnecting $false 'music-account: L env off cleared after connect'
            Assert-HelpCopy $shotLd.Path $lay.HelpY 'NoClient' 'music-account: L env off cleared after connect'
            Assert-ToggleAbsent $shotLd.Path $lay.ToggleLinkY 'music-account: L env off cleared after connect'
            Assert-StatusCopy $shotLd.Path $lay.StatusY $errClearedOff $errDisconnected $false 'music-account: L env off cleared after connect'
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: L card stays expanded with 2 edits after clearing' "visibleEdits=$ec"
            Assert-True (Test-Alive $proc) 'music-account: L launcher alive after env off connect/clear'
        }
    } catch {
        Fail 'music-account: L unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # M/N: env none / 0 -> NO CLIENT ID expanded, disabled Connect, no toggle
    # =======================================================================
    foreach ($tok in @('none', '0')) {
        Reset-Store -Root $Store -LastPage 'home' -Static
        Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
        $proc = $null
        try {
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId $tok)
            if ($null -eq $proc) { Fail ("music-account: env $tok launcher starts") 'no main window within 20s' }
            else {
                Start-Sleep -Milliseconds 600
                $lay = Open-SpotifyBox -Proc $proc -SeededSpotify -Expanded
                $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
                Assert-True ($ec -eq 2) ("music-account: env $tok expands card (2 edits)") "visibleEdits=$ec"
                $shotM = Save-Shot $proc.Main ("music-account-25-env-{0}.png" -f $tok)
                Assert-CardGeometry $shotM.Path $lay.CardY 166 ("music-account: env $tok")
                Assert-PillCopy $shotM.Path $lay.CardY 'NO CLIENT ID' ("music-account: env $tok")
                Assert-ActionPrimary $shotM.Path $lay.CardY $actConnect $actConnecting $false ("music-account: env $tok")
                Assert-HelpCopy $shotM.Path $lay.HelpY 'NoClient' ("music-account: env $tok")
                Assert-ToggleAbsent $shotM.Path $lay.ToggleLinkY ("music-account: env $tok")
                Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
                Start-Sleep -Milliseconds 520
                $jM = Read-JsonRetry $jsonPath
                Assert-True (($null -ne $jM) -and ([string]$jM.SpotifyDisplayName -eq '') -and ([bool]$jM.SpotifyPremium -eq $false)) ("music-account: env $tok disabled Connect is inert") ("name='$($jM.SpotifyDisplayName)' premium=$($jM.SpotifyPremium)")
                Assert-True (-not (Test-Path -LiteralPath $tokenFile)) ("music-account: env $tok writes no token") 'spotify-token.dat exists'
                Assert-True (Test-Alive $proc) ("music-account: env $tok launcher alive")
            }
        } catch {
            Fail ("music-account: env $tok unexpected exception") $_.Exception.Message
        } finally {
            Stop-Launcher $proc
        }
    }

    # =======================================================================
    # O: env valid custom wins (no saved) -> collapsed 130, field/toggle hidden
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId $secondClientId)
        if ($null -eq $proc) { Fail 'music-account: O launcher starts (env valid custom)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: O env custom collapses card with 1 edit (URL only)' "visibleEdits=$ec"
            $idAt = Find-VisibleEditAt $proc.Shell $lay.ClientFieldCx $lay.ClientFieldCy
            Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: O env custom hides the Client ID field' "edits=" + [SClick]::EditInfo($proc.Shell)
            $shotO = Save-Shot $proc.Main 'music-account-26-envcustom-ready.png'
            Assert-CardGeometry $shotO.Path $lay.CardY 130 'music-account: O env custom'
            Assert-PillCopy $shotO.Path $lay.CardY 'READY' 'music-account: O env custom'
            Assert-ActionPrimary $shotO.Path $lay.CardY $actConnect $actConnecting $true 'music-account: O env custom'
            Assert-HelpCopy $shotO.Path $lay.HelpY 'Custom' 'music-account: O env custom'
            Assert-ToggleAbsent $shotO.Path $lay.ToggleLinkY 'music-account: O env custom'
            $jO = Read-JsonRetry $jsonPath
            Assert-True ([string]$jO.SpotifyClientId -eq '') 'music-account: O env custom is never written into launcher.json' ("SpotifyClientId='$($jO.SpotifyClientId)'")
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $oConn = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $oConn 'music-account: O env custom Connect saves Stub Listener + premium, JSON ClientId stays empty' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 0) 'music-account: O env custom Connect writes token' "len=$tokLen"
            Start-Sleep -Milliseconds 320
            $shotOc = Save-Shot $proc.Main 'music-account-27-envcustom-connected.png'
            Assert-CardGeometry $shotOc.Path $lay.CardY 130 'music-account: O env custom connected'
            Assert-PillCopy $shotOc.Path $lay.CardY 'CONNECTED' 'music-account: O env custom connected'
            Assert-ActionCard $shotOc.Path $lay.CardY $actConnected $actLimited 'music-account: O env custom connected'
            Assert-HelpCopy $shotOc.Path $lay.HelpY 'Connected' 'music-account: O env custom connected'
            Assert-StatusCopy $shotOc.Path $lay.StatusY $errConnected $errDisconnected $false 'music-account: O env custom connected'
            Assert-ToggleAbsent $shotOc.Path $lay.ToggleLinkY 'music-account: O env custom connected'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $oDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq '') } 4000
            Assert-True $oDisc 'music-account: O env custom Disconnect clears display + premium' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: O env custom Disconnect deletes token' 'spotify-token.dat still exists'
            Start-Sleep -Milliseconds 320
            $shotOd = Save-Shot $proc.Main 'music-account-28-envcustom-disconnected.png'
            Assert-PillCopy $shotOd.Path $lay.CardY 'READY' 'music-account: O env custom disconnected'
            Assert-ActionPrimary $shotOd.Path $lay.CardY $actConnect $actConnecting $true 'music-account: O env custom disconnected'
            Assert-True (Test-Alive $proc) 'music-account: O launcher alive after env custom connect/disconnect'
        }
    } catch {
        Fail 'music-account: O unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # P: env invalid string ignored -> built-in READY collapsed, toggle visible
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId 'bad id!')
        if ($null -eq $proc) { Fail 'music-account: P launcher starts (env invalid ignored)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: P invalid env ignored -> built-in collapsed 1 edit' "visibleEdits=$ec"
            $shotP = Save-Shot $proc.Main 'music-account-29-envinvalid-builtin.png'
            Assert-CardGeometry $shotP.Path $lay.CardY 130 'music-account: P env invalid'
            Assert-PillCopy $shotP.Path $lay.CardY 'READY' 'music-account: P env invalid'
            Assert-ActionPrimary $shotP.Path $lay.CardY $actConnect $actConnecting $true 'music-account: P env invalid'
            Assert-HelpCopy $shotP.Path $lay.HelpY 'BuiltIn' 'music-account: P env invalid'
            Assert-ToggleCopy $shotP.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: P env invalid'
            Assert-True (Test-Alive $proc) 'music-account: P launcher alive'
        }
    } catch {
        Fail 'music-account: P unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # P2: env invalid + saved custom -> falls through to saved custom (SettingsCustom)
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId 'bad id!')
        if ($null -eq $proc) { Fail 'music-account: P2 launcher starts (env invalid + saved custom)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: P2 invalid env ignored -> saved custom collapsed 1 edit' "visibleEdits=$ec"
            $shotP2 = Save-Shot $proc.Main 'music-account-30-envinvalid-saved-custom.png'
            Assert-CardGeometry $shotP2.Path $lay.CardY 130 'music-account: P2 env invalid + saved custom'
            Assert-PillCopy $shotP2.Path $lay.CardY 'READY' 'music-account: P2 env invalid + saved custom'
            Assert-ActionPrimary $shotP2.Path $lay.CardY $actConnect $actConnecting $true 'music-account: P2 env invalid + saved custom'
            Assert-HelpCopy $shotP2.Path $lay.HelpY 'Custom' 'music-account: P2 env invalid + saved custom'
            Assert-ToggleCopy $shotP2.Path $lay.ToggleLinkY $togBuiltIn $togOwn 'music-account: P2 env invalid + saved custom'
            Assert-True (Test-Alive $proc) 'music-account: P2 launcher alive'
        }
    } catch {
        Fail 'music-account: P2 unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # Q: env equal to built-in ID -> BuiltIn, collapsed, toggle visible, JSON empty
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId $builtInId)
        if ($null -eq $proc) { Fail 'music-account: Q launcher starts (env == built-in ID)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: Q env built-in ID -> built-in collapsed 1 edit' "visibleEdits=$ec"
            $shotQ = Save-Shot $proc.Main 'music-account-31-env-builtin.png'
            Assert-CardGeometry $shotQ.Path $lay.CardY 130 'music-account: Q env built-in'
            Assert-PillCopy $shotQ.Path $lay.CardY 'READY' 'music-account: Q env built-in'
            Assert-ActionPrimary $shotQ.Path $lay.CardY $actConnect $actConnecting $true 'music-account: Q env built-in'
            Assert-HelpCopy $shotQ.Path $lay.HelpY 'BuiltIn' 'music-account: Q env built-in'
            Assert-ToggleCopy $shotQ.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: Q env built-in'
            Assert-True (Test-Alive $proc) 'music-account: Q launcher alive'
        }
    } catch {
        Fail 'music-account: Q unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # R: legacy saved SpotifyClientId == built-in -> normalized to empty on disk, built-in READY
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $builtInId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: R launcher starts (legacy built-in saved ID)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 700
            $normOk = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
            Assert-True $normOk 'music-account: R legacy saved built-in ID normalizes to empty/null on disk after startup' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: R legacy built-in -> built-in collapsed 1 edit' "visibleEdits=$ec"
            $shotR = Save-Shot $proc.Main 'music-account-32-legacy-builtin.png'
            Assert-CardGeometry $shotR.Path $lay.CardY 130 'music-account: R legacy built-in'
            Assert-PillCopy $shotR.Path $lay.CardY 'READY' 'music-account: R legacy built-in'
            Assert-ActionPrimary $shotR.Path $lay.CardY $actConnect $actConnecting $true 'music-account: R legacy built-in'
            Assert-HelpCopy $shotR.Path $lay.HelpY 'BuiltIn' 'music-account: R legacy built-in'
            Assert-ToggleCopy $shotR.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: R legacy built-in'
            Assert-True (-not (Test-Path -LiteralPath $tokenFile)) 'music-account: R legacy built-in with no token writes no token' 'spotify-token.dat exists'
            Assert-True (Test-Alive $proc) 'music-account: R launcher alive'
        }
    } catch {
        Fail 'music-account: R unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # S: legacy custom preserved; toggle clears/expands; save/clear flow in expanded card
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: S launcher starts (legacy custom saved ID)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 650
            $jS = Read-JsonRetry $jsonPath
            Assert-True ([string]$jS.SpotifyClientId -eq $goodClientId) 'music-account: S legacy custom ID is preserved on startup' ("SpotifyClientId='$($jS.SpotifyClientId)'")
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $shotS = Save-Shot $proc.Main 'music-account-33-legacy-custom.png'
            Assert-CardGeometry $shotS.Path $lay.CardY 130 'music-account: S legacy custom'
            Assert-PillCopy $shotS.Path $lay.CardY 'READY' 'music-account: S legacy custom'
            Assert-ActionPrimary $shotS.Path $lay.CardY $actConnect $actConnecting $true 'music-account: S legacy custom'
            Assert-HelpCopy $shotS.Path $lay.HelpY 'Custom' 'music-account: S legacy custom'
            Assert-ToggleCopy $shotS.Path $lay.ToggleLinkY $togBuiltIn $togOwn 'music-account: S legacy custom'
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: S legacy custom opens collapsed with 1 edit' "visibleEdits=$ec"
            # Toggle (collapsed SettingsCustom) -> clears saved custom -> built-in collapsed.
            Click-At $proc.Shell ([int][Math]::Round($lay.ToggleCenterX)) ([int][Math]::Round($lay.ToggleCenterY))
            $sClr = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
            Assert-True $sClr 'music-account: S collapsed SettingsCustom toggle clears saved custom' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            Start-Sleep -Milliseconds 420
            $shotS2 = Save-Shot $proc.Main 'music-account-34-legacy-custom-cleared.png'
            Assert-CardGeometry $shotS2.Path $lay.CardY 130 'music-account: S cleared built-in'
            Assert-PillCopy $shotS2.Path $lay.CardY 'READY' 'music-account: S cleared built-in'
            Assert-HelpCopy $shotS2.Path $lay.HelpY 'BuiltIn' 'music-account: S cleared built-in'
            Assert-ToggleCopy $shotS2.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: S cleared built-in'
            Assert-StatusCopy $shotS2.Path $lay.StatusY $errClearedBuiltIn $errDisconnected $false 'music-account: S cleared built-in'
            # Toggle again (BuiltIn collapsed) -> expands 166, field empty, Hide Client ID.
            Click-At $proc.Shell ([int][Math]::Round($lay.ToggleCenterX)) ([int][Math]::Round($lay.ToggleCenterY))
            Start-Sleep -Milliseconds 450
            $layE = Get-MusicLayout -Online -Spotify -HasStatus -SpotifyExpanded
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: S toggle expands built-in card to 2 edits' "visibleEdits=$ec"
            $idEdit = Find-VisibleEditAt $proc.Shell $layE.ClientFieldCx $layE.ClientFieldCy
            $idText = if ($idEdit -ne [IntPtr]::Zero) { [SClick]::EditText($idEdit) } else { '<none>' }
            Assert-True ($idText -eq '') 'music-account: S expanded built-in field is empty' "text='$idText'"
            $shotS3 = Save-Shot $proc.Main 'music-account-35-expanded-builtin.png'
            Assert-CardGeometry $shotS3.Path $layE.CardY 166 'music-account: S expanded built-in'
            Assert-ToggleCopy $shotS3.Path $layE.ToggleLinkY $togHide $togOwn 'music-account: S expanded built-in'
            Assert-HelpCopy $shotS3.Path $layE.HelpY 'BuiltIn' 'music-account: S expanded built-in'
            # Save secondClientId -> SettingsCustom expanded, toggle Use built-in one-click ID.
            $null = Submit-ClientId -Proc $proc -Lay $layE -Text $secondClientId -How enter
            $sSave = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq $secondClientId } 3000
            Assert-True $sSave 'music-account: S expanded field save persists custom ID' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            Start-Sleep -Milliseconds 380
            $shotS4 = Save-Shot $proc.Main 'music-account-36-expanded-custom-saved.png'
            Assert-CardGeometry $shotS4.Path $layE.CardY 166 'music-account: S expanded custom saved'
            Assert-PillCopy $shotS4.Path $layE.CardY 'READY' 'music-account: S expanded custom saved'
            Assert-ActionPrimary $shotS4.Path $layE.CardY $actConnect $actConnecting $true 'music-account: S expanded custom saved'
            Assert-HelpCopy $shotS4.Path $layE.HelpY 'Custom' 'music-account: S expanded custom saved'
            Assert-ToggleCopy $shotS4.Path $layE.ToggleLinkY $togBuiltIn $togOwn 'music-account: S expanded custom saved'
            Assert-StatusCopy $shotS4.Path $layE.StatusY $errSaved $errDisconnected $false 'music-account: S expanded custom saved'
            # Clear field -> BuiltIn with expanded flag still true (2 edits, Hide Client ID).
            $null = Submit-ClientId -Proc $proc -Lay $layE -Text '' -How enter
            $sClr2 = Wait-JsonCustom $jsonPath { param($j) [string]$j.SpotifyClientId -eq '' } 3000
            Assert-True $sClr2 'music-account: S clearing expanded field clears saved custom ID' ("SpotifyClientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            Start-Sleep -Milliseconds 400
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 2) 'music-account: S cleared built-in keeps expanded flag (2 edits)' "visibleEdits=$ec"
            $shotS5 = Save-Shot $proc.Main 'music-account-37-expanded-builtin-cleared.png'
            Assert-CardGeometry $shotS5.Path $layE.CardY 166 'music-account: S expanded built-in cleared'
            Assert-PillCopy $shotS5.Path $layE.CardY 'READY' 'music-account: S expanded built-in cleared'
            Assert-HelpCopy $shotS5.Path $layE.HelpY 'BuiltIn' 'music-account: S expanded built-in cleared'
            Assert-ToggleCopy $shotS5.Path $layE.ToggleLinkY $togHide $togOwn 'music-account: S expanded built-in cleared'
            Assert-StatusCopy $shotS5.Path $layE.StatusY $errClearedBuiltIn $errDisconnected $false 'music-account: S expanded built-in cleared'
            # Hide Client ID -> collapsed built-in 130, 1 edit.
            Click-At $proc.Shell ([int][Math]::Round($layE.ToggleCenterX)) ([int][Math]::Round($layE.ToggleCenterY))
            Start-Sleep -Milliseconds 450
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: S Hide Client ID collapses to 1 edit' "visibleEdits=$ec"
            $shotS6 = Save-Shot $proc.Main 'music-account-38-hidden-builtin.png'
            Assert-CardGeometry $shotS6.Path $lay.CardY 130 'music-account: S hidden built-in'
            Assert-PillCopy $shotS6.Path $lay.CardY 'READY' 'music-account: S hidden built-in'
            Assert-ToggleCopy $shotS6.Path $lay.ToggleLinkY $togOwn $togBuiltIn 'music-account: S hidden built-in'
            Assert-True (Test-Alive $proc) 'music-account: S launcher alive after legacy custom flow'
        }
    } catch {
        Fail 'music-account: S unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # T: corrupt token + saved custom + stale display/premium -> deleted/cleared, READY,
    #    then Connect works with a real token; Disconnect clears
    # =======================================================================
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; SpotifyClientId = $goodClientId; SpotifyDisplayName = 'Stale Name'; SpotifyPremium = $true }
    $musicDir = Join-Path $Store 'music'
    if (-not (Test-Path -LiteralPath $musicDir)) { $null = New-Item -ItemType Directory -Force -Path $musicDir }
    [System.IO.File]::WriteAllBytes($tokenFile, [System.Text.Encoding]::ASCII.GetBytes('not-a-token'))
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: T launcher starts (corrupt token + saved custom)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 750
            $tRecon = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyClientId -eq $goodClientId) -and ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) } 3500
            Assert-True $tRecon 'music-account: T startup reconcile clears stale display/premium and keeps saved custom ID' ("clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)' name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium)")
            # Corrupt token is treated as no token (TokenStore.Load -> null); it is overwritten by the next Connect.
            $lay = Open-SpotifyBox -Proc $proc -SeededSpotify
            $shotT = Save-Shot $proc.Main 'music-account-39-corrupt-token-ready.png'
            Assert-CardGeometry $shotT.Path $lay.CardY 130 'music-account: T corrupt token ready'
            Assert-PillCopy $shotT.Path $lay.CardY 'READY' 'music-account: T corrupt token ready'
            Assert-ActionPrimary $shotT.Path $lay.CardY $actConnect $actConnecting $true 'music-account: T corrupt token ready'
            Assert-HelpCopy $shotT.Path $lay.HelpY 'Custom' 'music-account: T corrupt token ready'
            Assert-ToggleCopy $shotT.Path $lay.ToggleLinkY $togBuiltIn $togOwn 'music-account: T corrupt token ready'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $tConn = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq 'Stub Listener') -and ([bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $tConn 'music-account: T Connect after reconcile saves Stub Listener + premium + custom ID' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $tokLen = Get-TokenLength $tokenFile
            Assert-True ($tokLen -gt 11) 'music-account: T Connect writes a real (non-corrupt) token longer than the seeded garbage' "len=$tokLen"
            Start-Sleep -Milliseconds 320
            $shotTc = Save-Shot $proc.Main 'music-account-40-corrupt-token-connected.png'
            Assert-PillCopy $shotTc.Path $lay.CardY 'CONNECTED' 'music-account: T corrupt token connected'
            Assert-ActionCard $shotTc.Path $lay.CardY $actConnected $actLimited 'music-account: T corrupt token connected'
            Assert-HelpCopy $shotTc.Path $lay.HelpY 'Connected' 'music-account: T corrupt token connected'
            Assert-StatusCopy $shotTc.Path $lay.StatusY $errConnected $errDisconnected $false 'music-account: T corrupt token connected'
            Click-At $proc.Shell ([int][Math]::Round($lay.AccountActionCx)) ([int][Math]::Round($lay.AccountActionCy))
            $tDisc = Wait-JsonCustom $jsonPath { param($j) ([string]$j.SpotifyDisplayName -eq '') -and (-not [bool]$j.SpotifyPremium) -and ([string]$j.SpotifyClientId -eq $goodClientId) } 4000
            Assert-True $tDisc 'music-account: T Disconnect clears display + premium and keeps saved custom ID' ("name='$((Read-JsonRetry $jsonPath).SpotifyDisplayName)' premium=$((Read-JsonRetry $jsonPath).SpotifyPremium) clientId='$((Read-JsonRetry $jsonPath).SpotifyClientId)'")
            $gone = Wait-FileGone $tokenFile 2500
            Assert-True $gone 'music-account: T Disconnect deletes the real token' 'spotify-token.dat still exists'
            $shotTd = Save-Shot $proc.Main 'music-account-41-corrupt-token-disconnected.png'
            Assert-PillCopy $shotTd.Path $lay.CardY 'READY' 'music-account: T corrupt token disconnected'
            Assert-ActionPrimary $shotTd.Path $lay.CardY $actConnect $actConnecting $true 'music-account: T corrupt token disconnected'
            Assert-True (Test-Alive $proc) 'music-account: T launcher alive after corrupt token flow'
        }
    } catch {
        Fail 'music-account: T unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }

    # =======================================================================
    # U: P9 minimum supported window 1240x850 with Spotify link + status
    # =======================================================================
    $layMax = Get-MusicLayout -Online -Spotify -HasTrack -HasStatus
    Assert-True ($layMax.Ph -eq 666) 'music-account: U P9 max panel height with Spotify+track+status is 666' "ph=$($layMax.Ph)"
    Assert-True ($layMax.PanelY -eq 42 -and $layMax.PanelBottom -eq 708) 'music-account: U P9 at 1360x880 panel spans y=42..708' "panelY=$($layMax.PanelY) bottom=$($layMax.PanelBottom)"
    $toggleYMin = 850.0 - 34.0 - 86.0 - 44.0
    $panelYMin = [Math]::Max(8.0, $toggleYMin - 8.0 - $layMax.Ph)
    Assert-True ($panelYMin -eq 12 -and ($panelYMin + $layMax.Ph) -le ($toggleYMin - 8.0)) 'music-account: U P9 at 1240x850 panel fits y=12..678 above toggle' "panelY=$panelYMin bottom=$($panelYMin + $layMax.Ph) toggleY=$toggleYMin"
    Reset-Store -Root $Store -LastPage 'home' -Static
    Set-LauncherJson -StoreRoot $Store -Values @{ MusicSource = 'spotify'; MusicExternalUrlSpotify = 'https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT' }
    $proc = $null
    try {
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv (New-MusicEnv -Stub 'premium' -ClientId '')
        if ($null -eq $proc) { Fail 'music-account: U launcher starts (min window P9)' 'no main window within 20s' }
        else {
            Start-Sleep -Milliseconds 600
            [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
            Start-Sleep -Milliseconds 550
            $cr = New-Object SClick+RECT
            [SClick]::GetClientRect($proc.Shell, [ref]$cr) | Out-Null
            $cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
            Assert-True ($cw -eq 1240 -and $ch -eq 850) 'music-account: U window resizes to client 1240x850' "client=${cw}x${ch}"
            $shotClosed = Save-Shot $proc.Main 'music-account-42-min-closed.png'
            Click-At $proc.Shell 114 704
            Start-Sleep -Milliseconds 850
            $shotOpen = Save-Shot $proc.Main 'music-account-43-min-open.png'
            $minDiff = Get-ShotRectDiffCount $shotClosed.Path $shotOpen.Path 14 8 330 690
            Assert-True ($minDiff -gt 200) 'music-account: U min-window music box draws in (14,8,330,690)' "diff=$minDiff"
            $ec = @([SClick]::ChildEdits($proc.Shell, $true)).Count
            Assert-True ($ec -eq 1) 'music-account: U min-window collapsed Spotify shows 1 edit (URL only)' "visibleEdits=$ec"
            $idAt = Find-VisibleEditAt $proc.Shell 138 203
            Assert-True ($idAt -eq [IntPtr]::Zero) 'music-account: U min-window collapsed card has no Client ID box' "edits=" + [SClick]::EditInfo($proc.Shell)
            Assert-CardGeometry $shotOpen.Path 120 130 'music-account: U min-window'
            Assert-PillCopy $shotOpen.Path 120 'READY' 'music-account: U min-window'
            Assert-ToggleCopy $shotOpen.Path (120 + 70 + 38) $togOwn $togBuiltIn 'music-account: U min-window'
            Assert-True ((-not (Test-Path -LiteralPath $webviewDir)) -and (-not (Test-Path -LiteralPath $webDir)) -and (-not (Test-WebView2Child $proc.Pid))) 'music-account: U min-window host off creates no webview2/web' ("webview2=$(Test-Path $webviewDir) web=$(Test-Path $webDir) children=" + ((Get-ChildProcessNames $proc.Pid) -join ','))
            Assert-True (Test-Alive $proc) 'music-account: U launcher alive at 1240x850'
        }
    } catch {
        Fail 'music-account: U unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: preflight (L1: --preflight CLI + Home preflight line)
# ---------------------------------------------------------------------------
function Invoke-Preflight {
    Write-Host '--- scenario: preflight ---'
    $fixtureRoot = "$Store-fixtures"
    $goodGame = Join-Path $fixtureRoot 'game'
    $badGame = Join-Path $fixtureRoot 'nope'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $modsJson = Join-Path $Store 'data\mods.json'
    $proc = $null
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        if (Test-Path -LiteralPath $fixtureRoot) { Remove-Item -LiteralPath $fixtureRoot -Recurse -Force }
        $null = New-Item -ItemType Directory -Force -Path (Join-Path $goodGame 'game')
        Write-Utf8Text (Join-Path $goodGame 'game\game_scarlett_master.exe') 'stub'
        Set-LauncherJson $Store @{ GameDir = $goodGame; UseCustomConfig = $false }

        # ---- valid store: CLI JSON + text ----
        $r = Invoke-LauncherCliJson $Exe @('--preflight', '--store', $Store)
        $j = $r.Json
        Assert-True ($r.ExitCode -eq 0) 'preflight: valid store --preflight --json exits 0' "exit=$($r.ExitCode) stderr=$($r.StdErr.Trim())"
        $okFlags = ($null -ne $j) -and ([bool]$j.ok) -and ([int]$j.blockers -eq 0) -and ([int]$j.warnings -eq 0)
        Assert-True $okFlags 'preflight: valid store JSON ok=true blockers=0 warnings=0' ("json=" + $r.StdOut.Trim())
        $ids = @()
        if ($j) { $ids = @($j.items | ForEach-Object { [string]$_.id }) }
        Assert-True (($ids -join ',') -eq 'game-exe,custom-toml,mods-json,disk-free,store-writable') 'preflight: valid store item ids are game-exe, custom-toml, mods-json, disk-free, store-writable' ("ids=" + ($ids -join ','))
        $notOk = @()
        if ($j) { $notOk = @($j.items | Where-Object { -not [bool]$_.ok }) }
        Assert-True ($notOk.Count -eq 0) 'preflight: valid store all five items report ok' ("notOk=" + (($notOk | ForEach-Object { $_.id }) -join ','))
        $itemGame = $null; $itemCustom = $null; $itemMods = $null
        if ($j -and @($j.items).Count -ge 3) {
            $itemGame = @($j.items | Where-Object { $_.id -eq 'game-exe' })[0]
            $itemCustom = @($j.items | Where-Object { $_.id -eq 'custom-toml' })[0]
            $itemMods = @($j.items | Where-Object { $_.id -eq 'mods-json' })[0]
        }
        $expectedExe = Join-Path $goodGame 'game\game_scarlett_master.exe'
        Assert-True (($null -ne $itemGame) -and [bool]$itemGame.ok -and (-not [bool]$itemGame.blocking) -and ([string]$itemGame.detail -ieq $expectedExe)) 'preflight: game-exe item is ok, not flagged blocking, detail is the resolved fixture exe path' ("detail=$($itemGame.detail) expected=$expectedExe blocking=$($itemGame.blocking)")
        Assert-True (($null -ne $itemCustom) -and (-not [bool]$itemCustom.blocking) -and [bool]$itemCustom.ok) 'preflight: custom-toml item is non-blocking and ok when UseCustomConfig=false' ("item=$($itemCustom | ConvertTo-Json -Compress)")
        Assert-True (($null -ne $itemMods) -and (-not [bool]$itemMods.blocking) -and [bool]$itemMods.ok) 'preflight: mods-json item is non-blocking and ok for []' ("item=$($itemMods | ConvertTo-Json -Compress)")

        $t = Invoke-LauncherCli -ExePath $Exe -Arguments @('--preflight', '--store', $Store)
        $tLines = Split-OutputLines $t.StdOut
        Assert-True ($t.ExitCode -eq 0) 'preflight: valid store --preflight text exits 0' "exit=$($t.ExitCode)"
        Assert-True (($tLines.Count -ge 6) -and ($tLines[0].Trim() -eq 'Preflight: ready')) 'preflight: valid text first line is "Preflight: ready"' ("text=" + ($tLines -join ' | '))
        Assert-True ((@($tLines | Where-Object { $_ -match '^\s+\[ok\] (game-exe|custom-toml|mods-json|disk-free|store-writable): .+' }).Count) -eq 5) 'preflight: valid text lists five [ok] item lines' ("text=" + ($tLines -join ' | '))

        # ---- Home paints the ready preflight line in green ----
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'preflight: launcher starts (valid store)' 'no main window within 20s'; return }
        Pass 'preflight: launcher starts (valid store)'
        Start-Sleep -Milliseconds 550
        $probeValid = Wait-ShotProbe $proc.Main 'preflight-00-home-valid.png' {
            param($s)
            $g = Get-ShotColorCount $s.Path 276 746 580 764 0x4C 0xF0 0xAE 45
            [pscustomobject]@{ Ok = ($g -ge 6); Green = $g }
        }
        $shotValid = $probeValid.Shot
        $greenValid = [int]$probeValid.Value.Green
        $roseValid = Get-ShotColorCount $shotValid.Path 276 746 580 764 0xFF 0x6E 0x90 45
        Assert-True ($greenValid -ge 6) 'preflight: Home paints the ready preflight line in green' "green=$greenValid band=(276,746,580,764)"
        Assert-True ($roseValid -eq 0) 'preflight: Home ready preflight band has no rose pixels' "rose=$roseValid"
        Assert-True (Test-Alive $proc) 'preflight: launcher alive on valid Home'
        Stop-Launcher $proc; $proc = $null

        # ---- broken store: invalid GameDir + UseCustomConfig missing file + corrupt mods.json ----
        Set-LauncherJson $Store @{ GameDir = $badGame; UseCustomConfig = $true }
        Write-Utf8Text $modsJson '{ not json'
        $r2 = Invoke-LauncherCliJson $Exe @('--preflight', '--store', $Store)
        $j2 = $r2.Json
        Assert-True ($r2.ExitCode -eq 1) 'preflight: broken store --preflight --json exits 1' "exit=$($r2.ExitCode)"
        $b2 = ($null -ne $j2) -and (-not [bool]$j2.ok) -and ([int]$j2.blockers -eq 1) -and ([int]$j2.warnings -eq 2)
        Assert-True $b2 'preflight: broken store JSON ok=false blockers=1 warnings=2' ("json=" + $r2.StdOut.Trim())
        $byId = @{}
        if ($j2) { foreach ($it in $j2.items) { $byId[[string]$it.id] = $it } }
        Assert-True (($byId.ContainsKey('game-exe')) -and (-not [bool]$byId['game-exe'].ok) -and [bool]$byId['game-exe'].blocking -and ([string]$byId['game-exe'].detail -like 'Game executable not found:*')) 'preflight: broken store game-exe is not ok, blocking, detail "Game executable not found: ..."' ("item=$($byId['game-exe'] | ConvertTo-Json -Compress)")
        Assert-True (($byId.ContainsKey('custom-toml')) -and (-not [bool]$byId['custom-toml'].ok) -and (-not [bool]$byId['custom-toml'].blocking) -and ([string]$byId['custom-toml'].detail -like '*custom.toml is missing*')) 'preflight: broken store custom-toml warning reports missing config\custom.toml' ("item=$($byId['custom-toml'] | ConvertTo-Json -Compress)")
        Assert-True (($byId.ContainsKey('mods-json')) -and (-not [bool]$byId['mods-json'].ok) -and (-not [bool]$byId['mods-json'].blocking) -and ([string]$byId['mods-json'].detail -like '*corrupt*')) 'preflight: broken store mods-json warning reports corrupt data\mods.json' ("item=$($byId['mods-json'] | ConvertTo-Json -Compress)")
        Assert-True (($byId.ContainsKey('disk-free')) -and [bool]$byId['disk-free'].ok -and ($byId.ContainsKey('store-writable')) -and [bool]$byId['store-writable'].ok) 'preflight: broken store disk-free and store-writable stay ok'

        $t2 = Invoke-LauncherCli -ExePath $Exe -Arguments @('--preflight', '--store', $Store)
        $t2Lines = Split-OutputLines $t2.StdOut
        Assert-True ($t2.ExitCode -eq 1) 'preflight: broken store --preflight text exits 1' "exit=$($t2.ExitCode)"
        Assert-True (($t2Lines.Count -ge 6) -and ($t2Lines[0].Trim() -eq 'Preflight: 1 blocker, 2 warnings — see Diagnostics')) 'preflight: broken text first line "Preflight: 1 blocker, 2 warnings — see Diagnostics"' ("text=" + ($t2Lines -join ' | '))
        Assert-True ((@($t2Lines | Where-Object { $_ -match '^\s+\[BLOCK\] game-exe: Game executable not found: ' }).Count) -eq 1) 'preflight: broken text has [BLOCK] game-exe line' ("text=" + ($t2Lines -join ' | '))
        Assert-True ((@($t2Lines | Where-Object { $_ -match '^\s+\[warn\] custom-toml: ' }).Count) -eq 1) 'preflight: broken text has [warn] custom-toml line' ("text=" + ($t2Lines -join ' | '))
        Assert-True ((@($t2Lines | Where-Object { $_ -match '^\s+\[warn\] mods-json: data\\mods\.json is corrupt; mods load as empty\.' }).Count) -eq 1) 'preflight: broken text has [warn] mods-json line' ("text=" + ($t2Lines -join ' | '))

        # ---- Home paints the blocker preflight line in rose ----
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'preflight: launcher starts (broken store)' 'no main window within 20s'; return }
        Pass 'preflight: launcher starts (broken store)'
        Start-Sleep -Milliseconds 550
        $probeBroken = Wait-ShotProbe $proc.Main 'preflight-01-home-blockers.png' {
            param($s)
            $ro = Get-ShotColorCount $s.Path 276 746 580 764 0xFF 0x6E 0x90 45
            [pscustomobject]@{ Ok = ($ro -ge 6); Rose = $ro }
        }
        $shotBroken = $probeBroken.Shot
        $roseBroken = [int]$probeBroken.Value.Rose
        $greenBroken = Get-ShotColorCount $shotBroken.Path 276 746 580 764 0x4C 0xF0 0xAE 45
        Assert-True ($roseBroken -ge 6) 'preflight: Home paints the blocker preflight line in rose' "rose=$roseBroken band=(276,746,580,764)"
        Assert-True ($greenBroken -eq 0) 'preflight: Home blocker preflight band has no green pixels' "green=$greenBroken"
        $bDiff = Get-ShotRectDiffCount $shotValid.Path $shotBroken.Path 276 744 580 766
        Assert-True ($bDiff -gt 20) 'preflight: Home preflight line screenshot differs between ready and blockers' "diff=$bDiff"
        Assert-True (Test-Alive $proc) 'preflight: launcher alive on broken Home'
        Stop-Launcher $proc; $proc = $null

        # ---- warnings only: valid game dir, UseCustomConfig false, corrupt mods.json ----
        Set-LauncherJson $Store @{ GameDir = $goodGame; UseCustomConfig = $false }
        $r3 = Invoke-LauncherCliJson $Exe @('--preflight', '--store', $Store)
        $j3 = $r3.Json
        $wOnly = ($r3.ExitCode -eq 0) -and ($null -ne $j3) -and [bool]$j3.ok -and ([int]$j3.blockers -eq 0) -and ([int]$j3.warnings -eq 1)
        Assert-True $wOnly 'preflight: warnings-only store --preflight --json exits 0 with ok=true blockers=0 warnings=1' ("exit=$($r3.ExitCode) json=" + $r3.StdOut.Trim())
        $t3 = Invoke-LauncherCli -ExePath $Exe -Arguments @('--preflight', '--store', $Store)
        $t3Lines = Split-OutputLines $t3.StdOut
        Assert-True (($t3.ExitCode -eq 0) -and ($t3Lines.Count -ge 1) -and ($t3Lines[0].Trim() -eq 'Preflight: 1 warning — see Diagnostics')) 'preflight: warnings-only text first line "Preflight: 1 warning — see Diagnostics"' ("exit=$($t3.ExitCode) text=" + ($t3Lines -join ' | '))
        Assert-True ((@($t3Lines | Where-Object { $_ -match '^\s+\[warn\] mods-json: ' }).Count) -eq 1) 'preflight: warnings-only text has [warn] mods-json line' ("text=" + ($t3Lines -join ' | '))

        # ---- LAU-2: corrupt custom.toml (garbage / stray '=') with UseCustomConfig=true -> custom-toml warning, exit 0 ----
        $customToml = Join-Path $Store 'config\custom.toml'
        Write-Utf8Text $modsJson '[]'
        Set-LauncherJson $Store @{ GameDir = $goodGame; UseCustomConfig = $true }
        foreach ($garbage in @('just some garbage text without sections', 'not a section = nope')) {
            Write-Utf8Text $customToml ($garbage + "`n")
            $rC = Invoke-LauncherCliJson $Exe @('--preflight', '--store', $Store)
            $jC = $rC.Json
            $ctItem = $null
            if ($jC -and @($jC.items).Count -ge 2) { $ctItem = @($jC.items | Where-Object { $_.id -eq 'custom-toml' })[0] }
            $ctOk = ($rC.ExitCode -eq 0) -and ($null -ne $jC) -and [bool]$jC.ok -and ([int]$jC.blockers -eq 0) -and ([int]$jC.warnings -eq 1) -and ($null -ne $ctItem) -and (-not [bool]$ctItem.ok) -and (-not [bool]$ctItem.blocking) -and ([string]$ctItem.detail -eq 'custom.toml is corrupt or has no parseable named [section] key = value entries.')
            Assert-True $ctOk "preflight: corrupt custom.toml ($garbage) with UseCustomConfig=true -> exit 0, blockers=0, warnings=1, custom-toml non-blocking warning with exact detail" ("exit=$($rC.ExitCode) json=" + $rC.StdOut.Trim())
        }
        $tC = Invoke-LauncherCli -ExePath $Exe -Arguments @('--preflight', '--store', $Store)
        $tCLines = Split-OutputLines $tC.StdOut
        Assert-True (($tC.ExitCode -eq 0) -and ($tCLines.Count -ge 1) -and ($tCLines[0].Trim() -eq 'Preflight: 1 warning — see Diagnostics') -and (@($tCLines | Where-Object { $_ -match '^\s+\[warn\] custom-toml: custom\.toml is corrupt or has no parseable named \[section\] key = value entries\.$' }).Count -eq 1)) 'preflight: corrupt custom.toml text first line "Preflight: 1 warning — see Diagnostics" with [warn] custom-toml line' ("exit=$($tC.ExitCode) text=" + ($tCLines -join ' | '))

        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'preflight: launcher starts (warnings store)' 'no main window within 20s'; return }
        Pass 'preflight: launcher starts (warnings store)'
        Start-Sleep -Milliseconds 550
        $probeWarn = Wait-ShotProbe $proc.Main 'preflight-02-home-warning.png' {
            param($s)
            $am = Get-ShotColorCount $s.Path 276 746 580 764 0xFF 0xC9 0x6E 45
            [pscustomobject]@{ Ok = ($am -ge 6); Amber = $am }
        }
        $shotWarn = $probeWarn.Shot
        $amberWarn = [int]$probeWarn.Value.Amber
        $roseWarn = Get-ShotColorCount $shotWarn.Path 276 746 580 764 0xFF 0x6E 0x90 45
        $greenWarn = Get-ShotColorCount $shotWarn.Path 276 746 580 764 0x4C 0xF0 0xAE 45
        Assert-True ($amberWarn -ge 6) 'preflight: Home paints the warnings preflight line in amber' "amber=$amberWarn band=(276,746,580,764)"
        Assert-True (($roseWarn -eq 0) -and ($greenWarn -eq 0)) 'preflight: Home warning preflight band has no rose or green pixels' "rose=$roseWarn green=$greenWarn"
        Assert-True (Test-Alive $proc) 'preflight: launcher alive on warnings Home'
        Stop-Launcher $proc; $proc = $null

        # ---- --game-dir overrides GameDir for the check only (does not save) ----
        Set-LauncherJson $Store @{ GameDir = $badGame; UseCustomConfig = $false }
        Write-Utf8Text $modsJson '[]'
        $rBad = Invoke-LauncherCliJson $Exe @('--preflight', '--store', $Store)
        Assert-True (($rBad.ExitCode -eq 1) -and ($null -ne $rBad.Json) -and ([int]$rBad.Json.blockers -eq 1)) 'preflight: missing GameDir without --game-dir exits 1 with 1 blocker' ("exit=$($rBad.ExitCode) json=" + $rBad.StdOut.Trim())
        $rOv = Invoke-LauncherCliJson $Exe @('--preflight', '--game-dir', $goodGame, '--store', $Store)
        $ovOk = ($rOv.ExitCode -eq 0) -and ($null -ne $rOv.Json) -and [bool]$rOv.Json.ok -and ([int]$rOv.Json.blockers -eq 0) -and ([int]$rOv.Json.warnings -eq 0) -and ([string]$rOv.Json.items[0].detail -like '*game_scarlett_master.exe*')
        Assert-True $ovOk 'preflight: --game-dir goodGame overrides an invalid stored GameDir and exits 0' ("exit=$($rOv.ExitCode) json=" + $rOv.StdOut.Trim())
        $afterOv = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $afterOv) -and ([string]$afterOv.GameDir -eq $badGame)) 'preflight: --game-dir does not save GameDir to launcher.json' ("GameDir=$($afterOv.GameDir)")
    } catch {
        Fail 'preflight: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: sessions (L2: --sessions CLI + Home session line)
# ---------------------------------------------------------------------------
function Invoke-Sessions {
    Write-Host '--- scenario: sessions ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $sessionsFile = Join-Path $Store 'state\sessions.jsonl'
    $proc = $null
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $seed = @(
            '{"startedUtc":"2026-12-30T10:00:00.0000000Z","endedUtc":"2026-12-30T11:00:00.0000000Z","seconds":3600,"preset":"fidelity30","kind":"play","exit":0}'
            'not-json-corrupt'
            '{"startedUtc":"2026-12-30T12:00:00.0000000Z","endedUtc":"2026-12-30T12:30:00.0000000Z","seconds":1800,"preset":"fidelity30","kind":"play","exit":0}'
            '{"startedUtc":"2026-12-30T13:00:00.0000000Z","endedUtc":"2026-12-30T13:01:00.0000000Z","seconds":60,"preset":"fidelity30","kind":"benchmark","exit":0}'
        ) -join "`n"
        Write-Utf8Text $sessionsFile ($seed + "`n")

        $r = Invoke-LauncherCliJson $Exe @('--sessions', '--store', $Store)
        $j = $r.Json
        Assert-True ($r.ExitCode -eq 0) 'sessions: --sessions --json exits 0' "exit=$($r.ExitCode)"
        $sumOk = ($null -ne $j) -and ([int]$j.sessions -eq 3) -and ([double]$j.playSeconds -eq 5400) -and ([double]$j.benchSeconds -eq 60) -and (@($j.recent).Count -eq 3)
        Assert-True $sumOk 'sessions: JSON sessions=3 playSeconds=5400 benchSeconds=60 recent count=3 (corrupt line skipped)' ("json=" + $r.StdOut.Trim())
        $recent = @()
        if ($j) { $recent = @($j.recent) }
        $firstOk = ($recent.Count -ge 3) -and ([string]$recent[0].startedUtc -eq '2026-12-30T10:00:00.0000000Z') -and ([string]$recent[0].endedUtc -eq '2026-12-30T11:00:00.0000000Z') -and ([double]$recent[0].seconds -eq 3600) -and ([string]$recent[0].preset -eq 'fidelity30') -and ([string]$recent[0].kind -eq 'play') -and ([int]$recent[0].exit -eq 0)
        Assert-True $firstOk 'sessions: recent[0] carries startedUtc/endedUtc/seconds=3600/preset/kind=play/exit=0' ("recent0=" + ($recent[0] | ConvertTo-Json -Compress))
        $orderOk = ($recent.Count -eq 3) -and ([string]$recent[1].kind -eq 'play') -and ([double]$recent[1].seconds -eq 1800) -and ([string]$recent[1].startedUtc -eq '2026-12-30T12:00:00.0000000Z') -and ([string]$recent[2].kind -eq 'benchmark') -and ([double]$recent[2].seconds -eq 60) -and ([string]$recent[2].startedUtc -eq '2026-12-30T13:00:00.0000000Z')
        Assert-True $orderOk 'sessions: recent is append order (play 3600, play 1800, benchmark 60) oldest to newest' ("recent=" + (($recent | ForEach-Object { "$($_.kind):$($_.seconds)" }) -join ','))

        $t = Invoke-LauncherCli -ExePath $Exe -Arguments @('--sessions', '--store', $Store)
        $tLines = Split-OutputLines $t.StdOut
        Assert-True ($t.ExitCode -eq 0) 'sessions: --sessions text exits 0' "exit=$($t.ExitCode)"
        Assert-True (($tLines.Count -ge 5) -and ($tLines[0].Trim() -eq 'Played 1h 30m · 3 sessions')) 'sessions: text first line "Played 1h 30m · 3 sessions"' ("lines=" + ($tLines -join ' | '))
        Assert-True (($tLines.Count -ge 2) -and ($tLines[1].Trim() -eq 'Play 1h 30m · bench 1m 0s')) 'sessions: text second line "Play 1h 30m · bench 1m 0s"' ("lines=" + ($tLines -join ' | '))
        Assert-True ((@($tLines | Where-Object { $_ -match '^\s+2026-12-30T10:00:00\.0000000Z\s+play\s+fidelity30\s+3600\.0s\s+exit 0$' }).Count) -eq 1) 'sessions: text lists the 3600.0s play row' ("lines=" + ($tLines -join ' | '))

        # ---- Home paints the seeded session line ----
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'sessions: launcher starts (seeded)' 'no main window within 20s'; return }
        Pass 'sessions: launcher starts (seeded)'
        Start-Sleep -Milliseconds 550
        $shotSeed = Save-Shot $proc.Main 'sessions-00-home-seeded.png'
        Assert-True ($shotSeed.Colors -gt 8) 'sessions: Home painted with seeded sessions' "colors=$($shotSeed.Colors)"
        $text2Seed = Get-ShotColorCount $shotSeed.Path 276 724 580 742 0xC6 0xD0 0xE4 45
        Assert-True ($text2Seed -ge 10) 'sessions: Home paints the session line in the Active profile card band' "text2=$text2Seed band=(276,724,580,742)"
        Assert-True (Test-Alive $proc) 'sessions: launcher alive on seeded Home'
        Stop-Launcher $proc; $proc = $null

        # ---- missing file -> zeros; corrupt-only -> zeros ----
        Reset-Store -Root $Store -LastPage 'home' -Static
        $rEmpty = Invoke-LauncherCliJson $Exe @('--sessions', '--store', $Store)
        $jE = $rEmpty.Json
        $emptyOk = ($rEmpty.ExitCode -eq 0) -and ($null -ne $jE) -and ([int]$jE.sessions -eq 0) -and ([double]$jE.playSeconds -eq 0) -and ([double]$jE.benchSeconds -eq 0) -and (@($jE.recent).Count -eq 0)
        Assert-True $emptyOk 'sessions: missing state\sessions.jsonl -> zeros and empty recent' ("json=" + $rEmpty.StdOut.Trim())
        $tE = Invoke-LauncherCli -ExePath $Exe -Arguments @('--sessions', '--store', $Store)
        $tELines = Split-OutputLines $tE.StdOut
        Assert-True (($tELines.Count -ge 2) -and ($tELines[0].Trim() -eq 'Played 0s · 0 sessions') -and ($tELines[1].Trim() -eq 'Play 0s · bench 0s')) 'sessions: missing file text "Played 0s · 0 sessions" / "Play 0s · bench 0s"' ("lines=" + ($tELines -join ' | '))

        Write-Utf8Text $sessionsFile ("not-json-1`n{ broken`n`nnot-json-2`n")
        $rC = Invoke-LauncherCliJson $Exe @('--sessions', '--store', $Store)
        $jC = $rC.Json
        $corruptOk = ($rC.ExitCode -eq 0) -and ($null -ne $jC) -and ([int]$jC.sessions -eq 0) -and ([double]$jC.playSeconds -eq 0) -and ([double]$jC.benchSeconds -eq 0) -and (@($jC.recent).Count -eq 0)
        Assert-True $corruptOk 'sessions: corrupt-only sessions.jsonl is skipped -> zeros' ("json=" + $rC.StdOut.Trim())
        $tC = Invoke-LauncherCli -ExePath $Exe -Arguments @('--sessions', '--store', $Store)
        $tCLines = Split-OutputLines $tC.StdOut
        Assert-True (($tCLines.Count -ge 1) -and ($tCLines[0].Trim() -eq 'Played 0s · 0 sessions')) 'sessions: corrupt-only text "Played 0s · 0 sessions"' ("text=" + ($tCLines -join ' | '))

        # ---- Home session line differs between seeded and empty store ----
        Remove-Item -LiteralPath $sessionsFile -Force
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'sessions: launcher starts (empty)' 'no main window within 20s'; return }
        Pass 'sessions: launcher starts (empty)'
        Start-Sleep -Milliseconds 550
        $shotEmpty = Save-Shot $proc.Main 'sessions-01-home-empty.png'
        $text2Empty = Get-ShotColorCount $shotEmpty.Path 276 724 580 742 0xC6 0xD0 0xE4 45
        Assert-True ($text2Empty -ge 6) 'sessions: empty Home still paints the session line band' "text2=$text2Empty"
        $lineDiff = Get-ShotRectDiffCount $shotSeed.Path $shotEmpty.Path 276 724 580 742
        Assert-True ($lineDiff -gt 15) 'sessions: Home session line differs between seeded (1h 30m · 3 sessions) and empty (0s · 0 sessions)' "diff=$lineDiff"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'sessions: no dialog on Home'
        Assert-True (Test-Alive $proc) 'sessions: launcher alive on empty Home'
        Stop-Launcher $proc; $proc = $null

        # ---- 12 entries: totals, recent capped at 10 (newest 10, append order) ----
        $lines12 = New-Object System.Collections.Generic.List[string]
        for ($i = 1; $i -le 12; $i++) {
            $secs = 60
            $kind = 'play'
            if ($i -eq 12) { $secs = 45; $kind = 'benchmark' }
            $lines12.Add(('{{"startedUtc":"2026-12-30T00:00:{0:00}.0000000Z","endedUtc":"2026-12-30T00:01:{0:00}.0000000Z","seconds":{1},"preset":"fidelity30","kind":"{2}","exit":0}}' -f $i, $secs, $kind))
        }
        Write-Utf8Text $sessionsFile (($lines12 -join "`n") + "`n")
        $r12 = Invoke-LauncherCliJson $Exe @('--sessions', '--store', $Store)
        $j12 = $r12.Json
        $twelveOk = ($r12.ExitCode -eq 0) -and ($null -ne $j12) -and ([int]$j12.sessions -eq 12) -and ([double]$j12.playSeconds -eq 660) -and ([double]$j12.benchSeconds -eq 45) -and (@($j12.recent).Count -eq 10)
        $twelveDetail = "exit=$($r12.ExitCode) json=" + $r12.StdOut.Trim()
        Assert-True $twelveOk 'sessions: 12 entries -> sessions=12 playSeconds=660 benchSeconds=45 recent capped at 10' $twelveDetail
        $rec12 = @()
        if ($j12) { $rec12 = @($j12.recent) }
        $capOk = ($rec12.Count -eq 10) -and ([string]$rec12[0].startedUtc -eq '2026-12-30T00:00:03.0000000Z') -and ([string]$rec12[9].startedUtc -eq '2026-12-30T00:00:12.0000000Z') -and ([string]$rec12[9].kind -eq 'benchmark')
        Assert-True $capOk 'sessions: recent keeps the newest 10 in append order (entry 3 first, entry 12 last)' ("count=$($rec12.Count) first=$($rec12[0].startedUtc) last=$($rec12[-1].startedUtc) kindLast=$($rec12[-1].kind)")
        $t12 = Invoke-LauncherCli -ExePath $Exe -Arguments @('--sessions', '--store', $Store)
        $t12Lines = Split-OutputLines $t12.StdOut
        Assert-True (($t12Lines.Count -ge 2) -and ($t12Lines[0].Trim() -eq 'Played 11m 0s · 12 sessions') -and ($t12Lines[1].Trim() -eq 'Play 11m 0s · bench 45s')) 'sessions: 12 entries text "Played 11m 0s · 12 sessions" / "Play 11m 0s · bench 45s"' ("lines=" + (($t12Lines | Select-Object -First 2) -join ' | '))

        # ---- single 42s play -> singular session wording ----
        Write-Utf8Text $sessionsFile ('{"startedUtc":"2026-12-30T00:00:01.0000000Z","endedUtc":"2026-12-30T00:00:43.0000000Z","seconds":42,"preset":"fidelity30","kind":"play","exit":0}' + "`n")
        $t1 = Invoke-LauncherCli -ExePath $Exe -Arguments @('--sessions', '--store', $Store)
        $t1Lines = Split-OutputLines $t1.StdOut
        Assert-True (($t1Lines.Count -ge 2) -and ($t1Lines[0].Trim() -eq 'Played 42s · 1 session') -and ($t1Lines[1].Trim() -eq 'Play 42s · bench 0s')) 'sessions: single 42s play -> "Played 42s · 1 session" / "Play 42s · bench 0s"' ("lines=" + ($t1Lines -join ' | '))
    } catch {
        Fail 'sessions: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: log-digest (L3: --log-digest CLI + Diagnostics digest paint)
# ---------------------------------------------------------------------------
function Invoke-LogDigest {
    Write-Host '--- scenario: log-digest ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $logsDir = Join-Path $Store 'logs'
    $logFile = Join-Path $logsDir '20261231-100000-fidelity30.log'
    $stdoutFile = Join-Path $logsDir '20261231-100000-fidelity30.stdout.log'
    $proc = $null
    $fixture = @(
        '2026-12-31 10:00:00 INFO engine boot'
        '2026-12-31 10:00:01 WARN shader cache stale'
        '2026-12-31 10:00:02 WARN something minor'
        '2026-12-31 10:00:03 ERROR pipeline creation failed for pso_12'
        '2026-12-31 10:00:04 ERROR device lost: DXGI_ERROR_DEVICE_REMOVED'
        '2026-12-31 10:00:05 INFO mod loaded: alpha'
        '2026-12-31 10:00:06 EXCEPTION E1234 in render thread'
    ) -join "`n"
    $top0 = '2026-12-31 10:00:04 ERROR device lost: DXGI_ERROR_DEVICE_REMOVED'
    $top1 = '2026-12-31 10:00:01 WARN shader cache stale'
    $top2 = '2026-12-31 10:00:03 ERROR pipeline creation failed for pso_12'
    $textExpected = 'Log: 3 errors · 2 warnings · 2 shader/pipeline · 1 mod line — top: ' + $top0
    try {
        # ---- empty store (logs dir exists but empty) -> zeros + "Log: no log loaded" ----
        Reset-Store -Root $Store -LastPage 'home' -Static
        $rEmpty = Invoke-LauncherCliJson $Exe @('--log-digest', '--store', $Store)
        $jE = $rEmpty.Json
        $zeroOk = ($rEmpty.ExitCode -eq 0) -and ($null -ne $jE) -and ([int]$jE.errors -eq 0) -and ([int]$jE.warnings -eq 0) -and ([int]$jE.shaderFailures -eq 0) -and ([int]$jE.modLines -eq 0) -and (@($jE.topFindings).Count -eq 0)
        Assert-True $zeroOk 'log-digest: empty logs dir --log-digest --json -> zeros and empty topFindings' ("json=" + $rEmpty.StdOut.Trim())
        $tE = Invoke-LauncherCli -ExePath $Exe -Arguments @('--log-digest', '--store', $Store)
        Assert-True (($tE.ExitCode -eq 0) -and ($tE.StdOut.Trim() -eq 'Log: no log loaded')) 'log-digest: empty logs dir text "Log: no log loaded"' ("text=" + $tE.StdOut.Trim())

        # ---- missing logs dir -> zeros + "Log: no log loaded" ----
        Remove-Item -LiteralPath $logsDir -Recurse -Force
        $rMiss = Invoke-LauncherCliJson $Exe @('--log-digest', '--store', $Store)
        $jM = $rMiss.Json
        $missOk = ($rMiss.ExitCode -eq 0) -and ($null -ne $jM) -and ([int]$jM.errors -eq 0) -and ([int]$jM.warnings -eq 0) -and ([int]$jM.shaderFailures -eq 0) -and ([int]$jM.modLines -eq 0) -and (@($jM.topFindings).Count -eq 0)
        Assert-True $missOk 'log-digest: missing logs dir --log-digest --json -> zeros' ("json=" + $rMiss.StdOut.Trim())
        $tM = Invoke-LauncherCli -ExePath $Exe -Arguments @('--log-digest', '--store', $Store)
        Assert-True (($tM.ExitCode -eq 0) -and ($tM.StdOut.Trim() -eq 'Log: no log loaded')) 'log-digest: missing logs dir text "Log: no log loaded"' ("text=" + $tM.StdOut.Trim())

        # ---- only a *.stdout.log present is ignored ----
        $null = New-Item -ItemType Directory -Force -Path $logsDir
        Write-Utf8Text $stdoutFile '2026-12-31 10:00:00 ERROR device lost: should be ignored'
        $tSO = Invoke-LauncherCli -ExePath $Exe -Arguments @('--log-digest', '--store', $Store)
        Assert-True (($tSO.ExitCode -eq 0) -and ($tSO.StdOut.Trim() -eq 'Log: no log loaded')) 'log-digest: *.stdout.log-only store is ignored -> "Log: no log loaded"' ("text=" + $tSO.StdOut.Trim())

        # ---- known fixture + newer *.stdout.log -> exact counts + topFindings + text ----
        Write-Utf8Text $logFile ($fixture + "`n")
        Write-Utf8Text $stdoutFile '2026-12-31 10:00:00 ERROR device lost: should be ignored'
        (Get-Item -LiteralPath $logFile).LastWriteTimeUtc = (Get-Date).AddMinutes(-5)
        (Get-Item -LiteralPath $stdoutFile).LastWriteTimeUtc = (Get-Date).AddMinutes(2)

        $r = Invoke-LauncherCliJson $Exe @('--log-digest', '--store', $Store)
        $j = $r.Json
        Assert-True ($r.ExitCode -eq 0) 'log-digest: fixture --log-digest --json exits 0' "exit=$($r.ExitCode)"
        $countsOk = ($null -ne $j) -and ([int]$j.errors -eq 3) -and ([int]$j.warnings -eq 2) -and ([int]$j.shaderFailures -eq 2) -and ([int]$j.modLines -eq 1)
        Assert-True $countsOk 'log-digest: JSON errors=3 warnings=2 shaderFailures=2 modLines=1' ("json=" + $r.StdOut.Trim())
        $tops = @()
        if ($j) { $tops = @($j.topFindings | ForEach-Object { [string]$_ }) }
        Assert-True (($tops.Count -eq 3) -and ($tops[0] -eq $top0)) 'log-digest: topFindings[0] is the device-lost line' ("tops=" + ($tops -join ' || '))
        Assert-True (($tops.Count -eq 3) -and ($tops[1] -eq $top1) -and ($tops[2] -eq $top2)) 'log-digest: topFindings priority device -> shader (oldest first) -> error' ("tops=" + ($tops -join ' || '))
        $t = Invoke-LauncherCli -ExePath $Exe -Arguments @('--log-digest', '--store', $Store)
        Assert-True (($t.ExitCode -eq 0) -and ($t.StdOut.Trim() -eq $textExpected)) 'log-digest: text equals "Log: 3 errors · 2 warnings · 2 shader/pipeline · 1 mod line — top: <top0>"' ("text=" + $t.StdOut.Trim())

        # ---- Diagnostics: grey "no log loaded" -> click Load latest log -> rose digest + log lines ----
        Reset-Store -Root $Store -LastPage 'home' -Static
        $null = New-Item -ItemType Directory -Force -Path $logsDir
        Write-Utf8Text $logFile ($fixture + "`n")
        Write-Utf8Text $stdoutFile '2026-12-31 10:00:00 ERROR device lost: should be ignored'
        (Get-Item -LiteralPath $logFile).LastWriteTimeUtc = (Get-Date).AddMinutes(-5)
        (Get-Item -LiteralPath $stdoutFile).LastWriteTimeUtc = (Get-Date).AddMinutes(2)

        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home'
        if ($null -eq $proc) { Fail 'log-digest: launcher starts' 'no main window within 20s'; return }
        Pass 'log-digest: launcher starts'
        Start-Sleep -Milliseconds 500
        $hits = Get-SidebarHits 'home'
        $pt = $hits['nav:diagnostics']
        Click-At $proc.Shell $pt[0] $pt[1]
        $navOk = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'diagnostics' -TimeoutMs 2500
        Assert-True $navOk 'log-digest: sidebar Diagnostics opens the page' ("LastPage='" + (Get-LastPage $jsonPath) + "'")
        Start-Sleep -Milliseconds 650
        $shotBefore = Save-Shot $proc.Main 'log-digest-00-diagnostics-empty.png'
        Assert-True ($shotBefore.Colors -gt 8) 'log-digest: Diagnostics page painted' "colors=$($shotBefore.Colors)"
        $roseBefore = Get-ShotColorCount $shotBefore.Path 846 128 1312 146 0xFF 0x6E 0x90 45
        $greyBefore = Get-ShotColorCount $shotBefore.Path 846 128 1312 146 0x93 0xA1 0xBC 45
        Assert-True ($roseBefore -eq 0) 'log-digest: Diagnostics starts with no rose digest line ("Log: no log loaded")' "rose=$roseBefore"
        Assert-True ($greyBefore -ge 6) 'log-digest: Diagnostics paints the grey "Log: no log loaded" digest line before load' "grey=$greyBefore"
        $logRoseBefore = Get-ShotColorCount $shotBefore.Path 846 166 1312 770 0xFF 0x6E 0x90 45
        $logAmberBefore = Get-ShotColorCount $shotBefore.Path 846 166 1312 770 0xFF 0xC9 0x6E 45
        Assert-True (($logRoseBefore -eq 0) -and ($logAmberBefore -eq 0)) 'log-digest: log box is empty before Load latest log (no rose/amber lines)' "rose=$logRoseBefore amber=$logAmberBefore"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'log-digest: no dialog on Diagnostics'

        Click-At $proc.Shell 960 793
        $probeLoad = Wait-ShotProbe $proc.Main 'log-digest-01-diagnostics-loaded.png' {
            param($s)
            $ro = Get-ShotColorCount $s.Path 846 128 1312 146 0xFF 0x6E 0x90 45
            [pscustomobject]@{ Ok = ($ro -ge 6); Rose = $ro }
        }
        $shotAfter = $probeLoad.Shot
        $roseAfter = [int]$probeLoad.Value.Rose
        Assert-True ($roseAfter -ge 6) 'log-digest: Load latest log paints the digest line rose (errors=3)' "rose=$roseAfter band=(846,128,1312,146)"
        $digestDiff = Get-ShotRectDiffCount $shotBefore.Path $shotAfter.Path 846 128 1312 146
        Assert-True ($digestDiff -gt 20) 'log-digest: digest line screenshot changes after loading the log' "diff=$digestDiff"
        $nameDiff = Get-ShotRectDiffCount $shotBefore.Path $shotAfter.Path 846 144 1312 160
        Assert-True ($nameDiff -gt 10) 'log-digest: active log file name is painted under the digest' "diff=$nameDiff"
        $logRoseAfter = Get-ShotColorCount $shotAfter.Path 846 166 1312 770 0xFF 0x6E 0x90 45
        $logAmberAfter = Get-ShotColorCount $shotAfter.Path 846 166 1312 770 0xFF 0xC9 0x6E 45
        Assert-True ($logRoseAfter -ge 8) 'log-digest: log box paints ERROR lines in rose after load' "rose=$logRoseAfter"
        Assert-True ($logAmberAfter -ge 8) 'log-digest: log box paints WARN lines in amber after load' "amber=$logAmberAfter"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'log-digest: no dialog after Load latest log'
        Assert-True (Test-Alive $proc) 'log-digest: launcher alive after loading the log'
    } catch {
        Fail 'log-digest: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: mods-conflicts (L4: --mods-conflicts CLI + Mods page amber UI)
# ---------------------------------------------------------------------------
function Invoke-ModsConflicts {
    Write-Host '--- scenario: mods-conflicts ---'
    $modsJson = Join-Path $Store 'data\mods.json'
    $conflictSeed = @'
[
  {"Id":"alpha","Name":"Alpha Mod","Files":["update/update.rpf","update/update.rpf","scripts\\a.lua"]},
  {"Id":"beta","Name":"Beta Mod","Files":["update\\update.rpf","scripts/a.lua"]},
  {"Id":"gamma","Name":"Gamma","Files":["common/data/x.rpf"]}
]
'@
    $disjointSeed = @'
[
  {"Id":"alpha","Name":"Alpha Mod","Files":["common/data/x.rpf"]},
  {"Id":"beta","Name":"Beta Mod","Files":["scripts/a.lua"]},
  {"Id":"gamma","Name":"Gamma","Files":["update/update.rpf"]}
]
'@
    $proc = $null
    try {
        Reset-Store -Root $Store -LastPage 'mods' -Static
        Write-Utf8Text $modsJson ($conflictSeed + "`n")

        $r = Invoke-LauncherCliJson $Exe @('--mods-conflicts', '--store', $Store)
        $j = $r.Json
        Assert-True ($r.ExitCode -eq 0) 'mods-conflicts: --mods-conflicts --json exits 0' "exit=$($r.ExitCode)"
        $files = @(); $ids = @()
        if ($j) { $files = @($j.files); $ids = @($j.modIds | ForEach-Object { [string]$_ }) }
        Assert-True (($files.Count -eq 2) -and (($ids -join ',') -eq 'alpha,beta')) 'mods-conflicts: JSON lists 2 shared files and modIds [alpha, beta]' ("json=" + $r.StdOut.Trim())
        $f0Ok = ($files.Count -eq 2) -and ([string]$files[0].relativePath -eq 'scripts\a.lua') -and ((@($files[0].modIds | ForEach-Object { [string]$_ }) -join ',') -eq 'alpha,beta') -and ((@($files[0].modNames | ForEach-Object { [string]$_ }) -join ',') -eq 'Alpha Mod,Beta Mod')
        Assert-True $f0Ok 'mods-conflicts: files[0] is scripts\a.lua with modIds [alpha,beta] and modNames [Alpha Mod,Beta Mod]' ("file0=" + ($files[0] | ConvertTo-Json -Compress -Depth 4))
        $f1Ok = ($files.Count -eq 2) -and ([string]$files[1].relativePath -eq 'update\update.rpf') -and ((@($files[1].modIds | ForEach-Object { [string]$_ }) -join ',') -eq 'alpha,beta') -and ((@($files[1].modNames | ForEach-Object { [string]$_ }) -join ',') -eq 'Alpha Mod,Beta Mod')
        Assert-True $f1Ok 'mods-conflicts: files[1] is update\update.rpf with modIds [alpha,beta] and modNames [Alpha Mod,Beta Mod]' ("file1=" + ($files[1] | ConvertTo-Json -Compress -Depth 4))

        $t = Invoke-LauncherCli -ExePath $Exe -Arguments @('--mods-conflicts', '--store', $Store)
        $tLines = @(Split-OutputLines $t.StdOut | Where-Object { $_.Trim().Length -gt 0 })
        $tOk = ($t.ExitCode -eq 0) -and ($tLines.Count -eq 2) -and ($tLines[0] -eq 'scripts\a.lua  <-  Alpha Mod, Beta Mod') -and ($tLines[1] -eq 'update\update.rpf  <-  Alpha Mod, Beta Mod')
        Assert-True $tOk 'mods-conflicts: text prints "scripts\a.lua  <-  Alpha Mod, Beta Mod" then "update\update.rpf  <-  Alpha Mod, Beta Mod"' ("text=" + ($tLines -join ' | '))

        # ---- disjoint mods -> no conflicts ----
        Write-Utf8Text $modsJson ($disjointSeed + "`n")
        $rD = Invoke-LauncherCliJson $Exe @('--mods-conflicts', '--store', $Store)
        $jD = $rD.Json
        $disjointOk = ($rD.ExitCode -eq 0) -and ($null -ne $jD) -and (@($jD.files).Count -eq 0) -and (@($jD.modIds).Count -eq 0)
        Assert-True $disjointOk 'mods-conflicts: disjoint mods -> files [] and modIds []' ("json=" + $rD.StdOut.Trim())
        $tD = Invoke-LauncherCli -ExePath $Exe -Arguments @('--mods-conflicts', '--store', $Store)
        Assert-True (($tD.ExitCode -eq 0) -and ($tD.StdOut.Trim() -eq 'No mod conflicts.')) 'mods-conflicts: disjoint text "No mod conflicts."' ("text=" + $tD.StdOut.Trim())

        # ---- missing data\mods.json -> empty result ----
        Remove-Item -LiteralPath $modsJson -Force
        $rM = Invoke-LauncherCliJson $Exe @('--mods-conflicts', '--store', $Store)
        $missOk = ($rM.ExitCode -eq 0) -and ($null -ne $rM.Json) -and (@($rM.Json.files).Count -eq 0) -and (@($rM.Json.modIds).Count -eq 0)
        Assert-True $missOk 'mods-conflicts: missing data\mods.json -> empty result' ("json=" + $rM.StdOut.Trim())

        # ---- Mods page with conflicts: amber hero pill + amber row pills + meta ----
        Write-Utf8Text $modsJson ($conflictSeed + "`n")
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'mods'
        if ($null -eq $proc) { Fail 'mods-conflicts: launcher starts (conflict store)' 'no main window within 20s'; return }
        Pass 'mods-conflicts: launcher starts (conflict store)'
        Start-Sleep -Milliseconds 650
        $shotConflict = Save-Shot $proc.Main 'mods-conflicts-00-page-conflict.png'
        Assert-True ($shotConflict.Colors -gt 8) 'mods-conflicts: Mods page painted (conflict store)' "colors=$($shotConflict.Colors)"
        $heroAmberC = Get-ShotColorCount $shotConflict.Path 254 82 1334 190 0xFF 0xC9 0x6E 45
        $row0AmberC = Get-ShotColorCount $shotConflict.Path 610 420 760 444 0xFF 0xC9 0x6E 45
        $row1AmberC = Get-ShotColorCount $shotConflict.Path 610 474 760 498 0xFF 0xC9 0x6E 45
        Assert-True ($heroAmberC -ge 8) 'mods-conflicts: Mods hero paints the amber "2 SHARED FILES · CONFLICT" pill' "amber=$heroAmberC rect=(254,82,1334,190)"
        Assert-True ($row0AmberC -ge 4) 'mods-conflicts: row 0 (alpha) paints an amber CONFLICT pill' "amber=$row0AmberC rect=(610,420,760,444)"
        Assert-True ($row1AmberC -ge 4) 'mods-conflicts: row 1 (beta) paints an amber CONFLICT pill' "amber=$row1AmberC rect=(610,474,760,498)"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'mods-conflicts: no dialog appears on the conflict store'
        Assert-True (Test-Alive $proc) 'mods-conflicts: launcher alive on conflict store'
        Stop-Launcher $proc; $proc = $null

        # ---- Mods page with disjoint mods: no amber, hero/row meta differ ----
        Reset-Store -Root $Store -LastPage 'mods' -Static
        Write-Utf8Text $modsJson ($disjointSeed + "`n")
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'mods'
        if ($null -eq $proc) { Fail 'mods-conflicts: launcher starts (disjoint store)' 'no main window within 20s'; return }
        Pass 'mods-conflicts: launcher starts (disjoint store)'
        Start-Sleep -Milliseconds 650
        $shotDisjoint = Save-Shot $proc.Main 'mods-conflicts-01-page-disjoint.png'
        Assert-True ($shotDisjoint.Colors -gt 8) 'mods-conflicts: Mods page painted (disjoint store)' "colors=$($shotDisjoint.Colors)"
        $heroAmberD = Get-ShotColorCount $shotDisjoint.Path 254 82 1334 190 0xFF 0xC9 0x6E 45
        $row0AmberD = Get-ShotColorCount $shotDisjoint.Path 610 420 760 444 0xFF 0xC9 0x6E 45
        $row1AmberD = Get-ShotColorCount $shotDisjoint.Path 610 474 760 498 0xFF 0xC9 0x6E 45
        Assert-True ($heroAmberD -eq 0) 'mods-conflicts: disjoint Mods hero has no amber conflict pill' "amber=$heroAmberD"
        Assert-True (($row0AmberD -eq 0) -and ($row1AmberD -eq 0)) 'mods-conflicts: disjoint rows have no amber CONFLICT pills' "row0=$row0AmberD row1=$row1AmberD"
        $heroDiff = Get-ShotRectDiffCount $shotConflict.Path $shotDisjoint.Path 254 82 1334 190
        $row0MetaDiff = Get-ShotRectDiffCount $shotConflict.Path $shotDisjoint.Path 324 430 600 446
        $row1MetaDiff = Get-ShotRectDiffCount $shotConflict.Path $shotDisjoint.Path 324 484 600 500
        Assert-True ($heroDiff -gt 20) 'mods-conflicts: hero screenshot differs between conflict (2 SHARED FILES · CONFLICT) and disjoint (0 SHARED FILES)' "diff=$heroDiff"
        Assert-True ($row0MetaDiff -gt 10) 'mods-conflicts: row 0 meta screenshot differs (conflict meta appended)' "diff=$row0MetaDiff"
        Assert-True ($row1MetaDiff -gt 10) 'mods-conflicts: row 1 meta screenshot differs (conflict meta appended)' "diff=$row1MetaDiff"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'mods-conflicts: no dialog appears on the disjoint store'
        Assert-True (Test-Alive $proc) 'mods-conflicts: launcher alive on disjoint store'
    } catch {
        Fail 'mods-conflicts: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# scenario: settings-backup (L5: Settings backup / rollback band)
# ---------------------------------------------------------------------------
function Invoke-SettingsBackup {
    Write-Host '--- scenario: settings-backup ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $backupsDir = Join-Path $Store 'config\backups'
    $validName = 'launcher-20261230-100000.json'
    $corruptName = 'launcher-20261231-090000.json'
    $validPath = Join-Path $backupsDir $validName
    $corruptPath = Join-Path $backupsDir $corruptName
    $validBackup = '{"SeedCache":false,"Preset":"fidelity30","SeasonalFx":false,"SlimePet":false,"DiscordPresence":true,"LastPage":"home"}'
    $proc = $null
    $saveX = 395.25; $restoreX = 643.75; $btnY = 684.0; $discordX = 732.0; $discordY = 557.0
    try {
        Reset-Store -Root $Store -LastPage 'settings' -Static
        Write-Utf8Text $validPath ($validBackup + "`n")
        Write-Utf8Text $corruptPath "{ broken json`n"

        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings'
        if ($null -eq $proc) { Fail 'settings-backup: launcher starts' 'no main window within 20s'; return }
        Pass 'settings-backup: launcher starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'settings-backup: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Start-Sleep -Milliseconds 600
        $shotStart = Save-Shot $proc.Main 'settings-backup-00-start.png'
        Assert-True ($shotStart.Colors -gt 8) 'settings-backup: Settings page painted' "colors=$($shotStart.Colors)"
        $jStart = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jStart) -and [bool]$jStart.SeedCache -and [bool]$jStart.DiscordPresence -and (-not [bool]$jStart.SeasonalFx) -and (-not [bool]$jStart.SlimePet)) 'settings-backup: seed store starts with SeedCache=true DiscordPresence=true static extras' ("json=" + ($jStart | ConvertTo-Json -Compress))

        # ---- 1. Save click creates launcher-<timestamp>.json equal to launcher.json ----
        $seededNames = @($validName, $corruptName)
        Click-At $proc.Shell $saveX $btnY
        $newBackup = $null
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt 3500) {
            $cand = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'launcher-*.json' -File | Where-Object { $seededNames -notcontains $_.Name })
            if ($cand.Count -ge 1) { $newBackup = $cand[0].FullName; break }
            Start-Sleep -Milliseconds 100
        }
        Assert-True ($null -ne $newBackup) 'settings-backup: Save click creates a new config\backups\launcher-<timestamp>.json' ("files=" + ((Get-ChildItem -LiteralPath $backupsDir -File | ForEach-Object { $_.Name }) -join ','))
        $newName = if ($newBackup) { Split-Path -Leaf $newBackup } else { '' }
        Assert-True ($newName -match '^launcher-\d{8}-\d{6}(-\d+)?\.json$') 'settings-backup: new backup name is launcher-yyyyMMdd-HHmmss.json' ("name=$newName")
        $backupText = if ($newBackup) { Read-TextRetry $newBackup } else { $null }
        $liveText = Read-TextRetry $jsonPath
        Assert-True (($null -ne $backupText) -and ($backupText -eq $liveText)) 'settings-backup: new backup content equals config\launcher.json byte for byte' ("backupLen=$($backupText.Length) liveLen=$($liveText.Length)")
        $jSaved = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jSaved) -and [bool]$jSaved.SeedCache -and [bool]$jSaved.DiscordPresence -and ([string]$jSaved.LastPage -eq 'settings')) 'settings-backup: Save keeps current settings (SeedCache=true Discord=true LastPage=settings)' ("json=" + ($jSaved | ConvertTo-Json -Compress))
        Start-Sleep -Milliseconds 450
        $shotSaved = Save-Shot $proc.Main 'settings-backup-01-saved.png'
        $statusDiffSaved = Get-ShotRectDiffCount $shotStart.Path $shotSaved.Path 276 706 770 726
        Assert-True ($statusDiffSaved -gt 15) 'settings-backup: status line changes after Save ("Backed up to <name>.")' "diff=$statusDiffSaved"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'settings-backup: no dialog after Save'
        Assert-True (Test-Alive $proc) 'settings-backup: launcher alive after Save'

        # ---- 2. Discord toggle flips JSON and paints the toggle ----
        Click-At $proc.Shell $discordX $discordY
        $discordOff = Wait-JsonField -Path $jsonPath -Field 'DiscordPresence' -Expected $false -TimeoutMs 2500
        $jToggle = Read-JsonRetry $jsonPath
        Assert-True $discordOff 'settings-backup: Discord toggle click flips DiscordPresence to false' ("DiscordPresence=$($jToggle.DiscordPresence)")
        Assert-True (($null -ne $jToggle) -and [bool]$jToggle.SeedCache) 'settings-backup: Discord toggle leaves SeedCache true' ("SeedCache=$($jToggle.SeedCache)")
        Start-Sleep -Milliseconds 450
        $shotToggled = Save-Shot $proc.Main 'settings-backup-02-discord-toggled.png'
        $toggleDiff = Get-ShotRectDiffCount $shotSaved.Path $shotToggled.Path 711 545 753 569
        Assert-True ($toggleDiff -gt 20) 'settings-backup: Discord toggle paint changes when flipped off' "diff=$toggleDiff"

        # ---- 3. Delete the save-created backup so the corrupt seed is newest again ----
        if ($newBackup) { Remove-Item -LiteralPath $newBackup -Force }
        $remaining = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'launcher-*.json' -File | Sort-Object Name -Descending | ForEach-Object { $_.Name })
        Assert-True (($remaining -join ',') -eq ($corruptName + ',' + $validName)) 'settings-backup: save-created backup removed; corrupt seed is newest, valid seed older' ("backups=" + ($remaining -join ','))

        # ---- 4. First restore click arms for 5 s; JSON untouched; label + status change ----
        $stampBeforeArm = Get-FileStamp $jsonPath
        $textBeforeArm = Read-TextRetry $jsonPath
        Click-At $proc.Shell $restoreX $btnY
        Start-Sleep -Milliseconds 520
        $stampAfterArm = Get-FileStamp $jsonPath
        $textAfterArm = Read-TextRetry $jsonPath
        Assert-True (($stampAfterArm -eq $stampBeforeArm) -and ($textAfterArm -eq $textBeforeArm)) 'settings-backup: first restore click only arms - launcher.json unchanged' "stamp=$stampAfterArm"
        $jArm = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jArm) -and [bool]$jArm.SeedCache -and (-not [bool]$jArm.DiscordPresence)) 'settings-backup: armed state keeps SeedCache=true DiscordPresence=false' ("SeedCache=$($jArm.SeedCache) Discord=$($jArm.DiscordPresence)")
        $shotArmed = Save-Shot $proc.Main 'settings-backup-03-armed.png'
        $armLabelDiff = Get-ShotRectDiffCount $shotToggled.Path $shotArmed.Path 524 666 762 702
        $armStatusDiff = Get-ShotRectDiffCount $shotToggled.Path $shotArmed.Path 276 706 770 726
        Assert-True ($armLabelDiff -gt 15) 'settings-backup: arm changes the restore button label ("Restore? Click again")' "diff=$armLabelDiff"
        Assert-True ($armStatusDiff -gt 15) 'settings-backup: arm changes the status line ("Click again to restore launcher-20261231-090000.json")' "diff=$armStatusDiff"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'settings-backup: no dialog after arming restore'
        Assert-True (Test-Alive $proc) 'settings-backup: launcher alive after arming restore'

        # ---- 5. Arm expires after 5 s (poll ~500 ms): button label reverts ----
        Start-Sleep -Milliseconds 5400
        $jExpired = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jExpired) -and [bool]$jExpired.SeedCache -and (-not [bool]$jExpired.DiscordPresence)) 'settings-backup: after the arm window launcher.json is still unchanged' ("SeedCache=$($jExpired.SeedCache) Discord=$($jExpired.DiscordPresence)")
        $shotExpired = Save-Shot $proc.Main 'settings-backup-04-arm-expired.png'
        $expireLabelDiff = Get-ShotRectDiffCount $shotArmed.Path $shotExpired.Path 524 666 762 702
        Assert-True ($expireLabelDiff -gt 15) 'settings-backup: expired arm reverts the restore button label' "diff=$expireLabelDiff"

        # Post-expiry click must re-arm, not restore.
        $stampBeforeReArm = Get-FileStamp $jsonPath
        $textBeforeReArm = Read-TextRetry $jsonPath
        Click-At $proc.Shell $restoreX $btnY
        Start-Sleep -Milliseconds 500
        $stampAfterReArm = Get-FileStamp $jsonPath
        $textAfterReArm = Read-TextRetry $jsonPath
        Assert-True (($stampAfterReArm -eq $stampBeforeReArm) -and ($textAfterReArm -eq $textBeforeReArm)) 'settings-backup: click after expiry re-arms instead of restoring (launcher.json unchanged)' "stamp=$stampAfterReArm"
        $shotReArmed = Save-Shot $proc.Main 'settings-backup-05-rearmed.png'
        $reArmLabelDiff = Get-ShotRectDiffCount $shotExpired.Path $shotReArmed.Path 524 666 762 702
        Assert-True ($reArmLabelDiff -gt 15) 'settings-backup: post-expiry click paints the armed label again' "diff=$reArmLabelDiff"

        # ---- 6. Second click within 5 s: skip corrupt newest, restore valid seed ----
        Click-At $proc.Shell $restoreX $btnY
        $restoredOk = $false
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt 3500) {
            $jj = Read-JsonRetry $jsonPath
            if (($null -ne $jj) -and (-not [bool]$jj.SeedCache) -and [bool]$jj.DiscordPresence) { $restoredOk = $true; break }
            Start-Sleep -Milliseconds 100
        }
        $jRestored = Read-JsonRetry $jsonPath
        Assert-True $restoredOk 'settings-backup: second click restores valid seed (SeedCache=false, DiscordPresence=true)' ("SeedCache=$($jRestored.SeedCache) Discord=$($jRestored.DiscordPresence) json=" + ($jRestored | ConvertTo-Json -Compress))
        Assert-True (($null -ne $jRestored) -and ([string]$jRestored.Preset -eq 'fidelity30') -and (-not [bool]$jRestored.SeasonalFx) -and (-not [bool]$jRestored.SlimePet) -and ([string]$jRestored.LastPage -eq 'settings')) 'settings-backup: restored JSON keeps Preset=fidelity30 static extras and LastPage=settings' ("json=" + ($jRestored | ConvertTo-Json -Compress))
        Assert-True (Test-Path -LiteralPath $corruptPath) 'settings-backup: corrupt newest backup stays on disk (skipped, not deleted)'
        $validAfter = Read-TextRetry $validPath
        Assert-True (($null -ne $validAfter) -and ($validAfter -match '"SeedCache":\s*false')) 'settings-backup: valid seed backup file is untouched'
        Start-Sleep -Milliseconds 500
        $shotRestored = Save-Shot $proc.Main 'settings-backup-06-restored.png'
        $seedToggleDiff = Get-ShotRectDiffCount $shotArmed.Path $shotRestored.Path 711 453 753 477
        $discordToggleDiff = Get-ShotRectDiffCount $shotArmed.Path $shotRestored.Path 711 545 753 569
        $restoreLabelDiff = Get-ShotRectDiffCount $shotArmed.Path $shotRestored.Path 524 666 762 702
        $restoreStatusDiff = Get-ShotRectDiffCount $shotArmed.Path $shotRestored.Path 276 706 770 726
        Assert-True ($seedToggleDiff -gt 15) 'settings-backup: UI reflects restored SeedCache=false toggle immediately' "diff=$seedToggleDiff rect=(711,453,753,477)"
        Assert-True ($discordToggleDiff -gt 15) 'settings-backup: UI reflects restored DiscordPresence=true toggle immediately' "diff=$discordToggleDiff rect=(711,545,753,569)"
        Assert-True ($restoreLabelDiff -gt 15) 'settings-backup: restore button label resets after restore' "diff=$restoreLabelDiff"
        Assert-True ($restoreStatusDiff -gt 15) 'settings-backup: status line changes to "Restored launcher-20261230-100000.json."' "diff=$restoreStatusDiff"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'settings-backup: no dialog after restore'
        Assert-True (Test-Alive $proc) 'settings-backup: launcher alive after restore'
        Stop-Launcher $proc; $proc = $null

        # ---- 7. Restore button disabled with no backups ----
        Reset-Store -Root $Store -LastPage 'settings' -Static
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'settings'
        if ($null -eq $proc) { Fail 'settings-backup: launcher starts (empty backups)' 'no main window within 20s'; return }
        Pass 'settings-backup: launcher starts (empty backups)'
        Start-Sleep -Milliseconds 600
        $shotNoBackups = Save-Shot $proc.Main 'settings-backup-07-no-backups.png'
        Assert-True ($shotNoBackups.Colors -gt 8) 'settings-backup: Settings page painted with no backups' "colors=$($shotNoBackups.Colors)"
        $stampNo = Get-FileStamp $jsonPath
        $textNo = Read-TextRetry $jsonPath
        Click-At $proc.Shell $restoreX $btnY
        Start-Sleep -Milliseconds 500
        $stampNo2 = Get-FileStamp $jsonPath
        $textNo2 = Read-TextRetry $jsonPath
        Assert-True (($stampNo2 -eq $stampNo) -and ($textNo2 -eq $textNo)) 'settings-backup: restore click with no backups is inert (launcher.json unchanged)' "stamp=$stampNo2"
        $backupsAfterDisabled = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'launcher-*.json' -File -ErrorAction SilentlyContinue)
        Assert-True ($backupsAfterDisabled.Count -eq 0) 'settings-backup: restore click with no backups creates no backup files' ("count=$($backupsAfterDisabled.Count)")
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'settings-backup: no dialog after disabled restore click'
        Assert-True (Test-Alive $proc) 'settings-backup: launcher alive after disabled restore click'

        # ---- 8. 12 old backups + Save -> prune to the newest 10 ----
        $oldNames = @()
        for ($i = 1; $i -le 12; $i++) {
            $nm = ('launcher-20250101-0000{0:00}.json' -f $i)
            $oldNames += $nm
            Write-Utf8Text (Join-Path $backupsDir $nm) ('{"SeedCache":true,"Preset":"fidelity30","OldIndex":' + $i + '}')
        }
        Click-At $proc.Shell $saveX $btnY
        $allNow = @()
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt 3500) {
            $allNow = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'launcher-*.json' -File)
            $newOnes = @($allNow | Where-Object { $oldNames -notcontains $_.Name })
            if (($allNow.Count -eq 10) -and ($newOnes.Count -eq 1)) { break }
            Start-Sleep -Milliseconds 100
        }
        $allNow = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'launcher-*.json' -File)
        $freshOnes = @($allNow | Where-Object { $oldNames -notcontains $_.Name })
        $freshName = if ($freshOnes.Count -eq 1) { $freshOnes[0].Name } else { '' }
        Assert-True (($allNow.Count -eq 10) -and ($freshOnes.Count -eq 1)) 'settings-backup: 12 backups + Save prunes to exactly 10 files (new backup + 9 newest old)' ("count=$($allNow.Count) fresh=$freshName files=" + (($allNow | Sort-Object Name -Descending | ForEach-Object { $_.Name }) -join ','))
        Assert-True ($freshName -match '^launcher-\d{8}-\d{6}(-\d+)?\.json$') 'settings-backup: pruned set includes the new launcher-<timestamp>.json' ("fresh=$freshName")
        $droppedOk = $true
        foreach ($n in @('launcher-20250101-000001.json', 'launcher-20250101-000002.json', 'launcher-20250101-000003.json')) {
            if (Test-Path -LiteralPath (Join-Path $backupsDir $n)) { $droppedOk = $false }
        }
        Assert-True $droppedOk 'settings-backup: prune removes the three oldest backups (000001..000003)' ("files=" + (($allNow | Sort-Object Name -Descending | ForEach-Object { $_.Name }) -join ','))
        $keptOk = $true
        for ($i = 4; $i -le 12; $i++) {
            $nm = ('launcher-20250101-0000{0:00}.json' -f $i)
            if (-not (Test-Path -LiteralPath (Join-Path $backupsDir $nm))) { $keptOk = $false }
        }
        Assert-True $keptOk 'settings-backup: prune keeps the nine newest old backups (000004..000012)'
        if ($freshOnes.Count -eq 1) {
            $freshText = Read-TextRetry $freshOnes[0].FullName
            $liveNow = Read-TextRetry $jsonPath
            Assert-True (($null -ne $freshText) -and ($freshText -eq $liveNow)) 'settings-backup: pruned-set new backup equals launcher.json' ("freshLen=$($freshText.Length) liveLen=$($liveNow.Length)")
        }
        Start-Sleep -Milliseconds 450
        $shotPruned = Save-Shot $proc.Main 'settings-backup-08-pruned.png'
        Assert-True ($shotPruned.Colors -gt 8) 'settings-backup: Settings page painted after prune save' "colors=$($shotPruned.Colors)"
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'settings-backup: no dialog after prune Save'
        Assert-True (Test-Alive $proc) 'settings-backup: launcher alive after prune Save'
    } catch {
        Fail 'settings-backup: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
    }
}

# ---------------------------------------------------------------------------
# Play Options helpers (Native / Classic switch, fake native root)
# ---------------------------------------------------------------------------
$script:NativeRootEnv = 'SUSPICION_NATIVE_ROOT'

# Builds a temp Suspect Native tree. Kind: full (starter + profile INIs), starter
# (starter only), empty (nothing). The starter file is a text placeholder and is
# never executed by the harness.
function Write-NativeRootSeed([string]$Root, [string]$Kind = 'full') {
    if (Test-Path -LiteralPath $Root) { Remove-Item -LiteralPath $Root -Recurse -Force }
    $null = New-Item -ItemType Directory -Force -Path $Root
    if ($Kind -eq 'empty') { return }
    [System.IO.File]::WriteAllBytes((Join-Path $Root 'suspect-native.exe'), [System.Text.Encoding]::ASCII.GetBytes("FAKE NATIVE STARTER - the harness never runs this`r`n"))
    if ($Kind -eq 'starter') { return }
    $data = Join-Path $Root 'home\data\7952987A'
    $null = New-Item -ItemType Directory -Force -Path $data
    $seedLines = @('; native settings kept', '[picture]', 'resolution = 1920x1080', 'frame_rate = 60', 'frame_generation = 6x', 'upscaler = dlss', 'upscaler_mode = native', 'ray_reconstruction = off', 'custom_key = keepme', '', '[other]', 'keep = 1')
    $seedText = ($seedLines -join "`r`n") + "`r`n"
    $seedBytes = [byte[]]([byte[]](0xEF, 0xBB, 0xBF) + [System.Text.Encoding]::UTF8.GetBytes($seedText))
    [System.IO.File]::WriteAllBytes((Join-Path $data 'settings.ini'), $seedBytes)
    $menuText = "console = series-s`r`ncontrols = mnk`r`npc_controls = suspect`r`nresolution_fitted = 1`r`n"
    [System.IO.File]::WriteAllText((Join-Path $data 'menu_style.ini'), $menuText, (New-Object System.Text.UTF8Encoding($false)))
}

function Get-IniValue([string]$Text, [string]$Key) {
    if ($null -eq $Text) { return $null }
    $m = [regex]::Matches($Text, '(?m)^\s*' + [regex]::Escape($Key) + '\s*=\s*(.*?)\s*$')
    if ($m.Count -eq 0) { return $null }
    return $m[$m.Count - 1].Groups[1].Value
}

# Returns the lines under [Section] up to the next section header (or $null when absent).
function Get-IniSectionText([string]$Text, [string]$Section) {
    if ($null -eq $Text) { return $null }
    $m = [regex]::Match($Text, '(?ms)^[ \t]*\[' + [regex]::Escape($Section) + '\][ \t]*\r?\n(.*?)(?=^[ \t]*\[|\z)')
    if (-not $m.Success) { return $null }
    return $m.Groups[1].Value
}

function Get-EnvProp($EnvObj, [string]$Name) {
    if ($null -eq $EnvObj) { return $null }
    foreach ($p in $EnvObj.PSObject.Properties) {
        if ($p.Name -ieq $Name) { return $p.Value }
    }
    return $null
}

# 8.3 short path for existing files/folders (keeps the missing-root preflight
# message under the launcher's 180-char StatusText cap so the whole sentence paints).
function Get-ShortPath([string]$Path) {
    try {
        $fso = New-Object -ComObject Scripting.FileSystemObject
        if (Test-Path -LiteralPath $Path -PathType Container) { return $fso.GetFolder($Path).ShortPath }
        if (Test-Path -LiteralPath $Path -PathType Leaf) { return $fso.GetFile($Path).ShortPath }
    } catch { }
    return $Path
}

# Windows.Media.Ocr helper runs under Windows PowerShell 5.1 (WinRT projection).
# Runs under Windows PowerShell 5.1 (GDI+ + WinRT): crops the painted status bar
# (x 268..1400, bottom 30..6), binarises at luminance 100 and scales 3x nearest
# (winrt OCR drops the backslash path in grayscale/bicubic, keeps it thresholded).
$script:HarnessOcrScript = @'
param([string]$ShotPath, [string]$Language = 'en-US', [int]$Threshold = 100, [int]$X0 = -1, [int]$Y0 = -1, [int]$X1 = -1, [int]$Y1 = -1, [double]$Scale = 3.0)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Foundation, ContentType = WindowsRuntime]
$null = [Windows.Globalization.Language, Windows.Globalization, ContentType = WindowsRuntime]
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($WinRtTask, $ResultType) {
    $asTask = $asTaskGeneric.MakeGenericMethod($ResultType)
    $netTask = $asTask.Invoke($null, @($WinRtTask))
    $netTask.Wait(-1) | Out-Null
    $netTask.Result
}
$src = New-Object System.Drawing.Bitmap $ShotPath
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("suspicion-status-ocr-" + $PID + ".png")
try {
    $w = $src.Width; $h = $src.Height
    if ($X0 -lt 0 -or $X1 -lt 0 -or $Y0 -lt 0 -or $Y1 -lt 0) {
        # Default crop: the painted status bar (x 268..1400, bottom 30..6).
        $x0 = [Math]::Min(268, [Math]::Max(0, $w - 1))
        $x1 = [Math]::Min(1400, $w)
        $y0 = [Math]::Max(0, $h - 30)
        $y1 = [Math]::Max($y0 + 1, $h - 6)
    } else {
        $x0 = [Math]::Max(0, [Math]::Min($X0, $w - 1))
        $x1 = [Math]::Max($x0 + 1, [Math]::Min($X1, $w))
        $y0 = [Math]::Max(0, [Math]::Min($Y0, $h - 1))
        $y1 = [Math]::Max($y0 + 1, [Math]::Min($Y1, $h))
    }
    if ($y1 -gt $h) { $y1 = $h }
    $cw = $x1 - $x0; $ch = $y1 - $y0
    $scale = if ($Scale -gt 0) { $Scale } else { 3.0 }
    $ow = [int]($cw * $scale); $oh = [int]($ch * $scale)
    $out = New-Object System.Drawing.Bitmap $ow, $oh
    try {
        for ($y = 0; $y -lt $oh; $y++) {
            $sy = $y0 + [int]($y / $scale)
            if ($sy -ge $h) { $sy = $h - 1 }
            for ($x = 0; $x -lt $ow; $x++) {
                $sx = $x0 + [int]($x / $scale)
                if ($sx -ge $w) { $sx = $w - 1 }
                $c = $src.GetPixel($sx, $sy)
                $lum = 0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B
                if ($lum -ge $Threshold) { $out.SetPixel($x, $y, [System.Drawing.Color]::White) } else { $out.SetPixel($x, $y, [System.Drawing.Color]::Black) }
            }
        }
        $out.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $out.Dispose() }
} finally { $src.Dispose() }
try {
    $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($tmp)) ([Windows.Storage.StorageFile])
    $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    $lang = [Windows.Globalization.Language]::new($Language)
    $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($lang)
    if ($null -eq $engine) { Write-Error "No OCR engine for $Language." }
    $result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
    $result.Lines | ForEach-Object { $_.Text }
} finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
'@

function Get-StatusBarTextOcr([string]$ShotPath) {
    $helper = Join-Path ([System.IO.Path]::GetTempPath()) 'suspicion-harness-ocr.ps1'
    [System.IO.File]::WriteAllText($helper, $script:HarnessOcrScript, (New-Object System.Text.UTF8Encoding($false)))
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $helper -ShotPath $ShotPath 2>&1
    return (@($out | ForEach-Object { [string]$_ }) -join ' ')
}

# OCR an arbitrary screenshot rectangle (x0,y0..x1,y1 inclusive), binarised at Threshold and scaled.
function Get-RegionOcr([string]$ShotPath, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$Threshold = 100, [double]$Scale = 3.5) {
    $helper = Join-Path ([System.IO.Path]::GetTempPath()) 'suspicion-harness-ocr.ps1'
    [System.IO.File]::WriteAllText($helper, $script:HarnessOcrScript, (New-Object System.Text.UTF8Encoding($false)))
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $helper -ShotPath $ShotPath -Threshold $Threshold -X0 $X0 -Y0 $Y0 -X1 ($X1 + 1) -Y1 ($Y1 + 1) -Scale $Scale 2>&1
    return (@($out | ForEach-Object { [string]$_ }) -join ' ')
}

# Compares a rendered band against a template rendered from the launcher's own embedded
# Pixelify Sans font (exact px/style, TextRenderingHint.AntiAliasGridFit, GenericTypographic
# NoWrap+Ellipsis rect draw, y - px*0.12). Windows OCR cannot read this pixel font at
# 8-11.5 px, so ink-mask IoU against the exact expected copy is the deterministic check.
# Runs in Windows PowerShell 5.1 (desktop GDI+) because the pixel font raster matches the
# WinForms launcher's output there; the expected copy must beat the wrong template.
$script:TextMatchCs = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

public static class TextMatch {
    static bool[,] Mask(Bitmap b, int ox, int oy, int w, int h, int thresh, bool invert) {
        var m = new bool[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) {
                var c = b.GetPixel(ox + x, oy + y);
                double l = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                m[x, y] = invert ? l <= thresh : l >= thresh;
            }
        return m;
    }
    static void Trim(bool[,] full, int w, int h, out bool[,] trimmed, out int tw, out int th) {
        int minx = w, maxx = -1, miny = h, maxy = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (full[x, y]) { if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y; }
        if (maxx < 0) { trimmed = new bool[1, 1]; tw = 0; th = 0; return; }
        tw = maxx - minx + 1; th = maxy - miny + 1;
        trimmed = new bool[tw, th];
        for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
                trimmed[x, y] = full[x + minx, y + miny];
    }
    static double BestIou(bool[,] sm, int sw, int sh, bool[,] tm, int tw, int th) {
        if (tw == 0 || th == 0) return 0;
        const int maxShift = 4;
        double best = 0;
        for (int dy = -maxShift; dy <= maxShift; dy++)
            for (int dx = -maxShift; dx <= maxShift; dx++) {
                int inter = 0, uni = 0;
                int loX = Math.Min(0, dx), hiX = Math.Max(sw, dx + tw);
                int loY = Math.Min(0, dy), hiY = Math.Max(sh, dy + th);
                for (int y = loY; y < hiY; y++)
                    for (int x = loX; x < hiX; x++) {
                        bool s = x >= 0 && x < sw && y >= 0 && y < sh && sm[x, y];
                        int tx = x - dx, ty = y - dy;
                        bool t = tx >= 0 && tx < tw && ty >= 0 && ty < th && tm[tx, ty];
                        if (s || t) { uni++; if (s && t) inter++; }
                    }
                double iou = uni == 0 ? 0 : (double)inter / uni;
                if (iou > best) best = iou;
            }
        return best;
    }
    public static string Analyze(string shotPath, string fontPath, string expected, string wrong, int x0, int y0, int x1, int y1, int shotThresh, float px, int bold, int invert) {
        var pfc = new PrivateFontCollection();
        pfc.AddFontFile(fontPath);
        var font = new Font(pfc.Families[0], px, bold == 1 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        int sw = x1 - x0 + 1, sh = y1 - y0 + 1;
        using (var shot = new Bitmap(shotPath)) {
            var full = Mask(shot, x0, y0, sw, sh, shotThresh, invert == 1);
            bool[,] sm; int iw, ih;
            Trim(full, sw, sh, out sm, out iw, out ih);
            Func<string, double> score = (text) => {
                using (var tb = new Bitmap(300, 44)) {
                    using (var g = Graphics.FromImage(tb)) {
                        g.Clear(Color.Black);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone()) {
                            sf.Trimming = StringTrimming.EllipsisCharacter;
                            sf.FormatFlags = StringFormatFlags.NoWrap;
                            var rect = new RectangleF(4, 4 - px * 0.12f, 4000, font.GetHeight(g) + 4);
                            g.DrawString(text, font, Brushes.White, rect, sf);
                        }
                    }
                    var tfull = Mask(tb, 0, 0, 300, 44, 30, false);
                    bool[,] tm; int tw, th;
                    Trim(tfull, 300, 44, out tm, out tw, out th);
                    return BestIou(sm, iw, ih, tm, tw, th);
                }
            };
            double se = score(expected), swrong = score(wrong);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F3}|{1:F3}|{2}|{3}", se, swrong, iw, ih);
        }
    }
}
'@

$script:TextMatchPsScript = @'
param([string]$ShotPath, [string]$FontPath, [string]$CsPath, [string]$Expected, [string]$Wrong, [int]$X0, [int]$Y0, [int]$X1, [int]$Y1, [int]$Threshold = 60, [double]$Px = 10.5, [int]$Bold = 1, [int]$Invert = 0)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$code = Get-Content -LiteralPath $CsPath -Raw
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
[Console]::Out.Write([TextMatch]::Analyze($ShotPath, $FontPath, $Expected, $Wrong, $X0, $Y0, $X1, $Y1, $Threshold, [single]$Px, $Bold, $Invert))
'@

function Get-TextTemplateMatch {
    param(
        [Parameter(Mandatory=$true)][string]$ShotPath,
        [Parameter(Mandatory=$true)][string]$Text,
        [string]$Wrong = '',
        [Parameter(Mandatory=$true)][int]$X0,
        [Parameter(Mandatory=$true)][int]$Y0,
        [Parameter(Mandatory=$true)][int]$X1,
        [Parameter(Mandatory=$true)][int]$Y1,
        [double]$Px = 10.5,
        [switch]$Bold,
        [switch]$Invert,
        [int]$Threshold = 60
    )
    $font = Join-Path $suspicionRoot 'launcher-src\SuspicionLauncher\Assets\Fonts\PixelifySans.ttf'
    if (-not (Test-Path -LiteralPath $font)) { return $null }
    $helper = Join-Path ([System.IO.Path]::GetTempPath()) 'suspicion-harness-textmatch.ps1'
    $cs = Join-Path ([System.IO.Path]::GetTempPath()) 'suspicion-harness-textmatch.cs'
    [System.IO.File]::WriteAllText($helper, $script:TextMatchPsScript, (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.File]::WriteAllText($cs, $script:TextMatchCs, (New-Object System.Text.UTF8Encoding($false)))
    $boldInt = if ($Bold) { 1 } else { 0 }
    $invInt = if ($Invert) { 1 } else { 0 }
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $helper -ShotPath $ShotPath -FontPath $font -CsPath $cs -Expected $Text -Wrong $Wrong -X0 $X0 -Y0 $Y0 -X1 ($X1 + 1) -Y1 ($Y1 + 1) -Threshold $Threshold -Px $Px -Bold $boldInt -Invert $invInt 2>&1
    $line = (@($out | ForEach-Object { [string]$_ }) -join ' ').Trim()
    $p = $line -split '\|'
    if ($p.Count -lt 4) { return $null }
    $se = 0.0; $sw = 0.0; $iw = 0; $ih = 0
    if (-not [double]::TryParse($p[0], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$se)) { return $null }
    if (-not [double]::TryParse($p[1], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$sw)) { return $null }
    if (-not [int]::TryParse($p[2], [ref]$iw) -or -not [int]::TryParse($p[3], [ref]$ih)) { return $null }
    return [pscustomobject]@{ ExpectedIou = $se; WrongIou = $sw; InkWidth = $iw; InkHeight = $ih }
}

function Get-HintTemplateMatch([string]$ShotPath, [string]$Text, [int]$X0 = 272, [int]$Y0 = 322, [int]$X1 = 440, [int]$Y1 = 340, [int]$Threshold = 60, [double]$Px = 10.5) {
    $other = if ($Text -like 'Native:*') { 'Classic: NVIDIA only' } else { 'Native: NVIDIA / AMD / Intel' }
    return Get-TextTemplateMatch -ShotPath $ShotPath -Text $Text -Wrong $other -X0 $X0 -Y0 $Y0 -X1 $X1 -Y1 $Y1 -Px $Px -Bold -Threshold $Threshold
}

# Em-dash copy used by the music-account card copy asserts.
$script:EmDash = [string][char]0x2014

function Get-NormalizedOcrText([string]$Text) {
    if ($null -eq $Text) { return '' }
    return ($Text.ToLowerInvariant() -replace '[^a-z0-9]', '')
}

# Min edit distance between Pattern and any substring of Text (free start; Sellers DP).
function Get-OcrApproxSubstringDistance([string]$Text, [string]$Pattern) {
    if ([string]::IsNullOrEmpty($Pattern)) { return 0 }
    if ([string]::IsNullOrEmpty($Text)) { return $Pattern.Length }
    $m = $Pattern.Length; $n = $Text.Length
    $prev = New-Object 'int[]' ($n + 1)
    $curr = New-Object 'int[]' ($n + 1)
    for ($i = 1; $i -le $m; $i++) {
        $curr[0] = $i
        $pc = $Pattern[$i - 1]
        for ($j = 1; $j -le $n; $j++) {
            $cost = if ($Text[$j - 1] -eq $pc) { 0 } else { 1 }
            $del = $prev[$j] + 1
            $ins = $curr[$j - 1] + 1
            $sub = $prev[$j - 1] + $cost
            $v = $del
            if ($ins -lt $v) { $v = $ins }
            if ($sub -lt $v) { $v = $sub }
            $curr[$j] = $v
        }
        $tmp = $prev; $prev = $curr; $curr = $tmp
    }
    $best = $prev[0]
    for ($j = 1; $j -le $n; $j++) { if ($prev[$j] -lt $best) { $best = $prev[$j] } }
    return $best
}

# OCR reads the custom-drawn 11.2px status font with deterministic glyph noise
# (e.g. found->Pound, native->notive); accept within 25% edit distance.
function Test-OcrApproxFragment([string]$OcrText, [string]$Expected, [double]$MaxRatio = 0.25) {
    $t = Get-NormalizedOcrText $OcrText
    $p = Get-NormalizedOcrText $Expected
    if ($p.Length -eq 0) { return $true }
    if ($t.Contains($p)) { return $true }
    $tol = [Math]::Max(2, [int][Math]::Floor($p.Length * $MaxRatio))
    return ((Get-OcrApproxSubstringDistance $t $p) -le $tol)
}

# Compiles a real temp fake Native tree: starter exe spawns <root>\native\suspect-native.exe
# (dummy runtime), writes fake-pids.txt, then both sleep until stopped. Never touches the game.
function New-FakeNativeSessionRoot([string]$Root) {
    Write-NativeRootSeed $Root 'full'
    $csc64 = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $csc32 = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $csc = if (Test-Path -LiteralPath $csc64) { $csc64 } elseif (Test-Path -LiteralPath $csc32) { $csc32 } else { $null }
    if ($null -eq $csc) { throw 'csc.exe not found for fake Native session binaries' }
    $nativeDir = Join-Path $Root 'native'
    $null = New-Item -ItemType Directory -Force -Path $nativeDir
    $starterSrc = Join-Path $Root 'fake-starter.cs'
    $runtimeSrc = Join-Path $nativeDir 'fake-runtime.cs'
    $starterCode = @'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
static class FakeStarter
{
    static int Main()
    {
        string root = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        string runtime = Path.Combine(root, "native", "suspect-native.exe");
        var psi = new ProcessStartInfo
        {
            FileName = runtime,
            WorkingDirectory = Path.GetDirectoryName(runtime),
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var child = Process.Start(psi);
        File.WriteAllText(Path.Combine(root, "fake-pids.txt"),
            "starter=" + Process.GetCurrentProcess().Id + "\r\nruntime=" + child.Id + "\r\n");
        Thread.Sleep(120000);
        return 0;
    }
}
'@
    $runtimeCode = @'
using System.Threading;
static class FakeRuntime
{
    static int Main()
    {
        Thread.Sleep(120000);
        return 0;
    }
}
'@
    Write-Utf8Text $starterSrc $starterCode
    Write-Utf8Text $runtimeSrc $runtimeCode
    $out1 = & $csc /nologo /target:winexe "/out:$Root\suspect-native.exe" $starterSrc 2>&1
    $code1 = $LASTEXITCODE
    if ($code1 -ne 0) { throw ("fake starter compile failed ({0}): {1}" -f $code1, (@($out1) -join ' ')) }
    $out2 = & $csc /nologo /target:winexe "/out:$nativeDir\suspect-native.exe" $runtimeSrc 2>&1
    $code2 = $LASTEXITCODE
    if ($code2 -ne 0) { throw ("fake runtime compile failed ({0}): {1}" -f $code2, (@($out2) -join ' ')) }
    Remove-Item -LiteralPath $starterSrc, $runtimeSrc -Force -ErrorAction SilentlyContinue
}

function Read-FakeNativePids([string]$Path) {
    $text = Read-TextRetry $Path
    if ($null -eq $text) { return $null }
    $map = @{}
    foreach ($line in ($text -split "`r?`n")) {
        if ($line -match '^(\w+)=(\d+)$') { $map[$Matches[1]] = [int]$Matches[2] }
    }
    if ($map.ContainsKey('starter') -and $map.ContainsKey('runtime')) {
        return [pscustomobject]@{ Starter = $map['starter']; Runtime = $map['runtime'] }
    }
    return $null
}

function Test-ProcessAliveById([int]$ProcessId) {
    try {
        $p = Get-Process -Id $ProcessId -ErrorAction Stop
        return (-not $p.HasExited)
    } catch { return $false }
}

function Stop-FakeNativeProcesses([string]$PidsFile, [string]$Root) {
    if (-not (Test-Path -LiteralPath $PidsFile)) { return }
    $pids = Read-FakeNativePids $PidsFile
    if ($null -eq $pids) { return }
    foreach ($id in @($pids.Starter, $pids.Runtime)) {
        try {
            $p = Get-Process -Id $id -ErrorAction Stop
            if (-not $p.HasExited) {
                $path = $null
                try { $path = [string]$p.Path } catch { }
                if ($path -and $path.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
            }
        } catch { }
    }
}

# ---------------------------------------------------------------------------
# scenario: play-options
# ---------------------------------------------------------------------------
function Invoke-PlayOptions {
    Write-Host '--- scenario: play-options ---'
    $jsonPath = Join-Path $Store 'config\launcher.json'
    $configPath = Join-Path $Store 'config\suspect.toml'
    $progressPath = Join-Path $Store 'state\progress.json'
    $backupsDir = Join-Path $Store 'backups'
    $base = Split-Path $Store -Parent
    $nativeRoot = Join-Path $base 'play-native-root'
    $emptyNative = Join-Path $base 'play-native-empty'
    $starterOnly = Join-Path $base 'play-native-starter'
    # Short isolated root (%TEMP%\snm) so the GUI preflight error text stays within the 180-char status cap.
    $emptyGui = Join-Path (Get-ShortPath ([System.IO.Path]::GetTempPath().TrimEnd('\'))) 'snm'
    $closeRoot = Join-Path $base 'play-native-close-session'
    $closePidsFile = Join-Path $closeRoot 'fake-pids.txt'
    $nativeEnv = @{ $script:NativeRootEnv = $nativeRoot }
    $emptyEnv = @{ $script:NativeRootEnv = $emptyNative }
    $emptyGuiEnv = @{ $script:NativeRootEnv = $emptyGui }
    $starterEnv = @{ $script:NativeRootEnv = $starterOnly }
    $homePath = Join-Path $nativeRoot 'home'
    $profilePath = Join-Path $nativeRoot 'home\data\7952987A'
    $settingsPath = Join-Path $profilePath 'settings.ini'
    $menuPath = Join-Path $profilePath 'menu_style.ini'
    $starterPath = Join-Path $nativeRoot 'suspect-native.exe'
    $gameExe = 'C:\Games\GTA6\game\game_scarlett_master.exe'
    $gameDir = 'C:\Games\GTA6'
    $gameExeDir = 'C:\Games\GTA6\game'
    $nativeCache = Join-Path $Store 'native-cache'
    $modsDir = Join-Path $Store 'mods'

    Reset-Store -Root $Store -LastPage 'home' -Static
    Write-NativeRootSeed $nativeRoot 'full'
    Write-NativeRootSeed $emptyNative 'empty'
    Write-NativeRootSeed $starterOnly 'starter'
    Write-NativeRootSeed $emptyGui 'empty'
    $seedSettingsHash = (Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash
    $seedMenuHash = (Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash
    $seedSettingsBytes = [System.IO.File]::ReadAllBytes($settingsPath)
    $seedMenuBytes = [System.IO.File]::ReadAllBytes($menuPath)

    $proc = $null
    try {
        # ---- 0. Native runtime matcher selftest: upstream parent/helper tuples fail closed ----
        $rSelf = Invoke-LauncherCli -ExePath $Exe -Arguments @('--native-runtime-selftest') -ExtraEnv $nativeEnv
        $selfText = ([string]$rSelf.StdOut + "`n" + [string]$rSelf.StdErr)
        $selfPrep = [regex]::IsMatch($selfText, '(?m)^PASS suspect-native\.exe: preparing \(starter->helper->program\) excluded\b')
        $selfLater = [regex]::IsMatch($selfText, '(?m)^PASS suspect-native\.exe: native-later \(helper->program\) excluded\b')
        $selfSummary = [regex]::Match($selfText, 'Native runtime matcher selftest: (\d+) passed, 0 failed')
        $selfCount = if ($selfSummary.Success) { [int]$selfSummary.Groups[1].Value } else { 0 }
        $selfOk = ($rSelf.ExitCode -eq 0) -and $selfPrep -and $selfLater -and $selfSummary.Success -and ($selfCount -ge 26) -and ($selfText -notmatch '(?m)^FAIL ')
        Assert-True $selfOk 'play-options: --native-runtime-selftest passes upstream preparing/native-later parent-helper tuples (0 failed)' ("exit=$($rSelf.ExitCode) prep=$selfPrep later=$selfLater summary=$($selfSummary.Value) out=$($selfText.Trim())")

        # ---- 1. Classic --plan (default): same engine, args and config as before ----
        $rClassic = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store) -ExtraEnv $nativeEnv
        $jC = $rClassic.Json
        Assert-True (($rClassic.ExitCode -eq 0) -and ($null -ne $jC)) 'play-options: classic --plan --json exits 0 with JSON' ("exit=$($rClassic.ExitCode) stderr=$($rClassic.StdErr.Trim())")
        $classicModeOk = ($null -ne $jC) -and ($jC.EngineMode -eq 'classic') -and (-not [bool]$jC.FrameGenEnabled)
        Assert-True $classicModeOk 'play-options: classic plan reports EngineMode=classic, FrameGenEnabled=false' ("EngineMode=$($jC.EngineMode) FrameGenEnabled=$($jC.FrameGenEnabled)")
        $classicFieldsOk = ($null -ne $jC) -and ([string]$jC.EngineExe -match 'SuspicionVI\.exe$') -and ([string]$jC.ConfigPath -ieq $configPath) -and ([string]$jC.ProgressFile -ieq $progressPath) -and ([string]$jC.GameExe -ieq $gameExe) -and ($null -eq $jC.NativeHome) -and ($null -eq $jC.NativeProfileDir) -and ($null -eq $jC.SettingsIni) -and ($null -eq $jC.MenuStyleIni)
        Assert-True $classicFieldsOk 'play-options: classic plan keeps SuspicionVI.exe, suspect.toml and null native fields' ("engine=$($jC.EngineExe) config=$($jC.ConfigPath) nativeHome=$($jC.NativeHome) settingsIni=$($jC.SettingsIni)")
        $expClassicArgs = @('run', $gameExe, '--execute', '--console', 'series-x', '--config', $configPath, '--progress-file', $progressPath, '--') -join '|'
        $gotClassicArgs = (@($jC.Arguments) -join '|')
        Assert-True ($gotClassicArgs -ieq $expClassicArgs) 'play-options: classic plan arguments unchanged' ("args=$gotClassicArgs")
        $classicEnvOk = ([string](Get-EnvProp $jC.Env 'SUSPECT_HOST_NAME') -eq 'suspect-classic.exe') -and ($null -eq (Get-EnvProp $jC.Env 'SUSPECT_NATIVE_HOME'))
        Assert-True $classicEnvOk 'play-options: classic plan env keeps SUSPECT_HOST_NAME and has no native vars' ("host=$(Get-EnvProp $jC.Env 'SUSPECT_HOST_NAME') nativeHome=$(Get-EnvProp $jC.Env 'SUSPECT_NATIVE_HOME')")
        $tomlClassic = Read-TextRetry $configPath
        $classicTomlOk = ($null -ne $tomlClassic) -and ($tomlClassic -match '(?m)^\s*fg_backend\s*=\s*"off"\s*$') -and ($tomlClassic -notmatch 'dlss_ngx')
        Assert-True $classicTomlOk 'play-options: classic plan writes suspect.toml with frame gen off' 'fg_backend = "off" not found'
        $classicUntouched = ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $seedMenuHash) -and (@(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*.ini' -File -ErrorAction SilentlyContinue).Count -eq 0)
        Assert-True $classicUntouched 'play-options: classic plan never touches native INIs or backups' 'native tree changed'

        # ---- 2. Classic --frame-gen on|off: suspect.toml transform, launcher.json untouched ----
        $jsonBeforeCli = Read-TextRetry $jsonPath
        $rClassicFg = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'classic', '--frame-gen', 'on') -ExtraEnv $nativeEnv
        $jCF = $rClassicFg.Json
        $tomlFg = Read-TextRetry $configPath
        $classicFgOk = ($rClassicFg.ExitCode -eq 0) -and ($null -ne $jCF) -and ($jCF.EngineMode -eq 'classic') -and ([bool]$jCF.FrameGenEnabled -eq $true) -and ($null -ne $tomlFg) -and ($tomlFg -match '(?m)^\s*fg_backend\s*=\s*"dlss_ngx"\s*$') -and ($tomlFg -match '(?m)^\s*fg_multiplier\s*=\s*"2x"\s*$') -and ($tomlFg -match '(?m)^\s*frame_rate\s*=\s*30\s*$')
        Assert-True $classicFgOk 'play-options: classic --frame-gen on writes fg_backend dlss_ngx + fg_multiplier 2x, cap 30, plan FrameGenEnabled=true' ("exit=$($rClassicFg.ExitCode) FrameGenEnabled=$($jCF.FrameGenEnabled)")
        $rClassicOff = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'classic', '--frame-gen', 'off') -ExtraEnv $nativeEnv
        $jCO = $rClassicOff.Json
        $tomlOff = Read-TextRetry $configPath
        $classicOffOk = ($rClassicOff.ExitCode -eq 0) -and ($null -ne $jCO) -and (-not [bool]$jCO.FrameGenEnabled) -and ($null -ne $tomlOff) -and ($tomlOff -match '(?m)^\s*fg_backend\s*=\s*"off"\s*$') -and ($tomlOff -notmatch 'dlss_ngx')
        Assert-True $classicOffOk 'play-options: classic --frame-gen off restores fg_backend off in suspect.toml' ("exit=$($rClassicOff.ExitCode) fg=$($jCO.FrameGenEnabled)")
        Assert-True ((Read-TextRetry $jsonPath) -eq $jsonBeforeCli) 'play-options: CLI --engine-mode/--frame-gen overrides never persist to launcher.json'

        # ---- 3. Invalid flag values fail closed ----
        $rBadMode = Invoke-LauncherCli -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'turbo') -ExtraEnv $nativeEnv
        $badModeText = [string]$rBadMode.StdOut + [string]$rBadMode.StdErr
        Assert-True (($rBadMode.ExitCode -eq 1) -and ($badModeText -match 'error: --engine-mode must be classic or native')) 'play-options: --engine-mode turbo exits 1 with the exact error' ("exit=$($rBadMode.ExitCode) out=$($badModeText.Trim())")
        $rBadFg = Invoke-LauncherCli -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--frame-gen', 'maybe') -ExtraEnv $nativeEnv
        $badFgText = [string]$rBadFg.StdOut + [string]$rBadFg.StdErr
        Assert-True (($rBadFg.ExitCode -eq 1) -and ($badFgText -match 'error: --frame-gen must be on or off')) 'play-options: --frame-gen maybe exits 1 with the exact error' ("exit=$($rBadFg.ExitCode) out=$($badFgText.Trim())")

        # ---- 4. Native --plan: starter, args, env, paths, notes; never writes native files ----
        $rNative = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $nativeEnv
        $jN = $rNative.Json
        Assert-True (($rNative.ExitCode -eq 0) -and ($null -ne $jN)) 'play-options: native --plan --json exits 0 with JSON' ("exit=$($rNative.ExitCode) out=$($rNative.StdErr.Trim())$($rNative.StdOut.Trim())")
        $nFieldsOk = ($null -ne $jN) -and ($jN.EngineMode -eq 'native') -and (-not [bool]$jN.FrameGenEnabled) -and ([string]$jN.EngineExe -ieq $starterPath) -and ([string]$jN.EngineDir -ieq $nativeRoot) -and ([string]$jN.WorkingDirectory -ieq $nativeRoot) -and ([string]$jN.GameExe -ieq $gameExe) -and ([string]$jN.GameDir -ieq $gameExeDir) -and ([string]$jN.ConfigPath -ieq $settingsPath) -and ([string]$jN.Console -eq 'series-x')
        Assert-True $nFieldsOk 'play-options: native plan targets the starter, native root, settings.ini and series-x' ("engine=$($jN.EngineExe) wd=$($jN.WorkingDirectory) config=$($jN.ConfigPath) console=$($jN.Console)")
        $jNLog = [string]$jN.LogPath; $jNOut = [string]$jN.StdoutPath; $jNFrames = [string]$jN.FramesPath;
        $nNativeOk = ($null -ne $jN) -and ([string]$jN.NativeHome -ieq $homePath) -and ([string]$jN.NativeProfileDir -ieq $profilePath) -and ([string]$jN.SettingsIni -ieq $settingsPath) -and ([string]$jN.MenuStyleIni -ieq $menuPath) -and ([string]$jN.ProgressFile -eq '') -and ($jNLog -match '-native\.log$') -and ($jNOut -match '-native\.stdout\.log$') -and ($jNFrames -match '-native\.log\.frames\.txt$') -and ([string](Get-EnvProp $jN.Env 'SUSPICION_NATIVE_LOG') -ieq $jNLog) -and ([string](Get-EnvProp $jN.Env 'SUSPICION_NATIVE_FRAMES') -ieq $jNFrames) -and ([string](Get-EnvProp $jN.Env 'SUSPICION_NATIVE_ROOT') -ieq $nativeRoot)
        Assert-True $nNativeOk 'play-options: native plan exposes NativeHome/NativeProfileDir/SettingsIni/MenuStyleIni, host log/frames paths and empty Classic progress file' ("home=$($jN.NativeHome) profile=$($jN.NativeProfileDir) settings=$($jN.SettingsIni) menu=$($jN.MenuStyleIni) log=$jNLog frames=$jNFrames")
        $nArgs = @('run', $gameExe, '--console', 'series-x') -join '|'
        $gotNArgs = if ($null -ne $jN) { @($jN.Arguments) -join '|' } else { '' }
        Assert-True ($gotNArgs -ieq $nArgs) 'play-options: native plan arguments are run <game exe> --console series-x' ("args=$gotNArgs")
        $envOk = ($null -ne $jN) -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_HOME') -ieq $homePath) -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_GAME_DIR') -ieq $gameExeDir) -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_CACHE_DIR') -ieq $nativeCache) -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_UPDATE_CHECK') -eq '0') -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_PRELOAD_WINDOW') -eq '0') -and ([string](Get-EnvProp $jN.Env 'SUSPECT_NATIVE_MODS_DIR') -ieq $modsDir)
        Assert-True $envOk 'play-options: native plan env sets NATIVE_HOME/GAME_DIR/CACHE_DIR/UPDATE_CHECK/PRELOAD_WINDOW/MODS_DIR' ("home=$(Get-EnvProp $jN.Env 'SUSPECT_NATIVE_HOME') cache=$(Get-EnvProp $jN.Env 'SUSPECT_NATIVE_CACHE_DIR') mods=$(Get-EnvProp $jN.Env 'SUSPECT_NATIVE_MODS_DIR')")
        $classicLeak = $false
        foreach ($k in @('SUSPECT_HOST_NAME', 'SUSPECT_HOST_NAME_HOLD', 'SUSPECT_CONFIG', 'SUSPICION_SEASON', 'SUSPICION_SEASONAL_FX', 'SUSPECT_FRAME_TIMES', 'SUSPECT_FRAME_PACING', 'SUSPECT_NATIVE_NO_MODS', 'SUSPECT_DATA_DIR', 'SUSPECT_CACHE_DIR')) {
            if ($null -ne (Get-EnvProp $jN.Env $k)) { $classicLeak = $true }
        }
        Assert-True (-not $classicLeak) 'play-options: native plan env strips Classic vars and omits NO_MODS while mods are on' 'classic env leaked'
        $nativeNote = if ($null -ne $jN) { (@($jN.Notes) -join ' | ') } else { '' }
        $nativeNoteOk = $nativeNote -match 'Native engine: Fidelity 30 \(30 fps cap, frame generation off, (DLSS|FSR) Quality\)'
        Assert-True $nativeNoteOk 'play-options: native plan note names Fidelity 30, cap 30, frame gen off and vendor quality' ("notes=$nativeNote")
        $isRtx = $nativeNote -match 'DLSS Quality'
        $nativePlanUntouched = ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $seedMenuHash) -and (@(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*.ini' -File -ErrorAction SilentlyContinue).Count -eq 0)
        Assert-True $nativePlanUntouched 'play-options: native --plan writes no native INI and no backup' 'native tree changed'

        $rNativeFg = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native', '--frame-gen', 'on') -ExtraEnv $nativeEnv
        $jNF = $rNativeFg.Json
        $nFgNote = if ($null -ne $jNF) { (@($jNF.Notes) -join ' | ') } else { '' }
        $nFgEnvGen = [string](Get-EnvProp $jNF.Env 'SUSPECT_NATIVE_FRAME_GENERATOR')
        $nFgOk = ($rNativeFg.ExitCode -eq 0) -and ($null -ne $jNF) -and ($jNF.EngineMode -eq 'native') -and ([bool]$jNF.FrameGenEnabled -eq $true) -and ($nFgNote -match 'frame gen 2x \(experimental\)') -and ([string](Get-EnvProp $jNF.Env 'SUSPECT_NATIVE_FRAME_GENERATION') -eq '2x') -and ($nFgEnvGen -match '^(dlss|fsr|xess)$') -and ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash)
        Assert-True $nFgOk 'play-options: native --frame-gen on plan sets FrameGenEnabled=true and an experimental 2x note without writing settings.ini' ("exit=$($rNativeFg.ExitCode) notes=$nFgNote")

        $rNativeNoMods = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native', '--no-mods') -ExtraEnv $nativeEnv
        $jNM = $rNativeNoMods.Json
        $noModsOk = ($rNativeNoMods.ExitCode -eq 0) -and ($null -ne $jNM) -and ([string](Get-EnvProp $jNM.Env 'SUSPECT_NATIVE_NO_MODS') -eq '1') -and ($null -eq (Get-EnvProp $jNM.Env 'SUSPECT_NATIVE_MODS_DIR'))
        Assert-True $noModsOk 'play-options: native --no-mods plan sets SUSPECT_NATIVE_NO_MODS=1 and omits SUSPECT_NATIVE_MODS_DIR' ("nomods=$(Get-EnvProp $jNM.Env 'SUSPECT_NATIVE_NO_MODS') mods=$(Get-EnvProp $jNM.Env 'SUSPECT_NATIVE_MODS_DIR')")

        $rNativeText = Invoke-LauncherCli -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $nativeEnv
        $nText = [string]$rNativeText.StdOut
        $nTextOk = ($rNativeText.ExitCode -eq 0) -and ($nText -match '(?m)^\s*engine mode\s*:\s*native\s*$') -and ($nText -match '(?m)^\s*frame gen\s*:\s*off') -and ($nText -match '(?m)^\s*native home\s*:') -and ($nText -match '(?m)^\s*native profile\s*:') -and ($nText -match 'settings\.ini') -and ($nText -match 'menu_style\.ini')
        Assert-True $nTextOk 'play-options: native --plan text lists engine mode, frame gen, native home/profile, settings.ini, menu_style.ini' ("exit=$($rNativeText.ExitCode)")

        # ---- 5. Native missing runtime / profile fail closed with exact errors ----
        $missingExeMsg = "Native engine not found: $emptyNative\suspect-native.exe. Install Suspect Native once or choose Classic."
        $rMissPlan = Invoke-LauncherCli -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $emptyEnv
        $missPlanText = ([string]$rMissPlan.StdOut + [string]$rMissPlan.StdErr).Trim()
        Assert-True (($rMissPlan.ExitCode -eq 1) -and ($missPlanText -like "*$missingExeMsg*")) 'play-options: native plan with no starter exits 1 and prints the exact missing-engine error' ("exit=$($rMissPlan.ExitCode) out=$missPlanText")
        $rMissPlay = Invoke-LauncherCli -ExePath $Exe -Arguments @('--play', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $emptyEnv
        $missPlayText = ([string]$rMissPlay.StdOut + [string]$rMissPlay.StdErr).Trim()
        Assert-True (($rMissPlay.ExitCode -eq 1) -and ($missPlayText -like "*$missingExeMsg*")) 'play-options: native --play with no starter exits 1 with the same error (no launch)' ("exit=$($rMissPlay.ExitCode) out=$missPlayText")
        $missingProfileMsg = "Native profile not initialised under $starterOnly\home\data. Start Native once, then press PLAY again."
        $rMissProfile = Invoke-LauncherCli -ExePath $Exe -Arguments @('--plan', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $starterEnv
        $missProfileText = ([string]$rMissProfile.StdOut + [string]$rMissProfile.StdErr).Trim()
        Assert-True (($rMissProfile.ExitCode -eq 1) -and ($missProfileText -like "*$missingProfileMsg*")) 'play-options: native plan with starter but no profile exits 1 with the exact profile error' ("exit=$($rMissProfile.ExitCode) out=$missProfileText")

        # ---- 6. Native Fidelity30 writer: keys, preservation, BOM/CRLF, backups, idempotence ----
        $rWrite = Invoke-LauncherCli -ExePath $Exe -Arguments @('--write-config', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $nativeEnv
        $writeText = ([string]$rWrite.StdOut + [string]$rWrite.StdErr).Trim()
        Assert-True ($rWrite.ExitCode -eq 0) 'play-options: --write-config --engine-mode native exits 0' ("exit=$($rWrite.ExitCode) out=$writeText")
        $iniBytes = [System.IO.File]::ReadAllBytes($settingsPath)
        $iniText = [System.Text.Encoding]::UTF8.GetString($iniBytes).TrimStart([char]0xFEFF)
        $hasBom = ($iniBytes.Length -ge 3) -and ($iniBytes[0] -eq 0xEF) -and ($iniBytes[1] -eq 0xBB) -and ($iniBytes[2] -eq 0xBF)
        $crlfOnly = ($iniText -match "`r`n") -and ($iniText -notmatch "(?<!`r)`n")
        Assert-True ($hasBom -and $crlfOnly) 'play-options: native writer preserves UTF-8 BOM and CRLF newlines in settings.ini' ("bom=$hasBom crlf=$crlfOnly")
        $pictureExpect = [ordered]@{ 'frame_rate' = '30'; 'frame_generation' = 'off'; 'upscaler_mode' = 'quality'; 'motion_blur' = 'off'; 'vignette' = 'off'; 'aim_vignette' = 'off' }
        if ($isRtx) {
            $pictureExpect['upscaler'] = 'dlss'; $pictureExpect['ray_tracing'] = 'hardware'; $pictureExpect['ray_reconstruction'] = 'on'; $pictureExpect['reflex'] = 'boost'; $pictureExpect['neural_rendering'] = 'off'
        } else {
            $pictureExpect['upscaler'] = 'fsr'; $pictureExpect['ray_tracing'] = 'off'
        }
        $pictureSection = Get-IniSectionText $iniText 'picture'
        $pictureBad = @()
        foreach ($k in $pictureExpect.Keys) {
            $got = Get-IniValue $pictureSection $k
            if ($got -ne $pictureExpect[$k]) { $pictureBad += "$k=$got(want $($pictureExpect[$k]))" }
        }
        Assert-True ($pictureBad.Count -eq 0) 'play-options: native writer sets [picture] Fidelity30 keys (frame_rate 30, frame_generation off, vendor fit)' ("vendor=$([bool]$isRtx) bad=" + ($pictureBad -join ','))
        $untestedExpect = [ordered]@{
            'object_detail_distance' = '0.5'; 'reflection_quality' = 'medium'; 'mirror_quality' = 'low'; 'directional_shadow_quality' = 'low'; 'local_shadow_quality' = 'low'; 'shadow_soft_shadows' = 'low'; 'bvh_quality' = 'medium'; 'global_illumination_quality' = 'low'; 'rt_local_shadows' = 'low'; 'rt_directional_shadows' = 'low'; 'rt_lod_light_shadows' = 'off'; 'rt_dynamic_shadows' = 'off'; 'directional_screen_space_shadow_quality' = '1'; 'shadow_alpha_shadow_quality' = 'low'; 'shadow_alpha_tinted_shadows' = 'off'; 'shadow_grass_shadows' = 'low'; 'shadow_particle_shadows' = 'off'; 'lighting_quality' = 'medium'; 'particle_quality' = 'low'; 'tessellation' = 'low'; 'subsurface_scatter_quality' = 'low'; 'decal_quality' = 'low'; 'hair_simulation_quality' = 'low'; 'hair_gpu_memory_budget' = 'low'; 'deepsurface_quality' = 'low'; 'fur_display_quality' = 'low'; 'damage_models_enabled' = 'on'; 'decoration_texture_shift' = '0'; 'texture_upgrades_a_frame' = '10'; 'people_props_texture_limit' = 'low'; 'weapon_texture_limit' = 'medium'; 'texture_streaming_quality' = 'medium'; 'volumetrics_lighting_quality' = 'low'; 'volumetrics_raymarch_resolution_unclamped' = 'off'; 'water_lighting_quality' = 'low'; 'water_simulation_quality' = 'low'; 'water_surface_wave_sim_quality' = 'low'; 'timecycle_quality' = 'medium'; 'tree_quality' = 'low'; 'imposter_quality' = 'low'; 'grass_lod' = '0.5'
        }
        $untestedSection = Get-IniSectionText $iniText 'untested'
        $untestedBad = @()
        foreach ($k in $untestedExpect.Keys) {
            $got = Get-IniValue $untestedSection $k
            if ($got -ne $untestedExpect[$k]) { $untestedBad += "$k=$got(want $($untestedExpect[$k]))" }
        }
        Assert-True ($untestedBad.Count -eq 0) 'play-options: native writer sets all 41 [untested] Fidelity30 keys' ("bad=" + (($untestedBad | Select-Object -First 6) -join ','))
        $preservedOk = ($iniText -match '(?m)^\s*;\s*native settings kept\s*$') -and ((Get-IniValue $iniText 'resolution') -eq '1920x1080') -and ((Get-IniValue $iniText 'custom_key') -eq 'keepme') -and ((Get-IniValue $iniText 'keep') -eq '1') -and ($iniText -match '(?m)^\[other\]\s*$') -and ($iniText -notmatch '(?m)^\s*vehicle_') -and ($iniText -notmatch '(?m)^\s*(dlss_preset|rr_preset)\s*=') -and ($iniText -notmatch 'fg_backend')
        Assert-True $preservedOk 'play-options: native writer preserves comments, unrelated keys/sections and omits vehicle/dlss_preset/TOML keys' 'preservation check failed'
        $menuText = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($menuPath))
        $menuOk = ((Get-IniValue $menuText 'console') -eq 'series-x') -and ((Get-IniValue $menuText 'tearing') -eq '0') -and ((Get-IniValue $menuText 'aniso') -eq '16') -and ((Get-IniValue $menuText 'controls') -eq 'mnk') -and ((Get-IniValue $menuText 'pc_controls') -eq 'suspect') -and ((Get-IniValue $menuText 'resolution_fitted') -eq '1') -and ($menuText -notmatch '(?m)^\[')
        Assert-True $menuOk 'play-options: native writer sets menu_style console=series-x, tearing=0, aniso=16 and keeps controls keys flat' ("text=$($menuText -replace "`r`n",' / ')")
        $bkSettings = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-settings-*.ini' -File -ErrorAction SilentlyContinue)
        $bkMenu = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-menu-style-*.ini' -File -ErrorAction SilentlyContinue)
        $bkOk = ($bkSettings.Count -eq 1) -and ($bkMenu.Count -eq 1) -and ((Get-FileHash -LiteralPath $bkSettings[0].FullName -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $bkMenu[0].FullName -Algorithm SHA256).Hash -eq $seedMenuHash) -and ($bkSettings[0].Name -match '^native-7952987A-settings-\d{8}-\d{6}\.ini$') -and ($bkMenu[0].Name -match '^native-7952987A-menu-style-\d{8}-\d{6}\.ini$')
        Assert-True $bkOk 'play-options: native writer backs up both original INIs under backups\native-<profile>-<kind>-<stamp>.ini' ("settings=$(($bkSettings | ForEach-Object Name) -join ',') menu=$(($bkMenu | ForEach-Object Name) -join ',')")
        $iniHash1 = (Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash
        $menuHash1 = (Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash
        $rWrite2 = Invoke-LauncherCli -ExePath $Exe -Arguments @('--write-config', '--store', $Store, '--engine-mode', 'native') -ExtraEnv $nativeEnv
        $bkSettings2 = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-settings-*.ini' -File -ErrorAction SilentlyContinue)
        $bkMenu2 = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-menu-style-*.ini' -File -ErrorAction SilentlyContinue)
        $idemOk = ($rWrite2.ExitCode -eq 0) -and ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $iniHash1) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $menuHash1) -and ($bkSettings2.Count -eq 1) -and ($bkMenu2.Count -eq 1)
        Assert-True $idemOk 'play-options: second native write is byte-identical and creates no extra backups' ("exit=$($rWrite2.ExitCode) settingsBackups=$($bkSettings2.Count) menuBackups=$($bkMenu2.Count)")

        $rWriteFg = Invoke-LauncherCli -ExePath $Exe -Arguments @('--write-config', '--store', $Store, '--engine-mode', 'native', '--frame-gen', 'on') -ExtraEnv $nativeEnv
        $iniFgText = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($settingsPath)).TrimStart([char]0xFEFF)
        $bkSettings3 = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-settings-*.ini' -File -ErrorAction SilentlyContinue)
        $bkMenu3 = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-menu-style-*.ini' -File -ErrorAction SilentlyContinue)
        $wantGen = if ($isRtx) { 'dlss' } else { 'fsr' }
        $fgWriteOk = ($rWriteFg.ExitCode -eq 0) -and ((Get-IniValue $iniFgText 'frame_rate') -eq '30') -and ((Get-IniValue $iniFgText 'frame_generation') -eq '2x') -and ((Get-IniValue $iniFgText 'frame_generator') -eq $wantGen) -and ($bkSettings3.Count -eq 2) -and ($bkMenu3.Count -eq 1)
        Assert-True $fgWriteOk 'play-options: native --frame-gen on writes frame_generation=2x + vendor frame_generator, keeps frame_rate 30, backs up only settings.ini' ("exit=$($rWriteFg.ExitCode) fg=$(Get-IniValue $iniFgText 'frame_generation') gen=$(Get-IniValue $iniFgText 'frame_generator') bkS=$($bkSettings3.Count) bkM=$($bkMenu3.Count)")
        $rWriteOff = Invoke-LauncherCli -ExePath $Exe -Arguments @('--write-config', '--store', $Store, '--engine-mode', 'native', '--frame-gen', 'off') -ExtraEnv $nativeEnv
        $iniOffText = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($settingsPath)).TrimStart([char]0xFEFF)
        $bkSettings4 = @(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*-settings-*.ini' -File -ErrorAction SilentlyContinue)
        $fgOffOk = ($rWriteOff.ExitCode -eq 0) -and ((Get-IniValue $iniOffText 'frame_generation') -eq 'off') -and ((Get-IniValue $iniOffText 'frame_rate') -eq '30') -and ($bkSettings4.Count -eq 3)
        Assert-True $fgOffOk 'play-options: native --frame-gen off restores frame_generation=off with frame_rate 30' ("exit=$($rWriteOff.ExitCode) fg=$(Get-IniValue $iniOffText 'frame_generation') rate=$(Get-IniValue $iniOffText 'frame_rate') bkS=$($bkSettings4.Count)")

        # ---- 7. UI: Home Play Options at 1360x880 ----
        Reset-Store -Root $Store -LastPage 'home' -Static
        Write-NativeRootSeed $nativeRoot 'full'
        if (Test-Path -LiteralPath $backupsDir) { Remove-Item -LiteralPath $backupsDir -Recurse -Force }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $nativeEnv
        if ($null -eq $proc) { Fail 'play-options: launcher window starts' 'no main window within 20s'; return }
        Pass 'play-options: launcher window starts'
        Assert-True ($proc.ClientW -eq 1360 -and $proc.ClientH -eq 880) 'play-options: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
        Assert-True ($proc.Dpi -eq 96) 'play-options: display DPI is 96 (100%)' "dpi=$($proc.Dpi)"
        Start-Sleep -Milliseconds 500
        $j0 = Read-JsonRetry $jsonPath
        $defaultOk = ($null -ne $j0) -and (($null -eq $j0.EngineMode) -or ($j0.EngineMode -eq 'classic')) -and (($null -eq $j0.FrameGenEnabled) -or (-not [bool]$j0.FrameGenEnabled))
        Assert-True $defaultOk 'play-options: legacy store (no EngineMode/FrameGenEnabled) defaults to Classic and frame gen off' ("EngineMode=$($j0.EngineMode) FrameGenEnabled=$($j0.FrameGenEnabled)")
        [SClick]::Move($proc.Shell, 900, 620); Start-Sleep -Milliseconds 260
        $shotClassic = Save-Shot $proc.Main 'play-options-00-home-classic-1360.png'
        Assert-True ($shotClassic.Colors -gt 8) 'play-options: Home page painted at 1360x880' "colors=$($shotClassic.Colors)"

        # Play Options cleanup: one bigger engine hint at (276,326); the old frame-gen row is gone.
        # The band below the hint now holds the Classic Prepare Shaders button (276,344,168,28) and its caption.
        $classicHint = Get-HintTemplateMatch $shotClassic.Path 'Classic: NVIDIA only'
        Assert-True ($null -ne $classicHint -and $classicHint.ExpectedIou -ge 0.38 -and ($classicHint.ExpectedIou - $classicHint.WrongIou) -ge 0.04) 'play-options: Classic hint matches "Classic: NVIDIA only" (10.5 px bold Pixelify Sans)' ("iou=$($classicHint.ExpectedIou) wrong=$($classicHint.WrongIou)")
        Assert-True ($classicHint.InkWidth -ge 88 -and $classicHint.InkWidth -le 100 -and $classicHint.InkHeight -ge 6 -and $classicHint.InkHeight -le 9) 'play-options: Classic hint is rendered at 10.5 px bold (ink 88..100 x 6..9 px)' ("w=$($classicHint.InkWidth) h=$($classicHint.InkHeight)")
        $classicLower = Get-ShotBrightRowInfo $shotClassic.Path 276 346 444 386 110 2
        Assert-True ($classicLower.Pixels -gt 0) 'play-options: Home Classic paints the Prepare Shaders button/caption below the hint' ("bright=$($classicLower.Pixels)")

        Click-At $proc.Shell 319.5 302
        $okNative = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        $jNui = Read-JsonRetry $jsonPath
        Assert-True $okNative 'play-options: clicking Native (319.5,302) sets EngineMode=native' ("EngineMode=$($jNui.EngineMode)")
        Assert-True ([bool]$jNui.FrameGenEnabled -eq $false) 'play-options: switching to Native leaves FrameGenEnabled false' ("FrameGenEnabled=$($jNui.FrameGenEnabled)")
        [SClick]::Move($proc.Shell, 900, 620); Start-Sleep -Milliseconds 300
        $shotNative = Save-Shot $proc.Main 'play-options-01-home-native-1360.png'
        $gutterDiff = Get-ShotRectDiffCount $shotClassic.Path $shotNative.Path 276 286 444 318 24
        Assert-True ($gutterDiff -gt 10) 'play-options: Native selected repaints the engine switch gutter (classic vs native shots differ)' "diffPixels=$gutterDiff"
        $hintBandDiff = Get-ShotRectDiffCount $shotClassic.Path $shotNative.Path 276 320 444 344 24
        Assert-True ($hintBandDiff -gt 10) 'play-options: Classic vs Native repaint the single engine hint band' "diffPixels=$hintBandDiff"
        $nativeHint = Get-HintTemplateMatch $shotNative.Path 'Native: NVIDIA / AMD / Intel'
        Assert-True ($null -ne $nativeHint -and $nativeHint.ExpectedIou -ge 0.38 -and ($nativeHint.ExpectedIou - $nativeHint.WrongIou) -ge 0.04) 'play-options: Native hint matches "Native: NVIDIA / AMD / Intel" (10.5 px bold Pixelify Sans)' ("iou=$($nativeHint.ExpectedIou) wrong=$($nativeHint.WrongIou)")
        Assert-True ($nativeHint.InkWidth -ge 128 -and $nativeHint.InkWidth -le 140 -and $nativeHint.InkHeight -ge 6 -and $nativeHint.InkHeight -le 9) 'play-options: Native hint is rendered at 10.5 px bold (ink 128..140 x 6..9 px)' ("w=$($nativeHint.InkWidth) h=$($nativeHint.InkHeight)")
        $lowerBandDiff = Get-ShotRectDiffCount $shotClassic.Path $shotNative.Path 276 346 444 386 24
        Assert-True ($lowerBandDiff -gt 10) 'play-options: Prepare Shaders button/caption repaint for the selected engine below the hint' "diffPixels=$lowerBandDiff"

        Click-At $proc.Shell 400.5 302
        $okClassic = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
        Assert-True $okClassic 'play-options: clicking Classic (400.5,302) sets EngineMode=classic'
        [SClick]::Move($proc.Shell, 900, 620); Start-Sleep -Milliseconds 300
        $shotClassic2 = Save-Shot $proc.Main 'play-options-02-home-classic-again-1360.png'
        $gutterDiff2 = Get-ShotRectDiffCount $shotNative.Path $shotClassic2.Path 276 286 444 318 24
        Assert-True ($gutterDiff2 -gt 10) 'play-options: Classic selected repaints the engine switch gutter (native vs classic shots differ)' "diffPixels=$gutterDiff2"

        # The old frame-gen row hotspot is gone from Home; that band now belongs to Prepare Shaders,
        # which the prepare-shaders scenario exercises. Play Options clicks outside the gutter stay inert.

        # Hit extents: outside the gutter (caption, gap, right of hint/row) is inert.
        foreach ($pt in @(@(450, 302), @(350, 278), @(350, 324), @(450, 362))) {
            Click-At $proc.Shell $pt[0] $pt[1]
            Start-Sleep -Milliseconds 260
        }
        $jInert = Read-JsonRetry $jsonPath
        $inertOk = ($null -ne $jInert) -and ($jInert.EngineMode -eq 'classic') -and (-not [bool]$jInert.FrameGenEnabled) -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) -and (Test-Alive $proc)
        Assert-True $inertOk 'play-options: clicks outside the gutter hits (450,302 / 350,278 / 350,324 / 450,362) leave Play Options unchanged' ("EngineMode=$($jInert.EngineMode) FrameGenEnabled=$($jInert.FrameGenEnabled)")

        # Native disables Benchmark; Classic navigates to Performance.
        Click-At $proc.Shell 319.5 302
        $okNative2 = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        Assert-True $okNative2 'play-options: Native re-selected for Benchmark check'
        Start-Sleep -Milliseconds 350
        $benchX = 254.0 + 200.0 + 248.0 + 12.0 + 75.0
        $benchY = 82.0 + 222.0 + 19.0
        Click-At $proc.Shell $benchX $benchY
        Start-Sleep -Milliseconds 650
        $jBench = Read-JsonRetry $jsonPath
        $nativeBenchOk = ($null -ne $jBench) -and ($jBench.LastPage -eq 'home') -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) -and (Test-Alive $proc)
        Assert-True $nativeBenchOk 'play-options: Benchmark is disabled in Native mode (click leaves LastPage=home)' ("LastPage=$($jBench.LastPage)")

        # Persistence: FrameGenEnabled has no Home row anymore; seed EngineMode=native +
        # FrameGenEnabled=true in launcher.json, restart, and verify Home paints frame gen On.
        Stop-Launcher $proc
        $proc = $null
        Set-LauncherJson $Store @{ EngineMode = 'native'; FrameGenEnabled = $true }
        $jPersist = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jPersist) -and ($jPersist.EngineMode -eq 'native') -and ([bool]$jPersist.FrameGenEnabled -eq $true)) 'play-options: seeded launcher.json holds EngineMode=native and FrameGenEnabled=true before restart' ("EngineMode=$($jPersist.EngineMode) FrameGenEnabled=$($jPersist.FrameGenEnabled)")
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $nativeEnv
        if ($null -eq $proc) { Fail 'play-options: launcher restarts for persistence check' 'no main window within 20s'; return }
        Pass 'play-options: launcher restarts for persistence check'
        Start-Sleep -Milliseconds 500
        $jRestart = Read-JsonRetry $jsonPath
        $persistOk = ($null -ne $jRestart) -and ($jRestart.EngineMode -eq 'native') -and ([bool]$jRestart.FrameGenEnabled -eq $true)
        Assert-True $persistOk 'play-options: EngineMode=native and FrameGenEnabled=true persist across restart' ("EngineMode=$($jRestart.EngineMode) FrameGenEnabled=$($jRestart.FrameGenEnabled)")
        [SClick]::Move($proc.Shell, 900, 620); Start-Sleep -Milliseconds 300
        $shotRestart = Save-Shot $proc.Main 'play-options-06-restart-native-fg.png'
        $gutterRestartDiff = Get-ShotRectDiffCount $shotClassic.Path $shotRestart.Path 276 286 444 318 24
        $chipRestartDiff = Get-ShotRectDiffCount $shotNative.Path $shotRestart.Path 454 254 880 284 24
        Assert-True (($gutterRestartDiff -gt 10) -and ($chipRestartDiff -gt 10)) 'play-options: restarted Home paints Native selected and FRAME GEN ON chip (hero chips differ from frame-gen Off)' "gutter=$gutterRestartDiff chips=$chipRestartDiff"
        $hintRestart = Get-HintTemplateMatch $shotRestart.Path 'Native: NVIDIA / AMD / Intel'
        Assert-True ($null -ne $hintRestart -and $hintRestart.ExpectedIou -ge 0.38 -and ($hintRestart.ExpectedIou - $hintRestart.WrongIou) -ge 0.04) 'play-options: restarted Native Home still shows only the Native hint' ("iou=$($hintRestart.ExpectedIou) wrong=$($hintRestart.WrongIou)")
        $lowerRestart = Get-ShotBrightRowInfo $shotRestart.Path 276 346 444 386 110 2
        Assert-True ($lowerRestart.Pixels -gt 0) 'play-options: restarted Home with frame gen On still paints the Prepare Shaders button/caption' ("bright=$($lowerRestart.Pixels)")

        # --plan from the store reflects both saved settings (no CLI override).
        $rStorePlan = Invoke-LauncherCliJson -ExePath $Exe -Arguments @('--plan', '--store', $Store) -ExtraEnv $nativeEnv
        $jSP = $rStorePlan.Json
        $spNote = if ($null -ne $jSP) { (@($jSP.Notes) -join ' | ') } else { '' }
        $spOk = ($rStorePlan.ExitCode -eq 0) -and ($null -ne $jSP) -and ($jSP.EngineMode -eq 'native') -and ([bool]$jSP.FrameGenEnabled -eq $true) -and ([string]$jSP.EngineExe -ieq $starterPath) -and ([string]$jSP.NativeProfileDir -ieq $profilePath) -and ($spNote -match 'frame gen 2x \(experimental\)')
        Assert-True $spOk 'play-options: --plan from the store reflects EngineMode=native + FrameGenEnabled=true with the experimental note' ("exit=$($rStorePlan.ExitCode) mode=$($jSP.EngineMode) fg=$($jSP.FrameGenEnabled) notes=$spNote")
        $storePlanUntouched = ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $seedMenuHash)
        Assert-True $storePlanUntouched 'play-options: store --plan still writes no native INI' 'native tree changed'

        # ---- 8. Minimum window 1240x850: same absolute hit targets work ----
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 650
        $crMin = New-Object SClick+RECT
        [SClick]::GetClientRect($proc.Shell, [ref]$crMin) | Out-Null
        $cwMin = $crMin.R - $crMin.L; $chMin = $crMin.B - $crMin.T
        Assert-True (($cwMin -eq 1240) -and ($chMin -eq 850)) 'play-options: window resizes to 1240x850' "client=${cwMin}x${chMin}"
        [SClick]::Move($proc.Shell, 900, 600); Start-Sleep -Milliseconds 300
        $shotMinNative = Save-Shot $proc.Main 'play-options-07-min-native-fg-1240x850.png'
        Assert-True ($shotMinNative.Colors -gt 8) 'play-options: Home paints at 1240x850' "colors=$($shotMinNative.Colors)"
        $minNativeHint = Get-HintTemplateMatch $shotMinNative.Path 'Native: NVIDIA / AMD / Intel'
        Assert-True ($null -ne $minNativeHint -and $minNativeHint.ExpectedIou -ge 0.38 -and ($minNativeHint.ExpectedIou - $minNativeHint.WrongIou) -ge 0.04) 'play-options: at 1240x850 Native hint reads "Native: NVIDIA / AMD / Intel"' ("iou=$($minNativeHint.ExpectedIou) wrong=$($minNativeHint.WrongIou)")
        $minLowerNative = Get-ShotBrightRowInfo $shotMinNative.Path 276 346 444 386 110 2
        Assert-True ($minLowerNative.Pixels -gt 0) 'play-options: at 1240x850 the Prepare Shaders button/caption paints below the Native hint' ("bright=$($minLowerNative.Pixels)")
        Click-At $proc.Shell 400.5 302
        $minCls = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
        Assert-True $minCls 'play-options: at 1240x850 clicking Classic (400.5,302) sets EngineMode=classic'
        [SClick]::Move($proc.Shell, 900, 600); Start-Sleep -Milliseconds 300
        $shotMinClassic = Save-Shot $proc.Main 'play-options-08-min-classic-fg-1240x850.png'
        $minGutterDiff = Get-ShotRectDiffCount $shotMinNative.Path $shotMinClassic.Path 276 286 444 318 24
        Assert-True ($minGutterDiff -gt 10) 'play-options: at 1240x850 Native vs Classic shots differ in the gutter' "diffPixels=$minGutterDiff"
        $minHintDiff = Get-ShotRectDiffCount $shotMinNative.Path $shotMinClassic.Path 276 320 444 344 24
        Assert-True ($minHintDiff -gt 10) 'play-options: at 1240x850 switching engine repaints the single hint band' "diffPixels=$minHintDiff"
        $minHint = Get-HintTemplateMatch $shotMinClassic.Path 'Classic: NVIDIA only'
        Assert-True ($null -ne $minHint -and $minHint.ExpectedIou -ge 0.38 -and ($minHint.ExpectedIou - $minHint.WrongIou) -ge 0.04) 'play-options: at 1240x850 Classic hint reads "Classic: NVIDIA only"' ("iou=$($minHint.ExpectedIou) wrong=$($minHint.WrongIou)")
        $minLowerDiff = Get-ShotRectDiffCount $shotMinNative.Path $shotMinClassic.Path 276 346 444 386 24
        Assert-True ($minLowerDiff -gt 10) 'play-options: at 1240x850 Prepare Shaders button/caption repaint for the selected engine' "diffPixels=$minLowerDiff"
        Click-At $proc.Shell 319.5 302
        $minNat = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        $jMin = Read-JsonRetry $jsonPath
        Assert-True ($minNat -and ($null -ne $jMin) -and ($jMin.EngineMode -eq 'native') -and ([bool]$jMin.FrameGenEnabled -eq $true)) 'play-options: at 1240x850 clicking Native sets EngineMode=native and keeps FrameGenEnabled=true' ("EngineMode=$($jMin.EngineMode) FrameGenEnabled=$($jMin.FrameGenEnabled)")
        Click-At $proc.Shell 400.5 302
        $minCls2 = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
        $jMin2 = Read-JsonRetry $jsonPath
        Assert-True ($minCls2 -and ($null -ne $jMin2) -and ($jMin2.EngineMode -eq 'classic') -and ([bool]$jMin2.FrameGenEnabled -eq $true)) 'play-options: at 1240x850 clicking Classic sets EngineMode=classic and keeps FrameGenEnabled=true' ("EngineMode=$($jMin2.EngineMode) FrameGenEnabled=$($jMin2.FrameGenEnabled)")

        # Classic Benchmark still navigates to Performance (bench disabled only in Native).
        Click-At $proc.Shell $benchX $benchY
        $okBench = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'performance' -TimeoutMs 2500
        Assert-True $okBench 'play-options: Benchmark still works in Classic mode (opens Performance)' ("LastPage=$(Get-LastPage $jsonPath)")
        $navHits = Get-SidebarHits 'performance'
        $navHome = $navHits['nav:play']
        Click-At $proc.Shell $navHome[0] $navHome[1]
        $okHome = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'home' -TimeoutMs 2500
        Assert-True $okHome 'play-options: sidebar Play returns to Home' ("LastPage=$(Get-LastPage $jsonPath)")
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'play-options: no dialog throughout 1360x880/1240x850 switches'
        Assert-True (Test-Alive $proc) 'play-options: launcher alive after all Play Options clicks'

        # Graphics-group frame-gen control stays on the NVIDIA sub-page (seg:graphics.fg_backend);
        # only the Home/Play frame-gen row was removed. Resize back to 1360x880 for its geometry.
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1360, 880, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 650
        Start-Sleep -Milliseconds 300
        $customToml = Join-Path $Store 'config\custom.toml'
        $navGfx = Get-SidebarHits 'graphics'
        $gfxNavHit = $navGfx['nav:graphics']
        Click-At $proc.Shell $gfxNavHit[0] $gfxNavHit[1]
        $gfxPageOk = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'graphics' -TimeoutMs 2500
        Assert-True $gfxPageOk 'play-options: Graphics group opens on the Graphics page' ("LastPage=$(Get-LastPage $jsonPath)")
        $navGfx2 = Get-SidebarHits 'graphics'
        $nvHit = $navGfx2['sub:nvidia']
        Click-At $proc.Shell $nvHit[0] $nvHit[1]
        $nvPageOk = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'nvidia' -TimeoutMs 2500
        Assert-True $nvPageOk 'play-options: NVIDIA sub-page opens inside the Graphics group' ("LastPage=$(Get-LastPage $jsonPath)")
        Start-Sleep -Milliseconds 650
        [SClick]::Move($proc.Shell, 900, 760); Start-Sleep -Milliseconds 260
        $shotNvOff = Save-Shot $proc.Main 'play-options-14-nvidia-fg-off.png'
        # NVIDIA page: fgCard=(254,430,552.24,400), fi=(276,448,508.24,364), first row y=478 (master toggle),
        # second row y=522 (FG backend). FG backend Segmented rect=(536.24,529,248,30), segW=60.5;
        # dlss_ngx center=(690.49,544), off=(569.49,544). Master toggle switch center=(753,500).
        Click-At $proc.Shell 753 500
        $fgMasterOff = Wait-JsonField -Path $jsonPath -Field 'FrameGenEnabled' -Expected $false -TimeoutMs 3000
        Assert-True $fgMasterOff 'play-options: Graphics frame_generation toggle turns FrameGenEnabled off in launcher.json' ("FrameGenEnabled=$(Read-JsonRetry $jsonPath | ForEach-Object { $_.FrameGenEnabled })")
        Click-At $proc.Shell 753 500
        $fgMasterOn = Wait-JsonField -Path $jsonPath -Field 'FrameGenEnabled' -Expected $true -TimeoutMs 3000
        Assert-True $fgMasterOn 'play-options: Graphics frame_generation toggle turns FrameGenEnabled back on in launcher.json' ("FrameGenEnabled=$(Read-JsonRetry $jsonPath | ForEach-Object { $_.FrameGenEnabled })")
        Click-At $proc.Shell 690.5 544
        $fgCtlOn = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $true -TimeoutMs 3000
        Start-Sleep -Milliseconds 250
        $customText = if (Test-Path -LiteralPath $customToml) { Read-TextRetry $customToml } else { '' }
        Assert-True ($fgCtlOn -and ($customText -match '(?m)^\s*fg_backend\s*=\s*"dlss_ngx"\s*$')) 'play-options: Graphics-group NVIDIA fg_backend control still works (dlss_ngx writes custom.toml)' ("on=$fgCtlOn text=$($customText -replace "`r`n",' / ')")
        [SClick]::Move($proc.Shell, 900, 760); Start-Sleep -Milliseconds 260
        $shotNvOn = Save-Shot $proc.Main 'play-options-15-nvidia-fg-dlss-ngx.png'
        $nvCardDiff = Get-ShotRectDiffCount $shotNvOff.Path $shotNvOn.Path 254 430 806 580 24
        Assert-True ($nvCardDiff -gt 10) 'play-options: NVIDIA frame generation card repaints when fg_backend is enabled' "diffPixels=$nvCardDiff"
        Click-At $proc.Shell 569.5 544
        $fgCtlOff = Wait-JsonField -Path $jsonPath -Field 'UseCustomConfig' -Expected $false -TimeoutMs 3000
        $customGone = -not (Test-Path -LiteralPath $customToml)
        Assert-True ($fgCtlOff -and $customGone) 'play-options: clicking fg_backend off restores the preset (UseCustomConfig=false, custom.toml removed)' ("off=$fgCtlOff customGone=$customGone")
        $navBack = Get-SidebarHits 'graphics'
        $playNavHit = $navBack['nav:play']
        Click-At $proc.Shell $playNavHit[0] $playNavHit[1]
        $okHomeBack = Wait-JsonField -Path $jsonPath -Field 'LastPage' -Expected 'home' -TimeoutMs 2500
        Assert-True $okHomeBack 'play-options: sidebar Play returns to Home after the Graphics-group check' ("LastPage=$(Get-LastPage $jsonPath)")

        # UI switching never writes native INIs or creates backups (no config write until launch).
        $uiNoWrite = ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $seedMenuHash) -and (@(Get-ChildItem -LiteralPath $backupsDir -Filter 'native-*.ini' -File -ErrorAction SilentlyContinue).Count -eq 0)
        Assert-True $uiNoWrite 'play-options: UI switches persist launcher.json only; native INIs stay byte-identical with no backups' 'native tree changed during UI switches'

        # --write-config without --engine-mode still defaults to the Classic TOML writer,
        # even when the store's saved EngineMode is native (design §3 CLI contract).
        Click-At $proc.Shell 319.5 302
        $okDefNative = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        $jDef = Read-JsonRetry $jsonPath
        Assert-True ($okDefNative -and ($null -ne $jDef) -and ($jDef.EngineMode -eq 'native') -and ([bool]$jDef.FrameGenEnabled -eq $true)) 'play-options: store back to native with FrameGenEnabled=true for the --write-config default check' ("EngineMode=$($jDef.EngineMode) FrameGenEnabled=$($jDef.FrameGenEnabled)")
        $rWriteDefault = Invoke-LauncherCli -ExePath $Exe -Arguments @('--write-config', '--store', $Store) -ExtraEnv $nativeEnv
        $writeDefaultText = ([string]$rWriteDefault.StdOut + [string]$rWriteDefault.StdErr).Trim()
        $writeDefaultOk = ($rWriteDefault.ExitCode -eq 0) -and ($writeDefaultText -match 'suspect\.toml') -and ($writeDefaultText -notmatch 'Native Fidelity 30') -and ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $seedSettingsHash) -and ((Get-FileHash -LiteralPath $menuPath -Algorithm SHA256).Hash -eq $seedMenuHash)
        Assert-True $writeDefaultOk 'play-options: --write-config with no --engine-mode defaults to Classic TOML even when launcher.json says native' ("exit=$($rWriteDefault.ExitCode) out=$writeDefaultText")

        # Put the store back to Classic/frame-gen off for the missing-root restart check
        # (no Home UI toggle for FrameGenEnabled anymore; seed launcher.json while stopped).
        Stop-Launcher $proc
        $proc = $null
        Set-LauncherJson $Store @{ EngineMode = 'classic'; FrameGenEnabled = $false }
        $jReset = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jReset) -and ($jReset.EngineMode -eq 'classic') -and (-not [bool]$jReset.FrameGenEnabled)) 'play-options: store returned to classic/frame-gen-off before missing-root restart' ("EngineMode=$($jReset.EngineMode) FrameGenEnabled=$($jReset.FrameGenEnabled)")

        # ---- 9. Native missing runtime: store stays Classic, Native clickable then switch back ----
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $emptyGuiEnv
        if ($null -eq $proc) { Fail 'play-options: launcher restarts with missing native root' 'no main window within 20s'; return }
        Pass 'play-options: launcher restarts with missing native root'
        Start-Sleep -Milliseconds 450
        $jMissUi = Read-JsonRetry $jsonPath
        Assert-True (($null -ne $jMissUi) -and ($jMissUi.EngineMode -eq 'classic') -and (-not [bool]$jMissUi.FrameGenEnabled)) 'play-options: store stays Classic/frame-gen Off when native root is missing' ("EngineMode=$($jMissUi.EngineMode) FrameGenEnabled=$($jMissUi.FrameGenEnabled)")
        Click-At $proc.Shell 319.5 302
        $missNat = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        Assert-True $missNat 'play-options: missing native root does not hide the switch (Native selectable; launch error is the gate)' 'EngineMode did not change to native'

        # P3-4: GUI PLAY in Native mode with missing starter -> visible preflight error, no crash, home:play usable.
        [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1900, 900, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 650
        [SClick]::Move($proc.Shell, 900, 500); Start-Sleep -Milliseconds 250
        $shotMissReady = Save-Shot $proc.Main 'play-options-10-missing-root-native-ready.png'
        Click-At $proc.Shell 578 323
        Start-Sleep -Milliseconds 1100
        $missPlayAlive = Test-Alive $proc
        $missPlayDialog = ([SClick]::FindDialog([uint32]$proc.Pid) -ne [IntPtr]::Zero)
        [SClick]::Move($proc.Shell, 900, 500); Start-Sleep -Milliseconds 250
        $shotMissPlay = Save-Shot $proc.Main 'play-options-11-missing-root-play-error.png'
        $ocrMissPlay = Get-StatusBarTextOcr $shotMissPlay.Path
        Write-Host "  missing-root PLAY status OCR: $ocrMissPlay"
        Assert-True ($missPlayAlive -and (-not $missPlayDialog)) 'play-options: missing-root GUI PLAY does not crash or open a dialog' ("alive=$missPlayAlive dialog=$missPlayDialog")
        Assert-True (Test-OcrApproxFragment $ocrMissPlay 'Preflight blocked') 'play-options: missing-root GUI PLAY paints a preflight-blocked status error' ("ocr=$ocrMissPlay")
        Assert-True (Test-OcrApproxFragment $ocrMissPlay 'Native engine not found') 'play-options: missing-root GUI PLAY error contains Native engine not found' ("ocr=$ocrMissPlay")
        Assert-True (Test-OcrApproxFragment $ocrMissPlay 'suspect-native.exe' 0.15) 'play-options: missing-root GUI PLAY error contains suspect-native.exe' ("ocr=$ocrMissPlay")
        Assert-True (Test-OcrApproxFragment $ocrMissPlay 'Install Suspect Native once or choose Classic.') 'play-options: missing-root GUI PLAY error contains Install Suspect Native once or choose Classic.' ("ocr=$ocrMissPlay")

        Click-At $proc.Shell 400.5 302
        $missCls = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
        Assert-True $missCls 'play-options: switching back to Classic with missing native root persists classic' ("EngineMode=$($jMissUi.EngineMode)")

        # home:play is usable again after the error: switch Native, click PLAY again, same visible error.
        Click-At $proc.Shell 319.5 302
        $missNat2 = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
        Click-At $proc.Shell 578 323
        Start-Sleep -Milliseconds 1100
        $missAgainAlive = Test-Alive $proc
        $missAgainDialog = ([SClick]::FindDialog([uint32]$proc.Pid) -ne [IntPtr]::Zero)
        [SClick]::Move($proc.Shell, 900, 500); Start-Sleep -Milliseconds 250
        $shotMissPlay2 = Save-Shot $proc.Main 'play-options-12-missing-root-play-again.png'
        $ocrMissPlay2 = Get-StatusBarTextOcr $shotMissPlay2.Path
        Write-Host "  missing-root PLAY again status OCR: $ocrMissPlay2"
        $missAgainOk = $missNat2 -and $missAgainAlive -and (-not $missAgainDialog) -and
            (Test-OcrApproxFragment $ocrMissPlay2 'Native engine not found') -and
            (Test-OcrApproxFragment $ocrMissPlay2 'suspect-native.exe' 0.15) -and
            (Test-OcrApproxFragment $ocrMissPlay2 'Install Suspect Native once or choose Classic.')
        Assert-True $missAgainOk 'play-options: missing-root home:play is usable again after the error (second PLAY re-shows the same error, no crash)' ("native=$missNat2 alive=$missAgainAlive dialog=$missAgainDialog ocr=$ocrMissPlay2")
        Click-At $proc.Shell 400.5 302
        $missCls2 = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
        Assert-True $missCls2 'play-options: switching back to Classic after the missing-root PLAY error persists classic' ("EngineMode=$($jMissUi.EngineMode)")
        Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'play-options: no dialog with missing native root'
        Assert-True (Test-Alive $proc) 'play-options: launcher alive with missing native root'

        # ---- 10. Close launcher during active Native session stops starter + runtime trees ----
        $closeCompiled = $false
        try {
            New-FakeNativeSessionRoot $closeRoot
            $closeCompiled = (Test-Path -LiteralPath (Join-Path $closeRoot 'suspect-native.exe')) -and (Test-Path -LiteralPath (Join-Path $closeRoot 'native\suspect-native.exe'))
            Assert-True $closeCompiled 'play-options: close-while-native: fake starter and dummy runtime compiled' ("root=$closeRoot")
        } catch {
            Fail 'play-options: close-while-native: fake starter and dummy runtime compiled' $_.Exception.Message
        }
        if ($closeCompiled) {
            Stop-Launcher $proc
            $proc = $null
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ $script:NativeRootEnv = $closeRoot }
            if ($null -eq $proc) {
                Fail 'play-options: close-while-native: launcher starts for fake Native session' 'no main window within 20s'
            } else {
                Pass 'play-options: close-while-native: launcher starts for fake Native session'
                Start-Sleep -Milliseconds 450
                Click-At $proc.Shell 319.5 302
                $closeNat = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
                Assert-True $closeNat 'play-options: close-while-native: Native mode selected' 'EngineMode did not change to native'
                Click-At $proc.Shell 578 323
                $closePids = $null
                $pidSw = [System.Diagnostics.Stopwatch]::StartNew()
                while ($pidSw.ElapsedMilliseconds -lt 12000) {
                    $closePids = Read-FakeNativePids $closePidsFile
                    if ($null -ne $closePids -and (Test-ProcessAliveById $closePids.Starter) -and (Test-ProcessAliveById $closePids.Runtime)) { break }
                    Start-Sleep -Milliseconds 150
                }
                $pidsAlive = ($null -ne $closePids) -and (Test-ProcessAliveById $closePids.Starter) -and (Test-ProcessAliveById $closePids.Runtime)
                $sessionPath = Join-Path $Store 'state\session.json'
                $sessionObj = if ($pidsAlive) { Read-JsonRetry $sessionPath } else { $null }
                $sessionActive = $pidsAlive -and ($null -ne $sessionObj) -and ([string]$sessionObj.engineMode -eq 'native') -and ([int]$sessionObj.pid -eq [int]$closePids.Starter)
                Assert-True $sessionActive 'play-options: close-while-native: PLAY starts fake starter + dummy runtime and native session.json is active' ("pids=$closePids alive=$(Test-Alive $proc) dialog=$([SClick]::FindDialog([uint32]$proc.Pid) -ne [IntPtr]::Zero)")
                Start-Sleep -Milliseconds 800
                $beforeCloseAlive = ($null -ne $closePids) -and (Test-ProcessAliveById $closePids.Starter) -and (Test-ProcessAliveById $closePids.Runtime) -and (Test-Alive $proc)
                Assert-True $beforeCloseAlive 'play-options: close-while-native: launcher, starter and runtime are all alive before close' ("starter=$($closePids.Starter) runtime=$($closePids.Runtime)")
                if ($null -ne $closePids) {
                    [SClick]::PostMessage($proc.Main, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
                    $exitSw = [System.Diagnostics.Stopwatch]::StartNew()
                    while ($exitSw.ElapsedMilliseconds -lt 12000) {
                        if ($proc.Process.HasExited) { break }
                        Start-Sleep -Milliseconds 120
                    }
                    $launcherExited = $false
                    try { $launcherExited = $proc.Process.HasExited } catch { $launcherExited = $true }
                    Assert-True $launcherExited 'play-options: close-while-native: WM_CLOSE exits the launcher' 'launcher still running after 12s'
                    $launcherExitCode = -1
                    if ($launcherExited) {
                        try { $proc.Process.Refresh(); $launcherExitCode = $proc.Process.ExitCode } catch { $launcherExitCode = -2 }
                    }
                    Assert-True ($launcherExited -and ($launcherExitCode -eq 0)) 'play-options: close-while-native: WM_CLOSE exits the launcher with exit code 0' ("exited=$launcherExited exitCode=$launcherExitCode")
                    $goneSw = [System.Diagnostics.Stopwatch]::StartNew()
                    $starterAlive = $true; $runtimeAlive = $true
                    while ($goneSw.ElapsedMilliseconds -lt 6000) {
                        $starterAlive = Test-ProcessAliveById $closePids.Starter
                        $runtimeAlive = Test-ProcessAliveById $closePids.Runtime
                        if ((-not $starterAlive) -and (-not $runtimeAlive)) { break }
                        Start-Sleep -Milliseconds 150
                    }
                    Assert-True (-not $starterAlive) 'play-options: close-while-native: starter process tree is gone after window close' ("pid=$($closePids.Starter)")
                    Assert-True (-not $runtimeAlive) 'play-options: close-while-native: runtime process tree is gone after window close' ("pid=$($closePids.Runtime)")
                    $leftover = @()
                    try { $leftover = @(Get-CimInstance Win32_Process -Filter "Name='suspect-native.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.ExecutablePath).StartsWith($closeRoot, [StringComparison]::OrdinalIgnoreCase) }) } catch { }
                    Assert-True ($leftover.Count -eq 0) 'play-options: close-while-native: no suspect-native process remains under the fake root' ("leftover=$($leftover.Count)")
                }
            }
        }
    } catch {
        Fail 'play-options: unexpected exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc
        try { Stop-FakeNativeProcesses $closePidsFile $closeRoot } catch { }
        if (Test-Path -LiteralPath $emptyGui) { Remove-Item -LiteralPath $emptyGui -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# ---------------------------------------------------------------------------
# ---------------------------------------------------------------------------
# prepare-shaders helpers + scenario (design logs\prepare-shaders-design.md rev 2)
# ---------------------------------------------------------------------------
function Move-PreparePointer([IntPtr]$Handle, [int]$X, [int]$Y) {
    if (-not ('SPrepCur' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class SPrepCur {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    public static bool RealMove(IntPtr h, int x, int y) {
        POINT p = new POINT { X = x, Y = y };
        ClientToScreen(h, ref p);
        bool a = SetCursorPos(p.X - 1, p.Y - 1);
        System.Threading.Thread.Sleep(30);
        bool b = SetCursorPos(p.X, p.Y);
        return a && b;
    }
}
"@
    }
    [void][SPrepCur]::RealMove($Handle, $X, $Y)
}

function Test-PrepareHoverDrive([IntPtr]$Handle, [int]$X, [int]$Y) {
    Move-PreparePointer $Handle $X $Y
    if (-not ('SPrepCur' -as [type])) { return $false }
    Start-Sleep -Milliseconds 120
    return [SPrepCur]::RealMove($Handle, $X, $Y)
}

function Get-PrepareShadersGeometry([int]$W, [int]$H) {
    $button = [pscustomobject]@{ X = 276; Y = 344; W = 168; H = 28; Right = 444; Bottom = 372; Cx = 360; Cy = 358 }
    $caption = [pscustomobject]@{ X = 276; Y = 376; W = 168; H = 24; Right = 444; Bottom = 400 }
    $play = [pscustomobject]@{ X = 454; Y = 296; W = 248; H = 54; Right = 702; Bottom = 350; Cx = 578; Cy = 323 }
    $stateLineX = 456
    $heroRow2Y = 422
    $livePanelX = $W - 372
    return [pscustomobject]@{
        ClientW = $W; ClientH = $H
        Button = $button; Caption = $caption; Play = $play
        StateLineX = $stateLineX; HeroRow2Y = $heroRow2Y; LivePanelX = $livePanelX
        GapButtonPlay = ($play.X - $button.Right)
        GapButtonState = ($stateLineX - $button.Right)
        NoOverlap = (($button.Right -lt $play.X) -and ($caption.Right -lt $play.X) -and ($button.Right -lt $stateLineX) -and ($caption.Right -lt $stateLineX) -and ($caption.Bottom -lt $heroRow2Y) -and ($button.Right -lt $livePanelX) -and ($caption.Right -lt $livePanelX) -and ($button.Bottom -lt $caption.Y))
    }
}

function Get-PrepareCaptionMatch([string]$ShotPath, [string]$Text, [string]$Wrong = '', [int]$Line = 0) {
    $y0 = 374; $y1 = 399
    if ($Line -eq 1) { $y0 = 374; $y1 = 386 }
    elseif ($Line -eq 2) { $y0 = 387; $y1 = 399 }
    return Get-TextTemplateMatch -ShotPath $ShotPath -Text $Text -Wrong $Wrong -X0 272 -Y0 $y0 -X1 446 -Y1 $y1 -Px 8.6 -Threshold 60
}

function Get-PrepareLabelMatch([string]$ShotPath, [string]$Text, [string]$Wrong = '', [switch]$Bold, [int]$Threshold = 60) {
    return Get-TextTemplateMatch -ShotPath $ShotPath -Text $Text -Wrong $Wrong -X0 288 -Y0 348 -X1 432 -Y1 364 -Px 10.5 -Threshold $Threshold -Bold:$Bold
}

function Assert-PrepareTemplate($Match, [string]$Name, [double]$MinIou = 0.35, [double]$MinMargin = 0.04) {
    $ok = ($null -ne $Match) -and ($Match.ExpectedIou -ge $MinIou) -and (($Match.ExpectedIou - $Match.WrongIou) -ge $MinMargin)
    $detail = if ($null -eq $Match) { 'template=null' } else { 'iou={0} wrong={1} ink={2}x{3}' -f $Match.ExpectedIou, $Match.WrongIou, $Match.InkWidth, $Match.InkHeight }
    Assert-True $ok $Name $detail
}

function Assert-PrepareCaption([string]$ShotPath, [string]$Text, [string]$Wrong, [string]$Name, [int]$Line = 0) {
    Assert-PrepareTemplate (Get-PrepareCaptionMatch $ShotPath $Text $Wrong $Line) $Name
}

function Assert-PrepareLabel([string]$ShotPath, [string]$Text, [string]$Wrong, [string]$Name, [switch]$Bold, [int]$Threshold = 60) {
    Assert-PrepareTemplate (Get-PrepareLabelMatch $ShotPath $Text $Wrong -Bold:$Bold -Threshold $Threshold) $Name
}

function Wait-PrepareCaption([IntPtr]$Handle, [string]$FileName, [string]$Text, [string]$Wrong = '', [int]$Line = 0, [int]$TimeoutMs = 6000) {
    $capText = $Text; $capWrong = $Wrong; $capLine = $Line
    return Wait-ShotProbe $Handle $FileName {
        param($s)
        $m = Get-PrepareCaptionMatch $s.Path $capText $capWrong $capLine
        $ok = ($null -ne $m) -and ($m.ExpectedIou -ge 0.35) -and (($m.ExpectedIou - $m.WrongIou) -ge 0.04)
        [pscustomobject]@{ Ok = $ok; Match = $m }
    } -TimeoutMs $TimeoutMs -IntervalMs 140
}

function Assert-PrepareStatus([string]$ShotPath, [string]$Expected, [string]$Name) {
    $ocr = Get-StatusBarTextOcr $ShotPath
    Assert-True (Test-OcrApproxFragment $ocr $Expected 0.25) $Name ("ocr='" + $ocr + "'")
}

$script:PrepareFakeEngineCs = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
static class FakePrepareEngine
{
    static int Main(string[] args)
    {
        string dir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        string modeFile = Path.Combine(dir, "mode.txt");
        string mode = File.Exists(modeFile) ? File.ReadAllText(modeFile).Trim().ToLowerInvariant() : "quick";
        if (args.Length > 0 && args[0] == "--child") { Thread.Sleep(120000); return 0; }
        // ShaderHeap.Query runs `<engine> nvprofile --check` on the Home page; a real engine exits immediately.
        if (args.Length > 0 && args[0] == "nvprofile") { Console.WriteLine("nvprofile: not set"); return 4; }
        try { File.AppendAllText(Path.Combine(dir, "runs.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " pid=" + Process.GetCurrentProcess().Id + " args=" + string.Join(" ", args) + "\r\n"); } catch { }
        var sb = new StringBuilder();
        sb.AppendLine("cwd=" + Environment.CurrentDirectory);
        foreach (var a in args) sb.AppendLine("arg=" + a);
        var env = Environment.GetEnvironmentVariables();
        var keys = new List<string>();
        foreach (DictionaryEntry e in env) keys.Add((string)e.Key);
        keys.Sort(StringComparer.Ordinal);
        foreach (var k in keys) sb.AppendLine("env=" + k + "=" + (string)env[k]);
        File.WriteAllText(Path.Combine(dir, "invoke.log"), sb.ToString(), new UTF8Encoding(false));
        if (mode == "tree")
        {
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var psi = new ProcessStartInfo { FileName = self, Arguments = "--child", UseShellExecute = false, CreateNoWindow = true };
            var child = Process.Start(psi);
            File.WriteAllText(Path.Combine(dir, "pids.log"), "main=" + Process.GetCurrentProcess().Id + "\r\nchild=" + child.Id + "\r\n");
            Thread.Sleep(120000);
            return 0;
        }
        if (mode == "progress")
        {
            Console.WriteLine("precompile: 12 recipes listed, 12 chosen, 0 already compiled, 12 to compile, 0 without shaders");
            Thread.Sleep(350);
            Console.WriteLine("precompile: translated 12 of 12 shaders");
            Thread.Sleep(350);
            for (int i = 1; i <= 12; i++)
            {
                Console.WriteLine("precompile: " + i + "/12 compiled, " + i + " made, 0 faulty, 2.5/s");
                Console.Out.Flush();
                Thread.Sleep((i == 4 || i == 8) ? 1400 : 120);
            }
            Console.WriteLine("precompile: compiled=12 made=12 skipped_warm=0 faulty_skipped=0 wall_s=0.8 rate_per_s=2.5");
            return 0;
        }
        Console.WriteLine("precompile: skipped (no created-pipelines.bin in test)");
        return 0;
    }
}
'@

function New-FakePrepareEngine([string]$Root, [string]$Mode) {
    $null = New-Item -ItemType Directory -Force -Path $Root
    $csc64 = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $csc32 = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $csc = if (Test-Path -LiteralPath $csc64) { $csc64 } elseif (Test-Path -LiteralPath $csc32) { $csc32 } else { throw 'csc.exe not found for fake prepare engine' }
    $src = Join-Path $Root 'fake-prepare-engine.cs'
    $exe = Join-Path $Root 'SuspicionVI.exe'
    [System.IO.File]::WriteAllText($src, $script:PrepareFakeEngineCs, (New-Object System.Text.UTF8Encoding($false)))
    $out = & $csc /nologo /target:exe "/out:$exe" $src 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("fake prepare engine compile failed: " + (@($out | ForEach-Object { [string]$_ }) -join ' ')) }
    Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue
    [System.IO.File]::WriteAllText((Join-Path $Root 'mode.txt'), $Mode, (New-Object System.Text.UTF8Encoding($false)))
    return $exe
}

function Read-PrepareInvokeLog([string]$Path) {
    $text = Read-TextRetry $Path
    if ($null -eq $text) { return $null }
    $argsList = @(); $envMap = @{}; $cwd = ''
    foreach ($line in ($text -split "`r?`n")) {
        if ($line.StartsWith('cwd=')) { $cwd = $line.Substring(4) }
        elseif ($line.StartsWith('arg=')) { $argsList += $line.Substring(4) }
        elseif ($line.StartsWith('env=')) {
            $kv = $line.Substring(4)
            $eq = $kv.IndexOf('=')
            if ($eq -gt 0) { $envMap[$kv.Substring(0, $eq)] = $kv.Substring($eq + 1) }
        }
    }
    return [pscustomobject]@{ Cwd = $cwd; Args = $argsList; Env = $envMap; Raw = $text }
}

function Reset-PrepareStore([string]$StoreRoot) {
    Reset-Store -Root $StoreRoot -LastPage 'home' -Static
    Set-LauncherJson $StoreRoot @{ SeedCache = $false; EngineMode = 'classic' }
}
function Invoke-PrepareShaders {
    Write-Host '--- scenario: prepare-shaders ---'
    $em = [string][char]0x2014
    $el = [string][char]0x2026
    $base = Split-Path $Store -Parent
    $nativeRoot = Join-Path $base 'ps-native-root'
    $seedMissing = Join-Path $base 'ps-no-seed-source'
    $realEngine = Join-Path (Split-Path $Exe -Parent) 'SuspicionVI.exe'
    $fakeProgressRoot = Join-Path $base 'ps-fake-progress'
    $fakeTreeRoot = Join-Path $base 'ps-fake-tree'
    $parkX = 800; $parkY = 620
    $idleCap = 'Warms the shader pipeline cache.'
    $nativeCap1 = 'Native prepares shaders'
    $nativeCap2 = ('automatically ' + $em + ' Play shows progress.')
    $skipCap1 = ('No pipeline catalog yet ' + $em + ' run the game')
    $skipCap2 = 'once.'
    $failCap1 = ('Prepare Shaders failed ' + $em + ' see status')
    $failCap2 = 'bar.'
    $cancelCap = ('Cancelled ' + $em + ' run again to resume.')
    $trCap = ('Translating shaders' + $el + ' ' + $em + ' click to cancel')
    $doneCap = 'Prepared 12 pipelines in 0.8s.'
    $idleCapWrong = 'Shaders already prepared (12 warm).'

    Write-NativeRootSeed $nativeRoot 'full'
    $fakeCode = $null
    try {
        $null = New-FakePrepareEngine $fakeProgressRoot 'progress'
        $null = New-FakePrepareEngine $fakeTreeRoot 'tree'
        $fakeCode = 'ok'
    } catch { $fakeCode = $_.Exception.Message }
    Assert-True ($fakeCode -eq 'ok') 'prepare-shaders: fake engine compiles (progress + tree)' ("err=$fakeCode")

    # ---- 1. Hang stub: idle geometry/caption, hover, Native disabled, 1240x850, guards, cancel ----
    $proc = $null
    try {
        Reset-PrepareStore $Store
        $envHang = @{
            SUSPICION_ENGINE = $realEngine
            SUSPICION_NATIVE_ROOT = $nativeRoot
            SUSPICION_SEED_CACHE_FROM = $seedMissing
            SUSPICION_PRECOMPILE_STUB = 'hang'
        }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envHang
        if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (hang stub)' 'no main window within 20s' }
        else {
            Pass 'prepare-shaders: launcher starts (hang stub)'
            $jsonPath = Join-Path $Store 'config\launcher.json'
            Start-Sleep -Milliseconds 650
            $hoverDrive = Test-PrepareHoverDrive $proc.Shell 360 358
            if (-not $hoverDrive) { Write-Host 'SKIP prepare-shaders: real-cursor hover unavailable on this desktop (SetCursorPos failed); hover-only assertions skipped' }
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 300

            $g1360 = Get-PrepareShadersGeometry 1360 880
            Assert-True (($proc.ClientW -eq 1360) -and ($proc.ClientH -eq 880)) 'prepare-shaders: shell client is 1360x880' "client=$($proc.ClientW)x$($proc.ClientH)"
            $rectOk = ($g1360.Button.X -eq 276) -and ($g1360.Button.Y -eq 344) -and ($g1360.Button.W -eq 168) -and ($g1360.Button.H -eq 28) -and ($g1360.Button.Cx -eq 360) -and ($g1360.Button.Cy -eq 358)
            Assert-True $rectOk 'prepare-shaders: geometry home:prepare-shaders rect is (276,344,168,28) center (360,358)' ("rect=$($g1360.Button.X),$($g1360.Button.Y),$($g1360.Button.W),$($g1360.Button.H) c=$($g1360.Button.Cx),$($g1360.Button.Cy)")
            Assert-True ($g1360.NoOverlap -and ($g1360.GapButtonPlay -ge 10) -and ($g1360.GapButtonState -ge 12)) 'prepare-shaders: 1360x880 button/caption clear PLAY (gap 10), stateLine (12) and hero row' ("gapPlay=$($g1360.GapButtonPlay) gapState=$($g1360.GapButtonState) noOverlap=$($g1360.NoOverlap)")

            $shotIdle = Save-Shot $proc.Main 'prepare-shaders-01-idle-1360x880.png'
            Assert-True ($shotIdle.Colors -gt 8) 'prepare-shaders: Classic Home paints at 1360x880' "colors=$($shotIdle.Colors)"
            Assert-PrepareCaption $shotIdle.Path $idleCap $idleCapWrong 'prepare-shaders: Classic idle caption reads "Warms the shader pipeline cache."'
            Assert-PrepareLabel $shotIdle.Path 'Prepare Shaders' 'Preparing Shaders' 'prepare-shaders: Classic idle button label reads "Prepare Shaders"'
            $jIdle = Read-JsonRetry $jsonPath
            Assert-True (($null -ne $jIdle) -and ($jIdle.EngineMode -eq 'classic') -and (-not [bool]$jIdle.SeedCache)) 'prepare-shaders: fixture holds EngineMode=classic and SeedCache=false' ("mode=$($jIdle.EngineMode) seed=$($jIdle.SeedCache)")

            # hover glow on enabled idle button (needs a real cursor; hidden desktop cannot move one)
            if ($hoverDrive) {
                Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 420
                $shotHover = Save-Shot $proc.Main 'prepare-shaders-02-hover-idle.png'
                $hoverDiff = Get-ShotRectDiffCount $shotIdle.Path $shotHover.Path 270 338 450 376 20
                Assert-True ($hoverDiff -gt 30) 'prepare-shaders: enabled button shows hover glow (button rect repaints on hover)' "diff=$hoverDiff"
                Assert-PrepareLabel $shotHover.Path 'Prepare Shaders' 'Preparing Shaders' 'prepare-shaders: hovered idle button label stays "Prepare Shaders"'
                Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 300
            } else {
                Save-Shot $proc.Main 'prepare-shaders-02-idle-parked.png' | Out-Null
            }

            # Native mode: disabled + native caption + dead click + no hover
            Click-At $proc.Shell 319.5 302
            $okNat = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'native' -TimeoutMs 2500
            Assert-True $okNat 'prepare-shaders: Native switch (319.5,302) sets EngineMode=native'
            Start-Sleep -Milliseconds 450
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 300
            $shotNat = Save-Shot $proc.Main 'prepare-shaders-03-native-disabled.png'
            Assert-PrepareCaption $shotNat.Path $nativeCap1 $failCap1 'prepare-shaders: Native caption line 1 reads "Native prepares shaders"' 1
            Assert-PrepareCaption $shotNat.Path $nativeCap2 $failCap2 'prepare-shaders: Native caption line 2 reads "automatically - Play shows progress."' 2
            Assert-PrepareLabel $shotNat.Path 'Prepare Shaders' 'Preparing Shaders' 'prepare-shaders: Native button still draws label (disabled muted)' -Threshold 40
            if ($hoverDrive) {
                Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 420
                $shotNatHover = Save-Shot $proc.Main 'prepare-shaders-04-native-hover.png'
                $natHoverDiff = Get-ShotRectDiffCount $shotNat.Path $shotNatHover.Path 270 338 450 376 20
                Assert-True ($natHoverDiff -le 15) 'prepare-shaders: disabled Native button shows no hover glow' "diff=$natHoverDiff"
            }
            Click-At $proc.Shell 360 358; Start-Sleep -Milliseconds 500
            $jNatClick = Read-JsonRetry $jsonPath
            $natDead = ($null -ne $jNatClick) -and ($jNatClick.EngineMode -eq 'native') -and ($jNatClick.LastPage -eq 'home') -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) -and (Test-Alive $proc)
            Assert-True $natDead 'prepare-shaders: clicking Prepare Shaders in Native is dead (no modal, no state change)' ("mode=$($jNatClick.EngineMode) page=$($jNatClick.LastPage)")
            Click-At $proc.Shell 400.5 302
            $okCls = Wait-JsonField -Path $jsonPath -Field 'EngineMode' -Expected 'classic' -TimeoutMs 2500
            Assert-True $okCls 'prepare-shaders: Classic switch (400.5,302) restores EngineMode=classic'
            Start-Sleep -Milliseconds 400

            # 1240x850: same geometry, caption and label
            [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
            Start-Sleep -Milliseconds 700
            $crMin = New-Object SClick+RECT
            [SClick]::GetClientRect($proc.Shell, [ref]$crMin) | Out-Null
            $cwMin = $crMin.R - $crMin.L; $chMin = $crMin.B - $crMin.T
            Assert-True (($cwMin -eq 1240) -and ($chMin -eq 850)) 'prepare-shaders: window resizes to 1240x850' "client=${cwMin}x${chMin}"
            $g1240 = Get-PrepareShadersGeometry 1240 850
            Assert-True ($g1240.NoOverlap -and ($g1240.LivePanelX -eq 868) -and ($g1240.Button.Right -lt $g1240.LivePanelX)) 'prepare-shaders: 1240x850 geometry keeps button/caption clear of live panel (x=868)' ("liveX=$($g1240.LivePanelX) noOverlap=$($g1240.NoOverlap)")
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 300
            $shotMin = Save-Shot $proc.Main 'prepare-shaders-05-idle-1240x850.png'
            Assert-PrepareCaption $shotMin.Path $idleCap $idleCapWrong 'prepare-shaders: 1240x850 Classic idle caption intact'
            Assert-PrepareLabel $shotMin.Path 'Prepare Shaders' 'Preparing Shaders' 'prepare-shaders: 1240x850 idle button label intact'
            [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1360, 880, 0x0014) | Out-Null
            Start-Sleep -Milliseconds 700
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250

            # click Prepare Shaders -> hang (Translating)
            Click-At $proc.Shell 360 358
            $probeTr = Wait-PrepareCaption $proc.Main 'prepare-shaders-06-translating.png' $trCap '' 0 4000
            Assert-True $probeTr.Ok 'prepare-shaders: hang stub click shows Translating caption with click-to-cancel' ("iou=$($probeTr.Value.Match.ExpectedIou)")
            Start-Sleep -Milliseconds 200
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 350
            $shotParked = Save-Shot $proc.Main 'prepare-shaders-06b-translating-parked.png'
            Assert-PrepareCaption $shotParked.Path $trCap '' 'prepare-shaders: Translating caption persists while preparing'
            Assert-PrepareLabel $shotParked.Path ('Preparing Shaders' + $el) 'Cancel' 'prepare-shaders: parked preparing button label reads "Preparing Shaders..."' -Bold
            Assert-PrepareStatus $shotParked.Path ('Preparing shaders ' + $em + ' translating shaders...') 'prepare-shaders: Translating status bar copy'
            if ($hoverDrive) {
                Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 260
                $shotTrHover = Save-Shot $proc.Main 'prepare-shaders-07-hover-cancel.png'
                Assert-PrepareLabel $shotTrHover.Path 'Cancel' ('Preparing Shaders' + $el) 'prepare-shaders: hover while preparing switches label to "Cancel"' -Bold
                $cancelHoverDiff = Get-ShotRectDiffCount $shotParked.Path $shotTrHover.Path 270 338 450 376 20
                Assert-True ($cancelHoverDiff -gt 15) 'prepare-shaders: hover while preparing changes border/label (cancel affordance)' "diff=$cancelHoverDiff"
                Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 350
                $shotTrBack = Save-Shot $proc.Main 'prepare-shaders-07b-translating-back.png'
                Assert-PrepareLabel $shotTrBack.Path ('Preparing Shaders' + $el) 'Cancel' 'prepare-shaders: label returns to "Preparing Shaders..." when pointer leaves' -Bold
            } else {
                Write-Host 'SKIP prepare-shaders: hover-while-preparing Cancel label/border and return (no cursor on hidden desktop)'
            }

            # inert guards: Benchmark and Native switch while preparing
            Click-At $proc.Shell 789 323; Start-Sleep -Milliseconds 450
            $jAfterBench = Read-JsonRetry $jsonPath
            $benchInert = ($null -ne $jAfterBench) -and ($jAfterBench.LastPage -eq 'home') -and ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero)
            Assert-True $benchInert 'prepare-shaders: Benchmark click while preparing is inert (LastPage=home, no dialog)' ("page=$($jAfterBench.LastPage)")
            Click-At $proc.Shell 319.5 302; Start-Sleep -Milliseconds 450
            $jAfterNat = Read-JsonRetry $jsonPath
            Assert-True (($null -ne $jAfterNat) -and ($jAfterNat.EngineMode -eq 'classic') -and (Test-Alive $proc)) 'prepare-shaders: Native switch while preparing is inert (EngineMode stays classic)' ("mode=$($jAfterNat.EngineMode)")
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250
            $shotStillTr = Save-Shot $proc.Main 'prepare-shaders-07c-still-translating.png'
            Assert-PrepareCaption $shotStillTr.Path $trCap '' 'prepare-shaders: still Translating after inert guard clicks'

            # cancel: click button again at center
            Click-At $proc.Shell 360 358
            $probeCancel = Wait-PrepareCaption $proc.Main 'prepare-shaders-08-cancelled.png' $cancelCap '' 0 4000
            Assert-True $probeCancel.Ok 'prepare-shaders: clicking during hang cancels (Cancelled caption)' ("iou=$($probeCancel.Value.Match.ExpectedIou)")
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 350
            $shotCancel = Save-Shot $proc.Main 'prepare-shaders-08b-cancelled-parked.png'
            Assert-PrepareCaption $shotCancel.Path $cancelCap '' 'prepare-shaders: cancelled caption reads "Cancelled - run again to resume."'
            Assert-PrepareStatus $shotCancel.Path ('Prepare Shaders cancelled ' + $em + ' run again to resume.') 'prepare-shaders: cancelled status bar copy'
            Assert-PrepareLabel $shotCancel.Path 'Prepare Shaders' ('Preparing Shaders' + $el) 'prepare-shaders: button returns to idle label after cancel'
            if ($hoverDrive) {
                Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 420
                $shotCancelHover = Save-Shot $proc.Main 'prepare-shaders-08c-cancelled-hover.png'
                $reHoverDiff = Get-ShotRectDiffCount $shotCancel.Path $shotCancelHover.Path 270 338 450 376 20
                Assert-True ($reHoverDiff -gt 15) 'prepare-shaders: button is re-enabled after cancel (hover glow returns)' "diff=$reHoverDiff"
            }
            $cancelDialog = [SClick]::FindDialog([uint32]$proc.Pid)
            Assert-True ($cancelDialog -eq [IntPtr]::Zero) 'prepare-shaders: cancel path shows no modal dialog' ("dialog=$cancelDialog")
            $envProcOk = (Test-Alive $proc)
            Assert-True $envProcOk 'prepare-shaders: launcher stays responsive/alive after cancel'
        }
    } catch {
        Fail 'prepare-shaders: section 1 (hang/native/cancel) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 2. Done stub: click -> progress -> Done caption/status, re-enabled, no dialog ----
    try {
        Reset-PrepareStore $Store
        $envDone = @{
            SUSPICION_ENGINE = $realEngine
            SUSPICION_NATIVE_ROOT = $nativeRoot
            SUSPICION_SEED_CACHE_FROM = $seedMissing
            SUSPICION_PRECOMPILE_STUB = 'done'
        }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envDone
        if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (done stub)' 'no main window within 20s' }
        else {
            Pass 'prepare-shaders: launcher starts (done stub)'
            Start-Sleep -Milliseconds 600
            Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 150
            Click-At $proc.Shell 360 358
            Start-Sleep -Milliseconds 70
            $shotMid = Save-Shot $proc.Main 'prepare-shaders-09-done-mid.png'
            Assert-True ($shotMid.Colors -gt 8) 'prepare-shaders: mid-progress shot captured during done stub' "colors=$($shotMid.Colors)"
            $probeDone = Wait-PrepareCaption $proc.Main 'prepare-shaders-09b-done.png' $doneCap $idleCapWrong 0 5000
            Assert-True $probeDone.Ok 'prepare-shaders: done stub ends with caption "Prepared 12 pipelines in 0.8s."' ("iou=$($probeDone.Value.Match.ExpectedIou)")
            Start-Sleep -Milliseconds 200
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 300
            $shotDone = Save-Shot $proc.Main 'prepare-shaders-09c-done-parked.png'
            Assert-PrepareCaption $shotDone.Path $doneCap $idleCapWrong 'prepare-shaders: done caption persists when pointer parked'
            Assert-PrepareStatus $shotDone.Path ('Shaders prepared ' + $em + ' 12 pipelines in 0.8s.') 'prepare-shaders: done status bar copy'
            Assert-PrepareLabel $shotDone.Path 'Prepare Shaders' ('Preparing Shaders' + $el) 'prepare-shaders: button label returns to idle after done'
            $doneDialog = [SClick]::FindDialog([uint32]$proc.Pid)
            Assert-True ($doneDialog -eq [IntPtr]::Zero) 'prepare-shaders: done path shows no modal dialog' ("dialog=$doneDialog")
        }
    } catch {
        Fail 'prepare-shaders: section 2 (done stub) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 3. Skip stub ----
    $proc = $null
    try {
        Reset-PrepareStore $Store
        $envSkip = @{
            SUSPICION_ENGINE = $realEngine
            SUSPICION_NATIVE_ROOT = $nativeRoot
            SUSPICION_SEED_CACHE_FROM = $seedMissing
            SUSPICION_PRECOMPILE_STUB = 'skip'
        }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envSkip
        if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (skip stub)' 'no main window within 20s' }
        else {
            Pass 'prepare-shaders: launcher starts (skip stub)'
            Start-Sleep -Milliseconds 600
            Click-At $proc.Shell 360 358
            $probeSkip = Wait-PrepareCaption $proc.Main 'prepare-shaders-10-skip.png' $skipCap1 $failCap1 1 4000
            Assert-True $probeSkip.Ok 'prepare-shaders: skip stub caption line 1 reads "No pipeline catalog yet - run the game"' ("iou=$($probeSkip.Value.Match.ExpectedIou)")
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250
            $shotSkip = Save-Shot $proc.Main 'prepare-shaders-10b-skip-parked.png'
            Assert-PrepareCaption $shotSkip.Path $skipCap1 $failCap1 'prepare-shaders: skip caption line 1 persists when parked' 1
            Assert-PrepareCaption $shotSkip.Path $skipCap2 $failCap2 'prepare-shaders: skip caption line 2 reads "once."' 2
            Assert-PrepareStatus $shotSkip.Path ('Shaders not prepared ' + $em + ' no pipeline catalog yet; the game builds it on first launch.') 'prepare-shaders: skip status bar copy'
            $skipDialog = [SClick]::FindDialog([uint32]$proc.Pid)
            Assert-True ($skipDialog -eq [IntPtr]::Zero) 'prepare-shaders: skip path shows no modal dialog' ("dialog=$skipDialog")
            Assert-PrepareLabel $shotSkip.Path 'Prepare Shaders' ('Preparing Shaders' + $el) 'prepare-shaders: button re-enabled (idle label) after skip'
        }
    } catch {
        Fail 'prepare-shaders: section 3 (skip stub) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 4. Fail stub ----
    try {
        Reset-PrepareStore $Store
        $envFail = @{
            SUSPICION_ENGINE = $realEngine
            SUSPICION_NATIVE_ROOT = $nativeRoot
            SUSPICION_SEED_CACHE_FROM = $seedMissing
            SUSPICION_PRECOMPILE_STUB = 'fail'
        }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envFail
        if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (fail stub)' 'no main window within 20s' }
        else {
            Pass 'prepare-shaders: launcher starts (fail stub)'
            Start-Sleep -Milliseconds 600
            Click-At $proc.Shell 360 358
            $probeFail = Wait-PrepareCaption $proc.Main 'prepare-shaders-11-fail.png' $failCap1 $skipCap1 1 4000
            Assert-True $probeFail.Ok 'prepare-shaders: fail stub caption line 1 reads "Prepare Shaders failed - see status"' ("iou=$($probeFail.Value.Match.ExpectedIou)")
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250
            $shotFail = Save-Shot $proc.Main 'prepare-shaders-11b-fail-parked.png'
            Assert-PrepareCaption $shotFail.Path $failCap1 $skipCap1 'prepare-shaders: fail caption line 1 persists when parked' 1
            Assert-PrepareCaption $shotFail.Path $failCap2 $skipCap2 'prepare-shaders: fail caption line 2 reads "bar."' 2
            Assert-PrepareStatus $shotFail.Path ('Prepare Shaders failed ' + $em + ' precompile: stub failure') 'prepare-shaders: fail status bar shows precompile error detail'
            $failDialog = [SClick]::FindDialog([uint32]$proc.Pid)
            Assert-True ($failDialog -eq [IntPtr]::Zero) 'prepare-shaders: fail path shows no modal dialog' ("dialog=$failDialog")
            Assert-PrepareLabel $shotFail.Path 'Prepare Shaders' ('Preparing Shaders' + $el) 'prepare-shaders: button re-enabled (idle label) after fail'
        }
    } catch {
        Fail 'prepare-shaders: section 4 (fail stub) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 5. Fake engine progress: percent label, progress track, hover Cancel, args/env identity ----
    try {
        if ($fakeCode -eq 'ok') {
            Reset-PrepareStore $Store
            $settingsDir = Join-Path $Store 'data\7952987A'
            $null = New-Item -ItemType Directory -Force -Path $settingsDir
            $settingsIni = Join-Path $settingsDir 'settings.ini'
            [System.IO.File]::WriteAllText($settingsIni, "; fake seed`r`n[picture]`r`nframe_rate = 30`r`n", (New-Object System.Text.UTF8Encoding($false)))
            $envProg = @{
                SUSPICION_ENGINE = (Join-Path $fakeProgressRoot 'SuspicionVI.exe')
                SUSPICION_NATIVE_ROOT = $nativeRoot
                SUSPICION_SEED_CACHE_FROM = $seedMissing
                SUSPICION_PRECOMPILE_STUB = ''
                SUSPECT_LEAK = 'leak1'
                VISE_LEAK = 'leak2'
                VICTORY_LEAK = 'leak3'
                SUSPECT_PACKFILE_CACHE = 'C:\leak-packfile'
                SUSPECT_PIPELINE_CACHE_DIR = 'C:\leak-pipeline'
                SUSPICION_SEASON = 'winter'
            }
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envProg
            if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (fake progress engine)' 'no main window within 20s' }
            else {
                Pass 'prepare-shaders: launcher starts (fake progress engine)'
                Start-Sleep -Milliseconds 650
                $hoverDrive5 = Test-PrepareHoverDrive $proc.Shell 360 358
                Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250
                $shotFakeIdle = Save-Shot $proc.Main 'prepare-shaders-12-fake-idle.png'
                Click-At $proc.Shell 360 358
                $cap4 = ('Compiling pipelines 4/12 ' + $em + ' click to cancel')
                $probe4 = Wait-PrepareCaption $proc.Main 'prepare-shaders-12b-progress-4of12.png' $cap4 $trCap 0 15000
                Assert-True $probe4.Ok 'prepare-shaders: fake engine reaches progress caption "Compiling pipelines 4/12 - click to cancel"' ("iou=$($probe4.Value.Match.ExpectedIou)")
                if ($probe4.Ok) {
                    Assert-PrepareLabel $probe4.Shot.Path 'Preparing Shaders 33%' 'Cancel' 'prepare-shaders: progress label reads "Preparing Shaders 33%"' -Bold
                    Assert-PrepareStatus $probe4.Shot.Path ('Preparing shaders ' + $em + ' compiling pipelines 4/12 (2.5/s)') 'prepare-shaders: compiling status bar includes D/T and rate'
                    $trackDiff = Get-ShotRectDiffCount $shotFakeIdle.Path $probe4.Shot.Path 277 367 443 369 24
                    Assert-True ($trackDiff -gt 25) 'prepare-shaders: progress track paints accent fill at 33%' "diff=$trackDiff"
                }
                if ($hoverDrive5) {
                    Move-PreparePointer $proc.Shell 360 358; Start-Sleep -Milliseconds 320
                    $shotProgHover = Save-Shot $proc.Main 'prepare-shaders-13-progress-hover-cancel.png'
                    Assert-PrepareLabel $shotProgHover.Path 'Cancel' ('Preparing Shaders 33%') 'prepare-shaders: hover during compile switches label to "Cancel"' -Bold
                } else {
                    Write-Host 'SKIP prepare-shaders: hover during compile Cancel label (no cursor on hidden desktop)'
                }
                Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 200
                $probeFakeDone = Wait-PrepareCaption $proc.Main 'prepare-shaders-14-fake-done.png' $doneCap $idleCapWrong 0 20000
                Assert-True $probeFakeDone.Ok 'prepare-shaders: fake engine completes with "Prepared 12 pipelines in 0.8s."' ("iou=$($probeFakeDone.Value.Match.ExpectedIou)")
                Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 200
                $shotFakeDone = Save-Shot $proc.Main 'prepare-shaders-14b-fake-done-parked.png'
                Assert-PrepareStatus $shotFakeDone.Path ('Shaders prepared ' + $em + ' 12 pipelines in 0.8s.') 'prepare-shaders: fake engine done status copy'
                $fakeDialog = [SClick]::FindDialog([uint32]$proc.Pid)
                Assert-True ($fakeDialog -eq [IntPtr]::Zero) 'prepare-shaders: fake engine run shows no modal dialog' ("dialog=$fakeDialog")

                $invokePath = Join-Path $fakeProgressRoot 'invoke.log'
                $invLog = $null
                for ($i = 0; $i -lt 25 -and $null -eq $invLog; $i++) { $invLog = Read-PrepareInvokeLog $invokePath; if ($null -eq $invLog) { Start-Sleep -Milliseconds 100 } }
                Assert-True ($null -ne $invLog) 'prepare-shaders: fake engine wrote invoke.log'
                if ($null -ne $invLog) {
                    $expArgs = @('precompile', '--cache-dir', (Join-Path $Store 'cache'), '--skip-missing-catalog', '--settings', $settingsIni)
                    $argsOk = (($invLog.Args -join '|') -ieq ($expArgs -join '|'))
                    Assert-True $argsOk 'prepare-shaders: args are precompile --cache-dir <store>\cache --skip-missing-catalog --settings <store>\data\7952987A\settings.ini' ("args=" + ($invLog.Args -join ' '))
                    $forbidden = @($invLog.Args | Where-Object { $_ -in @('--title-dir','--config','--console','--limit','--tier','--procs','--threads') })
                    Assert-True ($forbidden.Count -eq 0) 'prepare-shaders: args carry no --title-dir/--config/--console/--limit/--tier/--procs/--threads' ("forbidden=" + ($forbidden -join ','))
                    $cwdOk = ($invLog.Cwd.TrimEnd('\') -ieq $fakeProgressRoot.TrimEnd('\'))
                    Assert-True $cwdOk 'prepare-shaders: engine working directory is the engine directory' ("cwd=$($invLog.Cwd)")
                    $e = $invLog.Env
                    $cacheOk = $e.ContainsKey('SUSPECT_CACHE_DIR') -and ($e['SUSPECT_CACHE_DIR'] -ieq (Join-Path $Store 'cache'))
                    $dataOk = $e.ContainsKey('SUSPECT_DATA_DIR') -and ($e['SUSPECT_DATA_DIR'] -ieq (Join-Path $Store 'data'))
                    $modsOk = $e.ContainsKey('SUSPECT_MODS_DIR') -and ($e['SUSPECT_MODS_DIR'] -ieq (Join-Path $Store 'mods')) -and (-not $e.ContainsKey('SUSPECT_NO_MODS'))
                    Assert-True ($cacheOk -and $dataOk -and $modsOk) 'prepare-shaders: engine env carries store cache/data dirs and mods mirror' ("cache=$($e['SUSPECT_CACHE_DIR']) data=$($e['SUSPECT_DATA_DIR']) mods=$($e['SUSPECT_MODS_DIR']) noMods=$($e.ContainsKey('SUSPECT_NO_MODS'))")
                    $stripped = @($e.Keys | Where-Object { $_ -match '^(SUSPECT_LEAK|VISE_|VICTORY_|SUSPICION_|MIMALLOC_)' -or $_ -in @('SUSPECT_PACKFILE_CACHE','SUSPECT_PIPELINE_CACHE_DIR') })
                    Assert-True ($stripped.Count -eq 0) 'prepare-shaders: inherited SUSPECT_/VISE_/VICTORY_/SUSPICION_/MIMALLOC and cache env are stripped' ("leaked=" + ($stripped -join ','))
                    $playExtras = @($e.Keys | Where-Object { $_ -in @('SUSPECT_SCREENSHOTS','SUSPECT_BUG_REPORTS','SUSPECT_FRAME_TIMES','SUSPECT_HOST_NAME','SUSPECT_HOST_NAME_HOLD') })
                    Assert-True ($playExtras.Count -eq 0) 'prepare-shaders: precompile env omits Play-only extras (screenshots/bug reports/frame times/host name)' ("extras=" + ($playExtras -join ','))
                }
            }
        }
    } catch {
        Fail 'prepare-shaders: section 5 (fake progress engine) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 6. Fake engine tree: WM_CLOSE during prepare kills launcher + child tree, no --settings without settings.ini ----
    try {
        if ($fakeCode -eq 'ok') {
            Reset-PrepareStore $Store
            $envTree = @{
                SUSPICION_ENGINE = (Join-Path $fakeTreeRoot 'SuspicionVI.exe')
                SUSPICION_NATIVE_ROOT = $nativeRoot
                SUSPICION_SEED_CACHE_FROM = $seedMissing
                SUSPICION_PRECOMPILE_STUB = ''
            }
            $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envTree
            if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (fake tree engine)' 'no main window within 20s' }
            else {
                Pass 'prepare-shaders: launcher starts (fake tree engine)'
                Start-Sleep -Milliseconds 650
                Click-At $proc.Shell 360 358
                $probeTreeTr = Wait-PrepareCaption $proc.Main 'prepare-shaders-15-tree-translating.png' $trCap '' 0 5000
                Assert-True $probeTreeTr.Ok 'prepare-shaders: fake tree engine reaches Translating caption'

                $pidsPath = Join-Path $fakeTreeRoot 'pids.log'
                $pidsText = $null
                for ($i = 0; $i -lt 30 -and $null -eq $pidsText; $i++) {
                    $pidsText = Read-TextRetry $pidsPath
                    if ($null -eq $pidsText) { Start-Sleep -Milliseconds 100 }
                }
                $mainPid = 0; $childPid = 0
                if ($pidsText) {
                    foreach ($line in ($pidsText -split "`r?`n")) {
                        if ($line -match '^main=(\d+)$') { $mainPid = [int]$Matches[1] }
                        elseif ($line -match '^child=(\d+)$') { $childPid = [int]$Matches[1] }
                    }
                }
                Assert-True (($mainPid -gt 0) -and ($childPid -gt 0) -and (Test-ProcessAliveById $mainPid) -and (Test-ProcessAliveById $childPid)) 'prepare-shaders: fake engine parent and child are running while preparing' ("main=$mainPid child=$childPid")
                $invTreePath = Join-Path $fakeTreeRoot 'invoke.log'
                $invTree = $null
                for ($i = 0; $i -lt 20 -and $null -eq $invTree; $i++) { $invTree = Read-PrepareInvokeLog $invTreePath; if ($null -eq $invTree) { Start-Sleep -Milliseconds 100 } }
                if ($invTree) {
                    $expTreeArgs = @('precompile', '--cache-dir', (Join-Path $Store 'cache'), '--skip-missing-catalog')
                    Assert-True (($invTree.Args -join '|') -ieq ($expTreeArgs -join '|')) 'prepare-shaders: no settings.ini means args omit --settings' ("args=" + ($invTree.Args -join ' '))
                } else { Fail 'prepare-shaders: fake tree engine wrote invoke.log' 'log missing' }

                [SClick]::PostMessage($proc.Main, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
                $closeSw = [System.Diagnostics.Stopwatch]::StartNew()
                $launcherExited = $false
                while ($closeSw.ElapsedMilliseconds -lt 10000) {
                    try { $launcherExited = $proc.Process.HasExited } catch { $launcherExited = $true }
                    if ($launcherExited) { break }
                    Start-Sleep -Milliseconds 150
                }
                Assert-True $launcherExited 'prepare-shaders: WM_CLOSE during prepare exits the launcher promptly' 'still running after 10s'
                $goneSw = [System.Diagnostics.Stopwatch]::StartNew()
                $mainAlive = $true; $childAlive = $true
                while ($goneSw.ElapsedMilliseconds -lt 6000) {
                    $mainAlive = Test-ProcessAliveById $mainPid
                    $childAlive = Test-ProcessAliveById $childPid
                    if ((-not $mainAlive) -and (-not $childAlive)) { break }
                    Start-Sleep -Milliseconds 150
                }
                Assert-True (-not $mainAlive) 'prepare-shaders: close during prepare kills the engine parent process' ("pid=$mainPid")
                Assert-True (-not $childAlive) 'prepare-shaders: close during prepare kills the engine child process tree' ("pid=$childPid")
                Start-Sleep -Milliseconds 400
                $treeLeak = @(Get-CimInstance Win32_Process -Filter "Name='SuspicionVI.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.CommandLine).IndexOf($fakeTreeRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
                $runsTxt = Read-TextRetry (Join-Path $fakeTreeRoot 'runs.log')
                $runsCount = if ($runsTxt) { @($runsTxt -split "`r?`n" | Where-Object { $_.Trim() }).Count } else { 0 }
                Assert-True ($treeLeak.Count -eq 0) 'prepare-shaders: no fake tree engine process survives launcher close' ("leaked=" + (($treeLeak | ForEach-Object { $_.ProcessId }) -join ',') + " runs=" + $runsCount + " log=" + (($runsTxt -replace "`r?`n", '; ').Trim()))
            }
        }
    } catch {
        Fail 'prepare-shaders: section 6 (fake tree engine close) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
        try { Get-CimInstance Win32_Process -Filter "Name='SuspicionVI.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.CommandLine).IndexOf($fakeTreeRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0 } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } } catch { }
    }

    # ---- 7. Real process skip path on fresh temp store (empty cache, SeedCache=false, stub unset) ----
    try {
        Reset-PrepareStore $Store
        $envReal = @{
            SUSPICION_ENGINE = $realEngine
            SUSPICION_NATIVE_ROOT = $nativeRoot
            SUSPICION_SEED_CACHE_FROM = $seedMissing
            SUSPICION_PRECOMPILE_STUB = ''
        }
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv $envReal
        if ($null -eq $proc) { Fail 'prepare-shaders: launcher starts (real engine skip)' 'no main window within 20s' }
        else {
            Pass 'prepare-shaders: launcher starts (real engine skip)'
            Start-Sleep -Milliseconds 650
            Click-At $proc.Shell 360 358
            $probeReal = Wait-PrepareCaption $proc.Main 'prepare-shaders-16-real-skip.png' $skipCap1 $failCap1 1 20000
            Assert-True $probeReal.Ok 'prepare-shaders: real SuspicionVI.exe skip reaches "No pipeline catalog yet - run the game"' ("iou=$($probeReal.Value.Match.ExpectedIou)")
            Start-Sleep -Milliseconds 300
            Move-PreparePointer $proc.Shell $parkX $parkY; Start-Sleep -Milliseconds 250
            $shotReal = Save-Shot $proc.Main 'prepare-shaders-16b-real-skip-parked.png'
            Assert-PrepareCaption $shotReal.Path $skipCap1 $failCap1 'prepare-shaders: real skip caption line 1 persists' 1
            Assert-PrepareCaption $shotReal.Path $skipCap2 $failCap2 'prepare-shaders: real skip caption line 2 reads "once."' 2
            Assert-PrepareStatus $shotReal.Path ('Shaders not prepared ' + $em + ' no pipeline catalog yet; the game builds it on first launch.') 'prepare-shaders: real skip status bar copy'
            $cacheFiles = @(Get-ChildItem -LiteralPath (Join-Path $Store 'cache') -Recurse -File -ErrorAction SilentlyContinue)
            Assert-True ($cacheFiles.Count -eq 0) 'prepare-shaders: real skip leaves the temp store cache empty (no GPU work)' ("files=$($cacheFiles.Count)")
            $left = @()
            try { $left = @(Get-CimInstance Win32_Process -Filter "Name='SuspicionVI.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.CommandLine).IndexOf($Store, [StringComparison]::OrdinalIgnoreCase) -ge 0 }) } catch { }
            Assert-True ($left.Count -eq 0) 'prepare-shaders: real precompile child exited (no SuspicionVI.exe left for the temp store)' ("leftover=$($left.Count)")
            $realDialog = [SClick]::FindDialog([uint32]$proc.Pid)
            Assert-True ($realDialog -eq [IntPtr]::Zero) 'prepare-shaders: real skip path shows no modal dialog' ("dialog=$realDialog")
            Assert-True (Test-Alive $proc) 'prepare-shaders: launcher responsive after real skip'
        }
    } catch {
        Fail 'prepare-shaders: section 7 (real engine skip) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }
}

# ---------------------------------------------------------------------------
# scenario: updater
# ---------------------------------------------------------------------------
function New-UpdateFeedFixture([string]$Root, [string]$Tag, [string]$Version) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $null = New-Item -ItemType Directory -Force -Path $Root
    $zipName = "SuspicionVI-$Version-win-x64.zip"
    $zipPath = Join-Path $Root $zipName
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    $files = [ordered]@{
        'SuspicionLauncher.exe' = [System.Text.Encoding]::ASCII.GetBytes("upd-launcher-$Version-" + ('L' * 48))
        'SuspicionVI.exe'       = [System.Text.Encoding]::ASCII.GetBytes("upd-engine-$Version-" + ('E' * 48))
        'VERSION'               = [System.Text.Encoding]::ASCII.GetBytes("$Version`n")
    }
    $hashes = [ordered]@{}
    $fs = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::ReadWrite)
    try {
        $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($rel in @($files.Keys | Sort-Object)) {
                $entry = $zip.CreateEntry('SuspicionVI/' + $rel, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2027, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $bytes = [byte[]]$files[$rel]
                $s = $entry.Open()
                try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() }
                $sha = [System.Security.Cryptography.SHA256]::Create()
                try { $hashes[$rel] = ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
            }
        } finally { $zip.Dispose() }
    } finally { $fs.Dispose() }
    $zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $zipSize = (Get-Item -LiteralPath $zipPath).Length
    $shaName = $zipName + '.sha256'
    $sumsName = 'SHA256SUMS.txt'
    $shaText = "$zipHash  $zipName`n"
    Write-Utf8Text (Join-Path $Root $shaName) $shaText
    $sumsText = (@($hashes.Keys | Sort-Object | ForEach-Object { "$($hashes[$_])  $_" }) -join "`n") + "`n"
    Write-Utf8Text (Join-Path $Root $sumsName) $sumsText
    $release = [ordered]@{
        tag_name = $Tag
        name     = "Suspicion VI $Version"
        body     = "sha256:$('f' * 64)  stale body hash that must never be parsed`n"
        html_url = "https://example.invalid/releases/tag/$Tag"
        assets   = @(
            [ordered]@{ name = $zipName; size = $zipSize; digest = "sha256:$zipHash"; browser_download_url = $zipName },
            [ordered]@{ name = $shaName; size = ([System.Text.Encoding]::UTF8.GetByteCount($shaText)); browser_download_url = $shaName },
            [ordered]@{ name = $sumsName; size = ([System.Text.Encoding]::UTF8.GetByteCount($sumsText)); browser_download_url = $sumsName }
        )
    }
    $feedPath = Join-Path $Root 'feed.json'
    Write-Utf8Text $feedPath ($release | ConvertTo-Json -Depth 8)
    return [pscustomobject]@{
        Root = $Root; FeedPath = $feedPath; ZipName = $zipName; ZipPath = $zipPath
        ShaName = $shaName; SumsName = $sumsName; ZipHash = $zipHash; ZipSize = $zipSize
    }
}

function New-UpdateInstall([string]$Dir, [string]$Version = '3.2.0') {
    if (Test-Path -LiteralPath $Dir) { Remove-Item -LiteralPath $Dir -Recurse -Force }
    $null = New-Item -ItemType Directory -Force -Path $Dir
    Copy-Item -LiteralPath $Exe -Destination (Join-Path $Dir 'SuspicionLauncher.exe') -Force
    Write-Utf8Text (Join-Path $Dir 'VERSION') "$Version`n"
    # The launcher probes SuspicionVI.exe (ShaderHeap.Query) on startup; a text file makes Windows pop the
    # "Unsupported 16-Bit Application" dialog, so the old engine must be a real PE that exits 0.
    $stubCs = Join-Path $Dir 'engine-stub.cs'
    Write-Utf8Text $stubCs "static class P { static int Main() { return 0; } }`r`n"
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    & $csc /nologo /target:exe "/out:$(Join-Path $Dir 'SuspicionVI.exe')" $stubCs | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $Dir 'SuspicionVI.exe'))) { throw 'engine stub compile failed' }
    Remove-Item -LiteralPath $stubCs -Force -ErrorAction SilentlyContinue
    Write-Utf8Text (Join-Path $Dir 'oldfile.txt') 'old-install-marker'
}

# Top-bar updater pill: (w - 276 - presetPillW, 18, 132, 26); preset pill "FIDELITY 30" is 74.884 px wide.
function Get-UpdatePillGeometry([int]$W) {
    $prW = 74.884
    $x = $W - 276 - $prW
    return [pscustomobject]@{ X = $x; Y = 18; W = 132; H = 26; Right = ($x + 132); Bottom = 44; Cx = ($x + 66); Cy = 31 }
}

# Home banner spans the content width (254, 82, w - 280, 44); action is 124x28 at right-12, dismiss 28x28 beside it.
function Get-UpdateBannerGeometry([int]$W) {
    $bw = $W - 280
    $brX = 254; $brY = 82
    $actX = $brX + $bw - 12 - 124
    $disX = $actX - 8 - 28
    return [pscustomobject]@{
        X = $brX; Y = $brY; W = $bw; H = 44; Right = ($brX + $bw); Bottom = ($brY + 44)
        Action  = [pscustomobject]@{ X = $actX; Y = 90; W = 124; H = 28; Cx = ($actX + 62); Cy = 104 }
        Dismiss = [pscustomobject]@{ X = $disX; Y = 90; W = 28; H = 28; Cx = ($disX + 14); Cy = 104 }
        TextX0 = ($brX + 14); TextX1 = ($actX - 16); TextY0 = 88; TextY1 = 122
    }
}

# Crop inside the rounded pill border: the border's luminance crosses 60 and would fill the foreground mask.
function Get-UpdatePillMatch([string]$ShotPath, [string]$Text, [string]$Wrong, [int]$W) {
    $p = Get-UpdatePillGeometry $W
    return Get-TextTemplateMatch -ShotPath $ShotPath -Text $Text -Wrong $Wrong -X0 ([int][Math]::Floor($p.X + 10)) -Y0 24 -X1 ([int][Math]::Ceiling($p.X + 122)) -Y1 38 -Px 9.5 -Threshold 60 -Bold
}

# Hidden pill leaves the background (~17 luma); any visible pill fills its left padding (24-36 luma).
function Get-UpdatePillInteriorLuma([string]$ShotPath, [int]$W) {
    $p = Get-UpdatePillGeometry $W
    $bmp = [System.Drawing.Bitmap]::FromFile($ShotPath)
    try {
        $x0 = [int][Math]::Floor($p.X) + 8; $x1 = $x0 + 9
        $sum = 0.0; $n = 0
        for ($x = $x0; $x -le $x1; $x++) {
            for ($y = 26; $y -le 36; $y++) {
                $c = $bmp.GetPixel($x, $y)
                $sum += (0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B); $n++
            }
        }
        return ($sum / $n)
    } finally { $bmp.Dispose() }
}

function Get-UpdateBannerMatch([string]$ShotPath, [string]$Text, [string]$Wrong, [int]$W) {
    $g = Get-UpdateBannerGeometry $W
    return Get-TextTemplateMatch -ShotPath $ShotPath -Text $Text -Wrong $Wrong -X0 ([int]$g.TextX0) -Y0 ([int]$g.TextY0) -X1 ([int]$g.TextX1) -Y1 ([int]$g.TextY1) -Px 11.5 -Threshold 60 -Bold
}

function Test-UpdateTemplate($Match, [double]$MinIou = 0.28, [double]$MinMargin = 0.04) {
    return ($null -ne $Match) -and ($Match.ExpectedIou -ge $MinIou) -and (($Match.ExpectedIou - $Match.WrongIou) -ge $MinMargin)
}

function Format-UpdateTemplate($Match) {
    if ($null -eq $Match) { return 'template=null' }
    return ('iou={0:N3} wrong={1:N3} ink={2}x{3}' -f $Match.ExpectedIou, $Match.WrongIou, $Match.InkWidth, $Match.InkHeight)
}

function Assert-UpdatePillLabel([string]$ShotPath, [string]$Text, [string]$Wrong, [int]$W, [string]$Name) {
    $m = Get-UpdatePillMatch $ShotPath $Text $Wrong $W
    Assert-True (Test-UpdateTemplate $m) $Name (Format-UpdateTemplate $m)
}

function Wait-UpdatePillLabel([IntPtr]$Handle, [string]$FileName, [string]$Text, [string]$Wrong, [int]$W, [int]$TimeoutMs = 8000) {
    $want = $Text; $bad = $Wrong; $win = $W
    return Wait-ShotProbe $Handle $FileName {
        param($s)
        $m = Get-UpdatePillMatch $s.Path $want $bad $win
        [pscustomobject]@{ Ok = (Test-UpdateTemplate $m); Match = $m }
    } -TimeoutMs $TimeoutMs -IntervalMs 160
}

function Wait-UpdateBannerText([IntPtr]$Handle, [string]$FileName, [string]$Text, [string]$Wrong, [int]$W, [int]$TimeoutMs = 6000) {
    $want = $Text; $bad = $Wrong; $win = $W
    return Wait-ShotProbe $Handle $FileName {
        param($s)
        $m = Get-UpdateBannerMatch $s.Path $want $bad $win
        [pscustomobject]@{ Ok = (Test-UpdateTemplate $m); Match = $m }
    } -TimeoutMs $TimeoutMs -IntervalMs 180
}

function Assert-UpdateStatus([string]$ShotPath, [string]$Expected, [string]$Name) {
    $ocr = Get-StatusBarTextOcr $ShotPath
    Assert-True (Test-OcrApproxFragment $ocr $Expected 0.25) $Name ("ocr='" + $ocr + "'")
}

function Invoke-Updater {
    Write-Host '--- scenario: updater ---'
    $em = [string][char]0x2014
    $base = Join-Path (Split-Path -Parent $Store) 'updater'
    if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue }
    $null = New-Item -ItemType Directory -Force -Path $base
    $installDir = Join-Path $base 'install\upd-install'
    $feedRoot = Join-Path $base 'feeds'
    $proc = $null
    $plainHomePath = $null

    $fUp = New-UpdateFeedFixture (Join-Path $feedRoot 'uptodate') 'v3.2.0' '3.2.0'
    $fNew = New-UpdateFeedFixture (Join-Path $feedRoot 'available') 'v9.9.9' '9.9.9'
    New-UpdateInstall $installDir '3.2.0'
    $installExe = Join-Path $installDir 'SuspicionLauncher.exe'
    Assert-True ((Test-Path -LiteralPath $fUp.FeedPath) -and (Test-Path -LiteralPath $fNew.FeedPath)) 'updater: local feed fixtures written (v3.2.0 up-to-date, v9.9.9 available)'
    Assert-True ((Test-Path -LiteralPath $installExe) -and (Test-Path -LiteralPath (Join-Path $installDir 'VERSION'))) 'updater: fake release install prepared (launcher copy + VERSION + engine stub)'

    $pill1360 = Get-UpdatePillGeometry 1360
    $pill1240 = Get-UpdatePillGeometry 1240
    $ban1360 = Get-UpdateBannerGeometry 1360
    Assert-True (($pill1360.X -gt 1000) -and ($pill1360.Right -eq (1360 - 136 - 74.884 - 8)) -and ($pill1240.Right -eq (1240 - 136 - 74.884 - 8))) 'updater: updater pill sits 8 px left of the preset pill at 1360 and 1240' ("p1360=$($pill1360.X),$($pill1360.Right) p1240=$($pill1240.X),$($pill1240.Right)")

    # ---- 1. Ineligible install (publish exe lacks VERSION/engine beside it) hides the pill ----
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $proc = Start-Launcher -ExePath $Exe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = $fNew.FeedPath; SUSPICION_UPDATE_AUTOCHECK = '0' }
        if ($null -eq $proc) { Fail 'updater: publish launcher starts (eligibility probe)' 'no main window within 20s' }
        else {
            Pass 'updater: publish launcher starts (eligibility probe)'
            Start-Sleep -Milliseconds 700
            $shotNoMarker = Save-Shot $proc.Main 'updater-01-no-version-publish.png'
            $noLuma = Get-UpdatePillInteriorLuma $shotNoMarker.Path 1360
            Assert-True ($noLuma -lt 21) 'updater: non-release install hides the top-bar update pill' ("interiorLuma={0:N1}" -f $noLuma)
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'updater: no modal dialog (eligibility probe)'
        }
    } catch {
        Fail 'updater: section 1 (eligibility) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 2. Idle pill, manual check up to date, 4 s revert, 1240x850 layout ----
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = $fUp.FeedPath; SUSPICION_UPDATE_AUTOCHECK = '0' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (fake install, up-to-date feed)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (fake install, up-to-date feed)'
            Start-Sleep -Milliseconds 750
            $shotIdle = Save-Shot $proc.Main 'updater-02-idle-1360x880.png'
            $plainHomePath = $shotIdle.Path
            Assert-True ($shotIdle.Colors -gt 8) 'updater: Home paints at 1360x880' ("colors=$($shotIdle.Colors)")
            Assert-UpdatePillLabel $shotIdle.Path 'Check updates' 'Up to date' 1360 'updater: idle top-bar pill reads "Check updates" at 1360x880'

            Click-At $proc.Shell $pill1360.Cx $pill1360.Cy
            $wUp = Wait-UpdatePillLabel $proc.Main 'updater-03-uptodate.png' 'Up to date' 'Check updates' 1360 8000
            Assert-True $wUp.Ok 'updater: manual check against v3.2.0 feed shows "Up to date"' (Format-UpdateTemplate $wUp.Value.Match)
            $shotUp = $wUp.Shot
            Assert-UpdatePillLabel $shotUp.Path 'Up to date' 'Check updates' 1360 'updater: Up to date pill label confirmed on captured frame'
            Assert-UpdateStatus $shotUp.Path "You're on the latest version (3.2.0)." 'updater: Up to date status copy reads "You''re on the latest version (3.2.0)."'
            $cachePath = Join-Path $Store 'state\update-check.json'
            Assert-True (Test-Path -LiteralPath $cachePath) 'updater: check cache written to state\update-check.json'
            $banIdleDiff = Get-ShotRectDiffCount $plainHomePath $shotUp.Path 254 82 1334 126 24
            Assert-True ($banIdleDiff -eq 0) 'updater: Up to date draws no Home banner (strip identical to plain Home)' ("diff=$banIdleDiff")

            $wBack = Wait-UpdatePillLabel $proc.Main 'updater-04-reverted.png' 'Check updates' 'Up to date' 1360 8000
            Assert-True $wBack.Ok 'updater: Up to date pill reverts to "Check updates" after ~4 s' (Format-UpdateTemplate $wBack.Value.Match)

            [SClick]::SetWindowPos($proc.Main, [IntPtr]::Zero, 40, 30, 1240, 850, 0x0014) | Out-Null
            Start-Sleep -Milliseconds 650
            $crMin = New-Object SClick+RECT
            [SClick]::GetClientRect($proc.Shell, [ref]$crMin) | Out-Null
            $cwMin = $crMin.R - $crMin.L; $chMin = $crMin.B - $crMin.T
            Assert-True (($cwMin -eq 1240) -and ($chMin -eq 850)) 'updater: window resizes to 1240x850' "client=${cwMin}x${chMin}"
            $shotMin = Save-Shot $proc.Main 'updater-05-idle-1240x850.png'
            Assert-UpdatePillLabel $shotMin.Path 'Check updates' 'Up to date' 1240 'updater: idle pill reads "Check updates" at its 1240x850 position'
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'updater: no modal dialog (idle/check/min-window)'
            Assert-True (Test-Alive $proc) 'updater: launcher alive after up-to-date check and resize'
        }
    } catch {
        Fail 'updater: section 2 (up to date + layout) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 3. Available banner, dismiss, top-bar download -> Ready + staged files ----
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = $fNew.FeedPath; SUSPICION_UPDATE_AUTOCHECK = '0' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (available feed)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (available feed)'
            Start-Sleep -Milliseconds 750
            $shotPre = Save-Shot $proc.Main 'updater-06-idle-before-available.png'

            Click-At $proc.Shell $pill1360.Cx $pill1360.Cy
            $wAvail = Wait-UpdatePillLabel $proc.Main 'updater-07-available.png' 'Update 9.9.9' 'Check updates' 1360 8000
            Assert-True $wAvail.Ok 'updater: manual check finds v9.9.9; pill reads "Update 9.9.9"' (Format-UpdateTemplate $wAvail.Value.Match)
            $availText = 'Update 9.9.9 is available ' + $em + ' download 0.0 GB'
            $wBan = Wait-UpdateBannerText $proc.Main 'updater-08-available-banner.png' $availText 'Update 9.9.9 is ready' 1360 5000
            Assert-True $wBan.Ok ('updater: Home banner reads "Update 9.9.9 is available ' + $em + ' download 0.0 GB"') (Format-UpdateTemplate $wBan.Value.Match)
            $shotAvail = $wBan.Shot
            Assert-UpdatePillLabel $shotAvail.Path 'Update 9.9.9' 'Check updates' 1360 'updater: Available pill label persists on banner frame'
            Assert-UpdateStatus $shotAvail.Path 'Update 9.9.9 is available.' 'updater: Available status bar copy'
            $banDiff = Get-ShotRectDiffCount $shotPre.Path $shotAvail.Path 254 82 1334 126 24
            Assert-True ($banDiff -gt 800) 'updater: Available banner paints in the Home top strip' ("diff=$banDiff")

            Click-At $proc.Shell $ban1360.Dismiss.Cx $ban1360.Dismiss.Cy
            Start-Sleep -Milliseconds 450
            $shotDismiss = Save-Shot $proc.Main 'updater-09-dismissed.png'
            $disDiff = Get-ShotRectDiffCount $shotAvail.Path $shotDismiss.Path 254 82 1334 126 24
            Assert-True ($disDiff -gt 800) 'updater: dismissed banner region repaints back to the plain Home strip' ("diff=$disDiff")
            $disPlain = Get-ShotRectDiffCount $plainHomePath $shotDismiss.Path 254 82 1334 126 24
            Assert-True ($disPlain -eq 0) 'updater: banner dismiss (x) hides the Home banner (strip identical to plain Home)' ("diff=$disPlain")
            Assert-UpdatePillLabel $shotDismiss.Path 'Update 9.9.9' 'Check updates' 1360 'updater: pill stays "Update 9.9.9" after dismissing banner'

            Click-At $proc.Shell $pill1360.Cx $pill1360.Cy
            $wReady = Wait-UpdatePillLabel $proc.Main 'updater-10-ready.png' 'Restart to update' 'Update 9.9.9' 1360 12000
            Assert-True $wReady.Ok 'updater: clicking "Update 9.9.9" downloads + verifies and ends in "Restart to update"' (Format-UpdateTemplate $wReady.Value.Match)
            $bReady = 'Update 9.9.9 is ready ' + $em + ' restart to install'
            $wBanReady = Wait-UpdateBannerText $proc.Main 'updater-11-ready-banner.png' $bReady $availText 1360 5000
            Assert-True $wBanReady.Ok ('updater: Ready banner reads "Update 9.9.9 is ready ' + $em + ' restart to install"') (Format-UpdateTemplate $wBanReady.Value.Match)
            $shotReady = $wBanReady.Shot
            Assert-UpdatePillLabel $shotReady.Path 'Restart to update' 'Update 9.9.9' 1360 'updater: Ready pill label confirmed on banner frame'
            Assert-UpdateStatus $shotReady.Path 'Update 9.9.9 is ready — restart to install.' 'updater: Ready status bar copy'

            $stageDir = Join-Path $Store 'updates\9.9.9'
            $readyPath = Join-Path $stageDir 'ready.json'
            $readyRaw = if (Test-Path -LiteralPath $readyPath) { Get-Content -LiteralPath $readyPath -Raw } else { '' }
            $ready = $null
            if ($readyRaw) { try { $ready = $readyRaw | ConvertFrom-Json } catch { } }
            $readyOk = ($null -ne $ready) -and ($ready.version -eq '9.9.9') -and ($ready.sha256 -eq $fNew.ZipHash) -and ([string]$ready.zip -ieq (Join-Path $stageDir $fNew.ZipName)) -and ([string]$ready.sums -ieq (Join-Path $stageDir 'SHA256SUMS.txt')) -and ([string]$ready.shaAsset -ieq (Join-Path $stageDir $fNew.ShaName))
            Assert-True $readyOk 'updater: ready.json staged with version/zip/sha256/sums/shaAsset for 9.9.9' ("raw=$readyRaw")
            Assert-True ($readyRaw -match '"downloadedUtc":\s*"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z"') 'updater: ready.json downloadedUtc is ISO-8601 Z'
            Assert-True ((Test-Path -LiteralPath (Join-Path $stageDir $fNew.ZipName)) -and (Test-Path -LiteralPath (Join-Path $stageDir $fNew.ShaName)) -and (Test-Path -LiteralPath (Join-Path $stageDir 'SHA256SUMS.txt'))) 'updater: zip, .sha256 and SHA256SUMS.txt staged beside ready.json'
            $parts = @(Get-ChildItem -LiteralPath $stageDir -Filter '*.part' -ErrorAction SilentlyContinue)
            Assert-True ($parts.Count -eq 0) 'updater: no .part file left after download/verify'
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'updater: no modal dialog during Available/download/Ready'
            Assert-True (Test-Alive $proc) 'updater: launcher alive after download reaches Ready'
        }
    } catch {
        Fail 'updater: section 3 (available/dismiss/download) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 4. Staged Ready survives restart with feed off; DISABLE=1 hides everything ----
    try {
        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = 'off'; SUSPICION_UPDATE_AUTOCHECK = '0' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (staged Ready, feed off)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (staged Ready, feed off)'
            Start-Sleep -Milliseconds 750
            $shotStaged = Save-Shot $proc.Main 'updater-12-ready-feed-off.png'
            Assert-UpdatePillLabel $shotStaged.Path 'Restart to update' 'Check updates' 1360 'updater: staged ready.json shows Ready pill on restart with feed off'
            $mStagedBan = Get-UpdateBannerMatch $shotStaged.Path $bReady $availText 1360
            Assert-True (Test-UpdateTemplate $mStagedBan) 'updater: staged ready.json shows Ready banner even with feed off' (Format-UpdateTemplate $mStagedBan)
        }
    } catch {
        Fail 'updater: section 4a (staged Ready feed off) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    try {
        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = 'off'; SUSPICION_UPDATE_AUTOCHECK = '0'; SUSPICION_UPDATE_DISABLE = '1' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (DISABLE=1)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (DISABLE=1)'
            Start-Sleep -Milliseconds 750
            $shotDis = Save-Shot $proc.Main 'updater-13-disabled-hides-staged.png'
            $disLuma = Get-UpdatePillInteriorLuma $shotDis.Path 1360
            Assert-True ($disLuma -lt 21) 'updater: SUSPICION_UPDATE_DISABLE=1 hides the update pill even with staged ready.json' ("interiorLuma={0:N1}" -f $disLuma)
            $disBanDiff = Get-ShotRectDiffCount $plainHomePath $shotDis.Path 254 82 1334 126 24
            Assert-True ($disBanDiff -eq 0) 'updater: SUSPICION_UPDATE_DISABLE=1 hides the Ready banner (strip identical to plain Home)' ("diff=$disBanDiff")
        }
    } catch {
        Fail 'updater: section 4b (DISABLE=1) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 5. Failed check -> Update failed pill + banner, dismiss hides banner ----
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $missingFeed = Join-Path $feedRoot 'missing\feed.json'
        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = $missingFeed; SUSPICION_UPDATE_AUTOCHECK = '0' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (missing feed)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (missing feed)'
            Start-Sleep -Milliseconds 750
            Click-At $proc.Shell $pill1360.Cx $pill1360.Cy
            $wFail = Wait-UpdatePillLabel $proc.Main 'updater-14-failed.png' 'Update failed' 'Check updates' 1360 8000
            Assert-True $wFail.Ok 'updater: failed check shows "Update failed" pill' (Format-UpdateTemplate $wFail.Value.Match)
            $shotFail = $wFail.Shot
            $failText = 'Update failed ' + $em + " Couldn't reach GitHub " + $em + ' check your connection.'
            $wFailBan = Wait-UpdateBannerText $proc.Main 'updater-15-failed-banner.png' $failText 'Update 9.9.9 is available' 1360 5000
            Assert-True $wFailBan.Ok 'updater: failed check banner shows the error copy' (Format-UpdateTemplate $wFailBan.Value.Match)
            $shotFailBan = $wFailBan.Shot
            Assert-UpdateStatus $shotFailBan.Path "Couldn't reach GitHub — check your connection." 'updater: failed check status bar copy'
            Click-At $proc.Shell $ban1360.Dismiss.Cx $ban1360.Dismiss.Cy
            Start-Sleep -Milliseconds 450
            $shotFailDis = Save-Shot $proc.Main 'updater-16-failed-dismissed.png'
            $failDisDiff = Get-ShotRectDiffCount $shotFailBan.Path $shotFailDis.Path 255 83 1334 126 24
            Assert-True ($failDisDiff -gt 800) 'updater: dismissed failed-check banner region repaints' ("diff=$failDisDiff")
            $failPlainDiff = Get-ShotRectDiffCount $plainHomePath $shotFailDis.Path 254 82 1334 126 24
            Assert-True ($failPlainDiff -eq 0) 'updater: dismiss hides the failed-check banner (strip identical to plain Home)' ("diff=$failPlainDiff")
            Assert-UpdatePillLabel $shotFailDis.Path 'Update failed' 'Check updates' 1360 'updater: Update failed pill stays after dismissing banner'
            Assert-True ([SClick]::FindDialog([uint32]$proc.Pid) -eq [IntPtr]::Zero) 'updater: no modal dialog on failed check'
        }
    } catch {
        Fail 'updater: section 5 (failed check) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
    }

    # ---- 6. Ready -> Restart & update swaps install in place (NO_RELAUNCH so stub never starts) ----
    try {
        Reset-Store -Root $Store -LastPage 'home' -Static
        $dl = Invoke-LauncherCliJson -ExePath $installExe -Arguments @('--update-download', '--store', $Store) -ExtraEnv @{ SUSPICION_UPDATE_FEED = $fNew.FeedPath }
        Assert-True (($dl.ExitCode -eq 0) -and ($null -ne $dl.Json) -and ($dl.Json.state -eq 'ready')) 'updater: CLI --update-download stages 9.9.9 for the E2E apply' ("exit=$($dl.ExitCode) out=$($dl.StdOut) err=$($dl.StdErr)")

        $proc = Start-Launcher -ExePath $installExe -StoreRoot $Store -StartPage 'home' -ExtraEnv @{ SUSPICION_UPDATE_FEED = 'off'; SUSPICION_UPDATE_AUTOCHECK = '0'; SUSPICION_UPDATE_NO_RELAUNCH = '1' }
        if ($null -eq $proc) { Fail 'updater: launcher starts (E2E apply)' 'no main window within 20s' }
        else {
            Pass 'updater: launcher starts (E2E apply)'
            Start-Sleep -Milliseconds 800
            $shotE2E = Save-Shot $proc.Main 'updater-17-e2e-ready.png'
            Assert-UpdatePillLabel $shotE2E.Path 'Restart to update' 'Check updates' 1360 'updater: E2E launch shows Ready pill from staged ready.json'

            Click-At $proc.Shell $ban1360.Action.Cx $ban1360.Action.Cy
            $exited = $false
            try { $exited = $proc.Process.WaitForExit(15000) } catch { }
            Assert-True $exited 'updater: Restart & update closes the launcher so the helper can swap' 'launcher still running after 15s'

            $logPath = Join-Path $Store 'logs\update.log'
            $swE = [System.Diagnostics.Stopwatch]::StartNew()
            $logText = ''
            while ($swE.ElapsedMilliseconds -lt 15000) {
                if (Test-Path -LiteralPath $logPath) {
                    $logText = Get-Content -LiteralPath $logPath -Raw -ErrorAction SilentlyContinue
                    if ($logText -match 'apply ok\s*$') { break }
                }
                Start-Sleep -Milliseconds 150
            }
            Assert-True ($logText -match 'apply ok\s*$') 'updater: update helper finishes with "apply ok" in logs\update.log' ("log=" + ($logText -replace "`r?`n", ' | '))
            Assert-True (($logText -match 'extract ok') -and ($logText -match 'verify ok 3') -and ($logText -match 'move old ok') -and ($logText -match 'move new ok')) 'updater: helper log records extract/verify/move old/move new ok' ("log=" + ($logText -replace "`r?`n", ' | '))
            Assert-True (-not ($logText -match 'relaunch ok')) 'updater: SUSPICION_UPDATE_NO_RELAUNCH=1 suppresses the relaunch' ("log=" + ($logText -replace "`r?`n", ' | '))

            $verNow = if (Test-Path -LiteralPath (Join-Path $installDir 'VERSION')) { (Get-Content -LiteralPath (Join-Path $installDir 'VERSION') -Raw).Trim() } else { '' }
            Assert-True ($verNow -eq '9.9.9') 'updater: E2E install VERSION becomes 9.9.9' ("actual=$verNow")
            $engineNow = if (Test-Path -LiteralPath (Join-Path $installDir 'SuspicionVI.exe')) { Get-Content -LiteralPath (Join-Path $installDir 'SuspicionVI.exe') -Raw } else { '' }
            Assert-True ($engineNow -eq ("upd-engine-9.9.9-" + ('E' * 48))) 'updater: E2E SuspicionVI.exe replaced from update zip' ("actual=$engineNow")
            $launcherNow = if (Test-Path -LiteralPath (Join-Path $installDir 'SuspicionLauncher.exe')) { Get-Content -LiteralPath (Join-Path $installDir 'SuspicionLauncher.exe') -Raw } else { '' }
            Assert-True ($launcherNow -eq ("upd-launcher-9.9.9-" + ('L' * 48))) 'updater: E2E SuspicionLauncher.exe replaced from update zip' ("actual=$launcherNow")
            Assert-True (-not (Test-Path -LiteralPath (Join-Path $installDir 'oldfile.txt'))) 'updater: E2E old unlisted file removed by swap'
            Assert-True (Test-Path -LiteralPath (Join-Path $installDir 'SuspicionVI.exe')) 'updater: install folder keeps its original name (upd-install)'
            $sib = @(Get-ChildItem -LiteralPath (Split-Path -Parent $installDir) -Force | Where-Object { $_.Name -like '.upd-install.old-*' -or $_.Name -like '.suspicion-update-*' } | ForEach-Object { $_.Name })
            Assert-True ($sib.Count -eq 0) 'updater: E2E leaves no .old / .suspicion-update scratch folders beside the install' ("left=" + ($sib -join ','))
            $stageDir2 = Join-Path $Store 'updates\9.9.9'
            $stageLeft = @(Get-ChildItem -LiteralPath $stageDir2 -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
            Assert-True ($stageLeft.Count -eq 0) 'updater: E2E consumes staged zip, ready.json, SHA256SUMS.txt and .sha256' ("left=" + ($stageLeft -join ','))
            Start-Sleep -Milliseconds 500
            $relaunched = @()
            try { $relaunched = @(Get-CimInstance Win32_Process -Filter "Name='SuspicionLauncher.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.ExecutablePath).StartsWith($installDir, [StringComparison]::OrdinalIgnoreCase) -or ([string]$_.CommandLine).IndexOf($installDir, [StringComparison]::OrdinalIgnoreCase) -ge 0 }) } catch { }
            Assert-True ($relaunched.Count -eq 0) 'updater: E2E NO_RELAUNCH leaves no launcher/helper process from the install folder' ("pids=" + (($relaunched | ForEach-Object { $_.ProcessId }) -join ','))
        }
    } catch {
        Fail 'updater: section 6 (E2E apply) exception' $_.Exception.Message
    } finally {
        Stop-Launcher $proc; $proc = $null
        try { Get-CimInstance Win32_Process -Filter "Name='SuspicionLauncher.exe'" -ErrorAction SilentlyContinue | Where-Object { ([string]$_.CommandLine).IndexOf($base, [StringComparison]::OrdinalIgnoreCase) -ge 0 } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } } catch { }
    }
}

# main
# ---------------------------------------------------------------------------
try {
    if (-not (Test-Path -LiteralPath $Exe)) { throw "Exe not found: $Exe" }
    $Exe = (Resolve-Path -LiteralPath $Exe).Path

    $fullStore = [System.IO.Path]::GetFullPath($Store)
    $realStore = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SuspicionVI'
    if ($fullStore.TrimEnd('\') -ieq ([System.IO.Path]::GetFullPath($realStore)).TrimEnd('\')) {
        throw "Refusing to wipe the real store: $fullStore"
    }
    $Store = $fullStore
    $OutDir = [System.IO.Path]::GetFullPath($OutDir)
    $null = New-Item -ItemType Directory -Force -Path $OutDir

    $requested = @()
    foreach ($s in $Scenario) {
        foreach ($part in ($s -split '[,;]')) {
            $v = $part.Trim().ToLowerInvariant()
            if ($v -and $v -ne 'all') { $requested += $v }
        }
    }
    if ($Scenario -contains 'all' -or $requested.Count -eq 0) {
        $requested = @('mods-remove', 'nav', 'controls', 'models', 'extras', 'seasons', 'season-selector', 'scanner', 'music', 'music-account', 'preflight', 'sessions', 'log-digest', 'mods-conflicts', 'settings-backup', 'play-options', 'prepare-shaders', 'updater')
    }
    $valid = @('mods-remove', 'nav', 'controls', 'models', 'extras', 'seasons', 'season-selector', 'scanner', 'music', 'music-account', 'preflight', 'sessions', 'log-digest', 'mods-conflicts', 'settings-backup', 'play-options', 'prepare-shaders', 'updater')
    foreach ($r in $requested) {
        if ($valid -notcontains $r) { throw "Unknown scenario '$r'. Valid: all, mods-remove, nav, controls, models, extras, seasons, season-selector, scanner, music, music-account, preflight, sessions, log-digest, mods-conflicts, settings-backup, play-options, prepare-shaders, updater" }
    }

    Write-Host "EXE   $Exe"
    Write-Host "STORE $Store"
    Write-Host "OUT   $OutDir"
    Write-Host "SCEN  $($requested -join ', ')"

    foreach ($r in $requested) {
        switch ($r) {
            'mods-remove' { Invoke-ModsRemove -StartPage $Page }
            'nav'         { Invoke-Nav }
            'controls'    { Invoke-Controls }
            'models'      { Invoke-Models }
            'extras'      { Invoke-Extras }
            'seasons'     { Invoke-Seasons }
            'season-selector' { Invoke-SeasonSelector }
            'scanner'     { Invoke-Scanner }
            'music'       { Invoke-Music }
            'music-account' { Invoke-MusicAccount }
            'preflight'   { Invoke-Preflight }
            'sessions'    { Invoke-Sessions }
            'log-digest'  { Invoke-LogDigest }
            'mods-conflicts' { Invoke-ModsConflicts }
            'settings-backup' { Invoke-SettingsBackup }
            'play-options' { Invoke-PlayOptions }
            'prepare-shaders' { Invoke-PrepareShaders }
            'updater'        { Invoke-Updater }
        }
    }
} catch {
    Fail 'harness: fatal error' $_.Exception.Message
} finally {
    Write-Host '--- screenshots ---'
    foreach ($p in $script:ShotPaths) { Write-Host "SHOT $p" }
    Write-Host ("SUMMARY PASS={0} FAIL={1}" -f $script:PassCount, $script:FailCount)
}

if ($script:FailCount -gt 0) { exit 1 } else { exit 0 }
