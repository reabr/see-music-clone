using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Turns an audio file into piano notes. Implementations differ in what they can represent:
/// the YIN engine follows one pitch at a time, the Basic Pitch engine is polyphonic.
/// </summary>
public interface ITranscriptionEngine
{
    /// <summary>Name shown in the UI engine picker.</summary>
    string DisplayName { get; }

    /// <summary>True when the engine can report several simultaneous notes (chords).</summary>
    bool SupportsPolyphony { get; }

    MidiSong Transcribe(
        string filePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
