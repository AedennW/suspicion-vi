using System.Globalization;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Settings;

namespace CompatLab.Core.Workspace;

public sealed record DoctorCheck(string Id, string Title, string Status, string Detail);

/// <summary>Workspace health verdict. Status values are lower-case pass, warn, or fail.</summary>
public sealed class DoctorReport
{
    public List<DoctorCheck> Checks { get; set; } = [];
    public int Passed => Checks.Count(c => c.Status == "pass");
    public int Warnings => Checks.Count(c => c.Status == "warn");
    public int Failed => Checks.Count(c => c.Status == "fail");
    public string Overall => Failed > 0 ? "fail" : Warnings > 0 ? "warn" : "pass";
    public bool Healthy => Failed == 0;
}

/// <summary>Read-only health inspection of a CompatLab workspace. Probing writes only short-lived files inside temp/logs/reports.</summary>
public static class WorkspaceDoctor
{
    public const int MaxSettingsBytes = 1024 * 1024;

    public static DoctorReport Run(WorkspacePaths paths, IPathGuard? guard = null, string? launcherVersion = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var report = new DoctorReport();
        var pathGuard = guard ?? new PathGuard(paths.Root);
        var version = launcherVersion ?? AppInfo.Version;

        CheckRoot(report, paths, pathGuard);
        CheckMarker(report, paths);
        CheckStandardDirectories(report, paths);
        CheckSettings(report, paths);
        CheckLogs(report, paths);
        CheckPlugins(report, paths, version);
        CheckWritable(report, "workspace.temp", "Temp directory writable", paths.TempDir, "Temp directory");
        CheckWritable(report, "workspace.reports", "Reports directory writable", paths.ReportsDir, "Reports directory");

        return report;
    }

    private static void CheckRoot(DoctorReport report, WorkspacePaths paths, IPathGuard guard)
    {
        if (!Directory.Exists(paths.Root))
        {
            report.Checks.Add(new("workspace.root", "Workspace root", "fail", "Workspace root directory does not exist."));
            return;
        }
        var check = guard.ValidateUnderRoot(paths.Root);
        report.Checks.Add(check.IsValid
            ? new("workspace.root", "Workspace root", "pass", "Workspace root exists and is inside the guarded root.")
            : new("workspace.root", "Workspace root", "fail", "Workspace root was rejected: " + Clean(check.Message ?? "path invalid")));
    }

    private static void CheckMarker(DoctorReport report, WorkspacePaths paths)
    {
        var marker = Path.Combine(paths.Root, WorkspacePaths.MarkerFileName);
        report.Checks.Add(File.Exists(marker)
            ? new("workspace.marker", "Workspace marker", "pass", $"{WorkspacePaths.MarkerFileName} is present.")
            : new("workspace.marker", "Workspace marker", "fail", $"{WorkspacePaths.MarkerFileName} is missing; run bootstrap on this workspace."));
    }

    private static void CheckStandardDirectories(DoctorReport report, WorkspacePaths paths)
    {
        var missing = paths.StandardDirectories
            .Where(dir => !Directory.Exists(dir))
            .Select(dir => Path.GetRelativePath(paths.Root, dir).Replace('\\', '/'))
            .ToList();
        if (missing.Count == 0)
        {
            report.Checks.Add(new("workspace.directories", "Standard directories", "pass", $"All {paths.StandardDirectories.Count} standard directories exist."));
        }
        else
        {
            report.Checks.Add(new("workspace.directories", "Standard directories", "fail", "Missing: " + string.Join(", ", missing)));
        }
    }

