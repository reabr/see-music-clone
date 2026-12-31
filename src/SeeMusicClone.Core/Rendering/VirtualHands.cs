using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// One finger of a virtual hand at a moment in time. <see cref="FromNote"/> and <see cref="ToNote"/>
/// are MIDI notes; the finger is <see cref="Progress"/> (0..1, eased) of the way from the key of the
/// first to the key of the second. <see cref="Press"/> is 1 while the note the finger is on is
/// sounding (the fingertip touches the key) and 0 while it hovers; <see cref="Alpha"/> fades the
/// finger in before its first note and out after its last.
/// </summary>
public readonly record struct VirtualFinger(int Finger, bool IsRightHand, int FromNote, int ToNote, double Progress, double Press, double Alpha);

/// <summary>
/// The animated 2D hands that play the song from the notes, computed purely from the notes and the
/// time with the fingering from <see cref="FingerAssigner"/>. Each finger of each hand follows the
/// notes it was given: it rests on its last key, slides to the next key during the short travel
/// time before that note, presses while the note sounds and fades away after its last note. Pure
/// maths, so the live view and the exported video move every finger the same way.
/// </summary>
public static class VirtualHands
{
    /// <summary>How long before its first note a finger fades in above the key.</summary>
    public const double LookAheadSeconds = 1.6;

    /// <summary>How long a finger takes to slide from its last key to the next one.</summary>
    public const double TravelSeconds = 0.35;

    /// <summary>How long a finger lingers on its last key before fading out.</summary>
    public const double HoldSeconds = 0.4;

    /// <summary>How long the fade-in takes once a finger appears.</summary>
    public const double FadeInSeconds = 0.5;

    // Shape of a drawn finger, in white-key widths: a capsule rising from the fingertip.
    public const double FingerWidthInKeys = 0.6;
    public const double HoverInKeys = 0.16;
    public const double PalmHeightInKeys = 1.1;

    /// <summary>Length of a finger above the fingertip, in white-key widths (the thumb and little finger are shorter).</summary>
    public static double FingerLength(int finger) => finger switch
    {
        1 => 2.1,
        2 => 2.7,
        3 => 2.9,
        4 => 2.7,
        _ => 2.3
    };

    /// <summary>The visible fingers of both hands at a moment in time.</summary>
    public static IReadOnlyList<VirtualFinger> FingersAt(
        IReadOnlyList<PianoNote> notes,
        double timeSeconds,
        IReadOnlyDictionary<PianoNote, int> fingerNumbers)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(fingerNumbers);

        var result = new List<VirtualFinger>();
        if (notes.Count == 0)
            return result;

        var sequences = new Dictionary<(bool Right, int Finger), List<PianoNote>>();
        foreach (var note in notes)
        {
            if (!fingerNumbers.TryGetValue(note, out int finger) || finger < 1 || finger > 5)
                continue;

            var key = (note.IsRightHand, finger);
            if (!sequences.TryGetValue(key, out var list))
                sequences[key] = list = new List<PianoNote>();
            list.Add(note);
        }

        foreach (var ((right, finger), list) in sequences)
        {
            list.Sort((a, b) =>
            {
                int byStart = a.StartTimeSeconds.CompareTo(b.StartTimeSeconds);
                return byStart != 0 ? byStart : a.NoteNumber.CompareTo(b.NoteNumber);
            });

            var fingerState = FingerAt(list, timeSeconds);
            if (fingerState is { } state)
                result.Add(new VirtualFinger(finger, right, state.FromNote, state.ToNote, state.Progress, state.Press, state.Alpha));
        }

        return result;
    }

    private readonly record struct State(int FromNote, int ToNote, double Progress, double Press, double Alpha);

    private static State? FingerAt(List<PianoNote> sequence, double timeSeconds)
    {
        // The last note of this finger that has started by now, and the next one to start.
        int index = -1;
        for (int i = 0; i < sequence.Count && sequence[i].StartTimeSeconds <= timeSeconds; i++)
            index = i;

        PianoNote? current = index >= 0 ? sequence[index] : null;
        PianoNote? next = index + 1 < sequence.Count ? sequence[index + 1] : null;

        if (current != null && timeSeconds < current.EndTimeSeconds)
            return new State(current.NoteNumber, current.NoteNumber, 0, 1, 1); // pressing the key

        if (next != null)
        {
            double appearAt = next.StartTimeSeconds - LookAheadSeconds;
            if (current == null && timeSeconds < appearAt)
                return null; // not in play yet

            double travelStart = next.StartTimeSeconds - TravelSeconds;
            double progress = timeSeconds >= travelStart
                ? SmoothStep(Math.Clamp((timeSeconds - travelStart) / TravelSeconds, 0, 1))
                : 0;

            int fromNote = current?.NoteNumber ?? next.NoteNumber;
            double alpha = current == null
                ? Math.Clamp((timeSeconds - appearAt) / FadeInSeconds, 0, 1)
                : 1;

            return new State(fromNote, next.NoteNumber, progress, 0, alpha);
        }

        if (current != null)
        {
            double sinceEnd = timeSeconds - current.EndTimeSeconds;
            double remaining = 1 - sinceEnd / HoldSeconds;
            if (remaining <= 1e-6)
                return null;

            return new State(current.NoteNumber, current.NoteNumber, 0, 0, remaining);
        }

        return null;
    }

    private static double SmoothStep(double t) => t * t * (3 - 2 * t);
}
