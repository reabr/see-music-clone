namespace SeeMusicClone.App.ViewModels;

/// <summary>Which transcription engine runs when an audio file is opened.</summary>
public enum TranscriptionMode
{
    /// <summary>Polyphonic neural transcription. Handles chords, so this is the piano option.</summary>
    Piano,

    /// <summary>Single-pitch tracking. Cheaper, and steadier on solo voice, whistling or flute.</summary>
    Melody,

    /// <summary>Piano-specific Transkun model in a separate Python environment. Most accurate on piano.</summary>
    PianoTranskun
}

/// <summary>An entry in the transcription mode picker.</summary>
public sealed record TranscriptionModeOption(TranscriptionMode Mode, string DisplayName, string Description)
{
    public override string ToString() => DisplayName;
}
