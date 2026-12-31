using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Suspicion.Launcher;

/// <summary>One named Native program from the OS process table: PID, parent PID, file name and full image path.</summary>
public sealed record NativeProcessInfo(int Id, int ParentId, string Name, string ImagePath);

/// <summary>
/// Native's process identity rules, mirroring upstream references\Suspect\launcher\src-tauri\src\native.rs
/// (STARTER / STARTER_BEFORE, named(), same_file(), game_among): the running game is a named program running
/// `&lt;root&gt;\native\&lt;name&gt;` whose parent is our starter or is not one of Native's helpers running
/// `&lt;root&gt;\&lt;name&gt;`.
/// </summary>
public static class NativeRuntimeMatcher
{
    public const string StarterName = "suspect-native.exe";

    /// <summary>The current starter name plus the names used before v3.0.1.</summary>
    public static readonly string[] NamedPrograms = [StarterName, "victory-suspect-native.exe", "darner.exe"];

    public static string CanonicalName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim().Trim('"');
        if (trimmed.Length == 0)
            return string.Empty;
        var baseName = Path.GetFileName(trimmed);
        if (baseName.Length == 0)
            return string.Empty;
        if (!baseName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            baseName += ".exe";
        return baseName.ToLowerInvariant();
    }

    public static bool IsNamed(string? name) =>
        Array.IndexOf(NamedPrograms, CanonicalName(name)) >= 0;

