using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Suspicion.Launcher;

/// <summary>Decoded page → host event (contract §5.2). <see cref="Ev"/> is the switch key.</summary>
internal sealed record MusicPageEvent(
    string Ev,
    int Gen,
    string? Mode = null,
    string? Title = null,
    string? Author = null,
    string? ArtworkUrl = null,
    string? Uri = null,
    string? Code = null,
    string? Message = null,
    double Ms = 0,
    double DurationMs = 0,
    bool Paused = false);

/// <summary>
/// Hidden 1×1 WebView2 audio engine for online music. Lazy (nothing touches WebView2 until the first online
/// source needs it), single-flight, UI-thread only. The page is served from the virtual host music.local
/// mapped to the store's music\web folder, which is filled from the assembly's embedded assets.
/// </summary>
internal sealed class WebView2Host : IDisposable
{
    private const int MaxMessageChars = 16384;
    private const string AssetHost = "music.local";
    private const string PageUrl = "https://music.local/music.html";
    private const string HtmlResource = "SuspicionLauncher.music.html";
    private const string JsResource = "SuspicionLauncher.music.js";
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(15);

    private readonly MainForm _owner;
    private readonly LauncherPaths _paths;
    private readonly HashSet<string> _loggedUnknown = new(StringComparer.Ordinal);
    private readonly Queue<string> _pending = new();
    private WebView2? _webView;
    private CoreWebView2? _core;
    private Task<bool>? _creating;
    private TaskCompletionSource<bool>? _handshake;
    private Func<string>? _initFactory;
    private bool _initSent;
    private bool _handshakeDone;
    private bool _ready;
    private bool _failed;
    private bool _disposed;
    private int _gen;
    private int _recreatesLeft = 1;

    public event Action<MusicPageEvent>? PageEvent;
    /// <summary>Handshake finished and <c>init</c> was applied by the page.</summary>
    public event Action? Ready;
    /// <summary>Host died (ProcessFailed). Argument is true when one recreate is still allowed on the next open.</summary>
    public event Action<bool>? Crashed;
    /// <summary>Creation or handshake failed; the host is dead for the session. Argument is a diagnostic line.</summary>
    public event Action<string>? InitFailed;

    public bool IsPageReady => !_disposed && _ready && _core is not null;
    public bool IsFailed => _failed;
    public int CurrentGen => _gen;

    public WebView2Host(MainForm owner, LauncherPaths paths)
    {
        _owner = owner;
        _paths = paths;
    }

    // ---------- commands (contract §5.1) ----------

    public static string BuildInitCommand(double volume, string accent) =>
        Command("init", new Dictionary<string, object?>
        {
            ["soundcloud"] = true,
            ["spotify"] = true,
            ["volume"] = Math.Clamp(volume, 0d, 1d),
            ["accent"] = accent,
        });

    public void SendPlay() => Send(Command("play"));
    public void SendPause() => Send(Command("pause"));
    public void SendToggle() => Send(Command("toggle"));
    public void SendVolume(double value) => Send(Command("volume", new Dictionary<string, object?> { ["value"] = Math.Clamp(value, 0d, 1d) }));
    public void SendSeek(double ms) => Send(Command("seek", new Dictionary<string, object?> { ["ms"] = Math.Max(0d, ms) }));
    public void SendSpotifyToken(string accessToken, double expiresIn) =>
        Send(Command("spotify-token", new Dictionary<string, object?> { ["accessToken"] = accessToken, ["expiresIn"] = expiresIn }));
    public void SendSpotifyMode(string mode) =>
        Send(Command("spotify-mode", new Dictionary<string, object?> { ["mode"] = mode == "sdk" ? "sdk" : "embed" }));
    public void SendTeardown() => Send(Command("teardown"));

    /// <summary>Starts a new widget/controller. The only place <c>gen</c> is incremented; returns the new generation.</summary>
    public int SendLoad(string mode, string url, bool autoplay)
    {
        _gen++;
        Send(Command("load", new Dictionary<string, object?>
        {
            ["mode"] = mode,
            ["url"] = url,
            ["autoplay"] = autoplay,
            ["gen"] = _gen,
        }));
        return _gen;
    }

    private static string Command(string cmd, Dictionary<string, object?>? fields = null)
    {
        var msg = new Dictionary<string, object?> { ["v"] = 1, ["type"] = "cmd", ["cmd"] = cmd };
        if (fields is not null)
        {
            foreach (var pair in fields)
                msg[pair.Key] = pair.Value;
        }
        return JsonSerializer.Serialize(msg);
    }

    // ---------- creation ----------

