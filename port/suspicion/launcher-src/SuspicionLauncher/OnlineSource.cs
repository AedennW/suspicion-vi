namespace Suspicion.Launcher;

/// <summary>Shared state for the two online sources. Runtime flags reset whenever the link changes or the host dies.</summary>
internal abstract class OnlineSource : IMusicSource
{
    private readonly LauncherMusic _music;

    protected OnlineSource(MusicSourceKind kind, LauncherMusic music)
    {
        Kind = kind;
        _music = music;
    }

    public MusicSourceKind Kind { get; }
    public NormalizedLink? Link { get; private set; }
    public string? CanonicalUrl => Link?.Canonical;
    public bool HasTrack => Link is not null;
    public bool Loading { get; internal set; }
    public bool IsPlaying { get; internal set; }
    /// <summary>Play was requested while a load was still in flight; sent again when the widget reports loaded.</summary>
    public bool WantPlay { get; internal set; }
    public bool LastAutoplay { get; internal set; }
    public string? Title { get; internal set; }
    public string? Author { get; internal set; }
    public string? ArtworkUrl { get; internal set; }
    public double DurationSeconds { get; internal set; }
    public abstract string Subtitle { get; }

    public void SetLink(NormalizedLink link)
    {
        Link = link;
        ResetRuntime();
    }

    public void ClearLink()
    {
        Link = null;
        ResetRuntime();
    }

    public void ResetRuntime()
    {
        Loading = false;
        IsPlaying = false;
        WantPlay = false;
        LastAutoplay = false;
        Title = null;
        Author = null;
        ArtworkUrl = null;
        DurationSeconds = 0;
    }

    public void BeginLoading(bool autoplay)
    {
        Loading = true;
        IsPlaying = false;
        WantPlay = false;
        LastAutoplay = autoplay;
    }

    public void Play() => _music.OnlinePlay(this);
    public void Pause() => _music.OnlinePause(this);
    public void Toggle()
    {
        if (IsPlaying)
            Pause();
        else
            Play();
    }
}
