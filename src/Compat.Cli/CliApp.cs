using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompatLab.Core;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Settings;
using CompatLab.Core.Workspace;

namespace CompatLab.Cli;

public sealed class CliContext
{
    public CliContext(WorkspacePaths paths, PathGuard guard, StructuredLogger logger, ISystemClock clock, bool json, TextWriter output, TextWriter error)
    {
        Paths = paths;
        Guard = guard;
        Logger = logger;
        Clock = clock;
        Json = json;
        Output = output;
        Error = error;
    }

    public WorkspacePaths Paths { get; }
    public PathGuard Guard { get; }
    public StructuredLogger Logger { get; }
    public ISystemClock Clock { get; }
    public bool Json { get; }
    public TextWriter Output { get; }
    public TextWriter Error { get; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };

    public void WriteJson<T>(T value) => Output.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    public SettingsStore CreateSettingsStore() => new(Paths, Guard, Clock, Logger);

    public SettingsLoadResult LoadSettings(SettingsStore store)
    {
        var result = store.Load();
        ApplyLogOptions(result.Settings);
        return result;
    }

    public void ApplyLogOptions(AppSettings settings)
    {
        var level = settings.Diagnostics.MinimumLevel.ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => LogLevel.Info,
        };
        Logger.UpdateOptions(new LogRotationOptions
        {
            MaxBytes = Math.Clamp(settings.Diagnostics.MaxLogBytes, 4096, 67_108_864),
            RetainedFiles = Math.Clamp(settings.Diagnostics.RetainedLogFiles, 1, 50),
            MinimumLevel = level,
        });
    }
}

