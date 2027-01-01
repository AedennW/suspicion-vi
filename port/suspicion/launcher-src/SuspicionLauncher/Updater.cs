using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

internal enum UpdateState
{
    Disabled,
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Verifying,
    Ready,
    Installing,
    Failed,
}

internal sealed record UpdateAsset(string Name, long Size, string Url);

internal sealed record UpdateInfo(string Version, string Tag, UpdateAsset Zip, UpdateAsset ShaAsset, UpdateAsset SumsAsset, string Sha256);

/// <summary>Total is 0 when the server did not report a size.</summary>
internal sealed record UpdateProgress(long Received, long Total, double BytesPerSecond);

internal sealed record UpdateCheck(bool Ok, bool Available, UpdateInfo? Info, UpdateState State, string Message, string? ETag);

internal sealed record UpdateCacheEntry(string? ETag, DateTime CheckedUtc, UpdateInfo Info);

/// <summary>
/// In-app auto-updater core (design logs\auto-updater-design.md rev 3): GitHub release feed check with cache/ETag,
/// semver compare, asset selection, checksum agreement, streamed download, SHA-256 verify, verified extraction
/// and the detached swap helper.
/// </summary>
internal static class Updater
{
    public const string Repo = "AedennW/suspicion-vi";
    public const string FeedUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
    public const string VersionFileName = "VERSION";

    public const long MaxZipBytes = 4L * 1024 * 1024 * 1024;
    public const long MaxExtractedBytes = 4L * 1024 * 1024 * 1024;
    public const int FeedCapBytes = 1024 * 1024;
    public const int ShaCapBytes = 4 * 1024;
    public const int SumsCapBytes = 256 * 1024;
    private const int FeedTimeoutSeconds = 15;
    private const int StallTimeoutSeconds = 60;
    private const long MinInstallDriveFreeBytes = 4L * 1024 * 1024 * 1024;
    private const long StoreExtraFreeBytes = 256L * 1024 * 1024;
    private const int HelperWaitSeconds = 60;
    private const string ZipAssetPattern = @"^SuspicionVI-.+-win-x64\.zip$";

    private const string UserAgentValue = "SuspicionVI/" + Brand.Version + " (+https://github.com/" + Repo + ")";

    internal static string LastApplyMessage { get; private set; } = string.Empty;

    private static readonly Regex ZipAssetRx = new(ZipAssetPattern, RegexOptions.Compiled);
    private static readonly Regex ShaHexRx = new("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);
    private static readonly Regex VersionDirRx = new(@"^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$", RegexOptions.Compiled);

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        AutomaticDecompression = DecompressionMethods.All,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static readonly JsonSerializerOptions CacheWriteJson = new(LauncherJson.Camel);
    private static readonly JsonSerializerOptions ReadJson = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    // ---------- paths / environment ----------

    public static string UpdatesDir(LauncherPaths paths)
    {
        var env = Environment.GetEnvironmentVariable("SUSPICION_UPDATE_DIR");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env.Trim());
        return paths.UpdatesDir;
    }