    private static void CheckSettings(DoctorReport report, WorkspacePaths paths)
    {
        const string id = "workspace.settings";
        const string title = "Settings file";
        var settingsPath = paths.SettingsFile;
        if (!File.Exists(settingsPath))
        {
            report.Checks.Add(new(id, title, "pass", "No settings file present; defaults apply."));
            return;
        }

        string raw;
        try
        {
            var info = new FileInfo(settingsPath);
            if (info.Length > MaxSettingsBytes)
            {
                report.Checks.Add(new(id, title, "fail", "Settings file exceeds the 1 MiB read bound."));
                return;
            }
            raw = File.ReadAllText(settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Checks.Add(new(id, title, "fail", "Settings file could not be read."));
            return;
        }

        var decoded = SettingsCodec.Decode(raw);
        if (!decoded.Success)
        {
            report.Checks.Add(new(id, title, "fail", Clean(decoded.Error ?? "Settings file is invalid.")));
            return;
        }

        var errors = decoded.Issues.Where(i => i.Severity == SettingsSeverity.Error).Select(i => i.Message).ToList();
        if (errors.Count > 0)
        {
            report.Checks.Add(new(id, title, "fail", Clean("Settings validation errors: " + string.Join("; ", errors))));
            return;
        }
        if (decoded.Issues.Count > 0)
        {
            report.Checks.Add(new(id, title, "warn", Clean("Settings loaded with warnings: " + string.Join("; ", decoded.Issues.Select(i => i.Message)))));
            return;
        }
        report.Checks.Add(new(id, title, "pass", $"Settings file is valid (schema version {decoded.Settings.SchemaVersion.ToString(CultureInfo.InvariantCulture)})."));
    }

    private static void CheckLogs(DoctorReport report, WorkspacePaths paths)
    {
        const string id = "workspace.logs";
        const string title = "Logs directory";
        if (!Directory.Exists(paths.LogsDir))
        {
            report.Checks.Add(new(id, title, "fail", "Logs directory is missing."));
            return;
        }
        var probeError = ProbeWrite(paths.LogsDir);
        report.Checks.Add(probeError is null
            ? new(id, title, "pass", "Logs directory exists and is writable.")
            : new(id, title, "fail", "Logs directory is not writable: " + probeError + "."));
    }

    private static void CheckPlugins(DoctorReport report, WorkspacePaths paths, string launcherVersion)
    {
        const string id = "workspace.plugins";
        const string title = "Plugin manifests";
        if (!Directory.Exists(paths.PluginsDir))
        {
            report.Checks.Add(new(id, title, "fail", "Plugins directory is missing."));
            return;
        }

        var scan = PluginScanner.Scan(paths.PluginsDir, launcherVersion);
        if (scan.Error is not null)
        {
            report.Checks.Add(new(id, title, "fail", Clean(scan.Error)));
            return;
        }
        if (scan.Total == 0)
        {
            report.Checks.Add(new(id, title, "pass", "No plugin manifests found."));
            return;
        }
        if (scan.Invalid > 0)
        {
            var examples = scan.Files
                .Where(f => !f.IsValid)
                .Take(3)
                .Select(f => $"{f.FileName}: {(f.Errors.Count > 0 ? f.Errors[0] : "invalid manifest")}");
            report.Checks.Add(new(id, title, "fail", Clean($"{scan.Invalid} of {scan.Total} plugin manifest(s) invalid -- " + string.Join("; ", examples))));
            return;
        }
        var suffix = scan.Truncated ? " (scan truncated at file cap)" : string.Empty;
        report.Checks.Add(new(id, title, scan.Truncated ? "warn" : "pass", $"{scan.Valid} plugin manifest(s) valid{suffix}."));
    }

    private static void CheckWritable(DoctorReport report, string id, string title, string directory, string label)
    {
        if (!Directory.Exists(directory))
        {
            report.Checks.Add(new(id, title, "fail", label + " is missing."));
            return;
        }
        var error = ProbeWrite(directory);
        report.Checks.Add(error is null
            ? new(id, title, "pass", label + " exists and is writable.")
            : new(id, title, "fail", label + " is not writable: " + error + "."));
    }

    private static string? ProbeWrite(string directory)
    {
        var probe = Path.Combine(directory, ".doctor-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try
            {
                if (File.Exists(probe)) File.Delete(probe);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Best effort cleanup of the probe file.
            }
            return ex is UnauthorizedAccessException ? "access denied" : "write failed";
        }
    }

    private static string Clean(string text)
    {
        var clean = LogRedactor.RedactText(text).Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= 300 ? clean : clean[..300] + "…";
    }
}
