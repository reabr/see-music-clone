using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Post-processing for Basic Pitch notes on piano. The model is instrument-agnostic, and on piano
/// it makes two systematic mistakes that these passes undo:
/// <list type="bullet">
/// <item>Overtones: a loud note's harmonics (octave, octave + fifth, two octaves...) are reported
/// as extra, quieter notes above it.</item>
/// <item>Re-triggers: a held note is chopped into repeated notes whenever another key is struck,
/// because the onset head fires on every pitch that is ringing at that moment.</item>
/// </list>
/// </summary>
public static class NoteCleanup
{
    /// <summary>
    /// Semitone distances of the 2nd to 8th harmonics above a fundamental
    /// (2f = 12, 3f = 19, 4f = 24, 5f = 28, 6f = 31, 7f = 34, 8f = 36).
    /// </summary>
    private static readonly int[] HarmonicIntervals = { 12, 19, 24, 28, 31, 34, 36 };

    // A note counts as sounding under another if it started no later than this after it...
    private const double OnsetToleranceSeconds = 0.05;

    // ...and is still sounding at least this long after the other note starts.
    private const double OverlapSeconds = 0.03;

    // How many frames before a re-onset are checked for the energy dip a real re-strike leaves.
    private const int RetriggerLookbackFrames = 3;

    /// <summary>
    /// Joins back-to-back notes on the same key unless the boundary looks like a real re-strike:
    /// either the sustain energy jumps by <paramref name="minimumRise"/>, or the model's onset head is
    /// at least <paramref name="onsetConfidence"/> sure a key was struck. Measured on piano-like audio,
    /// real re-strikes score onset 0.95+ with a rise of 0.28+, while false re-triggers stay at onset
    /// 0.90 or below with a rise of 0.18 or below.
    /// </summary>
    public static List<PianoNote> MergeRetriggers(
        IReadOnlyList<PianoNote> notes,
        PitchActivationMap onsets,
        PitchActivationMap frames,
        double frameDurationSeconds,
        double minimumRise,
        double onsetConfidence)
    {
        var merged = new List<PianoNote>(notes.Count);

        foreach (var group in notes.GroupBy(n => n.NoteNumber))
        {
            PianoNote? current = null;
            foreach (var next in group.OrderBy(n => n.StartTimeSeconds))
            {
                if (current == null)
                {
                    current = next;
                    continue;
                }

                int boundary = ToFrame(next.StartTimeSeconds, frameDurationSeconds);
                int currentEnd = ToFrame(current.EndTimeSeconds, frameDurationSeconds);
                bool touching = boundary - currentEnd <= 2;

                int pitch = next.NoteNumber - PianoLayoutHelper.LowestNote;
                if (touching && !IsRestrike(onsets, frames, boundary, pitch, minimumRise, onsetConfidence))
                {
                    current = Extend(current, next);
                    continue;
                }

                merged.Add(current);
                current = next;
            }

            if (current != null)
                merged.Add(current);
        }

        return merged;
    }

    /// <summary>
    /// Drops notes that sit at a harmonic interval above a louder note that is sounding at the same
    /// moment, when they are quieter than <paramref name="energyRatio"/> times that note. Real octaves
    /// played together are usually about as loud as their partner, so they survive.
    /// </summary>
    public static List<PianoNote> SuppressOvertones(IReadOnlyList<PianoNote> notes, double energyRatio)
    {
        var kept = new List<PianoNote>(notes.Count);

        foreach (var note in notes)
        {
            bool isOvertone = notes.Any(lower =>
                !ReferenceEquals(lower, note) &&
                HarmonicIntervals.Contains(note.NoteNumber - lower.NoteNumber) &&
                lower.StartTimeSeconds <= note.StartTimeSeconds + OnsetToleranceSeconds &&
                lower.EndTimeSeconds > note.StartTimeSeconds + OverlapSeconds &&
                note.Velocity < lower.Velocity * energyRatio);

            if (!isOvertone)
                kept.Add(note);
        }

        return kept;
    }

    private static bool IsRestrike(
        PitchActivationMap onsets,
        PitchActivationMap frames,
        int boundary,
        int pitch,
        double minimumRise,
        double onsetConfidence)
    {
        if (pitch < 0 || pitch >= frames.PitchCount || boundary <= 0 || boundary >= frames.FrameCount)
            return true;

        float onset = 0;
        for (int f = Math.Max(0, boundary - 2); f <= Math.Min(onsets.FrameCount - 1, boundary + 2); f++)
            onset = Math.Max(onset, onsets[f, pitch]);
        if (onset >= onsetConfidence)
            return true;

        // Peak just after the boundary versus the lowest point just before it.
        float before = float.MaxValue;
        for (int f = Math.Max(0, boundary - RetriggerLookbackFrames); f < boundary; f++)
            before = Math.Min(before, frames[f, pitch]);

        float after = 0;
        for (int f = boundary; f < Math.Min(frames.FrameCount, boundary + RetriggerLookbackFrames); f++)
            after = Math.Max(after, frames[f, pitch]);

        return after - before >= minimumRise;
    }

    private static PianoNote Extend(PianoNote first, PianoNote second) => new()
    {
        NoteNumber = first.NoteNumber,
        StartTimeSeconds = first.StartTimeSeconds,
        DurationSeconds = Math.Max(first.EndTimeSeconds, second.EndTimeSeconds) - first.StartTimeSeconds,
        Velocity = Math.Max(first.Velocity, second.Velocity),
        Channel = first.Channel,
        Hand = first.Hand
    };

    private static int ToFrame(double seconds, double frameDurationSeconds) =>
        (int)Math.Round(seconds / frameDurationSeconds);
}
