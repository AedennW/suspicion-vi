using System.Globalization;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Advice;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Diagnostics;
using CompatLab.Core.Diff;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Reporting;
using CompatLab.Core.Workspace;
using CompatLab.Platform;

namespace CompatLab.Cli;

public static partial class Commands
{
    public static int Advisor(CliContext ctx, List<string> args)
    {
        if (args.Count > 0)
        {
            ctx.Error.WriteLine("Usage: advisor");
            return 2;
        }
        var hardware = ProbeHardware(ctx);
        var capabilities = hardware.Capabilities.Count > 0
            ? hardware.Capabilities
            : CapabilityEvaluator.Evaluate(hardware, TestbedLocator.Exists(ctx.Paths.Root));
        var recommendation = AdviceEngine.Recommend(hardware, capabilities);
        ctx.Logger.Log(LogLevel.Info, "advisor", "recommend", new Dictionary<string, string?>
        {
            ["profile"] = recommendation.Profile,
            ["confidence"] = recommendation.Confidence.ToString(),
        });
        if (ctx.Json)
        {
            ctx.WriteJson(recommendation);
            return 0;
        }
        ctx.Output.WriteLine($"Recommended profile: {recommendation.Profile} ({recommendation.DisplayName})");
        ctx.Output.WriteLine($"Confidence: {recommendation.Confidence}");
        ctx.Output.WriteLine(recommendation.Summary);
        ctx.Output.WriteLine("Reasons:");
        foreach (var reason in recommendation.Reasons)
            ctx.Output.WriteLine("  - " + reason);
        ctx.Output.WriteLine("Caveats:");
        foreach (var caveat in recommendation.Caveats)
            ctx.Output.WriteLine("  - " + caveat);
        return 0;
    }

