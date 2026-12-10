namespace SeeMusicClone.Core.Models;

public sealed class MidiSong
{
    public string FilePath { get; init; } = string.Empty;

    public string FileName => Path.GetFileName(FilePath);

    public IReadOnlyList<PianoNote> Notes { get; init; } = Array.Empty<PianoNote>();

    public double DurationSeconds { get; init; }

    public SongSourceType SourceType { get; init; } = SongSourceType.Midi;

    /// <summary>When the sustain pedal is down (from a transcription or the MIDI file's CC 64).</summary>
    public IReadOnlyList<PedalSpan> SustainPedal { get; init; } = Array.Empty<PedalSpan>();

    /// <summary>
    /// The video this song was transcribed from, when it came from one. <see cref="FilePath"/> then
    /// points at the extracted audio, which playback and export use.
    /// </summary>
    public string? SourceVideoPath { get; init; }

    public MidiSong WithSourceVideo(string? sourceVideoPath) => new()
    {
        FilePath = FilePath,
        Notes = Notes,
        DurationSeconds = DurationSeconds,
        SourceType = SourceType,
        SustainPedal = SustainPedal,
        SourceVideoPath = sourceVideoPath
    };
}