    public static string InstallDir()
    {
        var baseDir = (AppContext.BaseDirectory ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrWhiteSpace(baseDir))
            return Path.GetFullPath(baseDir);
        var exe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exe))
            return Path.GetDirectoryName(Path.GetFullPath(exe))!;
        return Directory.GetCurrentDirectory();
    }

    private static string? EnvText(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    }

    private static bool IsFeedOffValue(string value) =>
        value.Equals("off", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("none", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("0", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("disabled", StringComparison.OrdinalIgnoreCase);

    public static bool IsDisabledByEnv(out string reason)
    {
        var disable = EnvText("SUSPICION_UPDATE_DISABLE");
        if (disable is not null && (disable == "1" || disable.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            disable.Equals("yes", StringComparison.OrdinalIgnoreCase) || disable.Equals("on", StringComparison.OrdinalIgnoreCase)))
        {
            reason = "Updates are disabled.";
            return true;
        }
        var feed = EnvText("SUSPICION_UPDATE_FEED");
        if (feed is not null && IsFeedOffValue(feed))
        {
            reason = "Updates are disabled.";
            return true;
        }
        reason = string.Empty;
        return false;
    }

    /// <summary>Feed source: SUSPICION_UPDATE_FEED (http(s) URL or local JSON path) or the fixed GitHub latest feed.</summary>
    public static string? FeedSource()
    {
        var feed = EnvText("SUSPICION_UPDATE_FEED");
        if (feed is null)
            return FeedUrl;
        if (IsFeedOffValue(feed))
            return null;
        if (feed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            feed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return feed;
        if (feed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try { return new Uri(feed).LocalPath; }
            catch (UriFormatException) { return feed; }
        }
        return Path.GetFullPath(feed);
    }

    private static bool IsHttpSource(string source) =>
        source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static string LocalPathOf(string source) =>
        source.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ? new Uri(source).LocalPath : source;

    public static bool IsReleaseInstall(string dir, out string installedVersion)
    {
        installedVersion = string.Empty;
        if (string.IsNullOrWhiteSpace(dir))
            return false;
        try
        {
            var full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var versionFile = Path.Combine(full, VersionFileName);
            if (!File.Exists(versionFile) ||
                !File.Exists(Path.Combine(full, "SuspicionVI.exe")) ||
                !File.Exists(Path.Combine(full, "SuspicionLauncher.exe")))
                return false;
            installedVersion = File.ReadAllText(versionFile).Trim();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Probes the install folder's parent the same way the swap helper will. The launcher checks this before
    /// closing so a read-only install is reported in the window instead of failing after the window is gone.
    /// </summary>
    public static bool IsInstallParentWritable(string installDir)
    {
        try
        {
            var full = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = Path.GetDirectoryName(full);
            if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
                return false;
            var probe = Path.Combine(parent, ".suspicion-write-test");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    public static string CurrentVersion(string? installDir = null)
    {
        var dir = installDir ?? InstallDir();
        if (IsReleaseInstall(dir, out var installed) && !string.IsNullOrWhiteSpace(installed))
            return installed;
        return Brand.Version;
    }

    // ---------- semver ----------

    private static (int Major, int Minor, int Patch, string Pre) ParseSemver(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("Version is empty.");
        var s = text.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            s = s[1..];
        var plus = s.IndexOf('+');
        if (plus >= 0)
            s = s[..plus];
        var pre = string.Empty;
        var dash = s.IndexOf('-');
        if (dash >= 0)
        {
            pre = s[(dash + 1)..];
            s = s[..dash];
            if (pre.Length == 0)
                throw new FormatException("Version prerelease is empty: " + text);
        }
        var parts = s.Split('.');
        if (parts.Length != 3)
            throw new FormatException("Version is not major.minor.patch: " + text);
        var nums = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (parts[i].Length == 0 || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out nums[i]))
                throw new FormatException("Version is not major.minor.patch: " + text);
        }
        return (nums[0], nums[1], nums[2], pre);
    }

    public static int CompareVersions(string a, string b)
    {
        var pa = ParseSemver(a);
        var pb = ParseSemver(b);
        var c = pa.Major.CompareTo(pb.Major);
        if (c != 0) return c;
        c = pa.Minor.CompareTo(pb.Minor);
        if (c != 0) return c;
        c = pa.Patch.CompareTo(pb.Patch);
        if (c != 0) return c;
        if (pa.Pre.Length == 0 && pb.Pre.Length == 0) return 0;
        if (pa.Pre.Length == 0) return 1;
        if (pb.Pre.Length == 0) return -1;
        return ComparePrerelease(pa.Pre, pb.Pre);
    }

    /// <summary>Semver prerelease precedence: dot-separated identifiers, numeric compared numerically,
    /// numeric before alphanumeric, shorter list first.</summary>
    private static int ComparePrerelease(string a, string b)
    {
        var pa = a.Split('.');
        var pb = b.Split('.');
        var n = Math.Min(pa.Length, pb.Length);
        for (var i = 0; i < n; i++)
        {
            var x = pa[i];
            var y = pb[i];
            if (x == y) continue;
            var xn = int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var xi);
            var yn = int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var yi);
            if (xn && yn) return xi.CompareTo(yi);
            if (xn) return -1;
            if (yn) return 1;
            return string.CompareOrdinal(x, y);
        }
        return pa.Length.CompareTo(pb.Length);
    }

    public static bool IsNewer(string latestVersion, string currentVersion) =>
        CompareVersions(latestVersion, currentVersion) > 0;

    private static string NormalizeVersion(string tag)
    {
        var s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            s = s[1..];
        return s;
    }

    private static void ValidateVersionDirText(string version)
    {
        if (string.IsNullOrWhiteSpace(version) || !VersionDirRx.IsMatch(version) || version.Contains("..", StringComparison.Ordinal))
            throw new FormatException("Version is not safe for a staging folder: " + version);
    }

    // ---------- check ----------

    private static UpdateCheck Fail(UpdateState state, string message) =>
        new(false, false, null, state, message, null);

    private static UpdateCheck Fail(string message) => Fail(UpdateState.Failed, message);

    private static void ApplyFeedHeaders(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentValue);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
    }

    private static void ApplyAssetHeaders(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentValue);
    }

    public static async Task<UpdateCheck> CheckAsync(string currentVersion, UpdateCacheEntry? cache, CancellationToken ct)
    {
        if (IsDisabledByEnv(out var disabledReason))
            return Fail(UpdateState.Disabled, disabledReason);
        var source = FeedSource();
        if (source is null)
            return Fail(UpdateState.Disabled, "Updates are disabled.");
        if (!TryParseCurrent(currentVersion, out _))
            return Fail($"Current version isn't a version: {currentVersion}");

        var isLocal = !IsHttpSource(source);
        var feedDir = isLocal ? Path.GetDirectoryName(Path.GetFullPath(LocalPathOf(source))) : null;
        string body;
        string? etag = null;

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(FeedTimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        var token = linked.Token;
        try
        {
            if (isLocal)
            {
                var path = Path.GetFullPath(LocalPathOf(source));
                if (!File.Exists(path))
                    return Fail($"Couldn't reach GitHub — check your connection.");
                var info = new FileInfo(path);
                if (info.Length > FeedCapBytes)
                    return Fail("GitHub returned an unexpected release feed.");
                body = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
            }
            else
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, source);
                ApplyFeedHeaders(req);
                if (cache?.ETag is { Length: > 0 } cachedTag)
                    req.Headers.TryAddWithoutValidation("If-None-Match", cachedTag);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                var code = (int)resp.StatusCode;
                if (code == 304)
                {
                    if (cache?.Info is not null)
                    {
                        var etagVal = resp.Headers.ETag?.ToString() ?? cache.ETag;
                        return BuildCheckFromInfo(cache.Info, currentVersion, etagVal, ct);
                    }
                    return Fail("GitHub returned an unexpected release feed.");
                }
                if (!resp.IsSuccessStatusCode)
                    return Fail(DescribeHttpFailure(resp));
                etag = resp.Headers.ETag?.ToString();
                await using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                body = await ReadTextCappedAsync(stream, FeedCapBytes, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            return Fail("Couldn't reach GitHub — check your connection.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return Fail("Couldn't reach GitHub — check your connection.");
        }

        return await ParseReleaseAsync(body, source, feedDir, currentVersion, etag, ct).ConfigureAwait(false);
    }

    private static bool TryParseCurrent(string currentVersion, out string normalized)
    {
        try
        {
            var p = ParseSemver(currentVersion);
            normalized = $"{p.Major}.{p.Minor}.{p.Patch}";
            return true;
        }
        catch (FormatException)
        {
            normalized = string.Empty;
            return false;
        }
    }

    private static UpdateCheck BuildCheckFromInfo(UpdateInfo info, string currentVersion, string? etag, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var available = IsNewer(info.Version, currentVersion);
        var msg = available ? $"Update {info.Version} is available." : $"You're on the latest version ({currentVersion}).";
        return new UpdateCheck(true, available, info, available ? UpdateState.Available : UpdateState.UpToDate, msg, etag);
    }

    private static string DescribeHttpFailure(HttpResponseMessage resp)
    {
        var code = (int)resp.StatusCode;
        if (code == 404)
            return "No releases published yet.";
        if (code is 403 or 429)
        {
            var reset = FirstHeader(resp, "X-RateLimit-Reset");
            if (long.TryParse(reset, NumberStyles.Integer, CultureInfo.InvariantCulture, out var epoch) && epoch > 0)
            {
                try
                {
                    var local = DateTimeOffset.FromUnixTimeSeconds(epoch).ToLocalTime();
                    return $"GitHub rate limit reached — try again after {local:HH:mm}.";
                }
                catch (ArgumentOutOfRangeException)
                {
                }
            }
            var retryAfter = FirstHeader(resp, "Retry-After");
            if (long.TryParse(retryAfter, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
                return $"GitHub rate limit reached — try again after {DateTimeOffset.Now.AddSeconds(seconds):HH:mm}.";
            return "GitHub rate limit reached — try again later.";
        }
        return $"Couldn't reach GitHub — check your connection.";
    }

    private static string? FirstHeader(HttpResponseMessage resp, string name) =>
        resp.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static async Task<string> ReadTextCappedAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[16384];
        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (read <= 0)
                break;
            if (ms.Length + read > maxBytes)
                throw new InvalidOperationException("Remote response is too large.");
            ms.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private sealed class FeedAsset
    {
        public string Name = string.Empty;
        public long Size;
        public string Url = string.Empty;
        public string? Digest;
    }

    private sealed class FeedRelease
    {
        public string Tag = string.Empty;
        public string? Name;
        public string? Body;
        public string? HtmlUrl;
        public List<FeedAsset> Assets = new();
    }

    private static FeedRelease ParseFeedJson(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new FormatException("GitHub returned an unexpected release feed.");
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new FormatException("GitHub returned an unexpected release feed.");
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String)
                throw new FormatException("GitHub returned an unexpected release feed.");
            var rel = new FeedRelease { Tag = (tagEl.GetString() ?? string.Empty).Trim() };
            if (root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                rel.Name = nameEl.GetString();
            if (root.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String)
                rel.Body = bodyEl.GetString();
            if (root.TryGetProperty("html_url", out var htmlEl) && htmlEl.ValueKind == JsonValueKind.String)
                rel.HtmlUrl = htmlEl.GetString();
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assetsEl.EnumerateArray())
                {
                    if (a.ValueKind != JsonValueKind.Object)
                        continue;
                    var fa = new FeedAsset();
                    if (a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                        fa.Name = n.GetString() ?? string.Empty;
                    if (a.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var sz))
                        fa.Size = sz;
                    if (a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String)
                        fa.Url = u.GetString() ?? string.Empty;
                    if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                        fa.Digest = d.GetString();
                    rel.Assets.Add(fa);
                }
            }
            return rel;
        }
    }

    private static string ResolveAssetUrl(string rawUrl, string? feedDir)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return string.Empty;
        var url = rawUrl.Trim();
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            return url;
        if (Path.IsPathRooted(url))
            return Path.GetFullPath(url);
        if (feedDir is null)
            throw new FormatException("Release asset URL is invalid.");
        var full = Path.GetFullPath(Path.Combine(feedDir, url));
        var root = Path.GetFullPath(feedDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Release asset path is outside the feed folder.");
        return full;
    }

    private static bool IsAllowedAssetSource(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
        Path.IsPathRooted(url);

    private static async Task<UpdateCheck> ParseReleaseAsync(
        string body,
        string feedSource,
        string? feedDir,
        string currentVersion,
        string? etag,
        CancellationToken ct)
    {
        FeedRelease rel;
        try
        {
            rel = ParseFeedJson(body.TrimStart('\uFEFF'));
        }
        catch (FormatException ex)
        {
            return Fail(ex.Message);
        }
        if (rel.Tag.Length == 0)
            return Fail("GitHub returned an unexpected release feed.");
        bool available;
        try
        {
            available = CompareVersions(rel.Tag, currentVersion) > 0;
        }
        catch (FormatException)
        {
            return Fail($"Release tag isn't a version: {rel.Tag}");
        }
        var version = NormalizeVersion(rel.Tag);
        if (string.IsNullOrWhiteSpace(version))
            return Fail($"Release tag isn't a version: {rel.Tag}");

        // The asset name is bound to the release tag version: a misnamed or stale zip in a release is
        // refused rather than installed over a different version.
        var expectedZipName = $"SuspicionVI-{version}-win-x64.zip";
        FeedAsset? zip = null;
        FeedAsset? sha = null;
        FeedAsset? sums = null;
        foreach (var a in rel.Assets)
        {
            if (zip is null && string.Equals(a.Name, expectedZipName, StringComparison.Ordinal))
                zip = a;
        }
        if (zip is not null)
        {
            foreach (var a in rel.Assets)
            {
                if (sha is null && string.Equals(a.Name, zip.Name + ".sha256", StringComparison.OrdinalIgnoreCase))
                    sha = a;
                if (sums is null && string.Equals(a.Name, "SHA256SUMS.txt", StringComparison.Ordinal))
                    sums = a;
            }
        }

        if (!available)
        {
            UpdateAsset z = new(zip?.Name ?? string.Empty, zip?.Size ?? 0, zip is not null ? SafeResolve(zip.Url, feedDir) : string.Empty);
            UpdateAsset s = new(sha?.Name ?? string.Empty, sha?.Size ?? 0, sha is not null ? SafeResolve(sha.Url, feedDir) : string.Empty);
            UpdateAsset u = new(sums?.Name ?? string.Empty, sums?.Size ?? 0, sums is not null ? SafeResolve(sums.Url, feedDir) : string.Empty);
            var upToDateInfo = new UpdateInfo(version, rel.Tag, z, s, u, string.Empty);
            return new UpdateCheck(true, false, upToDateInfo, UpdateState.UpToDate, $"You're on the latest version ({currentVersion}).", etag);
        }

        if (zip is null || string.IsNullOrWhiteSpace(zip.Url))
            return Fail("Latest release has no update zip.");
        if (sha is null || sums is null || string.IsNullOrWhiteSpace(sha.Url) || string.IsNullOrWhiteSpace(sums.Url))
            return Fail("Update asset is missing its checksum files — skipped.");
        if (zip.Size > MaxZipBytes)
            return Fail("Latest release update zip is too large.");

        string zipUrl, shaUrl, sumsUrl;
        try
        {
            zipUrl = ResolveAssetUrl(zip.Url, feedDir);
            shaUrl = ResolveAssetUrl(sha.Url, feedDir);
            sumsUrl = ResolveAssetUrl(sums.Url, feedDir);
        }
        catch (FormatException ex)
        {
            return Fail(ex.Message);
        }
        if (!IsAllowedAssetSource(zipUrl) || !IsAllowedAssetSource(shaUrl) || !IsAllowedAssetSource(sumsUrl))
            return Fail("Release asset URL is invalid.");

        string shaText;
        try
        {
            shaText = await DownloadTextAsync(new UpdateAsset(sha.Name, sha.Size, shaUrl), ShaCapBytes, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(ChecksumFetchFailureCopy(ex));
        }

        if (!TryParseShaAsset(shaText, out var shaHex, out var namedFile) ||
            !string.Equals(namedFile, zip.Name, StringComparison.OrdinalIgnoreCase))
            return Fail("Update checksums disagree — skipped.");

        // Both sources are mandatory and must agree: the .sha256 sidecar and the release API digest.
        // A release whose digest is missing (still uploading, or an old asset) is refused, not downgraded
        // to a single-source check.
        if (string.IsNullOrWhiteSpace(zip.Digest) || !zip.Digest.Trim().StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            return Fail("Update checksums disagree — skipped.");
        {
            var digestHex = zip.Digest.Trim()["sha256:".Length..].Trim().ToLowerInvariant();
            if (!ShaHexRx.IsMatch(digestHex) || !string.Equals(digestHex, shaHex, StringComparison.OrdinalIgnoreCase))
                return Fail("Update checksums disagree — skipped.");
        }

        // Fetch SHA256SUMS.txt now so a missing or malformed manifest is caught before any download is offered.
        string sumsText;
        try
        {
            sumsText = await DownloadTextAsync(new UpdateAsset(sums.Name, sums.Size, sumsUrl), SumsCapBytes, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Fail(ChecksumFetchFailureCopy(ex));
        }
        try
        {
            _ = ParseSumsText(sumsText);
        }
        catch (InvalidDataException)
        {
            return Fail("Update asset is missing its checksum files — skipped.");
        }

        var info = new UpdateInfo(
            version,
            rel.Tag,
            new UpdateAsset(zip.Name, zip.Size, zipUrl),
            new UpdateAsset(sha.Name, sha.Size, shaUrl),
            new UpdateAsset(sums.Name, sums.Size, sumsUrl),
            shaHex);
        return new UpdateCheck(true, true, info, UpdateState.Available, $"Update {version} is available.", etag);
    }

    /// <summary>A 404 or empty asset is a missing checksum file; any other fetch failure keeps its own
    /// network/rate-limit copy instead of telling the user the release has no checksums.</summary>
    private static string ChecksumFetchFailureCopy(Exception ex)
    {
        if (ex is InvalidOperationException)
        {
            var m = ex.Message ?? string.Empty;
            if (m.StartsWith("Update asset returned HTTP 404", StringComparison.OrdinalIgnoreCase) ||
                m.StartsWith("Update asset file was not found", StringComparison.OrdinalIgnoreCase) ||
                m.StartsWith("Update asset URL is missing", StringComparison.OrdinalIgnoreCase))
                return "Update asset is missing its checksum files — skipped.";
            if (m.Contains("Couldn't reach GitHub", StringComparison.Ordinal))
                return m;
        }
        return "Couldn't reach GitHub — check your connection.";
    }

    private static string SafeResolve(string url, string? feedDir)
    {
        try { return ResolveAssetUrl(url, feedDir); }
        catch (FormatException) { return string.Empty; }
    }

    // ---------- cache ----------

    private sealed class CacheAssetDto
    {
        public string Name { get; set; } = string.Empty;
        public long Size { get; set; }
        public string Url { get; set; } = string.Empty;
    }

    private sealed class CacheFileDto
    {
        public string? Etag { get; set; }
        public DateTime CheckedUtc { get; set; }
        public string Tag { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public CacheAssetDto? Zip { get; set; }
        public string Sha256 { get; set; } = string.Empty;
        public string? Digest { get; set; }
        public CacheAssetDto? Sums { get; set; }
        public CacheAssetDto? ShaAsset { get; set; }
    }

    private static string CachePath(LauncherPaths paths) => Path.Combine(paths.StateDir, "update-check.json");

    public static UpdateCacheEntry? ReadCache(LauncherPaths paths)
    {
        try
        {
            var path = CachePath(paths);
            if (!File.Exists(path))
                return null;
            if (new FileInfo(path).Length > 512 * 1024)
                return null;
            var dto = JsonSerializer.Deserialize<CacheFileDto>(File.ReadAllText(path), ReadJson);
            if (dto is null || dto.Zip is null || string.IsNullOrWhiteSpace(dto.Version))
                return null;
            // A hand-edited or corrupt cache must not feed a non-semver version into IsNewer later.
            try
            {
                if (!string.Equals(NormalizeVersion(dto.Version), dto.Version, StringComparison.Ordinal))
                    return null;
                _ = ParseSemver(dto.Version);
            }
            catch (FormatException)
            {
                return null;
            }
            var zip = new UpdateAsset(dto.Zip.Name ?? string.Empty, dto.Zip.Size, dto.Zip.Url ?? string.Empty);
            var sha = dto.ShaAsset is not null
                ? new UpdateAsset(dto.ShaAsset.Name ?? string.Empty, dto.ShaAsset.Size, dto.ShaAsset.Url ?? string.Empty)
                : new UpdateAsset(zip.Name + ".sha256", 0, string.Empty);
            var sums = dto.Sums is not null
                ? new UpdateAsset(dto.Sums.Name ?? "SHA256SUMS.txt", dto.Sums.Size, dto.Sums.Url ?? string.Empty)
                : new UpdateAsset("SHA256SUMS.txt", 0, string.Empty);
            if (string.IsNullOrWhiteSpace(dto.Tag))
                dto.Tag = "v" + dto.Version;
            var info = new UpdateInfo(dto.Version, dto.Tag, zip, sha, sums, dto.Sha256 ?? string.Empty);
            return new UpdateCacheEntry(dto.Etag, dto.CheckedUtc, info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    public static void WriteCache(LauncherPaths paths, UpdateCacheEntry entry)
    {
        try
        {
            Directory.CreateDirectory(paths.StateDir);
            var dto = new CacheFileDto
            {
                Etag = entry.ETag,
                CheckedUtc = entry.CheckedUtc,
                Tag = entry.Info.Tag,
                Version = entry.Info.Version,
                Zip = new CacheAssetDto { Name = entry.Info.Zip.Name, Size = entry.Info.Zip.Size, Url = entry.Info.Zip.Url },
                Sha256 = entry.Info.Sha256,
                Digest = string.IsNullOrWhiteSpace(entry.Info.Sha256) ? null : "sha256:" + entry.Info.Sha256,
                Sums = new CacheAssetDto { Name = entry.Info.SumsAsset.Name, Size = entry.Info.SumsAsset.Size, Url = entry.Info.SumsAsset.Url },
                ShaAsset = new CacheAssetDto { Name = entry.Info.ShaAsset.Name, Size = entry.Info.ShaAsset.Size, Url = entry.Info.ShaAsset.Url },
            };
            var path = CachePath(paths);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dto, CacheWriteJson), new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
        }
    }

    // ---------- download / verify ----------

    public static async Task<string> DownloadTextAsync(UpdateAsset asset, int capBytes, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(asset.Url))
            throw new InvalidOperationException("Update asset URL is missing.");
        var source = asset.Url;
        if (!IsHttpSource(source))
        {
            var path = LocalPathOf(source);
            if (!File.Exists(path))
                throw new InvalidOperationException("Update asset file was not found.");
            var fi = new FileInfo(path);
            if (fi.Length > capBytes)
                throw new InvalidOperationException("Update asset is too large.");
            return await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        }
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(FeedTimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        var token = linked.Token;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, source);
            ApplyAssetHeaders(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Update asset returned HTTP {(int)resp.StatusCode}.");
            await using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            return await ReadTextCappedAsync(stream, capBytes, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            throw new InvalidOperationException("Couldn't reach GitHub — check your connection.");
        }
    }

    private static bool IsDiskFull(IOException ex)
    {
        var hr = ex.HResult & 0xFFFF;
        return hr is 39 or 112;
    }

    public static async Task DownloadAsync(UpdateInfo info, string destZip, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        var destFull = Path.GetFullPath(destZip);
        var dir = Path.GetDirectoryName(destFull)!;
        Directory.CreateDirectory(dir);
        var part = destFull + ".part";
        TryDeleteFile(part);
        if (File.Exists(destFull))
            TryDeleteFile(destFull);
        var expectedSize = info.Zip.Size;
        if (expectedSize > MaxZipBytes)
            throw new InvalidOperationException("Update package is too large.");

        var sw = Stopwatch.StartNew();
        long total = 0;
        var buffer = new byte[131072];
        FileStream? output = null;
        try
        {
            if (!IsHttpSource(info.Zip.Url))
            {
                var src = LocalPathOf(info.Zip.Url);
                if (!File.Exists(src))
                    throw new InvalidOperationException("Download failed — check connection and retry.");
                long srcLen = new FileInfo(src).Length;
                if (expectedSize > 0 && srcLen != expectedSize)
                    throw new InvalidOperationException("Update file failed verification — discarded.");
                long hint = expectedSize > 0 ? expectedSize : srcLen;
                if (hint > MaxZipBytes)
                    throw new InvalidOperationException("Update package is too large.");
                progress?.Report(new UpdateProgress(0, hint, 0));
                await using var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);
                output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, FileOptions.Asynchronous);
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                    if (read <= 0)
                        break;
                    total += read;
                    if (total > MaxZipBytes)
                        throw new InvalidOperationException("Update package is too large.");
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    var secs = sw.Elapsed.TotalSeconds;
                    progress?.Report(new UpdateProgress(total, hint, secs > 0.001 ? total / secs : 0));
                }
                if (expectedSize > 0 && total != expectedSize)
                    throw new InvalidOperationException("Update file failed verification — discarded.");
                await output.FlushAsync(ct).ConfigureAwait(false);
                output.Flush(true);
                await output.DisposeAsync().ConfigureAwait(false);
                output = null;
                File.Move(part, destFull, overwrite: true);
                var finalSecsLocal = sw.Elapsed.TotalSeconds;
                progress?.Report(new UpdateProgress(total, hint, finalSecsLocal > 0.001 ? total / finalSecsLocal : 0));
                return;
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, info.Zip.Url);
            ApplyAssetHeaders(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException("Download failed — check connection and retry.");
            var contentLength = resp.Content.Headers.ContentLength;
            if (expectedSize > 0 && contentLength is { } cl && cl != expectedSize)
                throw new InvalidOperationException("Update file failed verification — discarded.");
            long hintTotal = expectedSize > 0 ? expectedSize : (contentLength ?? 0);
            if (hintTotal > MaxZipBytes)
                throw new InvalidOperationException("Update package is too large.");
            progress?.Report(new UpdateProgress(0, hintTotal, 0));
            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, FileOptions.Asynchronous);
            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                readCts.CancelAfter(TimeSpan.FromSeconds(StallTimeoutSeconds));
                int read;
                try
                {
                    read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), readCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new InvalidOperationException("Download failed — check connection and retry.");
                }
                catch (IOException ex) when (IsDiskFull(ex))
                {
                    throw new InvalidOperationException("Not enough disk space for the update (~4 GB free needed on the install drive).");
                }
                if (read <= 0)
                    break;
                total += read;
                if (total > MaxZipBytes)
                    throw new InvalidOperationException("Update package is too large.");
                try
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
                catch (IOException ex) when (IsDiskFull(ex))
                {
                    throw new InvalidOperationException("Not enough disk space for the update (~4 GB free needed on the install drive).");
                }
                var secs = sw.Elapsed.TotalSeconds;
                progress?.Report(new UpdateProgress(total, hintTotal, secs > 0.001 ? total / secs : 0));
            }
            if (expectedSize > 0 && total != expectedSize)
                throw new InvalidOperationException("Update file failed verification — discarded.");
            await output.FlushAsync(ct).ConfigureAwait(false);
            output.Flush(true);
            await output.DisposeAsync().ConfigureAwait(false);
            output = null;
            File.Move(part, destFull, overwrite: true);
            var secs2 = sw.Elapsed.TotalSeconds;
            progress?.Report(new UpdateProgress(total, hintTotal, secs2 > 0.001 ? total / secs2 : 0));
        }
        catch (OperationCanceledException)
        {
            if (output is not null) { try { await output.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } output = null; }
            TryDeleteFile(part);
            throw;
        }
        catch (InvalidOperationException)
        {
            if (output is not null) { try { await output.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } output = null; }
            TryDeleteFile(part);
            throw;
        }
        catch (HttpRequestException)
        {
            if (output is not null) { try { await output.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } output = null; }
            TryDeleteFile(part);
            throw new InvalidOperationException("Download failed — check connection and retry.");
        }
        catch (IOException ex)
        {
            if (output is not null) { try { await output.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } output = null; }
            TryDeleteFile(part);
            if (IsDiskFull(ex))
                throw new InvalidOperationException("Not enough disk space for the update (~4 GB free needed on the install drive).");
            throw new InvalidOperationException("Download failed — check connection and retry.");
        }
        catch (UnauthorizedAccessException)
        {
            if (output is not null) { try { await output.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } output = null; }
            TryDeleteFile(part);
            throw new InvalidOperationException("Download failed — check connection and retry.");
        }
    }

    public static async Task<bool> VerifySha256Async(string zipPath, string expectedHex, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(expectedHex) || !ShaHexRx.IsMatch(expectedHex.Trim()))
            return false;
        if (!File.Exists(zipPath))
            return false;
        var expected = expectedHex.Trim();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        await using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read, buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var read = await fs.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (read <= 0)
                break;
            hash.AppendData(buffer, 0, read);
        }
        var actual = Convert.ToHexString(hash.GetHashAndReset());
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    public static string? ReadSha256Asset(string text)
    {
        return TryParseShaAsset(text, out var hex, out _) ? hex : null;
    }

    private static bool TryParseShaAsset(string text, out string hash, out string fileName)
    {
        hash = string.Empty;
        fileName = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var line = text.TrimStart('\uFEFF').Split(['\r', '\n']).FirstOrDefault(l => l.Trim().Length > 0);
        if (line is null)
            return false;
        var trimmed = line.Trim();
        if (trimmed.Length < 64)
            return false;
        var hex = trimmed[..64];
        if (!ShaHexRx.IsMatch(hex))
            return false;
        var rest = trimmed[64..];
        if (rest.Length > 0 && rest[0] != ' ' && rest[0] != '\t')
            return false;
        var name = rest.Trim();
        if (name.StartsWith('*'))
            name = name[1..];
        if (name.Length == 0)
            return false;
        // The name must be a bare file name, never a path.
        if (name.IndexOfAny(['/', '\\']) >= 0 || name.Contains("..", StringComparison.Ordinal))
            return false;
        hash = hex.ToLowerInvariant();
        fileName = name;
        return true;
    }

    // ---------- SHA256SUMS.txt + verified extraction ----------

    private static Dictionary<string, string> ParseSumsText(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidDataException("SHA256SUMS.txt is empty.");
        var lines = text.TrimStart('\uFEFF').Split(['\r', '\n']);
        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0)
                continue;
            var line = raw.TrimEnd();
            if (line.Length < 64 + 2 || !ShaHexRx.IsMatch(line[..64]))
                throw new InvalidDataException("SHA256SUMS.txt is malformed.");
            var rest = line[64..];
            if (rest.Length < 2 || rest[0] != ' ' || rest[1] != ' ')
                throw new InvalidDataException("SHA256SUMS.txt is malformed.");
            var rel = rest[2..].Trim();
            var norm = ValidateRelativeFile(rel);
            if (!map.TryAdd(norm, line[..64].ToLowerInvariant()))
                throw new InvalidDataException("SHA256SUMS.txt contains duplicate entries.");
        }
        if (map.Count == 0)
            throw new InvalidDataException("SHA256SUMS.txt is empty.");
        return map;
    }

    private static string ValidateRelativeFile(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidDataException("Update package contains an unsafe path.");
        if (raw.Contains('\\') || raw.StartsWith('/') || raw.EndsWith('/') || raw.Contains(':'))
            throw new InvalidDataException("Update package contains an unsafe path.");
        if (raw.IndexOfAny(['"', '<', '>', '|', '?', '*']) >= 0)
            throw new InvalidDataException("Update package contains an unsafe path.");
        var segs = raw.Split('/');
        foreach (var seg in segs)
        {
            if (seg.Length == 0 || seg == "." || seg == "..")
                throw new InvalidDataException("Update package contains an unsafe path.");
            if (seg.EndsWith('.') || seg.EndsWith(' ') || seg.StartsWith(' '))
                throw new InvalidDataException("Update package contains an unsafe path.");
            foreach (var ch in seg)
                if (ch < 0x20)
                    throw new InvalidDataException("Update package contains an unsafe path.");
        }
        return raw;
    }

    public static void ExtractVerified(string stagedZip, string extractRoot, string sumsText, string? expectedVersion = null)
    {
        var sums = ParseSumsText(sumsText);
        var extractFull = Path.GetFullPath(extractRoot);
        var rootWithSep = extractFull.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        try
        {
            if (!File.Exists(stagedZip))
                throw new InvalidDataException("Update package was not found.");
            if (Directory.Exists(extractFull))
                Directory.Delete(extractFull, recursive: true);
            Directory.CreateDirectory(extractFull);

            ZipArchive archive;
            try
            {
                archive = ZipFile.OpenRead(stagedZip);
            }
            catch (InvalidDataException)
            {
                throw new InvalidDataException("Update package is not a valid zip.");
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var extracted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalDeclared = 0;
            var fileEntries = 0;
            using (archive)
            {
                foreach (var entry in archive.Entries)
                {
                    var name = entry.FullName;
                    if (name.EndsWith('/') || name.EndsWith('\\'))
                    {
                        // Directory entries are allowed only as clean, empty SuspicionVI paths.
                        if (entry.Length != 0)
                            throw new InvalidDataException("Update package contains an unsafe path.");
                        continue;
                    }
                    if (name.Contains('\\') || name.Contains(':') || name.StartsWith('/'))
                        throw new InvalidDataException("Update package contains an unsafe path.");
                    if (!name.StartsWith("SuspicionVI/", StringComparison.Ordinal))
                        throw new InvalidDataException("Update package has an unexpected top-level entry.");
                    var rel = name["SuspicionVI/".Length..];
                    rel = ValidateRelativeFile(rel);
                    if (!seen.Add(rel))
                        throw new InvalidDataException("Update package contains duplicate entries.");
                    if (!sums.ContainsKey(rel))
                        throw new InvalidDataException("Update package contains a file not listed in SHA256SUMS.txt: " + rel);
                    if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & 0x400) != 0)
                        throw new InvalidDataException("Update package contains a link entry.");
                    if (entry.Length < 0 || entry.Length > MaxExtractedBytes)
                        throw new InvalidDataException("Update package is too large.");
                    totalDeclared += entry.Length;
                    if (totalDeclared > MaxExtractedBytes)
                        throw new InvalidDataException("Update package is too large.");
                    fileEntries++;
                    var dest = Path.GetFullPath(Path.Combine(extractFull, "SuspicionVI", rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!dest.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Update package contains an unsafe path.");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

                    using var input = entry.Open();
                    using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var buffer = new byte[1024 * 1024];
                    long written = 0;
                    while (true)
                    {
                        var read = input.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            break;
                        written += read;
                        if (written > entry.Length || written > MaxExtractedBytes)
                            throw new InvalidDataException("Update package is too large.");
                        hash.AppendData(buffer, 0, read);
                        output.Write(buffer, 0, read);
                    }
                    if (written != entry.Length)
                        throw new InvalidDataException("Update package is corrupt.");
                    var actualHex = Convert.ToHexString(hash.GetHashAndReset());
                    if (!string.Equals(actualHex, sums[rel], StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Update contents failed verification — discarded.");
                    extracted.Add(rel);
                }
            }
            if (fileEntries != sums.Count || extracted.Count != sums.Count)
                throw new InvalidDataException("Update package does not match SHA256SUMS.txt.");
            foreach (var rel in sums.Keys)
            {
                if (!extracted.Contains(rel))
                    throw new InvalidDataException("Update package is missing a listed file: " + rel);
            }
            var topDir = Path.Combine(extractFull, "SuspicionVI");
            if (!Directory.Exists(topDir))
                throw new InvalidDataException("Update package is missing the SuspicionVI folder.");
            // Only one top-level child is allowed.
            foreach (var d in Directory.GetDirectories(extractFull))
            {
                if (!string.Equals(Path.GetFileName(d), "SuspicionVI", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Update package has an unexpected top-level folder.");
            }
            foreach (var f in Directory.GetFiles(extractFull))
                throw new InvalidDataException("Update package has an unexpected top-level file.");
            if (!File.Exists(Path.Combine(topDir, "SuspicionLauncher.exe")) || !File.Exists(Path.Combine(topDir, VersionFileName)))
                throw new InvalidDataException("Update package is missing required files.");
            if (!string.IsNullOrWhiteSpace(expectedVersion))
            {
                var actualVersion = File.ReadAllText(Path.Combine(topDir, VersionFileName)).Trim();
                if (!string.Equals(actualVersion, expectedVersion, StringComparison.Ordinal))
                    throw new InvalidDataException("Update package VERSION does not match the release.");
            }
        }
        catch
        {
            try { if (Directory.Exists(extractFull)) Directory.Delete(extractFull, recursive: true); } catch (Exception) { }
            throw;
        }
    }

    // ---------- staging marker ----------

    public static string StageZipPath(LauncherPaths paths, string version)
    {
        ValidateVersionDirText(version);
        return Path.Combine(UpdatesDir(paths), version, $"SuspicionVI-{version}-win-x64.zip");
    }

    public static string ReadyPath(LauncherPaths paths, string version)
    {
        ValidateVersionDirText(version);
        return Path.Combine(UpdatesDir(paths), version, "ready.json");
    }

    internal sealed class StagedReady
    {
        public string Version { get; set; } = string.Empty;
        public string Zip { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public long Size { get; set; }
        public string Sums { get; set; } = string.Empty;
        public string ShaAsset { get; set; } = string.Empty;
        public string DownloadedUtc { get; set; } = string.Empty;
    }

    public static void WriteReady(LauncherPaths paths, UpdateInfo info, string sumsPath, string shaAssetPath)
    {
        var dir = Path.Combine(UpdatesDir(paths), info.Version);
        Directory.CreateDirectory(dir);
        var ready = new StagedReady
        {
            Version = info.Version,
            Zip = Path.GetFullPath(StageZipPath(paths, info.Version)),
            Sha256 = info.Sha256,
            Size = info.Zip.Size,
            Sums = Path.GetFullPath(sumsPath),
            ShaAsset = Path.GetFullPath(shaAssetPath),
            DownloadedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        };
        var path = Path.Combine(dir, "ready.json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(ready, CacheWriteJson), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    public static UpdateInfo? TryLoadStaged(LauncherPaths paths, string currentVersion)
    {
        try
        {
            var updates = UpdatesDir(paths);
            if (!Directory.Exists(updates))
                return null;
            UpdateInfo? best = null;
            foreach (var dir in Directory.GetDirectories(updates))
            {
                var leaf = Path.GetFileName(dir);
                if (!VersionDirRx.IsMatch(leaf))
                    continue;
                var readyPath = Path.Combine(dir, "ready.json");
                if (!File.Exists(readyPath))
                    continue;
                StagedReady? ready;
                try
                {
                    ready = JsonSerializer.Deserialize<StagedReady>(File.ReadAllText(readyPath), ReadJson);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    continue;
                }
                if (ready is null || string.IsNullOrWhiteSpace(ready.Version) || string.IsNullOrWhiteSpace(ready.Zip))
                    continue;
                if (!VersionDirRx.IsMatch(ready.Version))
                    continue;
                if (!string.Equals(leaf, ready.Version, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!File.Exists(ready.Zip))
                    continue;
                if (ready.Size > 0)
                {
                    try { if (new FileInfo(ready.Zip).Length != ready.Size) continue; }
                    catch (IOException) { continue; }
                }
                if (!ShaHexRx.IsMatch(ready.Sha256 ?? string.Empty))
                    continue;
                if (!IsNewer(ready.Version, currentVersion))
                    continue;
                var zipName = Path.GetFileName(ready.Zip);
                var info = new UpdateInfo(
                    ready.Version,
                    "v" + ready.Version,
                    new UpdateAsset(zipName, ready.Size, ready.Zip),
                    new UpdateAsset(Path.GetFileName(string.IsNullOrWhiteSpace(ready.ShaAsset) ? zipName + ".sha256" : ready.ShaAsset), 0, ready.ShaAsset ?? string.Empty),
                    new UpdateAsset("SHA256SUMS.txt", 0, ready.Sums ?? string.Empty),
                    ready.Sha256!.ToLowerInvariant());
                if (best is null || CompareVersions(info.Version, best.Version) > 0)
                    best = info;
            }
            return best;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    // ---------- helper spawn (host copy outside the install dir) ----------

    public static Process StartApplyHelper(string stagedZip, string sumsPath, string sha256, string targetDir, int waitPid, bool relaunch, string logPath, LauncherPaths paths)
    {
        var updates = UpdatesDir(paths);
        var version = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(stagedZip))) ?? "update";
        if (!VersionDirRx.IsMatch(version))
            version = "update";
        var hostDir = Path.Combine(updates, "host-" + version);
        try
        {
            if (Directory.Exists(hostDir))
                Directory.Delete(hostDir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        Directory.CreateDirectory(hostDir);
        var hostExe = Path.Combine(hostDir, "SuspicionLauncher.exe");
        var sourceExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(sourceExe) || !File.Exists(sourceExe))
        {
            sourceExe = Path.Combine(InstallDir(), "SuspicionLauncher.exe");
            if (!File.Exists(sourceExe))
                throw new InvalidOperationException("Couldn't start the update helper.");
        }
        File.Copy(sourceExe, hostExe, overwrite: true);

        var psi = new ProcessStartInfo
        {
            FileName = hostExe,
            WorkingDirectory = hostDir,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("--update-apply");
        psi.ArgumentList.Add("--staged");
        psi.ArgumentList.Add(Path.GetFullPath(stagedZip));
        psi.ArgumentList.Add("--sums");
        psi.ArgumentList.Add(Path.GetFullPath(sumsPath));
        psi.ArgumentList.Add("--sha256");
        psi.ArgumentList.Add(sha256);
        psi.ArgumentList.Add("--target");
        psi.ArgumentList.Add(Path.GetFullPath(targetDir));
        psi.ArgumentList.Add("--wait-pid");
        psi.ArgumentList.Add(waitPid.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--log");
        psi.ArgumentList.Add(Path.GetFullPath(logPath));
        if (relaunch)
            psi.ArgumentList.Add("--relaunch");
        try
        {
            return Process.Start(psi) ?? throw new InvalidOperationException("Couldn't start the update helper.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Couldn't start the update helper.");
        }
    }

    // ---------- apply helper (--update-apply) ----------

    public static int Apply(string stagedZip, string sumsPath, string targetDir, int waitPid, bool relaunch, string logPath, bool noRelaunch = false, string? expectedSha = null)
    {
        LastApplyMessage = string.Empty;

        void Log(string message)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(logPath))
                    return;
                var dir = Path.GetDirectoryName(Path.GetFullPath(logPath));
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var line = $"{DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)} {message}{Environment.NewLine}";
                File.AppendAllText(logPath, line, new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
        }

        int FailApply(string message, bool logFailure = true, string? userMessage = null)
        {
            LastApplyMessage = userMessage ?? message;
            if (logFailure)
                Log("apply FAILED: " + message + (userMessage is not null && userMessage != message ? " | " + userMessage : string.Empty));
            return 1;
        }

        var targetFull = string.Empty;
        var targetExists = false;
        string version = "unknown";
        try
        {
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                targetFull = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                targetExists = Directory.Exists(targetFull) && File.Exists(Path.Combine(targetFull, VersionFileName));
                if (targetExists)
                    version = File.ReadAllText(Path.Combine(targetFull, VersionFileName)).Trim();
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return FailApply("target path is invalid");
        }
        Log($"apply start {version} {targetFull} {Environment.ProcessId}");

        if (!targetExists)
            return FailApply("install folder is not a release install");
        if (string.IsNullOrWhiteSpace(stagedZip) || !File.Exists(stagedZip))
            return FailApply("staged zip was not found");
        if (string.IsNullOrWhiteSpace(sumsPath) || !File.Exists(sumsPath))
            return FailApply("SHA256SUMS.txt was not found");

        var stagedFull = Path.GetFullPath(stagedZip);
        var sumsFull = Path.GetFullPath(sumsPath);

        // Resolve the expected zip hash: caller arg, then sibling ready.json, then sibling .sha256 asset.
        string? expected = null;
        if (!string.IsNullOrWhiteSpace(expectedSha))
        {
            if (!ShaHexRx.IsMatch(expectedSha.Trim()))
                return FailApply("expected sha256 is invalid");
            expected = expectedSha.Trim().ToLowerInvariant();
        }
        if (expected is null)
        {
            var readyPath = Path.Combine(Path.GetDirectoryName(stagedFull)!, "ready.json");
            if (File.Exists(readyPath))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(readyPath));
                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("sha256", out var sh) && sh.ValueKind == JsonValueKind.String)
                    {
                        var hex = (sh.GetString() ?? string.Empty).Trim();
                        if (ShaHexRx.IsMatch(hex))
                            expected = hex.ToLowerInvariant();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                }
            }
        }
        if (expected is null)
        {
            var shaSibling = stagedFull + ".sha256";
            if (File.Exists(shaSibling))
            {
                try
                {
                    var hex = ReadSha256Asset(File.ReadAllText(shaSibling));
                    if (hex is not null)
                        expected = hex;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        if (expected is null)
            return FailApply("expected zip sha256 is missing");

        // 1. Wait for the launcher to exit, then a short grace for file handles.
        if (waitPid > 0)
        {
            var deadline = Environment.TickCount64 + HelperWaitSeconds * 1000L;
            while (true)
            {
                var alive = false;
                try
                {
                    using var p = Process.GetProcessById(waitPid);
                    alive = !p.HasExited;
                }
                catch (ArgumentException) { alive = false; }
                catch (InvalidOperationException) { alive = false; }
                if (!alive)
                    break;
                if (Environment.TickCount64 >= deadline)
                    return FailApply($"launcher pid {waitPid} did not exit within {HelperWaitSeconds} s");
                Thread.Sleep(100);
            }
            Log("wait ok");
            Thread.Sleep(250);
        }
        else
        {
            Log("wait ok");
        }

        // 2. Preflight: hash the staged zip, check the parent folder is writable.
        try
        {
            var actual = ComputeSha256File(stagedFull);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                return FailApply("staged zip hash mismatch (Update file failed verification — discarded.)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FailApply("staged zip could not be read: " + ex.Message);
        }
        Log("preflight hash ok");

        var parent = Path.GetDirectoryName(targetFull);
        var leaf = Path.GetFileName(targetFull);
        if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(leaf))
            return FailApply("target path is invalid");
        var probe = Path.Combine(parent, ".suspicion-write-test");
        try
        {
            File.WriteAllText(probe, "x");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch (Exception) { }
            return FailApply("target read-only", userMessage: "This folder is read-only — download the update manually from the release page.");
        }
        Log("preflight ok");

        // 3. Process scan: nothing else may be running from the install folder.
        var blockers = new List<string>();
        var watched = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SuspicionLauncher", "SuspicionVI", "SuspicionNative", "suspect-classic",
        };
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                using (proc)
                {
                    if (proc.Id == Environment.ProcessId)
                        continue;
                    string name;
                    try { name = proc.ProcessName; }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { continue; }
                    if (!watched.Contains(name))
                        continue;
                    try
                    {
                        var mod = proc.MainModule;
                        var file = mod?.FileName;
                        if (string.IsNullOrWhiteSpace(file))
                            continue;
                        var procDir = Path.GetDirectoryName(Path.GetFullPath(file));
                        if (procDir is not null && string.Equals(procDir.TrimEnd(Path.DirectorySeparatorChar), targetFull, StringComparison.OrdinalIgnoreCase))
                            blockers.Add($"{name} pid {proc.Id}");
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException or NotSupportedException or IOException)
                    {
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
        }
        if (blockers.Count > 0)
        {
            return FailApply("processes running from target (" + string.Join(", ", blockers) + ")", userMessage: "Close Suspicion VI and all launcher windows, then retry the update.");
        }
        Log("process-scan ok");

        // 4. Free space + extract/verify beside the target (same volume for the rename swap).
        try
        {
            var parentRoot = Path.GetPathRoot(parent);
            if (!string.IsNullOrEmpty(parentRoot))
            {
                var drive = new DriveInfo(parentRoot);
                if (drive.AvailableFreeSpace < MinInstallDriveFreeBytes)
                {
                    return FailApply("not enough disk space on install drive", userMessage: "Not enough disk space for the update (~4 GB free needed on the install drive).");
                }
            }
            var stagedRoot = Path.GetPathRoot(stagedFull);
            if (!string.IsNullOrEmpty(stagedRoot) && !string.Equals(stagedRoot, parentRoot, StringComparison.OrdinalIgnoreCase))
            {
                var drive2 = new DriveInfo(stagedRoot);
                var zipLen = new FileInfo(stagedFull).Length;
                if (drive2.AvailableFreeSpace < zipLen + StoreExtraFreeBytes)
                {
                    return FailApply("not enough disk space on store drive", userMessage: "Not enough disk space for the update (~4 GB free needed on the install drive).");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        var extractRoot = Path.Combine(parent, $".suspicion-update-{version}-{Environment.ProcessId}");
        try
        {
            if (Directory.Exists(extractRoot))
                Directory.Delete(extractRoot, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        try
        {
            var sumsText = File.ReadAllText(sumsFull);
            string? expectedVersion = null;
            var zipMatch = Regex.Match(Path.GetFileName(stagedFull), @"^SuspicionVI-(.+)-win-x64\.zip$", RegexOptions.IgnoreCase);
            if (zipMatch.Success)
                expectedVersion = zipMatch.Groups[1].Value;
            ExtractVerified(stagedFull, extractRoot, sumsText, expectedVersion);
            Log("extract ok " + DirectoryBytes(extractRoot));
            Log("verify ok " + ParseSumsText(sumsText).Count);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            TryDeleteDir(extractRoot);
            return FailApply("verification " + ex.Message, userMessage: "Update contents failed verification — discarded.");
        }

        var newTree = Path.Combine(extractRoot, "SuspicionVI");
        if (!File.Exists(Path.Combine(newTree, "SuspicionLauncher.exe")) || !File.Exists(Path.Combine(newTree, VersionFileName)))
        {
            TryDeleteDir(extractRoot);
            return FailApply("verification missing required files", userMessage: "Update contents failed verification — discarded.");
        }

        // 5. Swap: rename old tree aside, move new tree into the original folder name.
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var oldDir = Path.Combine(parent, "." + leaf + ".old-" + stamp);
        var n = 2;
        while (Directory.Exists(oldDir))
        {
            oldDir = Path.Combine(parent, "." + leaf + ".old-" + stamp + "-" + n.ToString(CultureInfo.InvariantCulture));
            n++;
        }
        try
        {
            RetryIo(() => Directory.Move(targetFull, oldDir), 5, 250);
            Log("move old ok");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteDir(extractRoot);
            LastApplyMessage = "Close Suspicion VI and all launcher windows, then retry the update.";
            return FailApply("move old " + ex.Message);
        }
        try
        {
            RetryIo(() => Directory.Move(newTree, targetFull), 5, 250);
            Log("move new ok");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var rollbackOk = false;
            try
            {
                RetryIo(() => Directory.Move(oldDir, targetFull), 5, 250);
                rollbackOk = true;
                Log("rollback ok");
            }
            catch (Exception rex) when (rex is IOException or UnauthorizedAccessException)
            {
                Log("ROLLBACK FAILED: " + rex.Message + " old=" + oldDir + " target=" + targetFull);
            }
            TryDeleteDir(extractRoot);
            LastApplyMessage = rollbackOk
                ? "Update didn't finish — see logs\\update.log."
                : "Close Suspicion VI and all launcher windows, then retry the update.";
            return FailApply("move new " + ex.Message + (rollbackOk ? " (rolled back)" : " (ROLLBACK FAILED)"));
        }

        // 6. Finish: clean old tree, scratch extract dir, and the staged files we consumed.
        try
        {
            RetryIo(() => Directory.Delete(oldDir, recursive: true), 3, 500);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log("stale old dir left: " + oldDir);
        }
        TryDeleteDir(extractRoot);
        TryDeleteFile(Path.Combine(Path.GetDirectoryName(stagedFull)!, "ready.json"));
        TryDeleteFile(stagedFull);
        TryDeleteFile(stagedFull + ".sha256");
        TryDeleteFile(sumsFull);
        Log("cleanup ok");

        // 7. Relaunch the new launcher from the same install folder.
        var suppressRelaunch = noRelaunch || IsEnvTrue("SUSPICION_UPDATE_NO_RELAUNCH");
        if (relaunch && !suppressRelaunch)
        {
            try
            {
                var exe = Path.Combine(targetFull, "SuspicionLauncher.exe");
                if (File.Exists(exe))
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exe,
                        WorkingDirectory = targetFull,
                        UseShellExecute = true,
                    };
                    var launched = Process.Start(psi);
                    Log("relaunch ok " + (launched?.Id.ToString(CultureInfo.InvariantCulture) ?? "0"));
                }
                else
                {
                    Log("relaunch failed: SuspicionLauncher.exe missing");
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                Log("relaunch failed: " + ex.Message);
            }
        }

        Log("apply ok");
        return 0;
    }

    private static bool IsEnvTrue(string name)
    {
        var v = (Environment.GetEnvironmentVariable(name) ?? string.Empty).Trim();
        return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("yes", StringComparison.OrdinalIgnoreCase) || v.Equals("on", StringComparison.OrdinalIgnoreCase);
    }

    private static void RetryIo(Action action, int attempts, int delayMs)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && i < attempts)
            {
                Thread.Sleep(delayMs);
            }
        }
    }

    private static string ComputeSha256File(string path)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, buffer.Length, FileOptions.SequentialScan);
        while (true)
        {
            var read = fs.Read(buffer, 0, buffer.Length);
            if (read <= 0)
                break;
            hash.AppendData(buffer, 0, read);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static long DirectoryBytes(string dir)
    {
        long total = 0;
        try
        {
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                total += new FileInfo(f).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return total;
    }

    // ---------- startup cleanup ----------

    public static void CleanupStale(LauncherPaths paths, string installDir)
    {
        try
        {
            var updates = UpdatesDir(paths);
            var current = CurrentVersion(installDir);

            // A helper mid-apply keeps its extraction folder beside the install. Do not delete its host copy,
            // staged zip or sibling extract tree while that folder is fresh.
            var installFull0 = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent0 = Path.GetDirectoryName(installFull0);
            var helperFresh = false;
            if (!string.IsNullOrWhiteSpace(parent0) && Directory.Exists(parent0))
            {
                try
                {
                    var freshCutoff = DateTime.UtcNow.AddHours(-1);
                    foreach (var d in Directory.EnumerateDirectories(parent0, ".suspicion-update-*"))
                    {
                        if (Directory.GetLastWriteTimeUtc(d) >= freshCutoff)
                        {
                            helperFresh = true;
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            if (!helperFresh && Directory.Exists(updates))
            {
                foreach (var dir in Directory.GetDirectories(updates))
                {
                    var name = Path.GetFileName(dir);
                    if (name.StartsWith("host-", StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteDir(dir);
                        continue;
                    }
                    if (VersionDirRx.IsMatch(name))
                    {
                        try
                        {
                            if (!string.IsNullOrWhiteSpace(current) && CompareVersions(name, current) < 0)
                                TryDeleteDir(dir);
                        }
                        catch (FormatException)
                        {
                        }
                    }
                }
                foreach (var part in Directory.GetFiles(updates, "*.part", SearchOption.AllDirectories))
                    TryDeleteFile(part);
            }

            // Stale sibling folders beside the install: failed cleanup .old-* and killed helper .suspicion-update-*
            // (only when the install itself is intact so a rollback candidate is never deleted).
            var installFull = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = Path.GetDirectoryName(installFull);
            var leaf = Path.GetFileName(installFull);
            if (!string.IsNullOrWhiteSpace(parent) && !string.IsNullOrWhiteSpace(leaf) &&
                Directory.Exists(installFull) && File.Exists(Path.Combine(installFull, "SuspicionLauncher.exe")))
            {
                if (Directory.Exists(parent))
                {
                    var extractCutoff = DateTime.UtcNow.AddHours(-1);
                    foreach (var dir in Directory.GetDirectories(parent))
                    {
                        var name = Path.GetFileName(dir);
                        if (name.StartsWith(".suspicion-update-", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                if (Directory.GetLastWriteTimeUtc(dir) >= extractCutoff)
                                    continue;
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                continue;
                            }
                        }
                        if (name.StartsWith("." + leaf + ".old-", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith(leaf + ".old-", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith(".suspicion-update-", StringComparison.OrdinalIgnoreCase))
                            TryDeleteDir(dir);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }

    internal static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }

    internal static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }
}
