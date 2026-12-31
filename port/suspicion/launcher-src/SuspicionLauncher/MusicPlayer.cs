using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Suspicion.Launcher;

/// <summary>
/// The launcher's music: one song of the player's own, copied into the store's music folder so it still plays
/// when the original file moves. No song ships with the launcher and nothing is sent anywhere.
/// </summary>
internal sealed class MusicPlayer : IDisposable
{
    public static readonly string[] Kinds = ["mp3", "m4a", "ogg", "opus", "flac", "wav"];
    public const long MaxBytes = 100L << 20;
    public const double DefaultVolume = 0.12;
    private const double FadeSeconds = 1.5;

    private static readonly Regex ClockPattern = new(@"^\s*(?:(\d{1,3})\s*[:.,]\s*)?(\d{1,4})\s*$", RegexOptions.Compiled);

    private readonly LauncherPaths _paths;
    private LauncherSettings _settings;
    private readonly MainForm _owner;
    private readonly MediaPlayer _player = new();
    private readonly System.Windows.Forms.Timer _fade = new() { Interval = 50 };
    private long _fadeStart;
    private bool _opened;
    private bool _playing;
    private bool _pendingPlay;
    private bool _disposed;

    public event Action? Changed;
    public event Action<string>? Failed;

    public string MusicDir => _paths.MusicDir;
    private string StartFile => Path.Combine(MusicDir, "start.txt");
    public string? SongPath { get; private set; }
    public string? SongName { get; private set; }
    public int StartSecond { get; private set; }
    public bool Fixed { get; private set; }
    public bool HasSong => SongPath is not null;
    public bool IsPlaying => _playing;
    public bool GameOpen { get; set; }
    public double DurationSeconds { get; private set; }

