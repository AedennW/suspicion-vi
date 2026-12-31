using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CompatLab.Core.Logging;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Benchmarks;

public static class BenchmarkJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}

public sealed record BenchmarkImportResult(
    bool Success,
    BenchmarkRecord? Record,
    string? StoredPath,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

public sealed record BenchmarkLibrary(IReadOnlyList<BenchmarkRecord> Records, IReadOnlyList<string> UnreadableFiles);

/// <summary>Local benchmark persistence. Corrupt or unsupported files are preserved untouched.</summary>
public sealed class BenchmarkStore
{
    private readonly WorkspacePaths _paths;
    private readonly IPathGuard _guard;
    private readonly ISystemClock _clock;
    private readonly IAppLogger _logger;

    public BenchmarkStore(WorkspacePaths paths, IPathGuard guard, ISystemClock clock, IAppLogger? logger = null)
    {
        _paths = paths;
        _guard = guard;
        _clock = clock;
        _logger = logger ?? NullLogger.Instance;
    }

    public BenchmarkImportResult ImportText(string json, string? sourceName = null)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            return new(false, null, null, [$"Benchmark file is not valid JSON: {ex.Message}"], []);
        }
        if (root is not JsonObject obj)
            return new(false, null, null, ["Benchmark file root must be a JSON object."], []);

        var warnings = new List<string>();
        var migratedFromV0 = false;
        if (!TryGetInt(obj, "schemaVersion", out var version))
        {
            if (obj.ContainsKey("framesMs") || obj.ContainsKey("frames_ms"))
            {
                obj = MigrateV0(obj);
                migratedFromV0 = true;
                warnings.Add("Legacy benchmark schema 0 was migrated in memory; the source file was preserved.");
            }
            else
            {
                return new(false, null, null, ["Benchmark record is missing schemaVersion."], warnings);
            }
        }
        else if (version > BenchmarkSchema.CurrentVersion)
        {
            return new(false, null, null, [$"Benchmark schemaVersion {version} is newer than supported version {BenchmarkSchema.CurrentVersion}; the file was preserved."], warnings);
        }
        else if (version < 1)
        {
            return new(false, null, null, [$"Unsupported benchmark schemaVersion {version}."], warnings);
        }

        BenchmarkRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<BenchmarkRecord>(obj.ToJsonString(), BenchmarkJson.Options);
        }
        catch (JsonException ex)
        {
            return new(false, null, null, [$"Benchmark record has invalid fields: {ex.Message}"], warnings);
        }
        if (record is null)
            return new(false, null, null, ["Benchmark record could not be read."], warnings);

        if (record.SchemaVersion == 0) record.SchemaVersion = BenchmarkSchema.CurrentVersion;
        if (record.TimestampUtc == default) record.TimestampUtc = _clock.UtcNow;
        if (string.IsNullOrWhiteSpace(record.TestId)) record.TestId = "imported-" + _clock.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(record.BuildVersion)) record.BuildVersion = "unknown";

        // Never trust a precomputed summary from an untrusted file: recompute from raw samples when possible.
        var analysis = FrameTimeAnalyzer.Analyze(record.FrameTimesMs ?? []);
        record.Summary = analysis.Valid ? analysis.Summary : null;
        warnings.AddRange(analysis.Issues);

        var validation = BenchmarkValidator.Validate(record);
        warnings.AddRange(validation.Warnings);
        if (!validation.IsValid)
        {
            var errors = validation.Errors.ToList();
            errors.AddRange(analysis.Issues.Where(i => !errors.Contains(i)));
            _logger.Log(LogLevel.Warn, "benchmarks", "import.invalid", new Dictionary<string, string?> { ["source"] = sourceName ?? "(text)", ["errors"] = errors.Count.ToString() });
            return new(false, null, null, errors, warnings);
        }

        var stored = StoreRecord(record);
        if (stored is null)
            return new(false, null, null, ["Benchmark could not be written inside the project benchmarks folder."], warnings);

        _logger.Log(LogLevel.Info, "benchmarks", "import.ok", new Dictionary<string, string?>
        {
            ["source"] = sourceName ?? "(text)",
            ["samples"] = (record.FrameTimesMs?.Count ?? 0).ToString(),
            ["migratedFromV0"] = migratedFromV0.ToString(),
        });
        return new(true, record, stored, [], warnings);
    }

    public BenchmarkImportResult ImportFile(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return new(false, null, null, ["Benchmark file was not found."], []);
        try
        {
            var info = new FileInfo(sourcePath);
            if (info.Length > 64 * 1024 * 1024)
                return new(false, null, null, ["Benchmark file exceeds the 64 MiB import cap."], []);
            return ImportText(File.ReadAllText(sourcePath), Path.GetFileName(sourcePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, null, null, [$"Benchmark file could not be read: {ex.Message}"], []);
        }
    }

    private static bool TryGetInt(JsonObject obj, string name, out int value)
    {
        var node = obj.FirstOrDefault(kvp => string.Equals(kvp.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
        if (node is JsonValue v && v.TryGetValue<int>(out value)) return true;
        value = 0;
        return false;
    }

    private static JsonObject MigrateV0(JsonObject legacy)
    {
        var frames = legacy["framesMs"] ?? legacy["frames_ms"];
        var migrated = new JsonObject
        {
            ["schemaVersion"] = BenchmarkSchema.CurrentVersion,
            ["testId"] = legacy["test"]?.DeepClone() ?? JsonValue.Create("legacy-import"),
            ["buildVersion"] = legacy["build"]?.DeepClone() ?? JsonValue.Create("unknown"),
            ["sceneId"] = legacy["scene"]?.DeepClone() ?? JsonValue.Create(BenchmarkSchema.SceneId),
            ["sceneVersion"] = JsonValue.Create(BenchmarkSchema.SceneVersion),
            ["timestampUtc"] = legacy["timestamp"]?.DeepClone() ?? JsonValue.Create(DateTimeOffset.UtcNow),
            ["width"] = legacy["width"]?.DeepClone() ?? JsonValue.Create(1920),
            ["height"] = legacy["height"]?.DeepClone() ?? JsonValue.Create(1080),
            ["vsync"] = JsonValue.Create(false),
            ["frameCapFps"] = JsonValue.Create(0),
            ["backend"] = JsonValue.Create("d3d12"),
            ["hardware"] = new JsonObject
            {
                ["cpu"] = legacy["cpu"]?.DeepClone() ?? JsonValue.Create("unknown"),
                ["logicalProcessors"] = JsonValue.Create(0),
                ["gpu"] = legacy["gpu"]?.DeepClone() ?? JsonValue.Create("unknown"),
                ["gpuDriver"] = legacy["driver"]?.DeepClone() ?? JsonValue.Create("unknown"),
                ["systemMemoryBytes"] = JsonValue.Create(0),
            },
            ["driver"] = new JsonObject
            {
                ["version"] = legacy["driver"]?.DeepClone() ?? JsonValue.Create("unknown"),
                ["backend"] = JsonValue.Create("d3d12"),
            },
            ["frameTimesMs"] = frames?.DeepClone() ?? new JsonArray(),
            ["validity"] = new JsonObject
            {
                ["complete"] = JsonValue.Create(true),
                ["sensorsMissing"] = JsonValue.Create(true),
                ["warnings"] = new JsonArray(JsonValue.Create("Migrated from schema 0.")),
            },
            ["environment"] = new JsonObject(),
        };
        return migrated;
    }

    public string? StoreRecord(BenchmarkRecord record)
    {
        try
        {
            Directory.CreateDirectory(_paths.BenchmarksDir);
            var safeTest = new string(record.TestId.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
            if (safeTest.Length == 0) safeTest = "run";
            safeTest = safeTest[..Math.Min(24, safeTest.Length)];
            var stamp = record.TimestampUtc.ToUniversalTime().ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture);
            var baseName = $"run-{stamp}-{safeTest}-{Guid.NewGuid():N}";
            if (baseName.Length > 110) baseName = baseName[..110];
            var fileName = baseName + ".json";
            var path = Path.Combine(_paths.BenchmarksDir, fileName);
            if (!_guard.ValidateUnderRoot(path, allowRoot: false).IsValid) return null;
            var json = JsonSerializer.Serialize(record, BenchmarkJson.Options);
            File.WriteAllText(path, json, new UTF8Encoding(false));
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Log(LogLevel.Error, "benchmarks", "store.failed", new Dictionary<string, string?> { ["error"] = ex.Message });
            return null;
        }
    }

    public BenchmarkLibrary LoadLibrary()
    {
        var records = new List<BenchmarkRecord>();
        var unreadable = new List<string>();
        if (!Directory.Exists(_paths.BenchmarksDir)) return new(records, unreadable);
        foreach (var path in Directory.EnumerateFiles(_paths.BenchmarksDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (!_guard.ValidateUnderRoot(path, allowRoot: false).IsValid) continue;
            try
            {
                var text = File.ReadAllText(path);
                var node = JsonNode.Parse(text) as JsonObject;
                if (node is null) { unreadable.Add(Path.GetFileName(path)); continue; }
                var record = JsonSerializer.Deserialize<BenchmarkRecord>(node.ToJsonString(), BenchmarkJson.Options);
                if (record is null) { unreadable.Add(Path.GetFileName(path)); continue; }
                var analysis = FrameTimeAnalyzer.Analyze(record.FrameTimesMs ?? []);
                if (analysis.Valid) record.Summary = analysis.Summary;
                if (!BenchmarkValidator.Validate(record).IsValid)
                {
                    unreadable.Add(Path.GetFileName(path));
                    continue;
                }
                records.Add(record);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                unreadable.Add(Path.GetFileName(path));
            }
        }
        return new(records.OrderByDescending(r => r.TimestampUtc).ToList(), unreadable);
    }

    public static string ToCsv(BenchmarkRecord record)
    {
        var sb = new StringBuilder();
        sb.AppendLine("index,frame_time_ms");
        for (var i = 0; i < record.FrameTimesMs.Count; i++)
            sb.Append(i).Append(',').Append(record.FrameTimesMs[i].ToString("R", CultureInfo.InvariantCulture)).AppendLine();
        return sb.ToString();
    }

    public static string SummaryToCsv(IEnumerable<BenchmarkRecord> records)
    {
        var sb = new StringBuilder();
        sb.AppendLine("test_id,timestamp_utc,scene_id,scene_version,width,height,vsync,frame_cap_fps,backend,gpu,driver,average_fps,one_percent_low_fps,zero_point_one_percent_low_fps,p99_frame_time_ms,stddev_ms,sample_count,complete");
        foreach (var r in records)
        {
            var s = r.Summary;
            string[] cols =
            [
                Csv(r.TestId), r.TimestampUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                Csv(r.SceneId), Csv(r.SceneVersion), r.Width.ToString(CultureInfo.InvariantCulture), r.Height.ToString(CultureInfo.InvariantCulture),
                r.VSync ? "true" : "false", r.FrameCapFps.ToString(CultureInfo.InvariantCulture), Csv(r.Backend),
                Csv(r.Hardware?.Gpu ?? ""), Csv(r.Driver?.Version ?? ""),
                F(s?.AverageFps), F(s?.OnePercentLowFps), F(s?.ZeroPointOnePercentLowFps), F(s?.P99FrameTimeMs), F(s?.FrameTimeStdDevMs),
                (s?.SampleCount ?? r.FrameTimesMs.Count).ToString(CultureInfo.InvariantCulture),
                (r.Validity?.Complete == true && s is not null) ? "true" : "false",
            ];
            sb.AppendLine(string.Join(',', cols));
        }
        return sb.ToString();
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    private static string F(double? value) => value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
}
