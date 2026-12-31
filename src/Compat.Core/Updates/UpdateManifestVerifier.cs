using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompatLab.Core.Models;
using CompatLab.Core.Workspace;

namespace CompatLab.Core.Updates;

public sealed class UpdateManifest
{
    public int SchemaVersion { get; set; }
    public string Version { get; set; } = string.Empty;
    public string Channel { get; set; } = "experimental";
    public string ReleaseNotes { get; set; } = string.Empty;
    public string ArtifactFileName { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTimeOffset PublishedUtc { get; set; }
    public string? ArtifactUrl { get; set; }
}

public enum UpdateVerificationStatus
{
    Verified,
    NotNewer,
    InvalidManifest,
    ArtifactMissing,
    HashMismatch,
    SizeMismatch,
    UnsupportedSchema,
}

public sealed record UpdateVerificationResult(
    UpdateVerificationStatus Status,
    bool IsVerified,
    string Message,
    UpdateManifest? Manifest,
    IReadOnlyList<string> Issues,
    string? ComputedSha256);

public sealed record UpdateStageResult(bool Success, string? StagedPath, string Message);

/// <summary>
/// Offline-only update metadata verification. No network client exists in this application.
/// Online update checking is unsupported; a manifest's URL is never fetched.
/// </summary>
public static partial class UpdateManifestVerifier
{
    public const int CurrentSchemaVersion = 1;
    public const long MaxArtifactBytes = 512L * 1024 * 1024;

