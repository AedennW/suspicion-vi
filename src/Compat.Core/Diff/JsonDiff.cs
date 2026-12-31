using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CompatLab.Core.Diff;

public sealed record JsonDiffChange(string Path, string Kind, string? OldValue, string? NewValue);

public sealed record JsonDiffSummary(int Added, int Removed, int Changed)
{
    public int Total => Added + Removed + Changed;
}

public sealed class JsonDiffResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public IReadOnlyList<JsonDiffChange> Changes { get; init; } = [];
    public JsonDiffSummary Summary { get; init; } = new(0, 0, 0);
}

/// <summary>Bounded recursive JSON comparison with deterministic JSON Pointer paths.</summary>
public static class JsonDiff
{
    public const int MaxFileBytes = 4 * 1024 * 1024;

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static JsonDiffResult CompareFiles(string leftPath, string rightPath)
    {
        if (string.IsNullOrWhiteSpace(leftPath) || string.IsNullOrWhiteSpace(rightPath))
            return Failure("Both JSON file paths are required.");
        if (!TryRead(leftPath, "left", out var leftJson, out var leftError))
            return Failure(leftError!);
        if (!TryRead(rightPath, "right", out var rightJson, out var rightError))
            return Failure(rightError!);
        return CompareJson(leftJson, rightJson);
    }

    public static JsonDiffResult CompareJson(string leftJson, string rightJson)
    {
        return CompareJson(leftJson, rightJson, "left", "right");
    }

    public static JsonDiffResult CompareJson(string leftJson, string rightJson, string leftLabel, string rightLabel)
    {
        JsonDocument leftDoc;
        try
        {
            leftDoc = JsonDocument.Parse(leftJson ?? string.Empty, DocumentOptions);
        }
        catch (JsonException ex)
        {
            return Failure($"The {leftLabel} JSON is not valid: {ex.Message}");
        }

        JsonDocument rightDoc;
        try
        {
            rightDoc = JsonDocument.Parse(rightJson ?? string.Empty, DocumentOptions);
        }
        catch (JsonException ex)
        {
            leftDoc.Dispose();
            return Failure($"The {rightLabel} JSON is not valid: {ex.Message}");
        }

        try
        {
            var changes = new List<JsonDiffChange>();
            CompareElements(leftDoc.RootElement, rightDoc.RootElement, string.Empty, changes);
            var added = changes.Count(c => c.Kind == "added");
            var removed = changes.Count(c => c.Kind == "removed");
            var changed = changes.Count(c => c.Kind == "changed");
            return new JsonDiffResult
            {
                Success = true,
                Changes = changes,
                Summary = new JsonDiffSummary(added, removed, changed),
            };
        }
        finally
        {
            leftDoc.Dispose();
            rightDoc.Dispose();
        }
    }

    private static JsonDiffResult Failure(string message) => new() { Success = false, Error = message };

    private static bool TryRead(string path, string label, out string json, out string? error)
    {
        json = string.Empty;
        error = null;
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = $"The {label} JSON path is not valid.";
            return false;
        }
        if (!File.Exists(full))
        {
            error = $"The {label} JSON file was not found.";
            return false;
        }
        try
        {
            var info = new FileInfo(full);
            if (info.Length > MaxFileBytes)
            {
                error = $"The {label} JSON file exceeds the {MaxFileBytes / (1024 * 1024)} MiB bound.";
                return false;
            }
            json = File.ReadAllText(full, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
            return true;
        }
        catch (DecoderFallbackException)
        {
            error = $"The {label} JSON file is not valid UTF-8.";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"The {label} JSON file could not be read.";
            return false;
        }
    }

    private static void CompareElements(JsonElement left, JsonElement right, string path, List<JsonDiffChange> changes)
    {
        if (AreEqual(left, right))
            return;

        if (left.ValueKind == JsonValueKind.Object && right.ValueKind == JsonValueKind.Object)
        {
            var leftMap = ToDictionary(left);
            var rightMap = ToDictionary(right);
            var names = leftMap.Keys.Concat(rightMap.Keys).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);
            foreach (var name in names)
            {
                var childPath = AppendSegment(path, name);
                var hasLeft = leftMap.TryGetValue(name, out var leftValue);
                var hasRight = rightMap.TryGetValue(name, out var rightValue);
                if (hasLeft && !hasRight)
                    changes.Add(new JsonDiffChange(childPath, "removed", leftValue.GetRawText(), null));
                else if (!hasLeft && hasRight)
                    changes.Add(new JsonDiffChange(childPath, "added", null, rightValue.GetRawText()));
                else if (hasLeft && hasRight)
                    CompareElements(leftValue, rightValue, childPath, changes);
            }
            return;
        }

        if (left.ValueKind == JsonValueKind.Array && right.ValueKind == JsonValueKind.Array)
        {
            var leftLength = left.GetArrayLength();
            var rightLength = right.GetArrayLength();
            var common = Math.Min(leftLength, rightLength);
            for (var i = 0; i < common; i++)
                CompareElements(left[i], right[i], AppendSegment(path, i.ToString(CultureInfo.InvariantCulture)), changes);
            for (var i = common; i < leftLength; i++)
                changes.Add(new JsonDiffChange(AppendSegment(path, i.ToString(CultureInfo.InvariantCulture)), "removed", left[i].GetRawText(), null));
            for (var i = common; i < rightLength; i++)
                changes.Add(new JsonDiffChange(AppendSegment(path, i.ToString(CultureInfo.InvariantCulture)), "added", null, right[i].GetRawText()));
            return;
        }

        changes.Add(new JsonDiffChange(path, "changed", left.GetRawText(), right.GetRawText()));
    }

    private static SortedDictionary<string, JsonElement> ToDictionary(JsonElement element)
    {
        var result = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            result[property.Name] = property.Value;
        return result;
    }

    private static bool AreEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
            return false;
        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var leftMap = ToDictionary(left);
                var rightMap = ToDictionary(right);
                if (leftMap.Count != rightMap.Count) return false;
                foreach (var (name, value) in leftMap)
                {
                    if (!rightMap.TryGetValue(name, out var other) || !AreEqual(value, other))
                        return false;
                }
                return true;
            }
            case JsonValueKind.Array:
            {
                if (left.GetArrayLength() != right.GetArrayLength()) return false;
                using var leftEnum = left.EnumerateArray();
                using var rightEnum = right.EnumerateArray();
                while (leftEnum.MoveNext() && rightEnum.MoveNext())
                {
                    if (!AreEqual(leftEnum.Current, rightEnum.Current)) return false;
                }
                return true;
            }
            case JsonValueKind.String:
                return string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal);
            case JsonValueKind.Number:
                if (left.TryGetDecimal(out var leftDecimal) && right.TryGetDecimal(out var rightDecimal))
                    return leftDecimal == rightDecimal;
                if (left.TryGetDouble(out var leftDouble) && right.TryGetDouble(out var rightDouble))
                    return leftDouble.Equals(rightDouble);
                return string.Equals(left.GetRawText(), right.GetRawText(), StringComparison.Ordinal);
            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
                return true;
            default:
                return string.Equals(left.GetRawText(), right.GetRawText(), StringComparison.Ordinal);
        }
    }

    private static string AppendSegment(string path, string segment)
    {
        var escaped = segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
        return path + "/" + escaped;
    }
}
