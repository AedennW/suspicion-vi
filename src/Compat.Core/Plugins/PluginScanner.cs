using CompatLab.Core.Logging;

namespace CompatLab.Core.Plugins;

public sealed record PluginFileResult(
    string FileName,
    bool IsValid,
    string? Id,
    string? Name,
    string? Version,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

/// <summary>Result of validating every top-level *.json plugin manifest in one directory.</summary>
public sealed class PluginScanResult
{
    public string Directory { get; set; } = string.Empty;
    public string? Error { get; set; }
    public bool Truncated { get; set; }
    public List<PluginFileResult> Files { get; set; } = [];
    public int Total => Files.Count;
    public int Valid => Files.Count(f => f.IsValid);
    public int Invalid => Files.Count(f => !f.IsValid);
}

public static class PluginScanner
{
    public const int MaxFiles = 256;

    public static PluginScanResult Scan(string directory, string launcherVersion = AppInfo.Version)
    {
        var result = new PluginScanResult { Directory = directory ?? string.Empty };
        if (string.IsNullOrWhiteSpace(directory) || !System.IO.Directory.Exists(directory))
        {
            result.Error = "Plugin directory was not found.";
            return result;
        }

        var files = new List<string>();
        try
        {
            foreach (var path in System.IO.Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
            {
                if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)) continue;
                if (files.Count >= MaxFiles * 16)
                {
                    result.Truncated = true;
                    break;
                }
                files.Add(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.Error = "Plugin directory could not be read.";
            return result;
        }

        files.Sort((a, b) =>
        {
            var byName = StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a), Path.GetFileName(b));
            return byName != 0 ? byName : StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b));
        });
        if (files.Count > MaxFiles)
        {
            result.Truncated = true;
            files = files.Take(MaxFiles).ToList();
        }

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            string json;
            try
            {
                var info = new FileInfo(file);
                if (info.Length > PluginManifestValidator.MaxManifestBytes)
                {
                    result.Files.Add(new PluginFileResult(
                        fileName,
                        false,
                        null,
                        null,
                        null,
                        [$"Manifest exceeds the {PluginManifestValidator.MaxManifestBytes} byte limit."],
                        []));
                    continue;
                }
                json = File.ReadAllText(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Files.Add(new PluginFileResult(fileName, false, null, null, null, ["Manifest could not be read."], []));
                continue;
            }

            var validation = PluginManifestValidator.ValidateJson(json, launcherVersion);
            var manifest = validation.Manifest;
            result.Files.Add(new PluginFileResult(
                fileName,
                validation.IsValid,
                manifest?.Id,
                manifest?.Name,
                manifest?.Version,
                CleanMessages(validation.Errors),
                CleanMessages(validation.Warnings)));
        }

        return result;
    }

    private static IReadOnlyList<string> CleanMessages(IReadOnlyList<string> messages)
    {
        if (messages.Count == 0)
            return [];
        return messages.Select(message =>
        {
            var clean = LogRedactor.RedactText(message).Replace('\r', ' ').Replace('\n', ' ').Trim();
            return clean.Length <= 500 ? clean : clean[..500] + "…";
        }).ToList();
    }
}
