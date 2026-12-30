using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Suggests a piano fingering for every note: 1 is the thumb and 5 the little finger.
/// Right-hand fingers rise with pitch (thumb on the lower notes) and left-hand fingers fall
/// (thumb on the upper notes), as piano fingering is numbered. Notes struck together get
/// distinct fingers; the hand slides only as far as it must to cover the notes, and when a
/// hand runs out of reach the thumb tucks under or a finger crosses over, the way scales
/// are fingered. The result is a playable suggestion, not a unique right answer.
/// </summary>
public static class FingerAssigner
{
    // Notes starting within this window belong to the same chord (same as HandAssigner).
    private const double ChordWindowSeconds = 0.04;

    // How far ahead to look to tell whether the hand starts a phrase moving up or down.
    private const double LookAheadSeconds = 1.5;

    // A hand covers five white keys: offsets 0..4 from the lowest note in its position.
    private const int HandSpan = 4;

    // Fingers are numbered thumb (1) to little finger (5); the middle finger is 3.
    private const int MiddleFinger = 3;

    /// <summary>
    /// The suggested finger for each note, keyed by the note instance (1 = thumb ... 5 = little finger).
    /// Notes whose hand is unknown use the middle-C split, like their colours do.
    /// </summary>
    public static IReadOnlyDictionary<PianoNote, int> Assign(IReadOnlyList<PianoNote> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var fingers = new Dictionary<PianoNote, int>(ReferenceEqualityComparer.Instance);
        if (notes.Count == 0)
            return fingers;

        foreach (bool right in new[] { true, false })
        {
            var handNotes = notes
                .Where(n => n.IsRightHand == right)
                .OrderBy(n => n.StartTimeSeconds)
                .ThenBy(n => n.NoteNumber)
                .ToList();
            if (handNotes.Count > 0)
                AssignHand(handNotes, right, fingers);
        }

        return fingers;
    }

    /// <summary>Finger for a position offset 0..4 in the hand: the thumb is 1, the little finger 5.</summary>
    public static int FingerAtOffset(int offset, bool rightHand) =>
        rightHand ? offset + 1 : 5 - offset;

    /// <summary>
    /// White-key position of a note: white keys are whole steps (C=0, D=1 ... B=6, next C=7) and
    /// a black key sits half a step above the white key below it.
    /// </summary>
    private static readonly double[] WithinOctave = { 0, 0.5, 1, 1.5, 2, 3, 3.5, 4, 4.5, 5, 5.5, 6 };

    private static double StepOf(int noteNumber) => noteNumber / 12 * 7 + WithinOctave[noteNumber % 12];