    /// <summary>Creates the host once and completes the ready/init handshake. Never throws out.</summary>
    public async Task<bool> EnsureCreatedAsync(Func<string> initFactory)
    {
        if (_disposed || _failed)
            return false;
        if (_webView is not null && _core is not null)
            return _ready;
        if (_creating is not null)
            return await _creating;
        _initFactory = initFactory;
        var task = CreateCoreAsync();
        _creating = task;
        try
        {
            return await task;
        }
        finally
        {
            if (ReferenceEquals(_creating, task))
                _creating = null;
        }
    }

    private async Task<bool> CreateCoreAsync()
    {
        try
        {
            CopyWebAssets();
            if (_disposed)
                return false;
            var options = new CoreWebView2EnvironmentOptions(additionalBrowserArguments: "--autoplay-policy=no-user-gesture-required");
            var env = await CoreWebView2Environment.CreateAsync(null, _paths.WebView2Dir, options);
            if (_disposed)
                return false;

            var view = _owner.View;
            _ = view.Handle;
            var wv = new WebView2
            {
                Visible = false,
                TabStop = false,
                Location = new Point(0, 0),
                Size = new Size(1, 1),
            };
            view.Controls.Add(wv);
            _ = wv.Handle;
            _webView = wv;
            _initSent = false;
            _handshakeDone = false;
            _handshake = new TaskCompletionSource<bool>();
            await wv.EnsureCoreWebView2Async(env);
            if (_disposed || !ReferenceEquals(_webView, wv))
                return false;

            var core = wv.CoreWebView2 ?? throw new InvalidOperationException("CoreWebView2 was not created.");
            _core = core;

            var settings = core.Settings;
            settings.IsWebMessageEnabled = true;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsBuiltInErrorPageEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;

            core.SetVirtualHostNameToFolderMapping(AssetHost, _paths.MusicWebDir, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += OnNavigationCompleted;
            core.NewWindowRequested += OnNewWindowRequested;
            core.PermissionRequested += OnPermissionRequested;
            core.ProcessFailed += OnProcessFailed;
            core.WebMessageReceived += OnWebMessageReceived;

            core.Navigate(PageUrl);
            var readyTask = _handshake.Task;
            var finished = await Task.WhenAny(readyTask, Task.Delay(ReadyTimeout));
            if (finished != readyTask || !readyTask.Result)
                throw new TimeoutException("The music page did not become ready within 15 s.");
            if (_disposed)
                return false;

            _ready = true;
            FlushPending();
            Ready?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            if (_disposed)
                return false;
            var diagnostic = ex is TimeoutException
                ? "Music page did not become ready in 15 s."
                : ex.GetType().Name + ": " + ex.Message;
            Fail(diagnostic);
            return false;
        }
    }

    private void Fail(string diagnostic)
    {
        if (_failed)
            return;
        _failed = true;
        _ready = false;
        _handshake?.TrySetResult(false);
        _handshake = null;
        DisposeControl();
        WriteStatusFile(diagnostic);
        InitFailed?.Invoke(diagnostic);
    }

    private void CopyWebAssets()
    {
        var dir = _paths.MusicWebDir;
        Directory.CreateDirectory(dir);
        WriteAsset(HtmlResource, Path.Combine(dir, "music.html"));
        WriteAsset(JsResource, Path.Combine(dir, "music.js"));
    }

    private static void WriteAsset(string resourceName, string target)
    {
        using var stream = typeof(WebView2Host).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("Missing embedded asset " + resourceName);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        try
        {
            if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
                return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable copy gets overwritten through the atomic .part + move below.
        }
        var temp = target + ".part";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, target, overwrite: true);
    }