    public static string? CanonicalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        var p = path.Trim().Trim('"');
        if (p.StartsWith(@"\\?\", StringComparison.Ordinal))
            p = p[4..];
        try
        {
            p = Path.GetFullPath(p);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
        }
        return p.Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
    }

    public static bool SameFile(string? a, string? b) =>
        CanonicalPath(a) is { Length: > 0 } left && left == CanonicalPath(b);

    /// <summary>
    /// Upstream game_among: returns the first named process running `&lt;root&gt;\native\&lt;its name&gt;` that is
    /// either our starter's child (parent == starterPid) or whose parent is not a helper running
    /// `&lt;root&gt;\&lt;its name&gt;`. `excludePid` skips the followed starter's own PID.
    /// </summary>
    public static int? FindRuntimeId(IReadOnlyList<NativeProcessInfo> all, string root, int? starterPid = null, int? excludePid = null)
    {
        if (string.IsNullOrWhiteSpace(root) || all.Count == 0)
            return null;

        foreach (var candidate in all)
        {
            if (excludePid is { } excluded && excluded == candidate.Id)
                continue;
            var name = CanonicalName(candidate.Name);
            if (!IsNamed(name))
                continue;
            if (!SameFile(candidate.ImagePath, Path.Combine(root, "native", name)))
                continue;
            if (starterPid is { } starter && candidate.ParentId == starter)
                return candidate.Id;

            var parentIsHelper = false;
            foreach (var possibleHelper in all)
            {
                if (possibleHelper.Id != candidate.ParentId || !IsNamed(possibleHelper.Name))
                    continue;
                var helperName = CanonicalName(possibleHelper.Name);
                if (SameFile(possibleHelper.ImagePath, Path.Combine(root, helperName)))
                {
                    parentIsHelper = true;
                    break;
                }
            }
            if (!parentIsHelper)
                return candidate.Id;
        }
        return null;
    }
}

/// <summary>Toolhelp32 process table reader: named Native processes with parent PIDs and full image paths.</summary>
public static class NativeProcessTable
{
    private const uint Th32csSnapProcess = 0x00000002;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32W
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry32W entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry32W entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder exeName, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>All accessible processes whose file name is a Native program name (current or legacy).</summary>
    public static IReadOnlyList<NativeProcessInfo> SnapshotNamed()
    {
        var rows = new List<(int Id, int ParentId, string Name)>();
        var snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snapshot == InvalidHandleValue || snapshot == IntPtr.Zero)
            return [];
        try
        {
            var entry = new ProcessEntry32W { Size = (uint)Marshal.SizeOf<ProcessEntry32W>() };
            if (Process32FirstW(snapshot, ref entry))
            {
                do
                {
                    var name = entry.ExeFile ?? string.Empty;
                    if (NativeRuntimeMatcher.IsNamed(name))
                        rows.Add(((int)entry.ProcessId, (int)entry.ParentProcessId, name));
                }
                while (Process32NextW(snapshot, ref entry));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        var result = new List<NativeProcessInfo>(rows.Count);
        foreach (var row in rows)
        {
            var path = ImagePath(row.Id);
            if (!string.IsNullOrEmpty(path))
                result.Add(new NativeProcessInfo(row.Id, row.ParentId, row.Name, path));
        }
        return result;
    }

    public static string? ImagePath(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == IntPtr.Zero)
            return null;
        try
        {
            var buffer = new StringBuilder(32768);
            var size = (uint)buffer.Capacity;
            return QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? buffer.ToString(0, (int)size) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}

/// <summary>
/// Runnable smoke for the Native runtime matcher: replays upstream native.rs:1201-1222 `the_game_under` tuples
/// (preparing starter->helper->program, game child of starter, starter exit, self-restart, native-later
/// helper->program, other install) for every named program name. Wired as `--native-runtime-selftest`.
/// </summary>
public static class NativeRuntimeSelfTest
{
    private const string Root = @"C:\n";

    public static int Run()
    {
        var passed = 0;
        var failed = 0;

        void Check(string label, int? actual, int? expected)
        {
            var ok = actual == expected;
            if (ok) passed++; else failed++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {label} — expected {Show(expected)}, got {Show(actual)}");
        }

        static string Show(int? value) => value is null ? "None" : value.Value.ToString(CultureInfo.InvariantCulture);

        foreach (var name in NativeRuntimeMatcher.NamedPrograms)
        {
            var beside = $@"{Root}\{name}";
            var program = $@"{Root}\native\{name}";
            var other = $@"D:\other\{name}";

            NativeProcessInfo P(int id, int parent, string? fileName = null, string? path = null) =>
                new(id, parent, fileName ?? name, path ?? program);

            // Starter 10 -> helper 11 (from <root>\<name>) -> compile child 21 (from <root>\native\<name>); no game yet.
            var preparing = new[]
            {
                P(10, 1, path: beside),
                P(11, 10, path: beside),
                P(21, 11, path: program),
                P(30, 1, path: other),
            };
            Check($"{name}: preparing (starter->helper->program) excluded", NativeRuntimeMatcher.FindRuntimeId(preparing, Root, starterPid: 10), null);
            Check($"{name}: preparing excluded without starter pid", NativeRuntimeMatcher.FindRuntimeId(preparing, Root, starterPid: null), null);

            // The game (20) is the starter's own child; the starter then ends and the game keeps running.
            var gameUnderStarter = new[] { P(10, 1, path: beside), P(20, 10, path: program) };
            Check($"{name}: game child of starter accepted", NativeRuntimeMatcher.FindRuntimeId(gameUnderStarter, Root, starterPid: 10), 20);
            var gameAfterStarter = new[] { P(20, 10, path: program) };
            Check($"{name}: game after starter exit accepted", NativeRuntimeMatcher.FindRuntimeId(gameAfterStarter, Root, starterPid: 10), 20);

            // Game started itself again (22, child of 20) with the helper waiting behind it (12).
            var restart = new[] { P(12, 10, path: beside), P(22, 20, path: program) };
            Check($"{name}: self-restart accepted", NativeRuntimeMatcher.FindRuntimeId(restart, Root, starterPid: 10), 22);

            // Game closed; helper 12 (native-later) compiles the rest with the game program (12 -> 21): no game.
            var later = new[] { P(12, 10, path: beside), P(21, 12, path: program) };
            Check($"{name}: native-later (helper->program) excluded", NativeRuntimeMatcher.FindRuntimeId(later, Root, starterPid: 10), null);

            // Another install on this PC is not ours.
            var otherInstall = new[] { P(30, 1, path: other) };
            Check($"{name}: other install rejected", NativeRuntimeMatcher.FindRuntimeId(otherInstall, Root, starterPid: null), null);

            // A named program running another file in the program folder is not the game.
            var wrongFile = new[] { P(20, 1, path: $@"{Root}\native\other.exe") };
            Check($"{name}: wrong file rejected", NativeRuntimeMatcher.FindRuntimeId(wrongFile, Root, starterPid: null), null);
        }

        // Non-named processes never count even if they sit in the program folder.
        var explorer = new[] { new NativeProcessInfo(20, 1, "explorer.exe", $@"{Root}\native\explorer.exe") };
        Check("explorer.exe rejected", NativeRuntimeMatcher.FindRuntimeId(explorer, Root, starterPid: null), null);

        // Current program name only matches the matching image file, not a legacy name in the same folder.
        var mixed = new[] { new NativeProcessInfo(20, 1, "suspect-native.exe", $@"{Root}\native\darner.exe") };
        Check("suspect-native.exe running darner.exe rejected", NativeRuntimeMatcher.FindRuntimeId(mixed, Root, starterPid: null), null);

        Console.WriteLine($"Native runtime matcher selftest: {passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