    public static int Report(CliContext ctx, List<string> args)
    {
        string? format = null;
        string? outputPath = null;
        var yes = false;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--format":
                    if (++i >= args.Count)
                    {
                        ctx.Error.WriteLine("--format requires markdown, json, or html.");
                        return 2;
                    }
                    format = args[i].ToLowerInvariant();
                    if (format is not ("markdown" or "json" or "html"))
                    {
                        ctx.Error.WriteLine("--format must be markdown, json, or html.");
                        return 2;
                    }
                    break;
                case "--output":
                    if (++i >= args.Count)
                    {
                        ctx.Error.WriteLine("--output requires a file path inside the workspace.");
                        return 2;
                    }
                    outputPath = args[i];
                    break;
                case "--yes":
                    yes = true;
                    break;
                default:
                    ctx.Error.WriteLine($"Unknown option '{args[i]}'.");
                    return 2;
            }
        }

        var effectiveFormat = format ?? (ctx.Json ? "json" : "markdown");
        var hardware = ProbeHardware(ctx);
        var report = CompatibilityReportBuilder.Build(hardware, ctx.Paths, ctx.Guard, ctx.Clock, AppInfo.Version);
        var content = CompatibilityReportBuilder.Render(report, effectiveFormat);

        // Fail closed: never print or write a report that trips the sanitizer.
        var sanitized = ReportSanitizer.Inspect(content);
        if (sanitized.Findings.Count > 0)
        {
            var message = "Report failed sanitization and was not written: " + string.Join(" ", sanitized.Findings);
            ctx.Logger.Log(LogLevel.Error, "report", "sanitize", new Dictionary<string, string?>
            {
                ["findings"] = sanitized.Findings.Count.ToString(CultureInfo.InvariantCulture),
            });
            if (ctx.Json && outputPath is not null)
                ctx.WriteJson(new { success = false, format = effectiveFormat, path = (string?)null, error = message });
            else
                ctx.Error.WriteLine(message);
            return 1;
        }

        if (outputPath is not null)
        {
            var full = Path.IsPathFullyQualified(outputPath) ? outputPath : Path.Combine(ctx.Paths.Root, outputPath);
            var (success, path, error) = CompatibilityReportBuilder.Export(content, full, ctx.Guard, allowOverwrite: yes);
            ctx.Logger.Log(success ? LogLevel.Info : LogLevel.Warn, "report", "export", new Dictionary<string, string?>
            {
                ["success"] = success.ToString(),
                ["format"] = effectiveFormat,
            });
            if (ctx.Json)
            {
                ctx.WriteJson(new
                {
                    success,
                    format = effectiveFormat,
                    path = path is null ? null : ctx.Guard.RedactPath(path),
                    error,
                });
            }
            else if (success)
            {
                ctx.Output.WriteLine($"Compatibility report exported ({effectiveFormat}): " + ctx.Guard.RedactPath(path));
                ctx.Output.WriteLine("Nothing was uploaded. The file stays inside the project workspace.");
            }
            else
            {
                ctx.Error.WriteLine(error);
            }
            return success ? 0 : 1;
        }

        ctx.Output.Write(content);
        if (!content.EndsWith('\n')) ctx.Output.WriteLine();
        return 0;
    }

    public static int Doctor(CliContext ctx, List<string> args)
    {
        if (args.Count > 0)
        {
            ctx.Error.WriteLine("Usage: doctor");
            return 2;
        }
        var report = WorkspaceDoctor.Run(ctx.Paths, ctx.Guard, AppInfo.Version);
        ctx.Logger.Log(report.Healthy ? LogLevel.Info : LogLevel.Warn, "workspace", "doctor", new Dictionary<string, string?>
        {
            ["overall"] = report.Overall,
            ["failed"] = report.Failed.ToString(CultureInfo.InvariantCulture),
        });
        if (ctx.Json)
        {
            ctx.WriteJson(report);
            return report.Healthy ? 0 : 1;
        }
        ctx.Output.WriteLine($"Workspace health: {report.Overall.ToUpperInvariant()} (pass {report.Passed}, warn {report.Warnings}, fail {report.Failed})");
        foreach (var check in report.Checks)
            ctx.Output.WriteLine($"  [{check.Status}] {check.Title} ({check.Id}): {check.Detail}");
        return report.Healthy ? 0 : 1;
    }

    public static int Diff(CliContext ctx, List<string> args)
    {
        if (args.Count != 2)
        {
            ctx.Error.WriteLine("Usage: diff <left.json> <right.json>");
            return 2;
        }
        var result = JsonDiff.CompareFiles(args[0], args[1]);
        if (!result.Success)
        {
            ctx.Error.WriteLine(result.Error ?? "JSON comparison failed.");
            return 1;
        }
        if (ctx.Json)
        {
            ctx.WriteJson(new
            {
                success = true,
                changes = result.Changes.Select(change => new
                {
                    path = DisplayDiffPath(change.Path),
                    kind = change.Kind,
                    oldValue = SanitizeDiffValue(change.OldValue),
                    newValue = SanitizeDiffValue(change.NewValue),
                }).ToList(),
                summary = result.Summary,
            });
            return 0;
        }

        ctx.Output.WriteLine($"JSON diff: {ctx.Guard.RedactPath(Path.GetFullPath(args[0]))} -> {ctx.Guard.RedactPath(Path.GetFullPath(args[1]))}");
        ctx.Output.WriteLine($"Summary: {result.Summary.Added} added, {result.Summary.Removed} removed, {result.Summary.Changed} changed");
        if (result.Changes.Count == 0)
        {
            ctx.Output.WriteLine("No differences.");
            return 0;
        }
        foreach (var change in result.Changes)
        {
            var path = DisplayDiffPath(change.Path);
            switch (change.Kind)
            {
                case "added":
                    ctx.Output.WriteLine($"  + {path} = {DisplayDiffValue(change.NewValue)}");
                    break;
                case "removed":
                    ctx.Output.WriteLine($"  - {path} = {DisplayDiffValue(change.OldValue)}");
                    break;
                default:
                    ctx.Output.WriteLine($"  ~ {path}: {DisplayDiffValue(change.OldValue)} -> {DisplayDiffValue(change.NewValue)}");
                    break;
            }
        }
        return 0;
    }

    public static int PluginList(CliContext ctx, List<string> args)
    {
        string? directory = null;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "--dir")
            {
                if (++i >= args.Count)
                {
                    ctx.Error.WriteLine("--dir requires a directory path.");
                    return 2;
                }
                directory = args[i];
            }
            else
            {
                ctx.Error.WriteLine($"Unknown option '{args[i]}'.");
                return 2;
            }
        }

        if (directory is not null && string.IsNullOrWhiteSpace(directory))
        {
            ctx.Error.WriteLine("--dir requires a directory path.");
            return 2;
        }
        var target = directory is null
            ? ctx.Paths.PluginsDir
            : Path.IsPathFullyQualified(directory) ? directory : Path.GetFullPath(directory);
        if (!Directory.Exists(target))
        {
            ctx.Error.WriteLine("Plugin directory was not found.");
            return 1;
        }

        var result = PluginScanner.Scan(target, AppInfo.Version);
        if (result.Error is not null)
        {
            ctx.Error.WriteLine(result.Error);
            return 1;
        }
        ctx.Logger.Log(LogLevel.Info, "plugins", "list", new Dictionary<string, string?>
        {
            ["total"] = result.Total.ToString(CultureInfo.InvariantCulture),
            ["valid"] = result.Valid.ToString(CultureInfo.InvariantCulture),
            ["invalid"] = result.Invalid.ToString(CultureInfo.InvariantCulture),
        });

        if (ctx.Json)
        {
            ctx.WriteJson(new
            {
                directory = ctx.Guard.RedactPath(result.Directory),
                error = result.Error,
                truncated = result.Truncated,
                total = result.Total,
                valid = result.Valid,
                invalid = result.Invalid,
                files = result.Files.Select(file => new
                {
                    fileName = Flat(LogRedactor.RedactText(file.FileName)),
                    isValid = file.IsValid,
                    id = file.Id is null ? null : Flat(LogRedactor.RedactText(file.Id)),
                    name = file.Name is null ? null : Flat(LogRedactor.RedactText(file.Name)),
                    version = file.Version is null ? null : Flat(LogRedactor.RedactText(file.Version)),
                    errors = file.Errors.Select(Flat).ToList(),
                    warnings = file.Warnings.Select(Flat).ToList(),
                }).ToList(),
            });
            return result.Invalid > 0 ? 1 : 0;
        }

        ctx.Output.WriteLine($"Plugin directory: {ctx.Guard.RedactPath(result.Directory)}");
        ctx.Output.WriteLine($"Summary: {result.Total} file(s), {result.Valid} valid, {result.Invalid} invalid");
        if (result.Truncated) ctx.Output.WriteLine("Note: scan truncated at the file cap.");
        foreach (var file in result.Files)
        {
            var fileName = Flat(LogRedactor.RedactText(file.FileName));
            if (file.IsValid)
            {
                var identity = file.Id is null
                    ? fileName
                    : $"{Flat(LogRedactor.RedactText(file.Name))} ({Flat(LogRedactor.RedactText(file.Id))}) v{Flat(LogRedactor.RedactText(file.Version))}";
                ctx.Output.WriteLine($"  VALID   {fileName} — {identity}");
                foreach (var warning in file.Warnings)
                    ctx.Output.WriteLine("      warning: " + Flat(warning));
            }
            else
            {
                ctx.Output.WriteLine($"  INVALID {fileName}");
                foreach (var error in file.Errors)
                    ctx.Output.WriteLine("      error: " + Flat(error));
                foreach (var warning in file.Warnings)
                    ctx.Output.WriteLine("      warning: " + Flat(warning));
            }
        }
        return result.Invalid > 0 ? 1 : 0;
    }

    public static int LogsSummary(CliContext ctx, List<string> args)
    {
        var limit = LogSummarizer.DefaultLimit;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--limit")
            {
                if (++i >= args.Count || !int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out limit) ||
                    limit < 1 || limit > LogSummarizer.MaxLimit)
                {
                    ctx.Error.WriteLine($"--limit must be an integer between 1 and {LogSummarizer.MaxLimit}.");
                    return 2;
                }
            }
            else
            {
                ctx.Error.WriteLine($"Unknown option '{arg}'.");
                return 2;
            }
        }

        var summary = LogSummarizer.Summarize(ctx.Paths, limit, ctx.Guard.RedactPath);
        if (ctx.Json)
        {
            ctx.WriteJson(new
            {
                directory = ctx.Guard.RedactPath(summary.Directory),
                filesScanned = summary.FilesScanned,
                filesSkipped = summary.FilesSkipped,
                limit = summary.Limit,
                entries = summary.Entries,
                entriesRead = summary.EntriesRead,
                malformedLines = summary.MalformedLines,
                truncated = summary.Truncated,
                firstTimestamp = summary.FirstTimestamp,
                lastTimestamp = summary.LastTimestamp,
                levels = summary.Levels,
                components = summary.Components,
                events = summary.Events,
                errors = summary.Errors.Select(error => new
                {
                    timestamp = error.Timestamp,
                    component = error.Component,
                    @event = error.Event,
                }).ToList(),
                errorsTruncated = summary.ErrorsTruncated,
            });
            return 0;
        }

        ctx.Output.WriteLine($"Log summary: {ctx.Guard.RedactPath(summary.Directory)}");
        ctx.Output.WriteLine($"Files scanned: {summary.FilesScanned}; skipped: {summary.FilesSkipped}");
        ctx.Output.WriteLine($"Entries counted: {summary.Entries} (read {summary.EntriesRead}, limit {summary.Limit}); malformed lines: {summary.MalformedLines}{(summary.Truncated ? "; byte cap reached" : string.Empty)}");
        ctx.Output.WriteLine($"First timestamp: {summary.FirstTimestamp?.ToString("O", CultureInfo.InvariantCulture) ?? "(none)"}");
        ctx.Output.WriteLine($"Last timestamp: {summary.LastTimestamp?.ToString("O", CultureInfo.InvariantCulture) ?? "(none)"}");
        WriteCounts(ctx, "Levels", summary.Levels);
        WriteCounts(ctx, "Components", summary.Components);
        WriteCounts(ctx, "Events", summary.Events);
        if (summary.Errors.Count == 0)
        {
            ctx.Output.WriteLine("Errors: none");
            return 0;
        }
        ctx.Output.WriteLine($"Errors: {summary.Errors.Count}{(summary.ErrorsTruncated ? "+ (truncated)" : string.Empty)}");
        foreach (var error in summary.Errors)
            ctx.Output.WriteLine($"  {error.Timestamp:O} [{error.Component}/{error.Event}]");
        return 0;
    }

    private static void WriteCounts(CliContext ctx, string label, IReadOnlyDictionary<string, int> counts)
    {
        if (counts.Count == 0)
        {
            ctx.Output.WriteLine($"{label}: none");
            return;
        }
        ctx.Output.WriteLine($"{label}: " + string.Join(", ", counts.Select(kv => $"{kv.Key}={kv.Value.ToString(CultureInfo.InvariantCulture)}")));
    }

    private static string? SanitizeDiffValue(string? raw) => raw is null ? null : DisplayDiffValue(raw);

    private static string DisplayDiffPath(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "(root)";
        var clean = Flat(LogRedactor.RedactText(raw));
        return clean.Length <= 200 ? clean : clean[..200] + "…";
    }

    private static string DisplayDiffValue(string? raw)
    {
        if (raw is null) return "(absent)";
        var clean = Flat(LogRedactor.RedactText(raw));
        return clean.Length <= 200 ? clean : clean[..200] + "…";
    }

    private static string Flat(string? value) =>
        (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
}