    private static void AssignHand(List<PianoNote> handNotes, bool right, Dictionary<PianoNote, int> fingers)
    {
        // The step the hand's lowest finger (offset 0) sits on. Null before the first note.
        double? position = null;
        // Fingers used on the lowest and highest notes of the previous chord, for crossings.
        int previousLowFinger = 0, previousHighFinger = 0;

        int index = 0;
        while (index < handNotes.Count)
        {
            int end = index + 1;
            while (end < handNotes.Count &&
                   handNotes[end].StartTimeSeconds - handNotes[index].StartTimeSeconds <= ChordWindowSeconds)
                end++;

            var cluster = handNotes.GetRange(index, end - index);
            var steps = cluster.Select(n => StepOf(n.NoteNumber)).Distinct().OrderBy(s => s).ToArray();
            double low = steps[0], high = steps[^1];

            int[] offsets; // position offset (0..4) for each distinct step, or finger directly for wide chords
            int[] clusterFingers;
            if (steps.Length > 1 && high - low > HandSpan)
            {
                // A chord wider than the hand: stretch across it, thumb on one end and little finger on the other.
                clusterFingers = SpreadFingers(steps.Length, right);
                position = low;
            }
            else if (steps.Length > 1)
            {
                double anchor = position is { } previous
                    ? Math.Clamp(previous, high - HandSpan, low)
                    : low;
                offsets = MakeDistinct(steps.Select(s => (int)Math.Round(s - anchor, MidpointRounding.AwayFromZero)).ToArray());
                clusterFingers = offsets.Select(o => FingerAtOffset(o, right)).ToArray();
                position = anchor;
            }
            else
            {
                double step = steps[0];
                double anchor;
                if (position is not { } previous)
                {
                    // First note of the hand: start on the thumb (right) or little finger (left) when
                    // the phrase rises, and on the other end when it falls.
                    bool falling = NextDifferentStep(handNotes, end, handNotes[index].StartTimeSeconds, step) < step;
                    anchor = falling ? step - HandSpan : step;
                }
                else
                {
                    double offset = step - previous;
                    if (offset < 0)
                    {
                        // Below the hand's reach: move down, crossing to the middle finger if the
                        // lowest finger was the one that just played.
                        anchor = previousLowFinger == FingerAtOffset(0, right)
                            ? step - 2
                            : step;
                    }
                    else if (offset > HandSpan)
                    {
                        // Above the hand's reach: the right thumb tucks under, the left hand crosses
                        // its middle finger over the thumb; otherwise the hand moves onto the little
                        // finger (right) or thumb (left).
                        bool crossing = previousHighFinger == FingerAtOffset(HandSpan, right);
                        anchor = crossing
                            ? (right ? step : step - 2)
                            : step - HandSpan;
                    }
                    else
                    {
                        anchor = previous;
                    }
                }

                int roundedOffset = Math.Clamp((int)Math.Round(step - anchor, MidpointRounding.AwayFromZero), 0, HandSpan);
                clusterFingers = new[] { FingerAtOffset(roundedOffset, right) };
                position = anchor;
            }

            for (int i = 0; i < cluster.Count; i++)
                fingers[cluster[i]] = clusterFingers[Array.IndexOf(steps, StepOf(cluster[i].NoteNumber))];

            previousLowFinger = clusterFingers[0];
            previousHighFinger = clusterFingers[^1];
            index = end;
        }
    }

    /// <summary>Steps of the first later note that differs in pitch, or the same step if none comes soon.</summary>
    private static double NextDifferentStep(List<PianoNote> handNotes, int fromIndex, double startTime, double step)
    {
        for (int i = fromIndex; i < handNotes.Count; i++)
        {
            if (handNotes[i].StartTimeSeconds - startTime > LookAheadSeconds)
                break;

            double next = StepOf(handNotes[i].NoteNumber);
            if (next != step)
                return next;
        }

        return step;
    }

    /// <summary>
    /// Rounds offsets to whole finger positions, keeping them inside 0..4 and strictly increasing
    /// for chords of up to five notes so no two notes of a chord share a finger.
    /// </summary>
    private static int[] MakeDistinct(int[] offsets)
    {
        for (int i = 0; i < offsets.Length; i++)
            offsets[i] = Math.Clamp(offsets[i], 0, HandSpan);

        if (offsets.Length > 5)
            return offsets;

        for (int i = 1; i < offsets.Length; i++)
            if (offsets[i] <= offsets[i - 1])
                offsets[i] = offsets[i - 1] + 1;

        if (offsets[^1] > HandSpan)
        {
            offsets[^1] = HandSpan;
            for (int i = offsets.Length - 2; i >= 0; i--)
                if (offsets[i] >= offsets[i + 1])
                    offsets[i] = offsets[i + 1] - 1;
        }

        return offsets;
    }

    /// <summary>Fingers for a chord wider than the hand: spread evenly from the thumb to the little finger.</summary>
    private static int[] SpreadFingers(int count, bool right)
    {
        var offsets = new int[count];
        for (int i = 0; i < count; i++)
            offsets[i] = (int)Math.Round(i * HandSpan / (double)Math.Max(1, count - 1), MidpointRounding.AwayFromZero);
        return offsets.Select(o => FingerAtOffset(o, right)).ToArray();
    }
}