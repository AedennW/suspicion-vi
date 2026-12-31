using System.Diagnostics;
using System.IO;

namespace Suspicion.Launcher;

/// <summary>Spotify Connect account card state; see contract addendum §1.3.</summary>
public enum SpotifyAccountState { NoClientId, Ready, Connecting, Connected }

/// <summary>
/// Music facade behind <see cref="MainForm.Music"/>: the local file player plus the two online sources
/// (SoundCloud widget, Spotify embed/SDK) driven through one hidden <see cref="WebView2Host"/>.
/// Nothing touches WebView2 until an online source is selected or the box is opened on one.
/// </summary>
public sealed class LauncherMusic : IDisposable
{
    private const string RuntimeMissingText = "Online sources need the Microsoft Edge WebView2 Runtime.";
    private const string CrashText = "Music engine crashed — reopen the music box to retry.";
    private const string LibraryText = "That track can't be played here — it may be private or blocked in your region.";
    private const string SoundCloudNetworkText = "Can't reach SoundCloud — check your connection.";
    private const string SpotifyNetworkText = "Can't reach Spotify — check your connection.";
    private const string NotPremiumText = "Full Spotify playback needs Premium — playing preview.";
    private const string SdkUnavailableText = "Spotify playback isn't available right now — using preview mode.";
    private const string ExpiredText = "Spotify session expired — reconnect.";
    private const string DisconnectedText = "Disconnected from Spotify.";

    private readonly LauncherPaths _paths;
    private LauncherSettings _settings;
    private readonly MainForm _owner;
    private readonly MusicPlayer _player;
    private readonly LocalSource _local;
    private readonly SoundCloudSource _soundCloud;
    private readonly SpotifySource _spotify;
    private readonly System.Windows.Forms.Timer _volTimer = new() { Interval = 60 };
    private WebView2Host? _host;
    private MusicSourceKind _source;
    private string? _statusText;
    private bool _statusIsError;
    private bool _gameOpen;
    private bool _resumeAfterGame;
    private bool _disposed;
    private bool _webViewAvailable = true;
    private bool _hostSuppressed;
    private bool _hostNeedsLoad;
    private bool _spotifyConnected;
    private bool _spotifyConnecting;
    private CancellationTokenSource? _connectCts;
    private int _connectEpoch;
    private bool _spotifySdkBlocked;
    private bool _spotifyNotPremium;
    private bool _spotifyAuthRetried;
    private volatile bool _tokenPushInFlight;
    private bool _profileChecked;
    private string _spotifyPageMode = "embed";
    private bool _pendingVolumeDirty;
    private double _pendingVolume;

    public event Action? Changed;
    public event Action<string>? Failed;

    public static string[] Kinds => MusicPlayer.Kinds;
    public const double DefaultVolume = MusicPlayer.DefaultVolume;

    public LauncherMusic(LauncherPaths paths, LauncherSettings settings, MainForm owner)
    {
        _paths = paths;
        _settings = settings;
        _owner = owner;
        _player = new MusicPlayer(paths, settings, owner);
        _local = new LocalSource(_player);
        _soundCloud = new SoundCloudSource(this);
        _spotify = new SpotifySource(this);
        _source = MusicSources.KindOf(settings.MusicSource);
        LoadSavedLink(_soundCloud, settings.MusicExternalUrlSoundCloud);
        LoadSavedLink(_spotify, settings.MusicExternalUrlSpotify);
        _hostSuppressed = string.Equals((Environment.GetEnvironmentVariable("SUSPICION_MUSIC_HOST") ?? string.Empty).Trim(), "off", StringComparison.OrdinalIgnoreCase);
        if (_hostSuppressed)
            _webViewAvailable = false;
        // Reconcile the account cache against the token file before any paint can read it (§1.7).
        var reconciled = false;
        if (settings.SpotifyClientId is null)
        {
            TokenStore.Delete(paths);
            if (settings.SpotifyDisplayName is not null) { settings.SpotifyDisplayName = null; reconciled = true; }
            if (settings.SpotifyPremium) { settings.SpotifyPremium = false; reconciled = true; }
            _spotifyConnected = false;
        }
        else if (TokenStore.HasToken(paths))
        {
            _spotifyConnected = true;
        }
        else
        {
            _spotifyConnected = false;
            if (settings.SpotifyDisplayName is not null) { settings.SpotifyDisplayName = null; reconciled = true; }
            if (settings.SpotifyPremium) { settings.SpotifyPremium = false; reconciled = true; }
        }
        if (reconciled)
            SaveSettings();
        _player.Changed += OnLocalChanged;
        _player.Failed += OnLocalFailed;
        _volTimer.Tick += (_, _) => FlushVolume();
    }