public static class CliApp
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage(Console.Out);
            return 0;
        }

        string? workspaceArg = null;
        var json = false;
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--workspace")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("--workspace requires a directory path.");
                    return 2;
                }
                workspaceArg = args[++i];
            }
            else if (arg == "--json")
            {
                json = true;
            }
            else
            {
                rest.Add(arg);
            }
        }

        if (rest.Count == 0)
        {
            PrintUsage(Console.Out);
            return 0;
        }

        var command = rest[0].ToLowerInvariant();
        if (IsHelp(command))
        {
            PrintUsage(Console.Out);
            return 0;
        }
        if (command is "version" or "--version")
        {
            Console.WriteLine($"{AppInfo.ProductName} {AppInfo.Version}");
            return 0;
        }

        WorkspacePaths paths;
        try
        {
            paths = ResolveWorkspace(workspaceArg);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or PathTooLongException)
        {
            Console.Error.WriteLine("Workspace path is not valid: " + ex.Message);
            return 2;
        }

        var guard = new PathGuard(paths.Root);
        var bootstrap = WorkspaceBootstrap.Ensure(paths, guard);
        if (!bootstrap.Success)
        {
            Console.Error.WriteLine("Workspace could not be prepared: " + bootstrap.Error);
            return 1;
        }

        using var logger = new StructuredLogger(paths.LogsDir, new LogRotationOptions(), guard.RedactPath);
        var ctx = new CliContext(paths, guard, logger, new SystemClock(), json, Console.Out, Console.Error);
        logger.Log(LogLevel.Debug, "cli", "invoke", new Dictionary<string, string?> { ["command"] = command });

        try
        {
            var tail = rest.Skip(1).ToList();
            return command switch
            {
                "bootstrap" => Commands.Bootstrap(ctx),
                "env" => Commands.Env(ctx),
                "capabilities" => Commands.Capabilities(ctx),
                "audit" => Commands.Audit(ctx),
                "target" => Commands.Target(ctx, tail),
                "diagnose" => Commands.Diagnose(ctx, tail),
                "advisor" => Commands.Advisor(ctx, tail),
                "report" => Commands.Report(ctx, tail),
                "doctor" => Commands.Doctor(ctx, tail),
                "diff" => Commands.Diff(ctx, tail),
                "logs" => Commands.Logs(ctx, tail),
                "testbed" => Commands.Testbed(ctx, tail),
                "selftest" => Commands.SelfTest(ctx),
                "settings" => Commands.Settings(ctx, tail),
                "bench" => Commands.Bench(ctx, tail),
                "plugin" => Commands.Plugin(ctx, tail),
                "update" => Commands.Update(ctx, tail),
                _ => Unknown(ctx, command),
            };
        }
        catch (Exception ex)
        {
            logger.Log(LogLevel.Error, "cli", "unhandled", new Dictionary<string, string?> { ["error"] = ex.Message, ["type"] = ex.GetType().Name });
            ctx.Error.WriteLine("The command failed: " + ex.Message);
            return 1;
        }
        finally
        {
            logger.Flush();
        }
    }

    private static int Unknown(CliContext ctx, string command)
    {
        ctx.Error.WriteLine($"Unknown command '{command}'. Run with --help to list commands.");
        return 2;
    }

    private static bool IsHelp(string value) => value is "help" or "--help" or "-h" or "/?";

    private static WorkspacePaths ResolveWorkspace(string? explicitRoot)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
            return WorkspacePaths.FromRoot(explicitRoot);

        var env = Environment.GetEnvironmentVariable(WorkspacePaths.RootEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env))
            return WorkspacePaths.FromRoot(env);

        var dir = new DirectoryInfo(Environment.CurrentDirectory);
        for (var i = 0; i < 12 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, WorkspacePaths.MarkerFileName)))
                return WorkspacePaths.FromRoot(dir.FullName);
        }

        return WorkspacePaths.Discover();
    }

    public static void PrintUsage(TextWriter writer)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{AppInfo.ProductName} {AppInfo.Version} — command line interface");
        sb.AppendLine();
        sb.AppendLine("Usage: CompatLab.Cli [--workspace <dir>] [--json] <command> [arguments]");
        sb.AppendLine();
        sb.AppendLine("Commands:");
        sb.AppendLine("  bootstrap                      Create/verify workspace directories and write probe");
        sb.AppendLine("  env                            Probe hardware, OS, display, graphics APIs, power");
        sb.AppendLine("  capabilities                   Print the capability matrix with evidence");
        sb.AppendLine("  audit                          Non-destructive workspace inventory");
        sb.AppendLine("  target validate <path> [--authorized]");
        sb.AppendLine("  target inspect <path> --authorized");
        sb.AppendLine("                                 Read-only top-level metadata inspection (never opens file content)");
        sb.AppendLine("  settings show | validate <file> | backup | list-backups | restore <name> | reset --yes");
        sb.AppendLine("  diagnose [--output <file>] [--exclude <key,key>] [--format text|json]");
        sb.AppendLine("  advisor                        Deterministic tuning recommendation from detected hardware");
        sb.AppendLine("  report [--format markdown|json|html] [--output <file>] [--yes]");
        sb.AppendLine("                                 Sanitized hardware/capabilities/advice/workspace report");
        sb.AppendLine("  doctor                         Workspace health checks (exit 1 on any failure)");
        sb.AppendLine("  diff <left.json> <right.json>  Recursive bounded JSON comparison");
        sb.AppendLine("  bench analyze <file> | import <file> | list | compare <a> <b> | csv <file> | summary-csv");
        sb.AppendLine("  plugin validate <manifest.json> | plugin list [--dir <path>]");
        sb.AppendLine("  update verify <manifest.json> [--artifact <file>]");
        sb.AppendLine("  update stage <manifest.json> --artifact <file> --yes");
        sb.AppendLine("  logs tail [count] | logs summary [--limit N]");
        sb.AppendLine("  testbed path | run [args...]");
        sb.AppendLine("  selftest                       Run built-in deterministic Core checks");
        sb.AppendLine("  version");
        sb.AppendLine();
        sb.AppendLine("All writable state stays inside the project workspace. Target folders are read-only metadata only.");
        writer.Write(sb.ToString());
    }
}
