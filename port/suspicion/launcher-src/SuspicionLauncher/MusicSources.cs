using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace Suspicion.Launcher;

/// <summary>Which player the rail's music box is driving. Only one source plays at a time.</summary>
public enum MusicSourceKind { Local, SoundCloud, Spotify }

/// <summary>A validated, normalised SoundCloud/Spotify link. Built by <see cref="MusicSources.TryNormalise"/> only.</summary>
internal sealed record NormalizedLink(MusicSourceKind Kind, string Id, string Canonical, string SpotifyUri)
{
    private static readonly Regex AccentPattern = new(@"^[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public string Url(string accentHex)
    {
        var hex = (accentHex ?? string.Empty).TrimStart('#');
        if (!AccentPattern.IsMatch(hex))
            hex = "3FE7FF";
        return Kind switch
        {
            MusicSourceKind.SoundCloud =>
                "https://w.soundcloud.com/player/?url=" + Uri.EscapeDataString(Canonical) +
                "&auto_play=false&color=%23" + hex +
                "&show_artwork=true&show_user=true&buying=false&sharing=false&download=false&show_playcount=false&single_active=false",
            MusicSourceKind.Spotify => "https://open.spotify.com/embed/" + SpotifyKind + "/" + Id + "?theme=dark",
            _ => string.Empty,
        };
    }

    public string SpotifyKind => SpotifyUri.Split(':') is [_, var kind, _] ? kind : "track";
}

/// <summary>Source names, settings helpers and the single URL validator/normaliser for online music.</summary>
internal static class MusicSources
{
    public const string Local = "local";
    public const string SoundCloud = "soundcloud";
    public const string Spotify = "spotify";
    public const string RejectMessage = "Paste a SoundCloud or Spotify track, album or playlist link.";
    public const string ShortLinkMessage = "Couldn't resolve that SoundCloud short link — paste the full soundcloud.com link.";
    private const string ShortLinkPrefix = "https://on.soundcloud.com/";
    private const int MaxLinkLength = 512;

    private static readonly Regex SoundCloudSegment = new(@"^[A-Za-z0-9._~-]+$", RegexOptions.Compiled);
    private static readonly Regex ShortId = new(@"^[A-Za-z0-9_-]+$", RegexOptions.Compiled);
    private static readonly HttpClient ResolverHttp = CreateResolverHttp();

    private static HttpClient CreateResolverHttp()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            UseCookies = false,
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
    }
    private static readonly Regex SpotifyId = new(@"^[A-Za-z0-9]{22}$", RegexOptions.Compiled);
    private static readonly Regex ClientIdPattern = new(@"^[A-Za-z0-9]{1,64}$", RegexOptions.Compiled);
    // "show" is left out: the /embed/show/ player is unverified, so podcast show links are rejected up front.
    private static readonly string[] SpotifyKinds = ["track", "album", "playlist", "episode"];

    public static bool IsValid(string? value) => value is Local or SoundCloud or Spotify;

    public static string Normalize(string? value)
    {
        var v = (value ?? string.Empty).Trim().ToLowerInvariant();
        return IsValid(v) ? v : Local;
    }

    public static MusicSourceKind KindOf(string? value) => Normalize(value) switch
    {
        SoundCloud => MusicSourceKind.SoundCloud,
        Spotify => MusicSourceKind.Spotify,
        _ => MusicSourceKind.Local,
    };

    public static string Key(MusicSourceKind kind) => kind switch
    {
        MusicSourceKind.SoundCloud => SoundCloud,
        MusicSourceKind.Spotify => Spotify,
        _ => Local,
    };

    public static string Label(MusicSourceKind kind) => kind switch
    {
        MusicSourceKind.SoundCloud => "SoundCloud",
        MusicSourceKind.Spotify => "Spotify",
        _ => "Local",
    };