    private void SaveSettings()
    {
        try { _settings.Save(_paths); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Post-restore sync: follow the new settings object, source and saved links.</summary>
    internal void RebindSettings(LauncherSettings settings)
    {
        _settings = settings;
        _player.RebindSettings(settings);
        var source = MusicSources.KindOf(settings.MusicSource);
        if (source != _source)
        {
            if (_source != MusicSourceKind.Local)
            {
                var old = CurrentOnline;
                old.WantPlay = false;
                old.IsPlaying = false;
                if (_host is { IsPageReady: true })
                    _host.SendPause();
            }
            _source = source;
            _resumeAfterGame = false;
            ClearStatus();
        }
        _soundCloud.ClearLink();
        _spotify.ClearLink();
        LoadSavedLink(_soundCloud, settings.MusicExternalUrlSoundCloud);
        LoadSavedLink(_spotify, settings.MusicExternalUrlSpotify);
        Changed?.Invoke();
    }

    private static void LoadSavedLink(OnlineSource source, string? raw)
    {
        if (!string.IsNullOrWhiteSpace(raw) && MusicSources.TryNormalise(source.Kind, raw, out var link, out _) && link is not null)
            source.SetLink(link);
    }

    // ---------- existing surface ----------

    public string MusicDir => _paths.MusicDir;
    public bool HasSong => _source == MusicSourceKind.Local ? _player.HasSong : CurrentOnline.HasTrack;
    public bool HasTrack => HasSong;
    public bool IsPlaying => _source == MusicSourceKind.Local ? _player.IsPlaying : CurrentOnline.IsPlaying;
    public MusicSourceKind Source => _source;
    public bool Loading => _source != MusicSourceKind.Local && CurrentOnline.Loading;
    public string? ExternalUrl => _source == MusicSourceKind.Local ? null : CurrentOnline.CanonicalUrl;
    public string? StatusText => _statusText;
    public bool StatusIsError => _statusIsError;
    public bool OnlineReady => _host is { IsPageReady: true };
    public bool WebViewAvailable => _webViewAvailable;
    public bool SpotifyConnected => _spotifyConnected;
    public string? SpotifyClientId => MusicSources.NormalizeClientId(_settings.SpotifyClientId);
    public string? SpotifyDisplayName => MusicSources.NormalizeDisplayName(_settings.SpotifyDisplayName);
    public bool SpotifyConnecting => _spotifyConnecting;
    public bool SpotifyPremium => _settings.SpotifyPremium;
    public SpotifyAccountState SpotifyAccountState =>
        _spotifyConnected ? SpotifyAccountState.Connected
        : _spotifyConnecting ? SpotifyAccountState.Connecting
        : SpotifyClientId is not null ? SpotifyAccountState.Ready
        : SpotifyAccountState.NoClientId;
    public bool SpotifyCanConnect => SpotifyAccountState == SpotifyAccountState.Ready;
    public bool StartAtSupported => _source == MusicSourceKind.Local;
    public int StartSecond => _source == MusicSourceKind.Local ? _player.StartSecond : 0;
    public bool Fixed => _source == MusicSourceKind.Local && _player.Fixed;
    public string? SongPath => _source == MusicSourceKind.Local ? _player.SongPath : null;
    public double DurationSeconds => _source == MusicSourceKind.Local ? _player.DurationSeconds : CurrentOnline.DurationSeconds;
    public string SourceSubtitle => _source switch
    {
        MusicSourceKind.Local => _local.Subtitle,
        MusicSourceKind.Spotify => _spotify.Subtitle,
        _ => _soundCloud.Subtitle,
    };

    public string? SongName
    {
        get
        {
            if (_source == MusicSourceKind.Local)
                return _player.SongName;
            var src = CurrentOnline;
            if (!string.IsNullOrWhiteSpace(src.Title))
                return src.Title;
            return _source == MusicSourceKind.Spotify ? "Spotify" : "SoundCloud";
        }
    }

    public double Volume
    {
        get => Math.Clamp(_settings.MusicVolume, 0d, 1d);
        set
        {
            var v = Math.Clamp(value, 0d, 1d);
            _settings.MusicVolume = v;
            _player.Volume = v;
            _pendingVolume = v;
            _pendingVolumeDirty = true;
            if (!_volTimer.Enabled)
                _volTimer.Start();
        }
    }

    public int VolumePercent
    {
        get => (int)Math.Round(Volume * 100d);
        set => Volume = Math.Clamp(value, 0, 100) / 100d;
    }

    public bool AutoStart
    {
        get => _settings.MusicAutoStart;
        set => _settings.MusicAutoStart = value;
    }

    public bool GameOpen
    {
        get => _gameOpen;
        set
        {
            if (_gameOpen == value)
                return;
            _gameOpen = value;
            _player.GameOpen = value;
            if (value)
            {
                _resumeAfterGame = IsPlaying;
                if (_source == MusicSourceKind.Local)
                {
                    _player.Hush();
                }
                else
                {
                    var src = CurrentOnline;
                    src.WantPlay = false;
                    src.IsPlaying = false;
                    if (_host is { IsPageReady: true })
                        _host.SendPause();
                }
            }
            else
            {
                var resume = _resumeAfterGame;
                _resumeAfterGame = false;
                if (resume)
                {
                    if (_source == MusicSourceKind.Local)
                        _player.Play();
                    else
                        ResumeOnlineAfterGame();
                }
            }
            if (!_disposed)
                Changed?.Invoke();
        }
    }

    // ---------- local-only wrappers ----------

    public string? Choose(string from) => _player.Choose(from);
    public void Remove() => _player.Remove();
    public bool SetStart(int second) => _source == MusicSourceKind.Local && _player.SetStart(second);

    // ---------- transport ----------

    public void Play()
    {
        if (_disposed)
            return;
        if (_source == MusicSourceKind.Local)
        {
            _player.Play();
            return;
        }
        if (_gameOpen)
            return;
        var src = CurrentOnline;
        if (src.Link is null)
            return;
        if (_host is { IsPageReady: true } && !_hostNeedsLoad)
        {
            if (src.Loading)
                src.WantPlay = true;
            else
                _host.SendPlay();
            return;
        }
        _ = LoadCurrentOnlineAsync(autoplay: true);
    }

    public void Pause()
    {
        if (_disposed)
            return;
        if (_source == MusicSourceKind.Local)
        {
            _player.Pause();
            return;
        }
        var src = CurrentOnline;
        src.WantPlay = false;
        if (src.IsPlaying)
        {
            src.IsPlaying = false;
            Changed?.Invoke();
        }
        if (_host is { IsPageReady: true } && !_hostNeedsLoad)
            _host.SendPause();
    }

    public void Toggle()
    {
        if (_disposed)
            return;
        if (_source == MusicSourceKind.Local)
        {
            _player.Toggle();
            return;
        }
        if (IsPlaying)
            Pause();
        else
            Play();
    }

    /// <summary>Fades the local player out when the game opens; online already paused on the GameOpen setter.</summary>
    public void Hush()
    {
        if (_source == MusicSourceKind.Local)
            _player.Hush();
    }

    internal void OnlinePlay(OnlineSource source)
    {
        if (_disposed || _source != source.Kind || _gameOpen)
            return;
        Play();
    }

    internal void OnlinePause(OnlineSource source)
    {
        if (_disposed || _source != source.Kind)
            return;
        Pause();
    }

    // ---------- source selection + links ----------

    public void SelectSource(MusicSourceKind kind)
    {
        if (_disposed)
            return;
        if (kind == _source)
        {
            if (kind != MusicSourceKind.Local)
            {
                if (!_webViewAvailable)
                {
                    SetStatus(RuntimeMissingText, true);
                    Changed?.Invoke();
                }
                else
                {
                    _ = ActivateCurrentOnlineAsync(forceLoad: false);
                }
            }
            return;
        }
        if (_source != MusicSourceKind.Local)
        {
            var old = CurrentOnline;
            old.WantPlay = false;
            old.IsPlaying = false;
            if (_host is { IsPageReady: true })
                _host.SendPause();
        }
        _source = kind;
        _settings.MusicSource = MusicSources.Key(kind);
        _owner.SaveSettings();
        _resumeAfterGame = false;
        ClearStatus();
        if (kind != MusicSourceKind.Local)
        {
            _player.Pause();
            if (!_webViewAvailable)
                SetStatus(RuntimeMissingText, true);
            else
                _ = ActivateCurrentOnlineAsync(forceLoad: true);
        }
        Changed?.Invoke();
    }

    /// <summary>Opening the music box while an online source is active creates/keeps the host warm. Never at startup.</summary>
    public void OnBoxOpened()
    {
        if (_disposed || _source == MusicSourceKind.Local)
            return;
        _ = ActivateCurrentOnlineAsync(forceLoad: false);
    }

    public void LoadExternal(string rawUrl)
    {
        if (_disposed || _source == MusicSourceKind.Local)
            return;
        var kind = _source;
        if (!MusicSources.TryNormalise(kind, rawUrl, out var link, out var error) || link is null)
        {
            SetStatus(error, true);
            Changed?.Invoke();
            return;
        }
        var src = OnlineFor(kind);
        src.SetLink(link);
        PersistUrl(kind, link.Canonical);
        _owner.SaveSettings();
        _spotifyAuthRetried = false;
        _resumeAfterGame = false;
        ClearStatus();
        if (!_webViewAvailable)
        {
            // Host off / runtime missing: the link is still kept, only playback cannot start (§1.8).
            SetStatus(RuntimeMissingText, true);
            Changed?.Invoke();
            return;
        }
        _ = LoadCurrentOnlineAsync(autoplay: true);
        Changed?.Invoke();
    }

    public void ClearExternal()
    {
        if (_disposed || _source == MusicSourceKind.Local)
            return;
        var src = CurrentOnline;
        src.WantPlay = false;
        src.IsPlaying = false;
        src.ClearLink();
        PersistUrl(_source, null);
        _owner.SaveSettings();
        ClearStatus();
        _resumeAfterGame = false;
        if (_host is { IsPageReady: true })
        {
            _host.SendPause();
            _host.SendTeardown();
        }
        Changed?.Invoke();
    }

    /// <summary>Validates and stores/clears the opt-in Spotify Client ID (account card, §1.7). True when accepted.</summary>
    public bool SaveSpotifyClientId(string? raw)
    {
        if (_disposed)
            return false;
        if (!MusicSources.TryNormalizeClientId(raw, out var normalized))
        {
            SetStatus(MusicSources.ClientIdErrorMessage, true);
            Changed?.Invoke();
            return false;
        }
        var changed = !string.Equals(normalized, _settings.SpotifyClientId, StringComparison.Ordinal);
        if (changed)
        {
            if (_spotifyConnecting)
                CancelSpotifyConnect();
            TokenStore.Delete(_paths);
            _settings.SpotifyDisplayName = null;
            _settings.SpotifyPremium = false;
            _spotifyConnected = false;
            _spotifySdkBlocked = false;
            _spotifyNotPremium = false;
            _spotifyAuthRetried = false;
            _profileChecked = false;
            _settings.SpotifyClientId = normalized;
            SaveSettings();
            SetStatus(normalized is null
                ? "Client ID cleared — Spotify plays 30 s previews."
                : "Client ID saved — press Connect Spotify.", false);
        }
        else
        {
            SetStatus(_spotifyConnected ? null : "Client ID saved — press Connect Spotify.", false);
        }
        if (_host is { IsPageReady: true })
        {
            EnsureSpotifyPageMode("embed");
            _spotify.ActiveSdk = false;
            if (_source == MusicSourceKind.Spotify && _spotify.Link is not null)
                _ = LoadSpotifyEmbedAsync(_spotify.Link, _spotify.IsPlaying || _spotify.LastAutoplay);
        }
        Changed?.Invoke();
        return true;
    }

    private void CancelSpotifyConnect()
    {
        _connectEpoch++;
        try { _connectCts?.Cancel(); } catch (ObjectDisposedException) { }
        _spotifyConnecting = false;
    }

    public void ConnectSpotify()
    {
        if (_disposed || _spotifyConnecting)
            return;
        var clientId = SpotifyClientId;
        if (clientId is null)
        {
            SetStatus("Add a Spotify Client ID first.", true);
            Changed?.Invoke();
            return;
        }
        _ = ConnectSpotifyAsync(clientId);
    }

    public void DisconnectSpotify()
    {
        if (_disposed)
            return;
        CancelSpotifyConnect();
        TokenStore.Delete(_paths);
        _settings.SpotifyDisplayName = null;
        _settings.SpotifyPremium = false;
        _spotifyConnected = false;
        _spotifySdkBlocked = false;
        _spotifyNotPremium = false;
        _spotifyAuthRetried = false;
        _profileChecked = false;
        SaveSettings();
        SetStatus(DisconnectedText, false);
        if (_host is { IsPageReady: true } && _source == MusicSourceKind.Spotify)
        {
            EnsureSpotifyPageMode("embed");
            _spotify.ActiveSdk = false;
            if (_spotify.Link is not null)
                _ = LoadSpotifyEmbedAsync(_spotify.Link, _spotify.IsPlaying || _spotify.LastAutoplay);
        }
        Changed?.Invoke();
    }

    /// <summary>Drops a dead Spotify session (refresh failed / SDK auth error) but keeps the saved Client ID.</summary>
    public void ExpireSpotifySession()
    {
        if (_disposed)
            return;
        CancelSpotifyConnect();
        TokenStore.Delete(_paths);
        _settings.SpotifyDisplayName = null;
        _settings.SpotifyPremium = false;
        _spotifyConnected = false;
        _spotifySdkBlocked = false;
        _spotifyNotPremium = false;
        _spotifyAuthRetried = false;
        _profileChecked = false;
        SaveSettings();
        SetStatus(ExpiredText, true);
        if (_host is { IsPageReady: true } && _source == MusicSourceKind.Spotify)
        {
            EnsureSpotifyPageMode("embed");
            _spotify.ActiveSdk = false;
            if (_spotify.Link is not null)
                _ = LoadSpotifyEmbedAsync(_spotify.Link, _spotify.IsPlaying || _spotify.LastAutoplay);
        }
        Changed?.Invoke();
    }

    // ---------- online internals ----------

    private OnlineSource CurrentOnline => OnlineFor(_source);

    private OnlineSource OnlineFor(MusicSourceKind kind) => kind == MusicSourceKind.Spotify ? _spotify : _soundCloud;

    // Do not gate on /me.product: Personal-mode apps no longer receive it. The page decides via not-premium / sdk-unavailable.
    private bool SpotifySdkEligible => _spotifyConnected && SpotifyClientId is not null && !_spotifySdkBlocked;

    private double TokenRemainingSeconds()
    {
        var data = TokenStore.Load(_paths);
        return data is null ? 3600d : Math.Max(60d, (data.ExpiresUtc - DateTime.UtcNow).TotalSeconds);
    }

    private bool WantsAutoplay() => _settings.MusicAutoStart && !_gameOpen;

    private void PersistUrl(MusicSourceKind kind, string? canonical)
    {
        if (kind == MusicSourceKind.SoundCloud)
            _settings.MusicExternalUrlSoundCloud = canonical;
        else if (kind == MusicSourceKind.Spotify)
            _settings.MusicExternalUrlSpotify = canonical;
    }

    private string BuildInitCommand() => WebView2Host.BuildInitCommand(Volume, _owner.View.MusicAccentHex());

    private void SetStatus(string? text, bool error)
    {
        _statusText = text;
        _statusIsError = error;
    }

    private void ClearStatus()
    {
        _statusText = null;
        _statusIsError = false;
    }

    private async Task<bool> EnsureHostAsync()
    {
        if (_disposed || !_webViewAvailable || _hostSuppressed)
            return false;
        if (_host is null)
        {
            var host = new WebView2Host(_owner, _paths);
            host.PageEvent += OnPageEvent;
            host.Ready += OnHostReady;
            host.Crashed += OnHostCrashed;
            host.InitFailed += OnHostInitFailed;
            _host = host;
        }
        var wasReady = _host.IsPageReady || _host.IsFailed;
        var ok = await _host.EnsureCreatedAsync(BuildInitCommand);
        if (_disposed || !ok || _host is null)
            return false;
        if (!wasReady)
            _hostNeedsLoad = true;
        return _host.IsPageReady;
    }

    private async Task ActivateCurrentOnlineAsync(bool forceLoad)
    {
        var kind = _source;
        if (kind == MusicSourceKind.Local)
            return;
        var src = OnlineFor(kind);
        if (!_webViewAvailable)
        {
            if (_statusText is null)
                SetStatus(RuntimeMissingText, true);
            Changed?.Invoke();
            return;
        }
        var ok = await EnsureHostAsync();
        if (_disposed || !ok || _source != kind)
            return;
        if (src.Link is null)
        {
            if (forceLoad && _host is { IsPageReady: true })
                _host.SendTeardown();
            if (src.Loading || src.IsPlaying)
                src.ResetRuntime();
            Changed?.Invoke();
            return;
        }
        if (!forceLoad && !_hostNeedsLoad)
            return;
        await LoadCurrentOnlineAsync(WantsAutoplay());
    }

    private async Task LoadCurrentOnlineAsync(bool autoplay)
    {
        var kind = _source;
        if (_disposed || kind == MusicSourceKind.Local)
            return;
        var src = OnlineFor(kind);
        var link = src.Link;
        if (link is null)
            return;
        var ok = await EnsureHostAsync();
        if (_disposed || !ok || _source != kind || _host is not { IsPageReady: true })
            return;
        if (src.Link?.Canonical != link.Canonical)
            return;
        if (kind == MusicSourceKind.SoundCloud)
        {
            if (MusicSources.IsSoundCloudShortLink(link))
            {
                var (resolved, error) = await MusicSources.ResolveSoundCloudShortLinkAsync(link);
                if (_disposed || _source != kind || src.Link?.Canonical != link.Canonical)
                    return;
                if (resolved is null)
                {
                    RetryableFailure(src);
                    SetStatus(error, true);
                    Changed?.Invoke();
                    return;
                }
                link = resolved;
                src.SetLink(link);
                PersistUrl(kind, link.Canonical);
                _owner.SaveSettings();
                if (_host is not { IsPageReady: true })
                {
                    _hostNeedsLoad = true;
                    Changed?.Invoke();
                    return;
                }
            }
            var auto = autoplay && !_gameOpen;
            _spotifyAuthRetried = false;
            _hostNeedsLoad = false;
            src.BeginLoading(auto);
            _host.SendLoad("soundcloud", link.Url(_owner.View.MusicAccentHex()), auto);
            Changed?.Invoke();
            return;
        }
        await LoadSpotifyCoreAsync(link, autoplay && !_gameOpen);
    }

    private async Task LoadSpotifyCoreAsync(NormalizedLink link, bool autoplay)
    {
        if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical)
            return;
        if (!await EnsureHostAsync())
            return;
        if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical || _host is not { IsPageReady: true })
            return;
        if (_spotifyConnected && SpotifyClientId is not null)
        {
            if (!_profileChecked)
                await RefreshSpotifyProfileAsync();
            if (TokenStore.Load(_paths) is null)
            {
                // Token vanished (corrupt/expired file) while the cached flag said connected.
                _spotifyConnected = false;
                _settings.SpotifyPremium = false;
                _settings.SpotifyDisplayName = null;
                SaveSettings();
            }
        }
        if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical || _host is not { IsPageReady: true })
            return;

