using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Tuning knobs for the Basic Pitch note builder. Defaults start from the reference implementation
/// and were re-tuned on a real solo-piano recording scored against its sheet music
/// (onset threshold 0.6, overtone removal on, re-trigger merge off).
/// </summary>
public sealed record BasicPitchOptions
{
    /// <summary>
    /// Minimum onset activation for a peak to start a note. Lower catches soft attacks and more false notes.
    /// 0.6 (reference: 0.5) scored best on a real piano recording: fewer false notes, same recall.
    /// </summary>
    public double OnsetThreshold { get; init; } = 0.6;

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

    /// <summary>
    /// Remove quiet notes at harmonic intervals (octave, octave + fifth, two octaves...) above a louder
    /// note sounding at the same time. Basic Pitch reports a piano note's overtones as extra notes.
    /// </summary>
    public bool SuppressOvertones { get; init; } = true;

    /// <summary>
    /// A note above a louder one at a harmonic interval is dropped when its energy is below this
    /// fraction of the louder note's. Higher removes more overtones but also more real octaves.
    /// </summary>
    public double OvertoneEnergyRatio { get; init; } = 0.75;

    /// <summary>
    /// Join a held note that was split into repeats because other keys were struck while it rang.
    /// Off by default: on real piano music with repeated chords (re-striking the same keys every
    /// eighth note) it merged real notes away and halved recall. It only helped on synthetic tones.
    /// </summary>
    public bool MergeRetriggers { get; init; }

    /// <summary>Sustain energy rise needed at a same-key boundary to count as a real re-strike.</summary>
    public double RetriggerMinimumRise { get; init; } = 0.22;

    /// <summary>Onset activation at a same-key boundary that counts as a real re-strike on its own.</summary>
    public double RetriggerOnsetConfidence { get; init; } = 0.93;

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
        if (OvertoneEnergyRatio is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(OvertoneEnergyRatio), OvertoneEnergyRatio, "Must be in [0, 2].");
        if (RetriggerMinimumRise is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(RetriggerMinimumRise), RetriggerMinimumRise, "Must be in [0, 1].");
        if (RetriggerOnsetConfidence is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(RetriggerOnsetConfidence), RetriggerOnsetConfidence, "Must be in (0, 1].");
        if (BatchSize < 1)
            throw new ArgumentOutOfRangeException(nameof(BatchSize));
        if (MinimumMidiNote < 0 || MaximumMidiNote > 127 || MinimumMidiNote > MaximumMidiNote)
            throw new ArgumentException("MIDI note range is invalid.", nameof(MinimumMidiNote));
    }
}