    [GeneratedRegex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SemverPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex ArtifactNamePattern();

    public static UpdateVerificationResult VerifyManifestAndArtifact(string manifestJson, string? artifactPath, string currentVersion)
    {
        var issues = new List<string>();
        UpdateManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<UpdateManifest>(manifestJson, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        }
        catch (JsonException ex)
        {
            return new(UpdateVerificationStatus.InvalidManifest, false, $"Update manifest is not valid JSON: {ex.Message}", null, ["Invalid JSON."], null);
        }
        if (manifest is null)
            return new(UpdateVerificationStatus.InvalidManifest, false, "Update manifest root must be a JSON object.", null, ["Empty manifest."], null);

        if (manifest.SchemaVersion != CurrentSchemaVersion)
            return new(UpdateVerificationStatus.UnsupportedSchema, false, $"Unsupported update manifest schemaVersion {manifest.SchemaVersion}; expected {CurrentSchemaVersion}.", manifest, [$"schemaVersion={manifest.SchemaVersion}"], null);

        Version? newVersion = null;
        Version? currentParsed = null;
        if (!SemverPattern().IsMatch(manifest.Version) || !Version.TryParse(StripPrerelease(manifest.Version), out newVersion))
            issues.Add("version must be semantic version format.");
        if (!SemverPattern().IsMatch(currentVersion) || !Version.TryParse(StripPrerelease(currentVersion), out currentParsed))
            issues.Add("Current application version is not semantic version format.");
        if (!ArtifactNamePattern().IsMatch(manifest.ArtifactFileName) || manifest.ArtifactFileName.Contains("..", StringComparison.Ordinal))
            issues.Add("artifactFileName must be a plain file name with no directories or traversal.");
        if (!Sha256Pattern().IsMatch(manifest.Sha256))
            issues.Add("sha256 must be exactly 64 hexadecimal characters.");
        if (manifest.SizeBytes is <= 0 or > MaxArtifactBytes)
            issues.Add($"sizeBytes must be between 1 and {MaxArtifactBytes}.");
        if (manifest.ArtifactUrl is not null && !manifest.ArtifactUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            issues.Add("artifactUrl, if present, must use https. It is never fetched by this offline application.");
        if (manifest.ReleaseNotes.Length > 8000)
            issues.Add("releaseNotes exceeds 8000 characters.");
        if (issues.Count > 0)
            return new(UpdateVerificationStatus.InvalidManifest, false, "Update manifest failed validation: " + string.Join(" ", issues), manifest, issues, null);

        if (newVersion is null || currentParsed is null)
            return new(UpdateVerificationStatus.InvalidManifest, false, "Update manifest version comparison failed.", manifest, issues, null);
        if (newVersion <= currentParsed)
            return new(UpdateVerificationStatus.NotNewer, false, $"Manifest version {manifest.Version} is not newer than the installed version {currentVersion}.", manifest, [], null);

        if (string.IsNullOrWhiteSpace(artifactPath))
            return new(UpdateVerificationStatus.ArtifactMissing, false, "Manifest metadata is valid, but no local artifact was supplied for hash verification.", manifest, ["No artifact selected."], null);
        if (!File.Exists(artifactPath))
            return new(UpdateVerificationStatus.ArtifactMissing, false, "Selected update artifact was not found.", manifest, ["Artifact path does not exist."], null);

        try
        {
            var info = new FileInfo(artifactPath);
            if (info.Length > MaxArtifactBytes)
                return new(UpdateVerificationStatus.SizeMismatch, false, "Artifact exceeds the 512 MiB verification cap.", manifest, ["Too large."], null);
            if (info.Length != manifest.SizeBytes)
                return new(UpdateVerificationStatus.SizeMismatch, false, $"Artifact size {info.Length} bytes does not match manifest size {manifest.SizeBytes} bytes.", manifest, [$"size {info.Length} != {manifest.SizeBytes}"], null);

            using var stream = new FileStream(artifactPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (!string.Equals(hash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                return new(UpdateVerificationStatus.HashMismatch, false, "Artifact SHA-256 does not match the manifest. The file was not staged or executed.", manifest, [$"expected {manifest.Sha256.ToLowerInvariant()}, got {hash}"], hash);

            return new(UpdateVerificationStatus.Verified, true,
                $"Verified version {manifest.Version} ({manifest.Channel}); size and SHA-256 match. Nothing was downloaded or executed.",
                manifest, [], hash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(UpdateVerificationStatus.ArtifactMissing, false, "Artifact could not be read for verification: " + ex.Message, manifest, ["Read failure."], null);
        }
    }

    /// <summary>Copies a verified artifact into artifacts/updates/&lt;version&gt;/ without overwriting anything.</summary>
    public static UpdateStageResult Stage(UpdateVerificationResult verification, string artifactPath, WorkspacePaths paths, IPathGuard guard)
    {
        if (!verification.IsVerified || verification.Manifest is null)
            return new(false, null, "Only a verified update artifact can be staged.");

        var manifest = verification.Manifest;
        var versionFolder = new string(manifest.Version.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-').ToArray());
        if (versionFolder.Length == 0 || versionFolder.Contains("..", StringComparison.Ordinal))
            return new(false, null, "Update version is not a safe folder name.");

        var folder = Path.Combine(paths.ArtifactsDir, "updates", versionFolder);
        if (!guard.ValidateUnderRoot(folder, allowRoot: false).IsValid)
            return new(false, null, "Update staging folder resolves outside the project workspace.");
        var destination = Path.Combine(folder, manifest.ArtifactFileName);
        if (!guard.ValidateUnderRoot(destination, allowRoot: false).IsValid)
            return new(false, null, "Update destination resolves outside the project workspace.");

        try
        {
            Directory.CreateDirectory(folder);
            if (File.Exists(destination))
            {
                using var existing = File.OpenRead(destination);
                var existingHash = Convert.ToHexString(SHA256.HashData(existing)).ToLowerInvariant();
                if (string.Equals(existingHash, manifest.Sha256, StringComparison.OrdinalIgnoreCase) && new FileInfo(destination).Length == manifest.SizeBytes)
                    return new(true, destination, "Identical verified artifact is already staged; existing copy kept.");
                return new(false, null, "A different file already exists at the staging destination. Nothing was overwritten.");
            }

            var temp = destination + ".partial-" + Guid.NewGuid().ToString("N");
            File.Copy(artifactPath, temp, overwrite: false);
            bool hashMatches;
            using (var check = File.OpenRead(temp))
            {
                var hash = Convert.ToHexString(SHA256.HashData(check)).ToLowerInvariant();
                hashMatches = string.Equals(hash, manifest.Sha256, StringComparison.OrdinalIgnoreCase);
            }
            // Close the read handle before removing a tampered partial copy; Windows
            // refuses to delete a file while another handle is still open.
            if (!hashMatches)
            {
                File.Delete(temp);
                return new(false, null, "Staged copy failed hash verification and was removed.");
            }
            File.Move(temp, destination);
            return new(true, destination, "Verified artifact staged. Automatic installation is not implemented; previous versions remain untouched.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, null, "Update staging failed: " + ex.Message);
        }
    }

    private static string StripPrerelease(string version)
    {
        var dash = version.IndexOf('-');
        return dash >= 0 ? version[..dash] : version;
    }
}
