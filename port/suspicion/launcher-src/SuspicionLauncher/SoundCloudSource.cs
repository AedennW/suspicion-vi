namespace Suspicion.Launcher;

/// <summary>SoundCloud playback through the public widget embedded in the hidden page. No API key, no OAuth.</summary>
internal sealed class SoundCloudSource : OnlineSource
{
    public SoundCloudSource(LauncherMusic music) : base(MusicSourceKind.SoundCloud, music) { }

    public override string Subtitle => "SoundCloud";
}
