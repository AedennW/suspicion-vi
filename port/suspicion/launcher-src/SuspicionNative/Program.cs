using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Suspicion.Native;

/// <summary>
/// Suspicion VI's own Native host. Sits between the launcher and Suspect Native's starter:
/// seeds the store pipeline cache from the warm Native home cache, fixes the vendor DLL paths,
/// spawns the starter with the launcher's args, tees starter output + the game's native log into
/// one log file, translates Native's "N fps, M ms a frame" samples into the launcher frames file,
/// follows the generated runtime and exits with its exit code.
/// </summary>
internal static class Program
{
    private const string StarterName = "suspect-native.exe";
    private static readonly string[] NamedPrograms = [StarterName, "victory-suspect-native.exe", "darner.exe"];

    private static readonly Regex FrameSample = new(@"suspect_pc::render::frames: (\d+(?:\.\d+)?) fps, (\d+(?:\.\d+)?) ms a frame", RegexOptions.CultureInvariant);

    private static readonly object LogLock = new();
    private static string? _logPath;
    private static StreamWriter? _logWriter;

    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            HostLine("fatal: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            env[(string)e.Key] = (string?)e.Value ?? string.Empty;

        var root = Environment.GetEnvironmentVariable("SUSPICION_NATIVE_ROOT");
        if (string.IsNullOrWhiteSpace(root))
        {
            var homeEnv = Environment.GetEnvironmentVariable("SUSPECT_NATIVE_HOME");
            root = !string.IsNullOrWhiteSpace(homeEnv)
                ? Path.GetDirectoryName(Path.GetFullPath(homeEnv!))!
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Suspect", "native");
        }
        root = Path.GetFullPath(root!);
        var starter = Path.Combine(root, StarterName);
        if (!File.Exists(starter))
        {
            HostLine("starter missing: " + starter);
            return 1;
        }

        _logPath = Environment.GetEnvironmentVariable("SUSPICION_NATIVE_LOG");
        var framesPath = Environment.GetEnvironmentVariable("SUSPICION_NATIVE_FRAMES");
        var pidPath = Environment.GetEnvironmentVariable("SUSPICION_NATIVE_PIDFILE");
        if (string.IsNullOrWhiteSpace(pidPath) && !string.IsNullOrWhiteSpace(_logPath))
            pidPath = _logPath + ".pid";
        var home = env.TryGetValue("SUSPECT_NATIVE_HOME", out var h) && !string.IsNullOrWhiteSpace(h)
            ? h
            : Path.Combine(root, "home");

        Directory.CreateDirectory(Path.GetDirectoryName(_logPath ?? Path.Combine(root, "native-host.log"))!);
        OpenLog(_logPath);
        HostLine($"host start root={root} cwd={root} args={string.Join(' ', args)}");

        // Cache: the launcher points SUSPECT_NATIVE_CACHE_DIR at our store folder, which may hold an old
        // partial compile. Seed it from Native's own warm home cache by hardlink so prepared pipelines are
        // visible without recompiling 100k+ pipelines.
        var storeCache = env.TryGetValue("SUSPECT_NATIVE_CACHE_DIR", out var sc) && !string.IsNullOrWhiteSpace(sc)
            ? sc
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuspicionVI", "native-cache");
        var sourceCache = Path.Combine(home, "cache-next");
        var starterCache = storeCache;
        if (Directory.Exists(sourceCache))
        {
            var sourcePrepared = File.Exists(Path.Combine(sourceCache, "pipelines", "pc", "prepared.txt"));
            var (linked, copied, failed) = SeedCache(sourceCache, storeCache);
            var destReady = File.Exists(Path.Combine(storeCache, "pipelines", "pc", "prepared.txt"));
            HostLine($"cache seed: source={sourceCache} sourcePrepared={sourcePrepared} dest={storeCache} hardlinked={linked} copied={copied} failed={failed} destReady={destReady}");
            if (sourcePrepared && !destReady)
                starterCache = sourceCache;
        }
        env["SUSPECT_NATIVE_CACHE_DIR"] = starterCache;
        env["SUSPECT_NATIVE_HOME"] = home;
        if (!env.ContainsKey("SUSPECT_NATIVE_UPDATE_CHECK") || string.IsNullOrWhiteSpace(env["SUSPECT_NATIVE_UPDATE_CHECK"]))
            env["SUSPECT_NATIVE_UPDATE_CHECK"] = "0";
        if (!env.ContainsKey("SUSPECT_NATIVE_PRELOAD_WINDOW") || string.IsNullOrWhiteSpace(env["SUSPECT_NATIVE_PRELOAD_WINDOW"]))
            env["SUSPECT_NATIVE_PRELOAD_WINDOW"] = "0";

        // Vendor guards: point the starter at the complete nvidia\dlss + nvidia\streamline folders.
        var nvidia = Path.Combine(root, "nvidia");
        var dlss = Path.Combine(nvidia, "dlss");
        if (Directory.Exists(dlss) && string.IsNullOrWhiteSpace(env.GetValueOrDefault("SUSPECT_NATIVE_DLSS_PATH")))
            env["SUSPECT_NATIVE_DLSS_PATH"] = dlss;
        var streamline = Path.Combine(nvidia, "streamline");
        if (Directory.Exists(streamline) && string.IsNullOrWhiteSpace(env.GetValueOrDefault("SUSPECT_NATIVE_STREAMLINE_DIR")))
            env["SUSPECT_NATIVE_STREAMLINE_DIR"] = streamline;

        var preexisting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var logsDir = Path.Combine(home, "logs");
        if (Directory.Exists(logsDir))
        {
            foreach (var file in Directory.GetFiles(logsDir, "suspect-native-play-*-native.log"))
                preexisting.Add(file);
        }
        var startUtc = DateTime.UtcNow.AddSeconds(-2);

        var psi = new ProcessStartInfo
        {
            FileName = starter,
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        psi.Environment.Clear();
        foreach (var (k, v) in env)
            psi.Environment[k] = v;

        var starterProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        if (!starterProc.Start())
        {
            HostLine("failed to start starter");
            return 1;
        }
        try
        {
            starterProc.StandardInput.WriteLine("n");
            starterProc.StandardInput.Flush();
            starterProc.StandardInput.Close();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
        WritePidFile(pidPath, starterProc.Id, 0);
        HostLine($"starter pid {starterProc.Id} cache={starterCache}");

        var outputTasks = Task.WhenAll(
            PumpAsync(starterProc.StandardOutput, "starter-out"),
            PumpAsync(starterProc.StandardError, "starter-err"));

        var tailStop = new ManualResetEventSlim(false);
        var tailThread = new Thread(() => TailGameLogs(logsDir, preexisting, startUtc, framesPath, tailStop))
        {
            IsBackground = true,
            Name = "native-log-tail",
        };
        tailThread.Start();

        var exitCode = TrackSession(root, starterProc, pidPath, tailStop, tailThread);

        try { outputTasks.Wait(1000); } catch (AggregateException) { }
        HostLine($"host exit {exitCode}");
        CloseLog();
        return exitCode;
    }

    private static int TrackSession(string root, Process starter, string? pidPath, ManualResetEventSlim tailStop, Thread tailThread)
    {
        var starterExitedAt = (DateTime?)null;
        var starterCode = 0;
        RuntimeProc? runtime = null;
        var runtimePid = 0;
        var runtimeGoneAt = (DateTime?)null;
        var runtimeCode = 0;
        var sawRuntime = false;

        try
        {
            while (true)
            {
                var now = DateTime.UtcNow;
                var starterAlive = !SafeExited(starter);

                if (runtime is null && runtimeGoneAt is null)
                {
                    runtime = FindRuntime(root, starterAlive ? starter.Id : null);
                    if (runtime is not null)
                    {
                        runtimePid = runtime.Pid;
                        sawRuntime = true;
                        WritePidFile(pidPath, starter.Id, runtimePid);
                        HostLine($"runtime pid {runtimePid}");
                    }
                }

                if (runtime is not null)
                {
                    if (runtime.HasExited)
                    {
                        runtimeCode = ExitCodeFromHandle(runtime.Handle);
                        HostLine($"runtime {runtimePid} exited code {runtimeCode}");
                        runtime.Dispose();
                        runtime = null;
                        runtimePid = 0;
                        runtimeGoneAt = now;
                        WritePidFile(pidPath, starter.Id, 0);
                    }
                }
                else if (runtimeGoneAt is { } gone)
                {
                    if ((now - gone).TotalMilliseconds >= 3000)
                    {
                        // F1 restart window: Native replaces its game program; only finish when none appears.
                        var next = FindRuntime(root, starterAlive ? starter.Id : null);
                        if (next is null)
                            return runtimeCode;
                        runtime = next;
                        runtimePid = runtime.Pid;
                        runtimeGoneAt = null;
                        sawRuntime = true;
                        WritePidFile(pidPath, starter.Id, runtimePid);
                        HostLine($"runtime restarted pid {runtimePid}");
                    }
                }
                else if (!starterAlive)
                {
                    if (starterExitedAt is null)
                    {
                        starterExitedAt = now;
                        starterCode = SafeExitCode(starter);
                        HostLine($"starter exited code {starterCode}");
                    }
                    var waitMs = starterCode == 0 ? 10_000 : 3_000;
                    if (!sawRuntime && (now - starterExitedAt.Value).TotalMilliseconds >= waitMs)
                    {
                        HostLine("starter exited without starting the game");
                        return starterCode;
                    }
                }

                Thread.Sleep(400);
            }
        }
        finally
        {
            tailStop.Set();
            try { tailThread.Join(1500); } catch (ThreadStateException) { }
            try { if (!SafeExited(starter)) starter.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }
    }

    private static bool SafeExited(Process p)
    {
        try { return p.HasExited; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return true; }
    }

    private static int SafeExitCode(Process p)
    {
        try { return p.ExitCode; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return -1; }
    }


    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    private static int ExitCodeFromHandle(IntPtr handle)
    {
        try
        {
            return GetExitCodeProcess(handle, out var code) && code != 259 ? unchecked((int)code) : -1;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private sealed class RuntimeProc : IDisposable
    {
        public int Pid { get; }
        public Process Proc { get; }
        public IntPtr Handle { get; }
        public RuntimeProc(int pid, Process proc, IntPtr handle) { Pid = pid; Proc = proc; Handle = handle; }
        public bool HasExited
        {
            get
            {
                try { return Proc.HasExited; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return true; }
            }
        }
        public void Dispose()
        {
            try { Proc.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException) { }
        }
    }

    private static RuntimeProc? TakeProcess(int pid)
    {
        try
        {
            var p = Process.GetProcessById(pid);
            var handle = OpenProcess(0x1000, false, (uint)pid);
            if (handle == IntPtr.Zero || p.HasExited)
            {
                if (handle != IntPtr.Zero) CloseHandle(handle);
                p.Dispose();
                return null;
            }
            return new RuntimeProc(pid, p, handle);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
    private static RuntimeProc? FindRuntime(string root, int? starterPid)
    {
        try
        {
            var snapshot = SnapshotNamed();
            foreach (var c in snapshot)
            {
                if (!SameFile(c.ImagePath, Path.Combine(root, "native", c.Name)))
                    continue;
                if (starterPid is { } sp && c.ParentId == sp)
                    return TakeProcess(c.Id);
                var parentIsHelper = false;
                foreach (var p in snapshot)
                {
                    if (p.Id != c.ParentId || !IsNamed(p.Name))
                        continue;
                    if (SameFile(p.ImagePath, Path.Combine(root, p.Name)))
                    {
                        parentIsHelper = true;
                        break;
                    }
                }
                if (!parentIsHelper)
                    return TakeProcess(c.Id);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        return null;
    }

    private static bool IsNamed(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim().Trim('"');
        var baseName = Path.GetFileName(trimmed).ToLowerInvariant();
        if (!baseName.EndsWith(".exe", StringComparison.Ordinal))
            baseName += ".exe";
        return Array.IndexOf(NamedPrograms, baseName) >= 0;
    }

    private static bool SameFile(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(a.Trim().Trim('"')).Replace('/', '\\').TrimEnd('\\'), Path.GetFullPath(b).Replace('/', '\\').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static void WritePidFile(string? path, int starterPid, int runtimePid)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, $"starter={starterPid}\r\nruntime={runtimePid}\r\n");
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    // ---------- cache seeding ----------

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string newLink, string existingFile, IntPtr security);

    private static (int Linked, int Copied, int Failed) SeedCache(string source, string dest)
    {
        int linked = 0, copied = 0, failed = 0;
        try
        {
            Directory.CreateDirectory(dest);
            foreach (var src in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(source, src);
                var dst = Path.Combine(dest, rel);
                try
                {
                    var srcLen = new FileInfo(src).Length;
                    if (File.Exists(dst) && new FileInfo(dst).Length == srcLen)
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    if (File.Exists(dst))
                        File.Delete(dst);
                    if (CreateHardLinkW(dst, src, IntPtr.Zero))
                    {
                        linked++;
                    }
                    else
                    {
                        File.Copy(src, dst, overwrite: true);
                        copied++;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    failed++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HostLine("cache seed failed: " + ex.Message);
        }
        return (linked, copied, failed);
    }

    // ---------- log + frames ----------

    private static void OpenLog(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _logWriter = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logWriter = null;
        }
    }

    private static void CloseLog()
    {
        lock (LogLock)
        {
            try { _logWriter?.Flush(); _logWriter?.Dispose(); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            _logWriter = null;
        }
    }

    private static void AppendLine(string line)
    {
        lock (LogLock)
        {
            try { _logWriter?.WriteLine(line); } catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
        }
    }

    private static void HostLine(string message) =>
        AppendLine($"[host {DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}] {message}");

    private static async Task PumpAsync(StreamReader reader, string tag)
    {
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                    break;
                AppendLine($"[{tag}] {line}");
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }
    }

    private static void TailGameLogs(string logsDir, HashSet<string> preexisting, DateTime startUtc, string? framesPath, ManualResetEventSlim stop)
    {
        long offset = 0;
        string? followed = null;
        long pipeOffset = 0;
        string? followedPipes = null;
        while (!stop.IsSet)
        {
            try
            {
                if (followed is null && Directory.Exists(logsDir))
                {
                    followed = Directory.GetFiles(logsDir, "suspect-native-play-*-native.log")
                        .Where(p => !preexisting.Contains(p))
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .FirstOrDefault();
                    if (followed is null)
                    {
                        // Starter may reuse a timestamped name already created between snapshot and spawn.
                        followed = Directory.GetFiles(logsDir, "suspect-native-play-*-native.log")
                            .Where(p => File.GetLastWriteTimeUtc(p) >= startUtc)
                            .OrderByDescending(File.GetLastWriteTimeUtc)
                            .FirstOrDefault();
                    }
                    if (followed is not null)
                    {
                        offset = 0;
                        HostLine("following game log " + Path.GetFileName(followed));
                    }
                }

                if (followed is not null && File.Exists(followed))
                {
                    using var shared = new FileStream(followed, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (shared.Length > offset)
                    {
                        shared.Seek(offset, SeekOrigin.Begin);
                        using var reader = new StreamReader(shared, Encoding.UTF8);
                        var chunk = reader.ReadToEnd();
                        offset = shared.Position;
                        var frames = new StringBuilder();
                        foreach (var raw in chunk.Split('\n'))
                        {
                            var line = raw.TrimEnd('\r');
                            if (line.Length == 0)
                                continue;
                            AppendLine("[game] " + line);
                            var m = FrameSample.Match(line);
                            if (!m.Success)
                                continue;
                            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) || ms <= 0)
                                continue;
                            var us = (ms * 1000.0).ToString("0", CultureInfo.InvariantCulture);
                            frames.Append("# 0.0 startup=0 made_in_play=1\n").Append(us).Append('\n');
                        }
                        if (frames.Length > 0 && !string.IsNullOrWhiteSpace(framesPath))
                            AppendFrames(framesPath!, frames.ToString());
                    }
                }

                // Native reports shader preload progress in a sibling "-native-pipelines.log"; tee it into the
                // same [game] stream so the launcher session box shows why startup is waiting.
                if (followed is not null && followedPipes is null)
                {
                    var pipeCandidate = followed.EndsWith("-native.log", StringComparison.OrdinalIgnoreCase)
                        ? followed[..^"-native.log".Length] + "-native-pipelines.log"
                        : null;
                    if (pipeCandidate is not null && File.Exists(pipeCandidate))
                    {
                        followedPipes = pipeCandidate;
                        pipeOffset = 0;
                        HostLine("following pipeline log " + Path.GetFileName(followedPipes));
                    }
                }
                if (followedPipes is not null && File.Exists(followedPipes))
                {
                    using var shared = new FileStream(followedPipes, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (shared.Length > pipeOffset)
                    {
                        shared.Seek(pipeOffset, SeekOrigin.Begin);
                        using var reader = new StreamReader(shared, Encoding.UTF8);
                        var chunk = reader.ReadToEnd();
                        pipeOffset = shared.Position;
                        foreach (var raw in chunk.Split('\n'))
                        {
                            var line = raw.TrimEnd('\r');
                            if (line.Length > 0)
                                AppendLine("[game] " + line);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
            }
            stop.Wait(500);
        }
    }

    private static void AppendFrames(string framesPath, string block)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(framesPath)!);
            var lead = File.Exists(framesPath) ? string.Empty : "# settings SUSPECT_FRAME_GENERATION=off\n";
            using var write = new FileStream(framesPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var bytes = Encoding.UTF8.GetBytes(lead + block);
            write.Write(bytes, 0, bytes.Length);
            write.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
    }

    // ---------- process table ----------

    private sealed record ProcRow(int Id, int ParentId, string Name, string ImagePath);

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

    private static List<ProcRow> SnapshotNamed()
    {
        var rows = new List<ProcRow>();
        var snapshot = CreateToolhelp32Snapshot(0x2, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
            return rows;
        try
        {
            var entry = new ProcessEntry32W { Size = (uint)Marshal.SizeOf<ProcessEntry32W>() };
            if (Process32FirstW(snapshot, ref entry))
            {
                do
                {
                    var name = entry.ExeFile ?? string.Empty;
                    if (!IsNamed(name))
                        continue;
                    var path = ImagePath((int)entry.ProcessId);
                    if (!string.IsNullOrEmpty(path))
                        rows.Add(new ProcRow((int)entry.ProcessId, (int)entry.ParentProcessId, name, path));
                }
                while (Process32NextW(snapshot, ref entry));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }
        return rows;
    }

    private static string? ImagePath(int pid)
    {
        var handle = OpenProcess(0x1000, false, (uint)pid);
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
