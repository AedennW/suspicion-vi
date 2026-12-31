namespace Suspicion.Launcher;

/// <summary>One music backend behind <see cref="LauncherMusic"/>. Only the active source plays at a time.</summary>
internal interface IMusicSource
{
    MusicSourceKind Kind { get; }
    bool HasTrack { get; }
    bool IsPlaying { get; }
    bool Loading { get; }
    string? Title { get; }
    double DurationSeconds { get; }
    string Subtitle { get; }
    void Play();
    void Pause();
    void Toggle();
}