    public static string? NormalizeSettingUrl(MusicSourceKind kind, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || kind == MusicSourceKind.Local)
            return null;
        return TryNormalise(kind, raw, out var link, out _) && link is not null ? link.Canonical : null;
    }

    public const string ClientIdErrorMessage = "Client ID should be 1-64 letters or digits.";

    public static bool TryNormalizeClientId(string? raw, out string? normalized)
    {
        var v = (raw ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            normalized = null;
            return true;
        }
        if (v.Length <= 64 && ClientIdPattern.IsMatch(v))
        {
            normalized = v;
            return true;
        }
        normalized = raw;
        return false;
    }

    public static string? NormalizeClientId(string? raw) =>
        TryNormalizeClientId(raw, out var normalized) ? normalized : null;

    public static string? NormalizeDisplayName(string? raw)
    {
        var src = (raw ?? string.Empty).Trim();
        if (src.Length == 0)
            return null;
        // /me is remote text drawn in the box: keep valid pairs, drop control/format junk (incl. bidi overrides) and lone surrogates.
        var sb = new StringBuilder(src.Length);
        for (var i = 0; i < src.Length; i++)
        {
            var c = src[i];
            if (char.IsHighSurrogate(c) && i + 1 < src.Length && char.IsLowSurrogate(src[i + 1]))
            {
                var rune = new Rune(c, src[i + 1]);
                i++;
                if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format)
                    continue;
                sb.Append(rune.ToString());
                continue;
            }
            if (char.IsSurrogate(c) || char.IsControl(c))
                continue;
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format)
                continue;
            sb.Append(c);
        }
        var v = sb.ToString().Trim();
        if (v.Length == 0)
            return null;
        if (v.Length > 64)
        {
            var cut = 64;
            if (char.IsHighSurrogate(v[cut - 1]))
                cut--;
            v = v[..cut].Trim();
        }
        return v;
    }

    /// <summary>Validates a pasted link and turns it into the canonical form the host loads. One place, offline-testable.</summary>
    public static bool TryNormalise(MusicSourceKind kind, string? raw, out NormalizedLink? link, out string error)
    {
        link = null;
        error = RejectMessage;
        if (kind == MusicSourceKind.Local)
            return false;
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0 || text.Length > MaxLinkLength || text.Any(char.IsWhiteSpace))
            return false;
        return kind == MusicSourceKind.SoundCloud
            ? TrySoundCloud(text, out link, out error)
            : TrySpotify(text, out link);
    }

    private static bool TrySoundCloud(string text, out NormalizedLink? link, out string error)
    {
        link = null;
        error = RejectMessage;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        var host = uri.Host.ToLowerInvariant();
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (host == "on.soundcloud.com")
        {
            if (segments.Length != 1 || !ShortId.IsMatch(segments[0]))
                return false;
            link = Make(ShortLinkPrefix + segments[0], segments[0]);
            return true;
        }
        if (host is not ("soundcloud.com" or "www.soundcloud.com" or "m.soundcloud.com"))
            return false;
        if (segments.Length is < 1 or > 3 || segments.Any(s => !SoundCloudSegment.IsMatch(s)))
            return false;
        if (!QueryAllowed(uri.Query))
            return false;
        var path = string.Join('/', segments);
        link = Make("https://soundcloud.com/" + path, segments[^1]);
        return true;

        static NormalizedLink Make(string canonical, string id) =>
            new(MusicSourceKind.SoundCloud, id, canonical, string.Empty);
    }

    public static bool IsSoundCloudShortLink(NormalizedLink link) =>
        link.Kind == MusicSourceKind.SoundCloud && link.Canonical.StartsWith(ShortLinkPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Follows an on.soundcloud.com redirect (max 5 hops, 8 s) to its canonical soundcloud.com path. The widget 404s
    /// unresolved short links, so the host resolves before sending load; failures return the shared error text.
    /// </summary>
    public static async Task<(NormalizedLink? Resolved, string Error)> ResolveSoundCloudShortLinkAsync(NormalizedLink shortLink, CancellationToken cancel = default)
    {
        if (!IsSoundCloudShortLink(shortLink))
            return (shortLink, string.Empty);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, shortLink.Canonical);
            using var response = await ResolverHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            var final = response.RequestMessage?.RequestUri;
            if (final is null || !string.Equals(final.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return (null, ShortLinkMessage);
            var canonical = final.GetLeftPart(UriPartial.Path);
            if (TryNormalise(MusicSourceKind.SoundCloud, canonical, out var resolved, out _) && resolved is not null &&
                !IsSoundCloudShortLink(resolved) &&
                resolved.Canonical.StartsWith("https://soundcloud.com/", StringComparison.Ordinal))
            {
                return (resolved, string.Empty);
            }
            return (null, ShortLinkMessage);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or InvalidOperationException or UriFormatException)
        {
            return (null, ShortLinkMessage);
        }
    }

    private static bool TrySpotify(string text, out NormalizedLink? link)
    {
        link = null;
        if (text.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = text.Split(':');
            if (parts.Length != 3)
                return false;
            var kind = parts[1].ToLowerInvariant();
            if (!SpotifyKinds.Contains(kind) || !SpotifyId.IsMatch(parts[2]))
                return false;
            link = Make(kind, parts[2]);
            return true;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        if (!string.Equals(uri.Host, "open.spotify.com", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Host, "play.spotify.com", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!QueryAllowed(uri.Query))
            return false;
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var index = 0;
        if (segments.Length >= 2 && segments[0].StartsWith("intl-", StringComparison.OrdinalIgnoreCase))
            index = 1;
        if (segments.Length - index != 2)
            return false;
        var spotifyKind = segments[index].ToLowerInvariant();
        var id = segments[index + 1];
        if (!SpotifyKinds.Contains(spotifyKind) || !SpotifyId.IsMatch(id))
            return false;
        link = Make(spotifyKind, id);
        return true;

        static NormalizedLink Make(string kind, string id) =>
            new(MusicSourceKind.Spotify, id, $"https://open.spotify.com/{kind}/{id}", $"spotify:{kind}:{id}");
    }

    private static bool QueryAllowed(string query)
    {
        if (string.IsNullOrEmpty(query) || query == "?")
            return true;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var key = pair.Split('=', 2)[0];
            // Share sheets append utm_* tracking; the canonical URL drops the whole query.
            if (!string.Equals(key, "si", StringComparison.OrdinalIgnoreCase) &&
                !key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }
}
