using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Tuning knobs for the Basic Pitch note builder. Defaults match the reference implementation,
/// which was tuned on solo piano among other instruments.
/// </summary>
public sealed record BasicPitchOptions
{
    /// <summary>Minimum onset activation for a peak to start a note. Lower catches soft attacks and more false notes.</summary>
    public double OnsetThreshold { get; init; } = 0.5;

    /// <summary>Minimum frame activation for a note to keep sounding. Lower holds decaying piano tails longer.</summary>
    public double FrameThreshold { get; init; } = 0.3;

    /// <summary>Notes shorter than this are discarded as detection noise.</summary>
    public double MinimumNoteLengthMilliseconds { get; init; } = 127.7;

    /// <summary>
    /// Also derive onsets from sharp rises in frame energy, not just the model's onset head.
    /// Recovers attacks the onset head misses inside sustained passages.
    /// </summary>
    public bool InferOnsets { get; init; } = true;

    /// <summary>
    /// After every onset is consumed, turn leftover high-energy regions into notes.
    /// Helps legato lines, but on dense piano it tends to add spurious notes, so it is off by default.
    /// </summary>
    public bool UseMelodiaTrick { get; init; }

    /// <summary>How many consecutive below-threshold frames a note may survive before it ends.</summary>
    public int EnergyToleranceFrames { get; init; } = 11;

    /// <summary>Lowest MIDI note to keep. Defaults to A0, the bottom of an 88-key piano.</summary>
    public int MinimumMidiNote { get; init; } = PianoLayoutHelper.LowestNote;

    /// <summary>Highest MIDI note to keep. Defaults to C8, the top of an 88-key piano.</summary>
    public int MaximumMidiNote { get; init; } = PianoLayoutHelper.HighestNote;

    /// <summary>Number of audio windows pushed through the model per inference call.</summary>
    public int BatchSize { get; init; } = 8;

    public void Validate()
    {
        if (OnsetThreshold is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(OnsetThreshold), OnsetThreshold, "Must be in (0, 1].");
        if (FrameThreshold is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(FrameThreshold), FrameThreshold, "Must be in (0, 1].");
        if (MinimumNoteLengthMilliseconds < 0)
            throw new ArgumentOutOfRangeException(nameof(MinimumNoteLengthMilliseconds));
        if (EnergyToleranceFrames < 1)
            throw new ArgumentOutOfRangeException(nameof(EnergyToleranceFrames));
        if (BatchSize < 1)
            throw new ArgumentOutOfRangeException(nameof(BatchSize));
        if (MinimumMidiNote < 0 || MaximumMidiNote > 127 || MinimumMidiNote > MaximumMidiNote)
            throw new ArgumentException("MIDI note range is invalid.", nameof(MinimumMidiNote));
    }
}
