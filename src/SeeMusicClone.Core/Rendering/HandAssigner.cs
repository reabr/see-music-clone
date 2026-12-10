using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Decides which hand plays each note when the source does not say (audio transcriptions,
/// single-track MIDI). A fixed split at middle C is wrong whenever the left hand plays chords
/// above it or the melody dips below it, which is most piano music. Instead this follows both
/// hands through the piece: notes struck together form a chord, and each chord is cut into a
/// lower (left) and upper (right) part at the point that keeps each hand nearest to where it was
/// playing and within a reachable span. Hand positions then move toward the notes just played.
/// </summary>
public static class HandAssigner
{
    // Notes starting within this window belong to the same chord.
    private const double ChordWindowSeconds = 0.035;

    // A hand comfortably spans about a ninth; wider stretches get expensive quickly.
    private const int ComfortableSpan = 14;
    private const double StretchPenaltyPerSemitone = 8.0;

    // How far a hand position moves toward the notes it just played (0..1).
    private const double FollowRate = 0.45;

    // Hands do not overlap: keep their centres at least this far apart.
    private const double MinimumHandDistance = 5.0;

    private const double InitialLeft = 48;  // C3
    private const double InitialRight = 72; // C5

    /// <summary>Returns the song with every <see cref="Hand.Unknown"/> note assigned; known hands are kept.</summary>
    public static MidiSong Apply(MidiSong song)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (song.Notes.All(n => n.Hand != Hand.Unknown))
            return song;

        return new MidiSong
        {
            FilePath = song.FilePath,
            Notes = Assign(song.Notes),
            DurationSeconds = song.DurationSeconds,
            SourceType = song.SourceType,
            SustainPedal = song.SustainPedal,
            SourceVideoPath = song.SourceVideoPath
        };
    }

    /// <summary>Assigns hands to notes whose hand is unknown, in the original order.</summary>
    public static IReadOnlyList<PianoNote> Assign(IReadOnlyList<PianoNote> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (notes.Count == 0 || notes.All(n => n.Hand != Hand.Unknown))
            return notes;

        var hands = new Dictionary<PianoNote, Hand>(ReferenceEqualityComparer.Instance);
        double left = InitialLeft, right = InitialRight;

        foreach (var chord in Chords(notes))
        {
            var pitches = chord.Select(n => n.NoteNumber).ToArray();
            int cut = BestCut(chord, pitches, left, right);

            for (int i = 0; i < chord.Count; i++)
            {
                // Notes that already know their hand keep it; they still steer the hand positions.
                var hand = chord[i].Hand != Hand.Unknown ? chord[i].Hand : (i < cut ? Hand.Left : Hand.Right);
                hands[chord[i]] = hand;
            }

            var leftNotes = chord.Where(n => hands[n] == Hand.Left).Select(n => (double)n.NoteNumber).ToList();
            var rightNotes = chord.Where(n => hands[n] == Hand.Right).Select(n => (double)n.NoteNumber).ToList();
            if (leftNotes.Count > 0)
                left += FollowRate * (leftNotes.Average() - left);
            if (rightNotes.Count > 0)
                right += FollowRate * (rightNotes.Average() - right);

            if (right - left < MinimumHandDistance)
            {
                double middle = (left + right) / 2;
                left = middle - MinimumHandDistance / 2;
                right = middle + MinimumHandDistance / 2;
            }
        }

        return notes.Select(n => n.Hand != Hand.Unknown ? n : n.WithHand(hands[n])).ToList();
    }

    /// <summary>
    /// Index that splits the (pitch-sorted) chord: notes before it go left, from it on go right.
    /// Notes with a known hand constrain the cut so they land on their own side.
    /// </summary>
    private static int BestCut(IReadOnlyList<PianoNote> chord, int[] pitches, double left, double right)
    {
        int bestCut = 0;
        double bestCost = double.MaxValue;

        for (int cut = 0; cut <= pitches.Length; cut++)
        {
            if (!RespectsKnownHands(chord, cut))
                continue;

            double cost = 0;
            for (int i = 0; i < cut; i++)
                cost += Math.Abs(pitches[i] - left);
            for (int i = cut; i < pitches.Length; i++)
                cost += Math.Abs(pitches[i] - right);

            if (cut > 0)
                cost += StretchPenalty(pitches[cut - 1] - pitches[0]);
            if (cut < pitches.Length)
                cost += StretchPenalty(pitches[^1] - pitches[cut]);

            if (cost < bestCost)
            {
                bestCost = cost;
                bestCut = cut;
            }
        }

        return bestCut;
    }

    private static bool RespectsKnownHands(IReadOnlyList<PianoNote> chord, int cut)
    {
        for (int i = 0; i < chord.Count; i++)
        {
            if (chord[i].Hand == Hand.Left && i >= cut) return false;
            if (chord[i].Hand == Hand.Right && i < cut) return false;
        }

        return true;
    }

    private static double StretchPenalty(int span) =>
        span > ComfortableSpan ? (span - ComfortableSpan) * StretchPenaltyPerSemitone : 0;

    /// <summary>Groups notes struck together, each chord sorted low to high.</summary>
    private static IEnumerable<List<PianoNote>> Chords(IReadOnlyList<PianoNote> notes)
    {
        var sorted = notes.OrderBy(n => n.StartTimeSeconds).ThenBy(n => n.NoteNumber).ToList();
        var chord = new List<PianoNote>();
        double chordStart = double.NegativeInfinity;

        foreach (var note in sorted)
        {
            if (chord.Count > 0 && note.StartTimeSeconds - chordStart > ChordWindowSeconds)
            {
                yield return chord.OrderBy(n => n.NoteNumber).ToList();
                chord = new List<PianoNote>();
            }

            if (chord.Count == 0)
                chordStart = note.StartTimeSeconds;
            chord.Add(note);
        }

        if (chord.Count > 0)
            yield return chord.OrderBy(n => n.NoteNumber).ToList();
    }
}
