using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Suspicion.Launcher;

/// <summary>Where the effective Spotify Client ID came from; drives env-pin UI rules and the connect path.</summary>
public enum EffectiveClientSource { EnvOff, EnvCustom, SettingsCustom, BuiltIn, None }

/// <summary>Opt-in Spotify account link: Authorization Code + PKCE on a 127.0.0.1 loopback listener, no client secret.</summary>
internal static class SpotifyAuth
{
    // Public desktop ("keymaster") Client ID shared by librespot / ncspot / spotify_player. Its loopback
    // redirect path is /login; a dashboard app passed through SUSPICION_SPOTIFY_CLIENT_ID uses /callback.
    public const string BuiltInClientId = "65b708073fc0480ea92a077233ca87bd";
    public const string ClientIdEnvVar = "SUSPICION_SPOTIFY_CLIENT_ID";
    public const string BuiltInRedirectPath = "/login";
    public const string CustomRedirectPath = "/callback";
    public const int BuiltInPreferredPort = 8898;
    public const int CustomPreferredPort = 8000;
    private const string AuthorizeUrl = "https://accounts.spotify.com/authorize";
    private const string TokenUrl = "https://accounts.spotify.com/api/token";
    private const string ApiBase = "https://api.spotify.com/v1";
    private const string Scopes = "streaming user-read-email user-read-private user-read-playback-state user-modify-playback-state user-read-currently-playing";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly SemaphoreSlim RefreshLock = new(1, 1);

    public const string CancelledText = "Spotify sign-in was cancelled.";
    public const string TimeoutText = "Spotify sign-in timed out — if Spotify showed an error page, paste your own Client ID and try again.";
    public const string InvalidClientText = "Spotify rejected the Client ID — use your own Client ID.";
    public const string RefusedText = "Spotify sign-in was refused.";
    public const string NetworkText = "Can't reach Spotify — check your connection.";
    public const string ScopeText = "Spotify refused the requested permissions.";
    public const string ExpiredGrantText = "Spotify sign-in expired — press Connect Spotify again.";
    public const string RateLimitedText = "Spotify is rate-limiting this Client ID — wait a moment or paste your own Client ID.";
    public const string LimitedStatusText = "Spotify limited the built-in Client ID — paste your own Client ID for in-app playback.";
    public const string BrowserOpenFailedText = "Could not open the browser for Spotify sign-in.";
    public const string GenericFailedText = "Spotify sign-in failed. Try Connect again.";

    internal sealed record ConnectResult(bool Ok, string? DisplayName, bool Premium, string? Error, bool Limited = false);

    internal enum MeStatus { Ok, RateLimited, Failed }

    internal readonly record struct MeResult(MeStatus Status, string? DisplayName, bool Premium);

    internal enum PlayOutcome { Ok, RateLimited, Failed }

    public readonly record struct ClientIdResolution(string? ClientId, EffectiveClientSource Source);