    private void WriteStatusFile(string diagnostic)
    {
        try
        {
            Directory.CreateDirectory(_paths.MusicDir);
            File.WriteAllText(_paths.MusicStatusFile, DateTime.UtcNow.ToString("o") + "  " + diagnostic);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // ---------- page events ----------

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_disposed)
            return;
        string json;
        try
        {
            json = e.WebMessageAsJson;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
        {
            return;
        }
        if (string.IsNullOrEmpty(json))
            return;
        if (json.Length > MaxMessageChars)
        {
            LogUnknown("oversize");
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                LogUnknown("non-object");
                return;
            }
            if (!root.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != 1)
            {
                LogUnknown("v?");
                return;
            }
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "ev")
            {
                LogUnknown("type?");
                return;
            }
            if (!root.TryGetProperty("ev", out var evProp) || evProp.ValueKind != JsonValueKind.String)
            {
                LogUnknown("ev?");
                return;
            }
            var ev = evProp.GetString() ?? string.Empty;
            switch (ev)
            {
                case "ready":
                    HandleReady();
                    return;
                case "loading":
                case "loaded":
                case "meta":
                case "play":
                case "pause":
                case "finish":
                case "progress":
                case "token-needed":
                case "error":
                case "torn-down":
                    break;
                default:
                    LogUnknown("ev:" + ev);
                    return;
            }
            if (!_ready)
                return;
            var gen = ReadInt(root, "gen", 0);
            if (gen != _gen)
                return; // stale widget from an older load
            PageEvent?.Invoke(new MusicPageEvent(
                ev,
                gen,
                Mode: ReadString(root, "mode"),
                Title: ReadString(root, "title"),
                Author: ReadString(root, "author"),
                ArtworkUrl: ReadString(root, "artworkUrl"),
                Uri: ReadString(root, "uri"),
                Code: ReadString(root, "code"),
                Message: ReadString(root, "message"),
                Ms: ReadDouble(root, "ms"),
                DurationMs: ReadDouble(root, "durationMs"),
                Paused: ReadBool(root, "paused")));
        }
        catch (JsonException)
        {
            LogUnknown("bad-json");
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException)
        {
            LogUnknown("parse");
        }
    }

    private void HandleReady()
    {
        if (!_initSent)
        {
            _initSent = true;
            var init = _initFactory?.Invoke();
            if (!string.IsNullOrEmpty(init))
                PostRaw(init);
            return;
        }
        if (_handshakeDone)
            return;
        _handshakeDone = true;
        _handshake?.TrySetResult(true);
    }

    private void LogUnknown(string key)
    {
        if (_loggedUnknown.Add(key))
            Debug.WriteLine("[suspicion-music] ignored page message: " + key);
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static int ReadInt(JsonElement root, string name, int fallback) =>
        root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : fallback;

    private static double ReadDouble(JsonElement root, string name, double fallback = 0) =>
        root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var n) && double.IsFinite(n) ? n : fallback;

    private static bool ReadBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    // ---------- core events ----------

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsAllowedNavigation(e.Uri))
            return;
        e.Cancel = true;
    }

    private static bool IsAllowedNavigation(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
            return false;
        if (string.Equals(uri, "about:blank", StringComparison.OrdinalIgnoreCase))
            return true;
        return Uri.TryCreate(uri, UriKind.Absolute, out var u) &&
               u.Scheme == Uri.UriSchemeHttps &&
               string.Equals(u.Host, AssetHost, StringComparison.OrdinalIgnoreCase);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_disposed || e.IsSuccess)
            return;
        if (_handshake is { Task.IsCompleted: false })
            _handshake.TrySetResult(false);
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e) => e.Handled = true;

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e) =>
        e.State = CoreWebView2PermissionState.Deny;

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e) => Crash();

    private void Crash()
    {
        if (_disposed || _failed || _webView is null)
            return;
        _ready = false;
        _handshake?.TrySetResult(false);
        _handshake = null;
        DisposeControl();
        var canRecreate = _recreatesLeft > 0;
        if (canRecreate)
            _recreatesLeft--;
        else
            _failed = true;
        Crashed?.Invoke(canRecreate);
    }

    // ---------- posting + teardown ----------

    private void Send(string json)
    {
        if (_disposed)
            return;
        if (!_ready || _core is null)
        {
            if (_pending.Count < 128)
                _pending.Enqueue(json);
            return;
        }
        PostRaw(json);
    }

    private void PostRaw(string json)
    {
        var core = _core;
        if (core is null)
            return;
        try
        {
            core.PostWebMessageAsJson(json);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
        {
        }
    }

    private void FlushPending()
    {
        while (_ready && _core is not null && _pending.Count > 0)
            PostRaw(_pending.Dequeue());
    }

    private void DisposeControl()
    {
        _pending.Clear();
        _initSent = false;
        _handshakeDone = false;
        var wv = _webView;
        _webView = null;
        _core = null;
        if (wv is null)
            return;
        try
        {
            if (wv.CoreWebView2 is { } core)
            {
                core.NavigationStarting -= OnNavigationStarting;
                core.NavigationCompleted -= OnNavigationCompleted;
                core.NewWindowRequested -= OnNewWindowRequested;
                core.PermissionRequested -= OnPermissionRequested;
                core.ProcessFailed -= OnProcessFailed;
                core.WebMessageReceived -= OnWebMessageReceived;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or COMException)
        {
        }
        try
        {
            if (wv.Parent is not null)
                wv.Parent.Controls.Remove(wv);
            wv.Dispose();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or COMException or Win32Exception)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        if (_ready && _core is not null)
        {
            try
            {
                _core.PostWebMessageAsJson(Command("teardown"));
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
            {
            }
        }
        _disposed = true;
        _ready = false;
        _handshake?.TrySetResult(false);
        _handshake = null;
        DisposeControl();
        PageEvent = null;
        Ready = null;
        Crashed = null;
        InitFailed = null;
    }
}