    public double Volume
    {
        get => Math.Clamp(_settings.MusicVolume, 0d, 1d);
        set
        {
            var v = Math.Clamp(value, 0d, 1d);
            _settings.MusicVolume = v;
            if (!_fade.Enabled)
                _player.Volume = v;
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

    public MusicPlayer(LauncherPaths paths, LauncherSettings settings, MainForm owner)
    {
        _paths = paths;
        _settings = settings;
        _owner = owner;
        _player.Volume = Volume;
        _player.MediaOpened += (_, _) => OnUi(HandleOpened);
        _player.MediaEnded += (_, _) => OnUi(HandleEnded);
        _player.MediaFailed += (_, _) => OnUi(HandleFailed);
        _fade.Tick += (_, _) => OnUi(TickFade);
        LoadFromDisk();
    }

    internal void RebindSettings(LauncherSettings settings)
    {
        _settings = settings;
        _player.Volume = Volume;
    }

    private void OnUi(Action action)
    {
        if (_disposed || _owner.IsDisposed)
            return;
        if (_owner.InvokeRequired)
        {
            try { _owner.BeginInvoke(action); }
            catch (InvalidOperationException) { }
            return;
        }
        action();
    }

    // ---------- store ----------

    private List<FileInfo> ListSongs()
    {
        if (!Directory.Exists(MusicDir))
            return [];
        try
        {
            return new DirectoryInfo(MusicDir).EnumerateFiles()
                .Where(f => Kinds.Contains(f.Extension.TrimStart('.').ToLowerInvariant()))
                .OrderByDescending(f => f.CreationTimeUtc)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void LoadFromDisk()
    {
        SongPath = null;
        SongName = null;
        StartSecond = 0;
        Fixed = false;
        var songs = ListSongs();
        var song = songs.FirstOrDefault();
        if (song is null)
            return;
        SongPath = song.FullName;
        SongName = Path.GetFileNameWithoutExtension(song.Name);
        Fixed = File.Exists(Path.Combine(MusicDir, "fixed.txt"));
        try
        {
            if (File.Exists(StartFile) && int.TryParse(File.ReadAllText(StartFile).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var from) && from >= 0)
                StartSecond = from;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Takes a copy of the player's file; theirs stays as it is. The copy of the song before goes.</summary>
    public string? Choose(string from)
    {
        string name;
        string kind;
        try
        {
            name = Path.GetFileName(from);
            kind = Path.GetExtension(from).TrimStart('.').ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return "That file type is not supported.";
        }
        if (string.IsNullOrEmpty(name) || !Kinds.Contains(kind))
            return "That file type is not supported.";
        long length;
        try
        {
            var info = new FileInfo(from);
            if (!info.Exists)
                return "The chosen file is no longer there.";
            length = info.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "The chosen file is no longer there.";
        }
        if (length == 0 || length > MaxBytes)
            return "That file is empty or larger than 100 MB.";
        try
        {
            Directory.CreateDirectory(MusicDir);
            var to = Path.GetFullPath(Path.Combine(MusicDir, name));
            var source = Path.GetFullPath(from);
            var before = ListSongs();
            var already = string.Equals(source, to, StringComparison.OrdinalIgnoreCase)
                          && before.Any(b => string.Equals(b.FullName, to, StringComparison.OrdinalIgnoreCase));
            if (!already)
            {
                var temp = to + ".part";
                File.Copy(from, temp, overwrite: true);
                File.Move(temp, to, overwrite: true);
                // Windows takes `Song.mp3` and `song.mp3` for one file: the one just written stays.
                foreach (var old in before)
                {
                    if (string.Equals(old.FullName, to, StringComparison.OrdinalIgnoreCase))
                        continue;
                    try { old.Delete(); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                // The second was the other song's.
                if (File.Exists(StartFile))
                    File.Delete(StartFile);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "Could not copy the song: " + ex.Message;
        }
        Unload();
        LoadFromDisk();
        Changed?.Invoke();
        return null;
    }

    /// <summary>Takes the copy away. The player's own file is elsewhere.</summary>
    public void Remove()
    {
        Unload();
        try
        {
            foreach (var song in ListSongs())
            {
                try { song.Delete(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (File.Exists(StartFile))
                File.Delete(StartFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        SongPath = null;
        SongName = null;
        StartSecond = 0;
        Fixed = false;
        Changed?.Invoke();
    }

    public bool SetStart(int second)
    {
        if (SongPath is null || second < 0)
            return false;
        if (_opened && DurationSeconds > 0 && second >= DurationSeconds - 1d)
            return false;
        try
        {
            Directory.CreateDirectory(MusicDir);
            var temp = StartFile + ".part";
            File.WriteAllText(temp, second.ToString(CultureInfo.InvariantCulture));
            File.Move(temp, StartFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        StartSecond = second;
        if (_opened)
            Begin();
        Changed?.Invoke();
        return true;
    }

    // ---------- playback ----------

    public void Toggle()
    {
        if (_playing)
            Pause();
        else
            Play();
    }

    public void Play()
    {
        if (_disposed || GameOpen || SongPath is null)
            return;
        if (!_opened)
        {
            _pendingPlay = true;
            try
            {
                _player.Open(new Uri(Path.GetFullPath(SongPath)));
            }
            catch (Exception ex) when (ex is UriFormatException or InvalidOperationException or IOException)
            {
                HandleFailed();
            }
            return;
        }
        _player.Volume = Volume;
        _player.Play();
        _playing = true;
        Changed?.Invoke();
    }

    public void Pause()
    {
        if (!_playing)
            return;
        _player.Pause();
        _playing = false;
        Changed?.Invoke();
    }

    /// <summary>Fades the song out over 1.5 s and pauses it, keeping the chosen volume for next time.</summary>
    public void Hush()
    {
        if (!_playing || _fade.Enabled)
            return;
        _fadeStart = Stopwatch.GetTimestamp();
        _fade.Start();
    }

    private void TickFade()
    {
        var left = 1d - (double)(Stopwatch.GetTimestamp() - _fadeStart) / Stopwatch.Frequency / FadeSeconds;
        if (left > 0)
        {
            _player.Volume = Math.Clamp(Volume * left, 0d, 1d);
            return;
        }
        _fade.Stop();
        _player.Pause();
        _playing = false;
        _player.Volume = Volume;
        Changed?.Invoke();
    }

    private void HandleOpened()
    {
        if (_disposed)
            return;
        DurationSeconds = _player.NaturalDuration.HasTimeSpan ? _player.NaturalDuration.TimeSpan.TotalSeconds : 0;
        _opened = true;
        if (_pendingPlay)
        {
            _pendingPlay = false;
            if (GameOpen)
            {
                Changed?.Invoke();
                return;
            }
            Begin();
            _player.Volume = Volume;
            _player.Play();
            _playing = true;
        }
        Changed?.Invoke();
    }

    private void HandleEnded()
    {
        if (_disposed)
            return;
        if (GameOpen || !_opened)
        {
            _playing = false;
            Changed?.Invoke();
            return;
        }
        Begin();
        _player.Play();
        _playing = true;
        Changed?.Invoke();
    }

    private void HandleFailed()
    {
        if (_disposed)
            return;
        _opened = false;
        _playing = false;
        _pendingPlay = false;
        try { _player.Close(); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }
        _player.Volume = Volume;
        Failed?.Invoke("That audio file could not be played. Its format is not supported or the file is damaged.");
        Changed?.Invoke();
    }

    /// <summary>Back to the second the player chose; a shorter song starts at its start.</summary>
    private void Begin()
    {
        var at = StartSecond;
        if (DurationSeconds > 0 && at >= DurationSeconds - 1d)
            at = 0;
        try { _player.Position = TimeSpan.FromSeconds(Math.Max(0, at)); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException) { }
    }

    private void Unload()
    {
        _fade.Stop();
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
        _player.Volume = Volume;
        _opened = false;
        _playing = false;
        _pendingPlay = false;
        DurationSeconds = 0;
    }

    // ---------- clock text ----------

    public static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    /// <summary>`2:50`, or seconds alone.</summary>
    public static int? ParseClock(string text)
    {
        var match = ClockPattern.Match(text ?? string.Empty);
        if (!match.Success)
            return null;
        var minutes = match.Groups[1].Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : 0;
        if (!int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            return null;
        return minutes * 60 + seconds;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _fade.Stop();
        _fade.Dispose();
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }
        Changed = null;
        Failed = null;
    }
}
