using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Suspicion.Launcher;

/// <summary>
/// NVIDIA driver shader-heap profile (DRS 0x001ABC0F). The driver matches profiles by executable
/// file name, so our engine exe needs its own 2048 MiB entry or the engine's startup guard stops it.
/// Mirrors the upstream launcher: ask the engine (`nvprofile --check`), and if it reports "not set"
/// (exit 4) run the engine's own `nv-profile --mb 2048 --heap-only --elevated` through UAC.
/// </summary>
public static class ShaderHeap
{
    public const int RequiredMb = 2048;

    public enum State
    {
        Set,
        NotSet,
        Unknown,
    }

    public static State Query(string engineExe, out string detail)
    {
        detail = string.Empty;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = engineExe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("nvprofile");
            psi.ArgumentList.Add("--check");
            using var process = Process.Start(psi);
            if (process is null)
                return State.Unknown;
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            if (!process.WaitForExit(15_000))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return State.Unknown;
            }
            detail = string.Join(' ', (stdout + "\n" + stderr).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return process.ExitCode switch
            {
                0 => State.Set,
                4 => State.NotSet,
                _ => State.Unknown,
            };
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            detail = ex.Message;
            return State.Unknown;
        }
    }

    /// <summary>Runs the engine elevated (UAC) to write the 2048 MiB heap profile; returns true when it applied.</summary>
    public static bool Apply(string engineExe, out string message)
    {
        var info = new ShellExecuteInfo
        {
            cbSize = (uint)Marshal.SizeOf<ShellExecuteInfo>(),
            fMask = SeeMaskNoCloseProcess | SeeMaskNoAsync,
            lpVerb = "runas",
            lpFile = engineExe,
            lpParameters = "nv-profile --mb 2048 --heap-only --elevated",
            nShow = 1,
        };
        try
        {
            if (!ShellExecuteExW(ref info) || info.hProcess == IntPtr.Zero)
            {
                message = "Windows elevation prompt was cancelled or could not start.";
                return false;
            }
            using var process = Process.GetProcessById((int)GetProcessId(info.hProcess));
            var exited = process.WaitForExit(120_000);
            if (!exited)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                message = "Elevated nv-profile helper did not finish in time.";
                return false;
            }
            message = process.ExitCode == 0
                ? "NVIDIA shader heap set to 2048 MiB for SuspicionVI.exe."
                : $"Elevated nv-profile helper exited with code {process.ExitCode}.";
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
        {
            message = "Could not elevate: " + ex.Message;
            return false;
        }
        finally
        {
            if (info.hProcess != IntPtr.Zero)
                _ = CloseHandle(info.hProcess);
        }
    }

    /// <summary>Ensures the profile is present before launch; returns true when the heap is set.</summary>
    public static bool Ensure(string engineExe, Action<string>? log, out string message)
    {
        var state = Query(engineExe, out var detail);
        if (state == State.Set)
        {
            message = "NVIDIA shader heap: 2048 MiB (set)";
            log?.Invoke(message);
            return true;
        }
        if (state == State.Unknown)
        {
            message = "NVIDIA shader heap: could not read driver profile (" + detail + "); continuing.";
            log?.Invoke(message);
            return true;
        }
        log?.Invoke("NVIDIA shader heap not set for " + Path.GetFileName(engineExe) + "; asking Windows for elevation...");
        var applied = Apply(engineExe, out var applyMessage);
        log?.Invoke(applyMessage);
        if (applied)
        {
            var after = Query(engineExe, out _);
            message = after == State.Set ? "NVIDIA shader heap: 2048 MiB (applied)" : "NVIDIA shader heap: applied, but re-check did not confirm it.";
            log?.Invoke(message);
            return after == State.Set;
        }
        message = "NVIDIA shader heap is not set (" + applyMessage + "). The engine will ask again at startup.";
        return false;
    }

    private const uint SeeMaskNoCloseProcess = 0x00000040;
    private const uint SeeMaskNoAsync = 0x00000100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public uint cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string? lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIconOrMonitor;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteExW(ref ShellExecuteInfo info);

    [DllImport("kernel32.dll")]
    private static extern uint GetProcessId(IntPtr process);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
