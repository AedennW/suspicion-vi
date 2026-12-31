using System.IO;

namespace Suspicion.Launcher;

/// <summary>Adapter over the existing local-file <see cref="MusicPlayer"/> so the facade can treat it like an online source.</summary>
internal sealed class LocalSource : IMusicSource
{
    private readonly MusicPlayer _player;

    public LocalSource(MusicPlayer player) => _player = player;

    public MusicSourceKind Kind => MusicSourceKind.Local;
    public bool HasTrack => _player.HasSong;
    public bool IsPlaying => _player.IsPlaying;
    public bool Loading => false;
    public string? Title => _player.SongName;
    public double DurationSeconds => _player.DurationSeconds;

    public string Subtitle
    {
        get
        {
            if (!_player.HasSong || _player.SongPath is null)
                return string.Empty;
            var ext = Path.GetExtension(_player.SongPath).TrimStart('.').ToUpperInvariant();
            var len = SafeLength(_player.SongPath);
            var bits = new List<string> { "Local copy" };
            if (ext.Length > 0)
                bits.Add(ext);
            if (len > 0)
                bits.Add(Ui.FormatBytes(len));
            return string.Join("  ·  ", bits);
        }
    }

    public void Play() => _player.Play();
    public void Pause() => _player.Pause();
    public void Toggle() => _player.Toggle();

    private static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }
}
