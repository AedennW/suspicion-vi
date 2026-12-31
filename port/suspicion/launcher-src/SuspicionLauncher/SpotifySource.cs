namespace Suspicion.Launcher;

/// <summary>Spotify playback: embed previews by default, Web Playback SDK when the user connects a Premium account.</summary>
internal sealed class SpotifySource : OnlineSource
{
    public SpotifySource(LauncherMusic music) : base(MusicSourceKind.Spotify, music) { }

    /// <summary>True when the last load was sent in SDK mode (label + URL shape depend on it).</summary>
    public bool ActiveSdk { get; internal set; }

    public override string Subtitle => ActiveSdk ? "Spotify · Web Playback SDK" : "Spotify · embed";

    public void ResetMode()
    {
        ActiveSdk = false;
        ResetRuntime();
    }
}
