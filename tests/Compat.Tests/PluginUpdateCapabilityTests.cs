using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompatLab.Core;
using CompatLab.Core.Benchmarks;
using CompatLab.Core.Capabilities;
using CompatLab.Core.Compatibility;
using CompatLab.Core.Models;
using CompatLab.Core.Plugins;
using CompatLab.Core.Settings;
using CompatLab.Core.Targets;
using CompatLab.Core.Updates;

namespace CompatLab.Tests;

public static class PluginTests
{
    private const string ValidManifest = """
        {
          "schemaVersion": 1,
          "id": "compat.sample-plugin",
          "name": "Sample Plugin",
          "version": "1.0.0",
          "minLauncherVersion": "0.1.0",
          "description": "A synthetic manifest used only by validator tests.",
          "permissions": ["read-own-config"]
        }
        """;

    [Fact]
    public static void Validator_AcceptsSafeManifestButNeverRunsPlugins()
    {
        var result = PluginManifestValidator.ValidateJson(ValidManifest, AppInfo.Version);
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        Assert.NotNull(result.Manifest);
        Assert.Equal("compat.sample-plugin", result.Manifest!.Id);
        Assert.SequenceEqual(["read-own-config"], result.ApprovedSafePermissions);
        Assert.Equal(0, result.PendingElevatedPermissions.Count);
        Assert.Equal(0, result.ForbiddenPermissions.Count);
        Assert.False(result.RuntimeSupported);
        Assert.Contains("not implemented", result.RuntimeNote, StringComparison.OrdinalIgnoreCase);
        Assert.False(result.Warnings.Any(w => w.Contains("entryPoint", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public static void Validator_ElevatedPermissionsNeedApprovalAndWarn()
    {
        var manifest = ValidManifest.Replace("\"permissions\": [\"read-own-config\"]", "\"permissions\": [\"read-own-config\", \"network\"]", StringComparison.Ordinal);
        var result = PluginManifestValidator.ValidateJson(manifest, AppInfo.Version);
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        Assert.SequenceEqual(["read-own-config"], result.ApprovedSafePermissions);
        Assert.SequenceEqual(["network"], result.PendingElevatedPermissions);
        Assert.True(result.Warnings.Any(w => w.Contains("elevated", StringComparison.OrdinalIgnoreCase)));
        Assert.False(result.Warnings.Any(w => w.Contains("granted", StringComparison.OrdinalIgnoreCase) && !w.Contains("not granted", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public static void Validator_RejectsForbiddenAndUnknownPermissions()
    {
        var forbidden = PluginManifestValidator.ValidateJson(ValidManifest.Replace("read-own-config", "execute-shell", StringComparison.Ordinal), AppInfo.Version);
        Assert.False(forbidden.IsValid);
        Assert.SequenceEqual(["execute-shell"], forbidden.ForbiddenPermissions);
        Assert.Null(forbidden.Manifest);
        Assert.True(forbidden.Errors.Any(e => e.Contains("forbidden", StringComparison.OrdinalIgnoreCase)));

        var unknown = PluginManifestValidator.ValidateJson(ValidManifest.Replace("read-own-config", "mine-bitcoin", StringComparison.Ordinal), AppInfo.Version);
        Assert.False(unknown.IsValid);
        Assert.True(unknown.Errors.Any(e => e.Contains("Unknown permission", StringComparison.OrdinalIgnoreCase)));

        var duplicate = PluginManifestValidator.ValidateJson(ValidManifest.Replace("[\"read-own-config\"]", "[\"read-own-config\", \"read-own-config\"]", StringComparison.Ordinal), AppInfo.Version);
        Assert.False(duplicate.IsValid);
        Assert.True(duplicate.Errors.Any(e => e.Contains("more than once", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public static void Validator_RejectsEachStructuralErrorClass()
    {
        Assert.False(PluginManifestValidator.ValidateJson("", AppInfo.Version).IsValid);
        Assert.False(PluginManifestValidator.ValidateJson("{not json", AppInfo.Version).IsValid);
        Assert.False(PluginManifestValidator.ValidateJson("null", AppInfo.Version).IsValid);
        Assert.False(PluginManifestValidator.ValidateJson("[1,2,3]", AppInfo.Version).IsValid);

        var cases = new (string Name, string Json)[]
        {
            ("schema", ValidManifest.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal)),
            ("id-uppercase", ValidManifest.Replace("compat.sample-plugin", "Compat.Sample", StringComparison.Ordinal)),
            ("id-short", ValidManifest.Replace("compat.sample-plugin", "ab", StringComparison.Ordinal)),
            ("name-empty", ValidManifest.Replace("Sample Plugin", "", StringComparison.Ordinal)),
            ("name-long", ValidManifest.Replace("Sample Plugin", new string('n', 81), StringComparison.Ordinal)),
            ("version", ValidManifest.Replace("\"1.0.0\"", "\"1.0\"", StringComparison.Ordinal)),
            ("min-launcher-format", ValidManifest.Replace("\"minLauncherVersion\": \"0.1.0\"", "\"minLauncherVersion\": \"latest\"", StringComparison.Ordinal)),
            ("min-launcher-too-new", ValidManifest.Replace("\"minLauncherVersion\": \"0.1.0\"", "\"minLauncherVersion\": \"9.0.0\"", StringComparison.Ordinal)),
            ("description-missing", ValidManifest.Replace("\"description\": \"A synthetic manifest used only by validator tests.\",", string.Empty, StringComparison.Ordinal)),
            ("description-long", ValidManifest.Replace("A synthetic manifest used only by validator tests.", new string('d', 501), StringComparison.Ordinal)),
            ("entrypoint-traversal", ValidManifest.Replace("\"permissions\": [\"read-own-config\"]", "\"permissions\": [\"read-own-config\"], \"entryPoint\": \"..\\\\evil.dll\"", StringComparison.Ordinal)),
            ("entrypoint-not-dll", ValidManifest.Replace("\"permissions\": [\"read-own-config\"]", "\"permissions\": [\"read-own-config\"], \"entryPoint\": \"plugin.exe\"", StringComparison.Ordinal)),
            ("too-many-permissions", ValidManifest.Replace("\"read-own-config\"", string.Join(", ", Enumerable.Range(0, 17).Select(i => $"\"perm-{i}\"")), StringComparison.Ordinal)),
            ("empty-permission", ValidManifest.Replace("\"read-own-config\"", "\"read-own-config\", \" \"", StringComparison.Ordinal)),
        };
        foreach (var (name, json) in cases)
        {
            var result = PluginManifestValidator.ValidateJson(json, AppInfo.Version);
            Assert.False(result.IsValid, $"Case '{name}' should be rejected.");
            Assert.True(result.Errors.Count > 0, $"Case '{name}' should explain the error.");
        }

        var plainDll = PluginManifestValidator.ValidateJson(
            ValidManifest.Replace("\"permissions\": [\"read-own-config\"]", "\"permissions\": [\"read-own-config\"], \"entryPoint\": \"plugin.dll\"", StringComparison.Ordinal),
            AppInfo.Version);
        Assert.True(plainDll.IsValid, string.Join("; ", plainDll.Errors));
        Assert.True(plainDll.Warnings.Any(w => w.Contains("never loads", StringComparison.OrdinalIgnoreCase)));

        var tooBig = ValidManifest.Replace("\"permissions\": [\"read-own-config\"]", "\"permissions\": [\"read-own-config\"], \"padding\": \"" + new string('p', 70_000) + "\"", StringComparison.Ordinal);
        var sizeResult = PluginManifestValidator.ValidateJson(tooBig, AppInfo.Version);
        Assert.False(sizeResult.IsValid);
        Assert.True(sizeResult.Errors.Any(e => e.Contains("byte limit", StringComparison.OrdinalIgnoreCase)));
    }
}

public static class UpdateTests
{
    private static (string Path, byte[] Bytes, string Hash) Artifact(TestSandbox sandbox, string name, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var path = Path.Combine(sandbox.Paths.TempDir, name);
        File.WriteAllBytes(path, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return (path, bytes, hash);
    }

    private static string ManifestJson(string version, string sha, long size, string fileName = "artifact.bin", string channel = "experimental", string? url = "https://example.invalid/artifact.bin", int schema = 1, string releaseNotes = "Offline test release.")
    {
        var manifest = new UpdateManifest
        {
            SchemaVersion = schema,
            Version = version,
            Channel = channel,
            ReleaseNotes = releaseNotes,
            ArtifactFileName = fileName,
            Sha256 = sha,
            SizeBytes = size,
            PublishedUtc = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            ArtifactUrl = url,
        };
        return JsonSerializer.Serialize(manifest, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    [Fact]
    public static void Verifier_AcceptsExactlyMatchingOfflineArtifact()
    {
        using var sandbox = new TestSandbox();
        var (path, bytes, hash) = Artifact(sandbox, "artifact.bin", "compatlab-artifact-v2");
        var manifest = ManifestJson("0.2.0", hash, bytes.Length);
        var result = UpdateManifestVerifier.VerifyManifestAndArtifact(manifest, path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.Verified, result.Status);
        Assert.True(result.IsVerified);
        Assert.NotNull(result.Manifest);
        Assert.Equal("0.2.0", result.Manifest!.Version);
        Assert.Equal(hash, result.ComputedSha256);
        Assert.Equal(0, result.Issues.Count);
        Assert.Contains("Nothing was downloaded", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant());

        var prerelease = ManifestJson("0.2.0-beta.1", hash, bytes.Length);
        Assert.Equal(UpdateVerificationStatus.Verified, UpdateManifestVerifier.VerifyManifestAndArtifact(prerelease, path, AppInfo.Version).Status);
    }

    [Fact]
    public static void Verifier_ReportsNotNewerAndSchemaAndInvalidManifest()
    {
        using var sandbox = new TestSandbox();
        var (path, bytes, hash) = Artifact(sandbox, "artifact.bin", "payload");
        var same = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.1.0", hash, bytes.Length), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.NotNewer, same.Status);
        Assert.False(same.IsVerified);
        var older = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.0.9", hash, bytes.Length), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.NotNewer, older.Status);
        var equalPrerelease = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.1.0-beta", hash, bytes.Length), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.NotNewer, equalPrerelease.Status);

        var schema = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("9.0.0", hash, bytes.Length, schema: 2), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.UnsupportedSchema, schema.Status);
        Assert.Contains("schemaVersion", schema.Issues[0], StringComparison.OrdinalIgnoreCase);

        Assert.Equal(UpdateVerificationStatus.InvalidManifest, UpdateManifestVerifier.VerifyManifestAndArtifact("{oops", path, AppInfo.Version).Status);
        Assert.Equal(UpdateVerificationStatus.InvalidManifest, UpdateManifestVerifier.VerifyManifestAndArtifact("null", path, AppInfo.Version).Status);
        var notObject = UpdateManifestVerifier.VerifyManifestAndArtifact("[1,2,3]", path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.InvalidManifest, notObject.Status);

        var invalid = ManifestJson("1.0", "abc", 0, fileName: "../evil.exe", url: "http://insecure.example/x", releaseNotes: new string('r', 8001));
        var invalidResult = UpdateManifestVerifier.VerifyManifestAndArtifact(invalid, path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.InvalidManifest, invalidResult.Status);
        Assert.True(invalidResult.Issues.Count >= 6, string.Join(" | ", invalidResult.Issues));
        Assert.Contains("failed validation", invalidResult.Message, StringComparison.OrdinalIgnoreCase);

        var badCurrent = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", hash, bytes.Length), path, "not-semver");
        Assert.Equal(UpdateVerificationStatus.InvalidManifest, badCurrent.Status);

        var httpUrl = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", hash, bytes.Length, url: "http://example.invalid/a"), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.InvalidManifest, httpUrl.Status);

        var nullUrl = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", hash, bytes.Length, url: null), path, AppInfo.Version);
        Assert.True(nullUrl.IsVerified);
    }

    [Fact]
    public static void Verifier_ReportsMissingSizeAndHashMismatch()
    {
        using var sandbox = new TestSandbox();
        var (path, bytes, hash) = Artifact(sandbox, "artifact.bin", "payload-123");
        var valid = ManifestJson("0.2.0", hash, bytes.Length);

        var noArtifact = UpdateManifestVerifier.VerifyManifestAndArtifact(valid, null, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.ArtifactMissing, noArtifact.Status);
        Assert.Contains("no local artifact", noArtifact.Message, StringComparison.OrdinalIgnoreCase);

        var emptyArtifact = UpdateManifestVerifier.VerifyManifestAndArtifact(valid, "  ", AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.ArtifactMissing, emptyArtifact.Status);

        var missing = UpdateManifestVerifier.VerifyManifestAndArtifact(valid, Path.Combine(sandbox.Paths.TempDir, "missing.bin"), AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.ArtifactMissing, missing.Status);
        Assert.Contains("was not found", missing.Message, StringComparison.OrdinalIgnoreCase);

        var wrongSize = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", hash, bytes.Length + 1), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.SizeMismatch, wrongSize.Status);

        var wrongHash = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", new string('0', 64), bytes.Length), path, AppInfo.Version);
        Assert.Equal(UpdateVerificationStatus.HashMismatch, wrongHash.Status);
        Assert.False(wrongHash.IsVerified);
        Assert.Contains("not staged or executed", wrongHash.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(wrongHash.Issues[0].Contains("expected ", StringComparison.Ordinal) && wrongHash.Issues[0].Contains("got " + hash, StringComparison.Ordinal));
        Assert.Equal(hash, wrongHash.ComputedSha256);

        Assert.SequenceEqual(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public static void Stage_CopiesVerifiedArtifactOnceAndRefusesEverythingElse()
    {
        using var sandbox = new TestSandbox();
        var (path, bytes, hash) = Artifact(sandbox, "artifact.bin", "stage-me");
        var verified = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", hash, bytes.Length), path, AppInfo.Version);
        Assert.True(verified.IsVerified);

        var staged = UpdateManifestVerifier.Stage(verified, path, sandbox.Paths, sandbox.Guard);
        Assert.True(staged.Success, staged.Message);
        Assert.NotNull(staged.StagedPath);
        Assert.Contains(Path.Combine("artifacts", "updates", "0.2.0"), staged.StagedPath);
        Assert.Equal("artifact.bin", Path.GetFileName(staged.StagedPath));
        Assert.SequenceEqual(bytes, File.ReadAllBytes(staged.StagedPath!));
        Assert.Equal(0, Directory.EnumerateFiles(Path.GetDirectoryName(staged.StagedPath!)!, "*.partial").Count());

        var again = UpdateManifestVerifier.Stage(verified, path, sandbox.Paths, sandbox.Guard);
        Assert.True(again.Success);
        Assert.Contains("already staged", again.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(staged.StagedPath, again.StagedPath);

        var tampered = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", new string('1', 64), bytes.Length), path, AppInfo.Version);
        Assert.False(tampered.IsVerified);
        var refused = UpdateManifestVerifier.Stage(tampered, path, sandbox.Paths, sandbox.Guard);
        Assert.False(refused.Success);
        Assert.Contains("Only a verified", refused.Message, StringComparison.OrdinalIgnoreCase);

        var otherBytes = Encoding.UTF8.GetBytes("different-file");
        var (otherPath, _, otherHash) = Artifact(sandbox, "other.bin", "different-file");
        var otherVerified = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.2.0", otherHash, otherBytes.Length), otherPath, AppInfo.Version);
        Assert.True(otherVerified.IsVerified);
        var collision = UpdateManifestVerifier.Stage(otherVerified, otherPath, sandbox.Paths, sandbox.Guard);
        Assert.False(collision.Success);
        Assert.Contains("different file already exists", collision.Message, StringComparison.OrdinalIgnoreCase);
        Assert.SequenceEqual(bytes, File.ReadAllBytes(staged.StagedPath!));
    }

    [Fact]
    public static void Stage_RehashesCopyAndDeletesPartialOnMidFlightTamper()
    {
        using var sandbox = new TestSandbox();
        var (path, bytes, hash) = Artifact(sandbox, "artifact.bin", "original-content");
        var verified = UpdateManifestVerifier.VerifyManifestAndArtifact(ManifestJson("0.3.0", hash, bytes.Length), path, AppInfo.Version);
        Assert.True(verified.IsVerified);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("modified-content"));
        Assert.Equal(bytes.Length, new FileInfo(path).Length);

        var staged = UpdateManifestVerifier.Stage(verified, path, sandbox.Paths, sandbox.Guard);
        Assert.False(staged.Success);
        Assert.Contains("hash", staged.Message, StringComparison.OrdinalIgnoreCase);
        var folder = Path.Combine(sandbox.Paths.ArtifactsDir, "updates", "0.3.0");
        Assert.False(File.Exists(Path.Combine(folder, "artifact.bin")));
        Assert.Equal(0, Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Count() : 0);
    }
}

public static class CapabilityAndCompatibilityTests
{
    [Fact]
    public static void FrameGenerationPolicy_ExposesOffOnlyAndNeverClaimsGeneratedFramesAreNative()
    {
        Assert.True(FrameGenerationPolicy.IsExposed("off"));
        Assert.False(FrameGenerationPolicy.IsExposed("2x"));
        Assert.False(FrameGenerationPolicy.IsExposed("3x"));
        Assert.False(FrameGenerationPolicy.IsExposed("4x"));
        Assert.False(FrameGenerationPolicy.IsExposed("8x"));
        Assert.Equal(FeatureStatus.Implemented, FrameGenerationPolicy.Modes.Single(m => m.Mode == "off").Status);
        foreach (var mode in new[] { "2x", "3x", "4x" })
        {
            var info = FrameGenerationPolicy.Modes.Single(m => m.Mode == mode);
            Assert.Equal(FeatureStatus.Unsupported, info.Status);
            Assert.False(info.ExposedInUi);
        }
        Assert.Equal("native frames", FrameGenerationPolicy.FrameAccountingLabel("off"));
        var generated = FrameGenerationPolicy.FrameAccountingLabel("2x");
        Assert.Contains("generated", generated, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unsupported", generated, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("native", generated, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("compat-scene-v1", BenchmarkSchema.SceneId);
    }

    [Fact]
    public static void UpscalePolicy_OnlyNativeIsImplemented()
    {
        Assert.Equal(FeatureStatus.Implemented, UpscalePolicy.Modes.Single(m => m.Mode == "native").Status);
        foreach (var mode in new[] { "dlss", "fsr", "xess" })
        {
            var info = UpscalePolicy.Modes.Single(m => m.Mode == mode);
            Assert.Equal(FeatureStatus.Unsupported, info.Status);
            Assert.Contains("No licensed", info.Explanation, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public static void CapabilityEvaluator_GatesOnEvidenceNotGpuNames()
    {
        var hardware = Synthetic.Hardware();
        var present = CapabilityEvaluator.Evaluate(hardware, testbedBinaryPresent: true);
        var absent = CapabilityEvaluator.Evaluate(hardware, testbedBinaryPresent: false);
        Assert.Equal(13, present.Count);
        Assert.All(present, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Id));
            Assert.False(string.IsNullOrWhiteSpace(c.Title));
            Assert.False(string.IsNullOrWhiteSpace(c.Summary));
            Assert.False(string.IsNullOrWhiteSpace(c.Evidence));
        });
        Assert.Equal(present.Count, present.Select(c => c.Id).Distinct().Count());

        CapabilityResult Cap(IReadOnlyList<CapabilityResult> list, string id) => list.Single(c => c.Id == id);
        Assert.Equal(FeatureStatus.Implemented, Cap(present, "graphics.d3d12").Status);
        Assert.Equal(FeatureStatus.Experimental, Cap(present, "graphics.d3d12.testbed").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(absent, "graphics.d3d12.testbed").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "graphics.framegen").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "graphics.upscaling").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "graphics.vulkan").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "graphics.vulkan.discovery").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "plugins.runtime").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "updates.online").Status);
        Assert.Equal(FeatureStatus.Unsupported, Cap(present, "compat.game_launch").Status);
        Assert.Equal(FeatureStatus.Implemented, Cap(present, "target.metadata").Status);
        Assert.Equal(FeatureStatus.Implemented, Cap(present, "os.windows").Status);

        var failedDevice = CapabilityEvaluator.Evaluate(Synthetic.Hardware(d3d12Device: false), testbedBinaryPresent: false);
        Assert.Equal(FeatureStatus.Unsupported, Cap(failedDevice, "graphics.d3d12").Status);
        var unknownDevice = CapabilityEvaluator.Evaluate(Synthetic.Hardware(d3d12Device: null), testbedBinaryPresent: false);
        Assert.Equal(FeatureStatus.Unknown, Cap(unknownDevice, "graphics.d3d12").Status);
        var noDisplay = CapabilityEvaluator.Evaluate(Synthetic.Hardware(displays: 0), testbedBinaryPresent: false);
        Assert.Equal(FeatureStatus.Unknown, Cap(noDisplay, "display.enumeration").Status);
    }

    [Fact]
    public static void CompatibilityEvaluator_IsTruthfulAboutUnsupportedAndReadyStates()
    {
        var hardware = Synthetic.Hardware();
        var settings = AppSettings.CreateDefault();
        var missingTarget = TargetValidator.Validate(null, false);
        var missing = CompatibilityEvaluator.Evaluate(hardware, settings, [], missingTarget, testbedPresent: false, testbedVerifiedThisSession: false);
        Assert.Equal(StatusIndicator.Experimental, missing.OverallStatus);
        Assert.Contains("no target selected", missing.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(6, missing.Checks.Count);
        Assert.All(missing.Checks, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Title));
            Assert.False(string.IsNullOrWhiteSpace(c.Message));
            Assert.False(string.IsNullOrWhiteSpace(c.Detail));
        });
        Assert.Equal(StatusIndicator.Unsupported, missing.Checks.Single(c => c.Id == "compat.launch").Status);
        Assert.Equal(StatusIndicator.Unsupported, missing.Checks.Single(c => c.Id == "compat.upscaling").Status);
        Assert.Equal(StatusIndicator.Ready, missing.Checks.Single(c => c.Id == "d3d12").Status);
        Assert.Equal(StatusIndicator.Missing, missing.Checks.Single(c => c.Id == "testbed").Status);
        Assert.Equal(StatusIndicator.Missing, missing.Checks.Single(c => c.Id == "target").Status);

        using var sandbox = new TestSandbox();
        var targetFolder = Path.Combine(sandbox.Root, "targets", "selftest-ready");
        Directory.CreateDirectory(targetFolder);
        File.WriteAllText(Path.Combine(targetFolder, TargetValidator.SelfTestMarker), "selftest");
        var readyTarget = TargetValidator.Validate(targetFolder, true);
        Assert.True(readyTarget.IsSelectable);
        var ready = CompatibilityEvaluator.Evaluate(hardware, settings, [], readyTarget, testbedPresent: true, testbedVerifiedThisSession: true);
        Assert.Equal(StatusIndicator.Experimental, ready.OverallStatus);
        Assert.Contains("game launch is unsupported", ready.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(StatusIndicator.Ready, ready.Checks.Single(c => c.Id == "testbed").Status);
        Assert.Equal(StatusIndicator.Ready, ready.Checks.Single(c => c.Id == "target").Status);
        Assert.Contains("Unsupported", ready.Detail, StringComparison.OrdinalIgnoreCase);

        var presentUnverified = CompatibilityEvaluator.Evaluate(hardware, settings, [], readyTarget, testbedPresent: true, testbedVerifiedThisSession: false);
        Assert.Equal(StatusIndicator.Experimental, presentUnverified.Checks.Single(c => c.Id == "testbed").Status);

        var configError = new SettingsIssue("graphics.frameCapFps", SettingsSeverity.Error, "frameCapFps must be 0 or between 30 and 240.");
        var broken = CompatibilityEvaluator.Evaluate(hardware, settings, [configError], readyTarget, testbedPresent: true, testbedVerifiedThisSession: true);
        Assert.Equal(StatusIndicator.NeedsAttention, broken.OverallStatus);
        Assert.Equal(StatusIndicator.NeedsAttention, broken.Checks.Single(c => c.Id == "config").Status);
        Assert.Contains("frameCapFps", broken.Checks.Single(c => c.Id == "config").Detail, StringComparison.Ordinal);

        var warningOnly = CompatibilityEvaluator.Evaluate(hardware, settings, [new SettingsIssue("general.startPage", SettingsSeverity.Warning, "normalized")], readyTarget, testbedPresent: true, testbedVerifiedThisSession: true);
        Assert.Equal(StatusIndicator.NeedsAttention, warningOnly.Checks.Single(c => c.Id == "config").Status);
        Assert.Equal(StatusIndicator.Experimental, warningOnly.OverallStatus);

        var badTarget = TargetValidator.Validate("C:\\", true);
        var attention = CompatibilityEvaluator.Evaluate(hardware, settings, [], badTarget, testbedPresent: true, testbedVerifiedThisSession: true);
        Assert.Contains("needs attention", attention.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(StatusIndicator.Unsupported, attention.Checks.Single(c => c.Id == "target").Status);

        var d3dFailed = CompatibilityEvaluator.Evaluate(Synthetic.Hardware(d3d12Device: false), settings, [], readyTarget, testbedPresent: true, testbedVerifiedThisSession: true);
        Assert.Equal(StatusIndicator.Unsupported, d3dFailed.Checks.Single(c => c.Id == "d3d12").Status);
    }
}

public static class NavigationTests
{
    [Fact]
    public static void Pages_CoverAllSettingsPagesWithUniqueIdsAndShortcuts()
    {
        var pages = NavigationModel.Pages;
        Assert.Equal(10, pages.Count);
        Assert.Equal(10, pages.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.SequenceEqual(SettingsValidator.KnownPages.OrderBy(p => p), pages.Select(p => p.Id).OrderBy(p => p));
        var shortcuts = pages.Select(p => p.ShortcutNumber).ToList();
        Assert.All(shortcuts, s => Assert.True(s is >= 0 and <= 9));
        Assert.Equal(10, shortcuts.Distinct().Count());
        Assert.True(shortcuts.Contains(0));
        for (var i = 0; i < pages.Count; i++) Assert.Equal(i, NavigationModel.IndexOf(pages[i].Id));
        Assert.Equal(0, NavigationModel.IndexOf("OVERVIEW"));
        Assert.Equal(-1, NavigationModel.IndexOf("missing"));
        Assert.Equal(-1, NavigationModel.IndexOf(null));
    }

    [Fact]
    public static void State_SelectsByShortcutAndWraps()
    {
        var state = new NavigationState(NavigationModel.Pages);
        Assert.Equal(0, state.CurrentIndex);
        Assert.Equal("overview", state.CurrentPage.Id);

        state.MovePrevious();
        Assert.Equal("settings", state.CurrentPage.Id);
        state.MoveNext();
        Assert.Equal("overview", state.CurrentPage.Id);

        Assert.True(state.ActivateShortcut(0));
        Assert.Equal("settings", state.CurrentPage.Id);
        Assert.True(state.ActivateShortcut(7));
        Assert.Equal("logs", state.CurrentPage.Id);
        Assert.False(state.ActivateShortcut(42));
        Assert.Equal("logs", state.CurrentPage.Id);

        Assert.True(state.Select("Benchmarks"));
        Assert.Equal("benchmarks", state.CurrentPage.Id);
        Assert.False(state.Select("nope"));
        Assert.Equal("benchmarks", state.CurrentPage.Id);
    }

    [Fact]
    public static void State_GuardsEmptyAndOutOfRangeInitialIndex()
    {
        Assert.Throws<ArgumentException>(() => new NavigationState([]));
        var clampedHigh = new NavigationState(NavigationModel.Pages, 99);
        Assert.Equal(9, clampedHigh.CurrentIndex);
        var clampedLow = new NavigationState(NavigationModel.Pages, -5);
        Assert.Equal(0, clampedLow.CurrentIndex);
    }
}