        if (SpotifySdkEligible)
        {
            var clientId = SpotifyClientId!;
            var token = await SpotifyAuth.GetAccessTokenAsync(clientId, _paths);
            if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical || _host is not { IsPageReady: true })
                return;
            if (!string.IsNullOrEmpty(token))
            {
                SendSpotifySdkLoad(link, token, autoplay);
                return;
            }
            // Token refresh failed: the stored session is dead. ExpireSpotifySession reports it and reloads the embed.
            ExpireSpotifySession();
            return;
        }
        if (_spotifyConnected && _spotifyNotPremium)
            SetStatus(NotPremiumText, false);
        await LoadSpotifyEmbedAsync(link, autoplay);
    }

    private void SendSpotifySdkLoad(NormalizedLink link, string token, bool autoplay)
    {
        if (_host is not { IsPageReady: true })
            return;
        var expiresIn = TokenRemainingSeconds();
        var auto = autoplay && !_gameOpen;
        EnsureSpotifyPageMode("sdk");
        _host.SendSpotifyToken(token, expiresIn);
        _spotify.ActiveSdk = true;
        _spotify.BeginLoading(auto);
        _hostNeedsLoad = false;
        _host.SendLoad("spotify", link.SpotifyUri, auto);
        Changed?.Invoke();
    }

    private async Task LoadSpotifyEmbedAsync(NormalizedLink link, bool autoplay)
    {
        if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical)
            return;
        if (_host is not { IsPageReady: true })
            return;
        // Yield once so callers inside event handlers finish setting status before the page reports loading.
        await Task.Yield();
        if (_disposed || _source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical || _host is not { IsPageReady: true })
            return;
        var auto = autoplay && !_gameOpen;
        EnsureSpotifyPageMode("embed");
        _spotify.ActiveSdk = false;
        _spotify.BeginLoading(auto);
        _hostNeedsLoad = false;
        _host.SendLoad("spotify", link.Url(_owner.View.MusicAccentHex()), auto);
        Changed?.Invoke();
    }

    private void EnsureSpotifyPageMode(string mode)
    {
        if (_host is not { IsPageReady: true })
        {
            _spotifyPageMode = "embed";
            return;
        }
        if (_spotifyPageMode == mode)
            return;
        // Tear the active Spotify widget down first: the page auto-reloads on a live mode change under the same gen.
        _host.SendTeardown();
        _host.SendSpotifyMode(mode);
        _spotifyPageMode = mode;
    }

    private async Task RefreshSpotifyProfileAsync()
    {
        var clientId = SpotifyClientId;
        if (clientId is null || !_spotifyConnected || _profileChecked)
            return;
        _profileChecked = true;
        try
        {
            var me = await SpotifyAuth.GetMeAsync(clientId, _paths);
            if (_disposed || me is null)
                return;
            var name = MusicSources.NormalizeDisplayName(me.Value.DisplayName);
            if (name is not null)
                _settings.SpotifyDisplayName = name;
            // Premium tier is persisted from the SDK outcome (MarkSpotifySdkWorking / not-premium), not /me.product.
            SaveSettings();
        }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _profileChecked = false;
        }
    }

    private async Task ConnectSpotifyAsync(string clientId)
    {
        _spotifyConnecting = true;
        _connectEpoch++;
        var epoch = _connectEpoch;
        _connectCts?.Dispose();
        _connectCts = new CancellationTokenSource();
        SetStatus("Waiting for Spotify sign-in in your browser...", false);
        Changed?.Invoke();
        try
        {
            var result = await SpotifyAuth.ConnectAsync(clientId, _paths, _connectCts.Token);
            if (_disposed || epoch != _connectEpoch)
                return;
            _spotifyConnecting = false;
            if (!result.Ok)
            {
                SetStatus(string.IsNullOrWhiteSpace(result.Error) ? "Spotify sign-in failed. Try Connect again." : result.Error!, true);
                Changed?.Invoke();
                return;
            }
            _spotifyConnected = true;
            _spotifySdkBlocked = false;
            _spotifyNotPremium = false;
            _spotifyAuthRetried = false;
            _profileChecked = true;
            _settings.SpotifyDisplayName = MusicSources.NormalizeDisplayName(result.DisplayName);
            _settings.SpotifyPremium = result.Premium;
            SaveSettings();
            var name = _settings.SpotifyDisplayName is { Length: > 0 } n ? n : "Spotify";
            SetStatus("Connected as " + name + ".", false);
            if (_host is { IsPageReady: true } && _source == MusicSourceKind.Spotify)
            {
                if (_spotify.Link is not null)
                {
                    _ = LoadCurrentOnlineAsync(_spotify.IsPlaying || _spotify.LastAutoplay);
                }
                else
                {
                    // Always try the SDK; account_error (not-premium) or sdk-unavailable falls back to the embed.
                    EnsureSpotifyPageMode("sdk");
                    var token = await SpotifyAuth.GetAccessTokenAsync(clientId, _paths, cancel: _connectCts?.Token ?? default);
                    if (_disposed || epoch != _connectEpoch)
                        return;
                    if (string.IsNullOrEmpty(token))
                    {
                        ExpireSpotifySession();
                        return;
                    }
                    _host?.SendSpotifyToken(token, TokenRemainingSeconds());
                }
            }
        }
        catch (Exception)
        {
            if (_disposed || epoch != _connectEpoch)
                return;
            _spotifyConnecting = false;
            SetStatus("Spotify sign-in failed. Try Connect again.", true);
            Changed?.Invoke();
        }
    }

    private void ResumeOnlineAfterGame()
    {
        var src = CurrentOnline;
        if (src.Link is null)
            return;
        if (_host is { IsPageReady: true } && !_hostNeedsLoad)
        {
            if (src.Loading)
                src.WantPlay = true;
            else
                _host.SendPlay();
        }
        else
        {
            _ = LoadCurrentOnlineAsync(autoplay: true);
        }
    }

    // ---------- page events ----------

    private void OnPageEvent(MusicPageEvent ev)
    {
        if (_disposed || _source == MusicSourceKind.Local)
            return;
        var src = CurrentOnline;
        switch (ev.Ev)
        {
            case "loading":
                src.Loading = true;
                src.IsPlaying = false;
                Changed?.Invoke();
                break;
            case "loaded":
                src.Loading = false;
                MarkSpotifySdkWorking(src);
                if (!string.IsNullOrEmpty(ev.Title))
                    src.Title = ev.Title;
                if (!string.IsNullOrEmpty(ev.Author))
                    src.Author = ev.Author;
                if (ev.DurationMs > 0)
                    src.DurationSeconds = ev.DurationMs / 1000d;
                if (_statusIsError)
                    ClearStatus();
                if (_gameOpen)
                {
                    // A load sent before the game opened can self-start on the page; pause it and stay hushed.
                    src.WantPlay = false;
                    src.IsPlaying = false;
                    _host?.SendPause();
                }
                else if (src.WantPlay)
                {
                    src.WantPlay = false;
                    _host?.SendPlay();
                }
                Changed?.Invoke();
                break;
            case "meta":
                if (!string.IsNullOrEmpty(ev.Title))
                    src.Title = ev.Title;
                if (!string.IsNullOrEmpty(ev.Author))
                    src.Author = ev.Author;
                if (!string.IsNullOrEmpty(ev.ArtworkUrl))
                    src.ArtworkUrl = ev.ArtworkUrl;
                Changed?.Invoke();
                break;
            case "play":
                src.Loading = false;
                MarkSpotifySdkWorking(src);
                if (_gameOpen)
                {
                    src.IsPlaying = false;
                    src.WantPlay = false;
                    _host?.SendPause();
                    Changed?.Invoke();
                    break;
                }
                src.IsPlaying = true;
                if (_statusIsError)
                    ClearStatus();
                Changed?.Invoke();
                break;
            case "pause":
                src.IsPlaying = false;
                Changed?.Invoke();
                break;
            case "finish":
                src.IsPlaying = false;
                Changed?.Invoke();
                break;
            case "progress":
                if (ev.DurationMs > 0)
                    src.DurationSeconds = ev.DurationMs / 1000d;
                if (_gameOpen)
                {
                    var active = src.IsPlaying || src.WantPlay || !ev.Paused;
                    src.IsPlaying = false;
                    src.WantPlay = false;
                    if (active)
                        _host?.SendPause();
                }
                else if (ev.Paused && src.IsPlaying)
                {
                    src.IsPlaying = false;
                }
                else if (!ev.Paused && !src.IsPlaying && !src.Loading)
                {
                    src.IsPlaying = true;
                }
                Changed?.Invoke();
                break;
            case "token-needed":
                // The SDK token cache ran dry: refresh once single-flight and hand the page a fresh access token.
                _ = PushSpotifyTokenAsync();
                break;
            case "error":
                HandlePageError(src, ev);
                break;
        }
    }

    private void HandlePageError(OnlineSource src, MusicPageEvent ev)
    {
        src.Loading = false;
        src.IsPlaying = false;
        var code = ev.Code ?? string.Empty;
        // The page tears its active widget down on these; the link stays, the next Play/reopen/chip click re-sends load.
        var failLoad = code is "network" or "load-failed" or "no-embed";
        if (src.Kind == MusicSourceKind.Spotify)
        {
            switch (code)
            {
                case "not-premium":
                    _settings.SpotifyPremium = false;
                    SaveSettings();
                    _spotifySdkBlocked = true;
                    _spotifyNotPremium = true;
                    SetStatus(NotPremiumText, false);
                    FallBackToEmbed(src.LastAutoplay || src.WantPlay);
                    return;
                case "sdk-unavailable":
                    _spotifySdkBlocked = true;
                    SetStatus(string.IsNullOrWhiteSpace(ev.Message) ? SdkUnavailableText : ev.Message!, false);
                    FallBackToEmbed(src.LastAutoplay || src.WantPlay);
                    return;
                case "auth":
                    if (!_spotifyAuthRetried && _spotifyConnected && SpotifyClientId is not null)
                    {
                        _spotifyAuthRetried = true;
                        _ = RetrySpotifyAuthAsync();
                        return;
                    }
                    ExpireSpotifySession();
                    return;
                case "network":
                    _spotify.ActiveSdk = false;
                    RetryableFailure(src);
                    SetStatus(SpotifyNetworkText, true);
                    Changed?.Invoke();
                    return;
                default:
                    if (failLoad)
                        RetryableFailure(src);
                    SetStatus(string.IsNullOrWhiteSpace(ev.Message) ? LibraryText : ev.Message!, true);
                    Changed?.Invoke();
                    return;
            }
        }
        if (failLoad)
            RetryableFailure(src);
        if (code == "network")
            SetStatus(SoundCloudNetworkText, true);
        else
            SetStatus(string.IsNullOrWhiteSpace(ev.Message) ? LibraryText : ev.Message!, true);
        Changed?.Invoke();
    }

    // Fail-load teardown: keep the saved link, reset runtime flags, flag the host so the next Play, box reopen
    // or same-chip click sends a fresh load instead of poking a widget the page already tore down.
    private void RetryableFailure(OnlineSource src)
    {
        _hostNeedsLoad = true;
        src.ResetRuntime();
    }

    private void FallBackToEmbed(bool autoplay)
    {
        var link = _spotify.Link;
        if (_disposed || link is null || _source != MusicSourceKind.Spotify || _host is not { IsPageReady: true })
        {
            Changed?.Invoke();
            return;
        }
        _ = LoadSpotifyEmbedAsync(link, autoplay);
    }

    private async Task PushSpotifyTokenAsync()
    {
        if (_disposed || _tokenPushInFlight || !_spotifyConnected || SpotifyClientId is null)
            return;
        if (_source != MusicSourceKind.Spotify || _host is not { IsPageReady: true })
            return;
        var clientId = SpotifyClientId;
        _tokenPushInFlight = true;
        try
        {
            var token = await SpotifyAuth.GetAccessTokenAsync(clientId, _paths);
            if (_disposed)
                return;
            if (string.IsNullOrEmpty(token))
            {
                ExpireSpotifySession();
                return;
            }
            if (!_spotifyConnected || _disposed || _source != MusicSourceKind.Spotify || _host is not { IsPageReady: true })
                return;
            _host.SendSpotifyToken(token, TokenRemainingSeconds());
        }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            ExpireSpotifySession();
        }
        finally
        {
            _tokenPushInFlight = false;
        }
    }

    private async Task RetrySpotifyAuthAsync()
    {
        var clientId = SpotifyClientId;
        var link = _spotify.Link;
        if (clientId is null || link is null)
        {
            ExpireSpotifySession();
            return;
        }
        try
        {
            var token = await SpotifyAuth.GetAccessTokenAsync(clientId, _paths, forceRefresh: true);
            if (_disposed)
                return;
            if (string.IsNullOrEmpty(token))
            {
                ExpireSpotifySession();
                return;
            }
            if (_source != MusicSourceKind.Spotify || _spotify.Link?.Canonical != link.Canonical || _host is not { IsPageReady: true })
                return;
            SendSpotifySdkLoad(link, token, _spotify.LastAutoplay || _spotify.WantPlay);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            ExpireSpotifySession();
        }
    }

    // An SDK-mode load/play event is the only reliable Premium proof on Personal-mode apps (/me no longer has product).
    private void MarkSpotifySdkWorking(OnlineSource src)
    {
        if (src.Kind != MusicSourceKind.Spotify || !_spotify.ActiveSdk || _settings.SpotifyPremium)
            return;
        _settings.SpotifyPremium = true;
        _spotifyNotPremium = false;
        SaveSettings();
    }

    private void OnHostReady()
    {
        _spotifyPageMode = "embed";
    }

    private void OnHostCrashed(bool canRecreate)
    {
        if (_disposed)
            return;
        _spotifyPageMode = "embed";
        _spotify.ActiveSdk = false;
        _hostNeedsLoad = true;
        _soundCloud.ResetRuntime();
        _spotify.ResetRuntime();
        if (!canRecreate)
            _webViewAvailable = false;
        SetStatus(CrashText, true);
        Changed?.Invoke();
    }

    private void OnHostInitFailed(string diagnostic)
    {
        if (_disposed)
            return;
        _webViewAvailable = false;
        _hostNeedsLoad = false;
        SetStatus(RuntimeMissingText, true);
        Debug.WriteLine("[suspicion-music] host init failed: " + diagnostic);
        Changed?.Invoke();
    }

    private void FlushVolume()
    {
        _volTimer.Stop();
        if (_disposed || !_pendingVolumeDirty)
            return;
        _pendingVolumeDirty = false;
        if (_source != MusicSourceKind.Local && _host is { IsPageReady: true })
            _host.SendVolume(_pendingVolume);
    }

    private void OnLocalChanged()
    {
        if (!_disposed)
            Changed?.Invoke();
    }

    private void OnLocalFailed(string message)
    {
        if (!_disposed)
            Failed?.Invoke(message);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _connectEpoch++;
        try { _connectCts?.Cancel(); } catch (ObjectDisposedException) { }
        _connectCts?.Dispose();
        _connectCts = null;
        _volTimer.Stop();
        _volTimer.Dispose();
        if (_host is not null)
        {
            _host.PageEvent -= OnPageEvent;
            _host.Ready -= OnHostReady;
            _host.Crashed -= OnHostCrashed;
            _host.InitFailed -= OnHostInitFailed;
            _host.Dispose();
            _host = null;
        }
        _player.Dispose();
        Changed = null;
        Failed = null;
    }
}