    public static bool IsEnvOff(string? envOverride = null)
    {
        var v = (envOverride ?? Environment.GetEnvironmentVariable(ClientIdEnvVar) ?? string.Empty).Trim();
        return v.Equals("off", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("none", StringComparison.OrdinalIgnoreCase) || v == "0";
    }

    /// <summary>
    /// Resolves the Client ID for this launch: env override > saved custom ID > bundled public desktop ID.
    /// env off/none/0 disables the bundled ID (saved custom stays usable; otherwise NoClientId/null).
    /// </summary>
    public static ClientIdResolution ResolveClientId(string? settingsId = null, string? envOverride = null)
    {
        var saved = MusicSources.NormalizeClientId(settingsId);
        if (IsEnvOff(envOverride))
        {
            if (saved is not null && !IsBuiltInClientId(saved))
                return new ClientIdResolution(saved, EffectiveClientSource.EnvOff);
            return new ClientIdResolution(null, EffectiveClientSource.None);
        }
        var env = (envOverride ?? Environment.GetEnvironmentVariable(ClientIdEnvVar) ?? string.Empty).Trim();
        if (env.Length > 0 && MusicSources.TryNormalizeClientId(env, out var envId) && envId is not null)
        {
            if (IsBuiltInClientId(envId))
                return new ClientIdResolution(BuiltInClientId, EffectiveClientSource.BuiltIn);
            return new ClientIdResolution(envId, EffectiveClientSource.EnvCustom);
        }
        if (saved is not null && !IsBuiltInClientId(saved))
            return new ClientIdResolution(saved, EffectiveClientSource.SettingsCustom);
        return new ClientIdResolution(BuiltInClientId, EffectiveClientSource.BuiltIn);
    }

    public static string? EffectiveClientId(string? settingsId = null, string? envOverride = null) =>
        ResolveClientId(settingsId, envOverride).ClientId;

    public static bool IsBuiltInClientId(string clientId) =>
        string.Equals(clientId, BuiltInClientId, StringComparison.Ordinal);

    public static string RedirectPathFor(string clientId) =>
        IsBuiltInClientId(clientId) ? BuiltInRedirectPath : CustomRedirectPath;

    public static int PreferredPortFor(string clientId) =>
        IsBuiltInClientId(clientId) ? BuiltInPreferredPort : CustomPreferredPort;

    public static string AuthorizeEndpoint(string clientId, string redirectUri, string state, string challenge) =>
        AuthorizeUrl +
        "?client_id=" + Uri.EscapeDataString(clientId) +
        "&response_type=code" +
        "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
        "&state=" + state +
        "&scope=" + Uri.EscapeDataString(Scopes) +
        "&code_challenge_method=S256" +
        "&code_challenge=" + challenge;

    private static string? AuthStub()
    {
        var v = (Environment.GetEnvironmentVariable("SUSPICION_SPOTIFY_AUTH_STUB") ?? string.Empty).Trim().ToLowerInvariant();
        return v switch
        {
            "premium" or "free" or "denied" or "fail" => v,
            "network" => "fail",
            "timeout" => "timeout",
            "invalid_client" or "invalid-client" => "invalid_client",
            "rate-limited" or "limited" => "limited",
            _ => null,
        };
    }

    public static async Task<ConnectResult> ConnectAsync(string clientId, LauncherPaths paths, CancellationToken cancel = default)
    {
        var stub = AuthStub();
        if (stub is not null)
        {
            if (stub != "timeout")
            {
                try
                {
                    await Task.Delay(250, cancel);
                }
                catch (OperationCanceledException)
                {
                    return new ConnectResult(false, null, false, CancelledText);
                }
            }
            switch (stub)
            {
                case "denied":
                    return new ConnectResult(false, null, false, CancelledText);
                case "fail":
                    return new ConnectResult(false, null, false, NetworkText);
                case "timeout":
                    return new ConnectResult(false, null, false, TimeoutText);
                case "invalid_client":
                    return new ConnectResult(false, null, false, InvalidClientText);
            }
            TokenStore.Save(paths, new SpotifyTokenData
            {
                Access = "stub-access",
                Refresh = "stub-refresh",
                ExpiresUtc = DateTime.UtcNow.AddHours(1),
                ClientId = clientId,
            });
            var limited = stub == "limited";
            return new ConnectResult(true, "Stub Listener", stub == "premium" || limited, null, limited);
        }

        // Built-in keymaster uses /login (port 8898); an env override dashboard app uses /callback (port 8000).
        // Any free loopback port is allowed with PKCE; fall back to an ephemeral port when the preferred one is busy.
        var redirectPath = RedirectPathFor(clientId);
        var listener = new TcpListener(IPAddress.Loopback, PreferredPortFor(clientId));
        try
        {
            try
            {
                listener.Start();
            }
            catch (SocketException)
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
            }
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirect = $"http://127.0.0.1:{port}{redirectPath}";
            var verifier = RandomString(64);
            var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var url = AuthorizeEndpoint(clientId, redirect, state, challenge);

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
            {
                return new ConnectResult(false, null, false, BrowserOpenFailedText);
            }

            string? code = null;
            string? error = null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(180));
            while (code is null && error is null)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    return new ConnectResult(false, null, false, cancel.IsCancellationRequested ? CancelledText : TimeoutText);
                }
                using (client)
                {
                    // A speculative preconnect or probe must not stall the loop until the 180 s overall timeout.
                    using var perClient = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                    perClient.CancelAfter(TimeSpan.FromSeconds(5));
                    try
                    {
                        using var stream = client.GetStream();
                        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                        var requestLine = await reader.ReadLineAsync(perClient.Token) ?? string.Empty;
                        string? header;
                        while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync(perClient.Token))) { }
                        var path = requestLine.Split(' ') is [_, var p, _] ? p : string.Empty;
                        if (path != redirectPath && !path.StartsWith(redirectPath + "?", StringComparison.Ordinal))
                        {
                            await WriteResponseAsync(stream, 404, "Not found");
                            continue;
                        }
                        Dictionary<string, string> query;
                        try
                        {
                            query = ParseQuery(path);
                        }
                        catch (FormatException)
                        {
                            // Malformed %-escape in the query (e.g. ?state=%ZZ): reject this request, keep listening.
                            await WriteResponseAsync(stream, 400, "Bad request — close this tab and try again.");
                            continue;
                        }
                        if (!query.TryGetValue("state", out var gotState) || !string.Equals(gotState, state, StringComparison.Ordinal))
                        {
                            await WriteResponseAsync(stream, 400, "State mismatch — close this tab and try again.");
                            continue;
                        }
                        if (query.TryGetValue("error", out var err))
                        {
                            error = CallbackErrorText(err);
                            await WriteResponseAsync(stream, 200, "Suspicion VI was not connected. You can close this tab.");
                            break;
                        }
                        if (!query.TryGetValue("code", out var gotCode) || string.IsNullOrEmpty(gotCode))
                        {
                            await WriteResponseAsync(stream, 400, "Missing code — close this tab and try again.");
                            continue;
                        }
                        code = gotCode;
                        await WriteResponseAsync(stream, 200, "Suspicion VI is connected to Spotify. You can close this tab.");
                    }
                    catch (OperationCanceledException) when (!timeout.IsCancellationRequested)
                    {
                        continue;
                    }
                    catch (OperationCanceledException)
                    {
                        return new ConnectResult(false, null, false, cancel.IsCancellationRequested ? CancelledText : TimeoutText);
                    }
                }
            }
            if (error is not null || code is null)
                return new ConnectResult(false, null, false, error ?? "Spotify sign-in failed.");

            var fields = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirect,
                ["client_id"] = clientId,
                ["code_verifier"] = verifier,
            };
            HttpStatusCode status;
            string tokenBody;
            TimeSpan? retryAfter = null;
            using (var form = new FormUrlEncodedContent(fields))
            using (var response = await Http.PostAsync(TokenUrl, form, timeout.Token))
            {
                status = response.StatusCode;
                tokenBody = await response.Content.ReadAsStringAsync(timeout.Token);
                if (status == HttpStatusCode.TooManyRequests)
                    retryAfter = SmallRetryAfter(response);
            }
            if (status == HttpStatusCode.TooManyRequests && retryAfter is { } wait)
            {
                await Task.Delay(wait, timeout.Token);
                using var retryForm = new FormUrlEncodedContent(fields);
                using var retry = await Http.PostAsync(TokenUrl, retryForm, timeout.Token);
                status = retry.StatusCode;
                tokenBody = await retry.Content.ReadAsStringAsync(timeout.Token);
            }
            if ((int)status < 200 || (int)status >= 300)
                return new ConnectResult(false, null, false, TokenEndpointError(status, tokenBody));
            using var doc = JsonDocument.Parse(tokenBody);
            var root = doc.RootElement;
            var access = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            var refresh = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
            var expiresIn = root.TryGetProperty("expires_in", out var ei) && ei.TryGetDouble(out var secs) ? secs : 3600;
            if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh))
                return new ConnectResult(false, null, false, GenericFailedText);
            var data = new SpotifyTokenData { Access = access, Refresh = refresh, ExpiresUtc = DateTime.UtcNow.AddSeconds(expiresIn), ClientId = clientId };
            TokenStore.Save(paths, data);
            var me = await GetMeAsync(clientId, paths, timeout.Token);
            if (me.Status == MeStatus.RateLimited)
                return new ConnectResult(true, null, false, null, Limited: true);
            if (me.Status != MeStatus.Ok)
                return new ConnectResult(true, null, false, null);
            return new ConnectResult(true, me.DisplayName, me.Premium, null);
        }
        catch (OperationCanceledException)
        {
            return new ConnectResult(false, null, false, cancel.IsCancellationRequested ? CancelledText : TimeoutText);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or SocketException or JsonException or InvalidOperationException)
        {
            return new ConnectResult(false, null, false, NetworkText);
        }
        finally
        {
            try { listener.Stop(); } catch (SocketException) { }
        }
    }

    /// <summary>Returns a usable access token, refreshing once when it is close to expiry or after a 401.</summary>
    public static async Task<string?> GetAccessTokenAsync(string clientId, LauncherPaths paths, bool forceRefresh = false, CancellationToken cancel = default)
    {
        await RefreshLock.WaitAsync(cancel);
        try
        {
            var data = TokenStore.Load(paths);
            if (data is null)
                return null;
            if (AuthStub() is not null)
            {
                // Stub mode never touches the network: a forced refresh fails, otherwise the cached token is reused while fresh.
                if (forceRefresh)
                    return null;
                return !string.IsNullOrEmpty(data.Access) && data.ExpiresUtc > DateTime.UtcNow.AddMinutes(2) ? data.Access : null;
            }
            if (!forceRefresh && !string.IsNullOrEmpty(data.Access) && data.ExpiresUtc > DateTime.UtcNow.AddMinutes(2))
                return data.Access;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = data.Refresh,
                ["client_id"] = clientId,
            });
            using var response = await Http.PostAsync(TokenUrl, form, cancel);
            if (!response.IsSuccessStatusCode)
                return null;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            var root = doc.RootElement;
            var access = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            if (string.IsNullOrEmpty(access))
                return null;
            data.Access = access;
            if (root.TryGetProperty("refresh_token", out var rt) && rt.GetString() is { Length: > 0 } rotated)
                data.Refresh = rotated;
            var expiresIn = root.TryGetProperty("expires_in", out var ei) && ei.TryGetDouble(out var secs) ? secs : 3600;
            data.ExpiresUtc = DateTime.UtcNow.AddSeconds(expiresIn);
            // Rebind on refresh too: a legacy token refreshed with the effective ID is now bound to it.
            data.ClientId = clientId;
            TokenStore.Save(paths, data);
            return access;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or JsonException or OperationCanceledException)
        {
            return null;
        }
        finally
        {
            RefreshLock.Release();
        }
    }

    public static async Task<MeResult> GetMeAsync(string clientId, LauncherPaths paths, CancellationToken cancel = default)
    {
        using var response = await SendApiAsync(clientId, paths, HttpMethod.Get, "/me", null, cancel);
        if (response is null)
            return new MeResult(MeStatus.Failed, null, false);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return new MeResult(MeStatus.RateLimited, null, false);
        if (!response.IsSuccessStatusCode)
            return new MeResult(MeStatus.Failed, null, false);
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            var root = doc.RootElement;
            var name = root.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String ? dn.GetString() : null;
            var product = root.TryGetProperty("product", out var pr) && pr.ValueKind == JsonValueKind.String ? pr.GetString() : null;
            return new MeResult(MeStatus.Ok, name, string.Equals(product, "premium", StringComparison.OrdinalIgnoreCase));
        }
        catch (JsonException)
        {
            return new MeResult(MeStatus.Failed, null, false);
        }
    }

    public static async Task<PlayOutcome> PlayAsync(string clientId, LauncherPaths paths, string deviceId, NormalizedLink link)
    {
        var body = link.SpotifyKind is "track" or "episode"
            ? JsonSerializer.Serialize(new { uris = new[] { link.SpotifyUri } })
            : JsonSerializer.Serialize(new { context_uri = link.SpotifyUri });
        var path = "/me/player/play?device_id=" + Uri.EscapeDataString(deviceId);
        using var first = await SendApiAsync(clientId, paths, HttpMethod.Put, path, body);
        if (first is not null && first.IsSuccessStatusCode)
            return PlayOutcome.Ok;
        if (first is not null && first.StatusCode == HttpStatusCode.TooManyRequests)
            return PlayOutcome.RateLimited;
        // The SDK device may not be the active one yet: transfer, then retry once.
        var transfer = JsonSerializer.Serialize(new { device_ids = new[] { deviceId }, play = false });
        using var moved = await SendApiAsync(clientId, paths, HttpMethod.Put, "/me/player", transfer);
        if (moved is null || !moved.IsSuccessStatusCode)
            return moved?.StatusCode == HttpStatusCode.TooManyRequests ? PlayOutcome.RateLimited : PlayOutcome.Failed;
        using var second = await SendApiAsync(clientId, paths, HttpMethod.Put, path, body);
        if (second is not null && second.IsSuccessStatusCode)
            return PlayOutcome.Ok;
        return second?.StatusCode == HttpStatusCode.TooManyRequests ? PlayOutcome.RateLimited : PlayOutcome.Failed;
    }

    public static Task<bool> PauseAsync(string clientId, LauncherPaths paths, string deviceId) =>
        SendSimpleAsync(clientId, paths, HttpMethod.Put, "/me/player/pause?device_id=" + Uri.EscapeDataString(deviceId), null);

    public static Task<bool> NextAsync(string clientId, LauncherPaths paths, string deviceId) =>
        SendSimpleAsync(clientId, paths, HttpMethod.Post, "/me/player/next?device_id=" + Uri.EscapeDataString(deviceId), null);

    public static Task<bool> PreviousAsync(string clientId, LauncherPaths paths, string deviceId) =>
        SendSimpleAsync(clientId, paths, HttpMethod.Post, "/me/player/previous?device_id=" + Uri.EscapeDataString(deviceId), null);

    public static Task<bool> SeekAsync(string clientId, LauncherPaths paths, string deviceId, long positionMs) =>
        SendSimpleAsync(clientId, paths, HttpMethod.Put,
            "/me/player/seek?position_ms=" + positionMs + "&device_id=" + Uri.EscapeDataString(deviceId), null);

    private static async Task<bool> SendSimpleAsync(string clientId, LauncherPaths paths, HttpMethod method, string path, string? body)
    {
        using var response = await SendApiAsync(clientId, paths, method, path, body);
        return response is not null && response.IsSuccessStatusCode;
    }

    private static async Task<HttpResponseMessage?> SendApiAsync(string clientId, LauncherPaths paths, HttpMethod method, string path, string? jsonBody, CancellationToken cancel = default)
    {
        // Stub runs never touch api.spotify.com (harness safety + no bogus bearer calls).
        if (AuthStub() is not null)
            return null;
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var token = await GetAccessTokenAsync(clientId, paths, forceRefresh: attempt > 0, cancel: cancel);
                if (string.IsNullOrEmpty(token))
                    return null;
                using var request = new HttpRequestMessage(method, ApiBase + path);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                if (jsonBody is not null)
                    request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                var response = await Http.SendAsync(request, cancel);
                if (response.StatusCode != HttpStatusCode.Unauthorized)
                    return response;
                response.Dispose();
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return null;
        }
    }

    private static string CallbackErrorText(string error) => error switch
    {
        "access_denied" => CancelledText,
        "invalid_client" => InvalidClientText,
        "invalid_scope" => ScopeText,
        _ => RefusedText,
    };

    // Only a short Retry-After gets one bounded retry; long or missing waits surface RateLimitedText.
    private static TimeSpan? SmallRetryAfter(HttpResponseMessage response)
    {
        var ra = response.Headers.RetryAfter;
        if (ra is null)
            return null;
        var wait = ra.Delta ?? (ra.Date is { } date ? date - DateTimeOffset.UtcNow : null);
        if (wait is not { } w || w <= TimeSpan.Zero || w > TimeSpan.FromSeconds(10))
            return null;
        return w;
    }

    private static string TokenEndpointError(HttpStatusCode status, string body)
    {
        var code = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
                code = err.GetString() ?? string.Empty;
        }
        catch (JsonException) { }
        if (status == HttpStatusCode.TooManyRequests)
            return RateLimitedText;
        return code switch
        {
            "invalid_client" => InvalidClientText,
            "invalid_grant" => ExpiredGrantText,
            "invalid_scope" => ScopeText,
            _ => NetworkText,
        };
    }

    private static string RandomString(int length)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";
        var limit = 256 - (256 % alphabet.Length);
        var sb = new StringBuilder(length);
        while (sb.Length < length)
        {
            foreach (var b in RandomNumberGenerator.GetBytes(length - sb.Length + 8))
            {
                if (b >= limit)
                    continue;
                sb.Append(alphabet[b % alphabet.Length]);
                if (sb.Length == length)
                    break;
            }
        }
        return sb.ToString();
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static Dictionary<string, string> ParseQuery(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var q = path.IndexOf('?');
        if (q < 0)
            return result;
        foreach (var pair in path[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            result[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
        }
        return result;
    }

    private static async Task WriteResponseAsync(Stream stream, int status, string message)
    {
        var body = "<!doctype html><meta charset=\"utf-8\"><title>Suspicion VI</title><body style=\"background:#0b0f18;color:#e6eefc;font:15px system-ui;padding:40px\">" +
                   WebUtility.HtmlEncode(message) + "</body>";
        var bytes = Encoding.UTF8.GetBytes(body);
        var reason = status == 200 ? "OK" : status == 404 ? "Not Found" : "Bad Request";
        var head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        await stream.WriteAsync(headBytes);
        await stream.WriteAsync(bytes);
        await stream.FlushAsync();
    }
}
