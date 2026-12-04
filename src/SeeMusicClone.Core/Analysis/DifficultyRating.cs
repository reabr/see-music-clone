using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Analysis;

/// <summary>How hard a song is to play, with the numbers behind it, for an on-screen badge.</summary>
public sealed record DifficultyRating(
    int Score,
    int NoteCount,
    double NotesPerSecond,
    double PeakNotesPerSecond,
    int LargestChord,
    double OctaveSpan,
    double AverageHandLeapSemitones)
{
    public const int MaximumScore = 10;

    private const double PeakWindowSeconds = 3.0;
    private const double ChordOnsetToleranceSeconds = 0.05;

    /// <summary>
    /// Rates 1 (very easy) to 10 (virtuoso) from speed (average and busiest 3 seconds), chord size,
    /// how far each hand jumps between notes, and the range of the keyboard used.
    /// </summary>
    public static DifficultyRating Compute(IReadOnlyList<PianoNote> notes)
    {
        if (notes.Count == 0)
            return new DifficultyRating(1, 0, 0, 0, 0, 0, 0);

        var sorted = notes.OrderBy(n => n.StartTimeSeconds).ToArray();
        double start = sorted[0].StartTimeSeconds;
        double end = notes.Max(n => n.EndTimeSeconds);
        double playedSeconds = Math.Max(1.0, end - start);
        double notesPerSecond = notes.Count / playedSeconds;

        // Busiest stretch: most note onsets inside any PeakWindowSeconds window.
        int peakCount = 0;
        for (int i = 0, j = 0; i < sorted.Length; i++)
        {
            while (sorted[i].StartTimeSeconds - sorted[j].StartTimeSeconds > PeakWindowSeconds) j++;
            peakCount = Math.Max(peakCount, i - j + 1);
        }
        double peakNotesPerSecond = peakCount / Math.Min(PeakWindowSeconds, playedSeconds);

        // Largest chord: notes struck together (within a few milliseconds) by the same hand.
        int largestChord = 1;
        foreach (var hand in new[] { true, false })
        {
            var handNotes = sorted.Where(n => n.IsRightHand == hand).ToArray();
            for (int i = 0, j = 0; i < handNotes.Length; i++)
            {
                while (handNotes[i].StartTimeSeconds - handNotes[j].StartTimeSeconds > ChordOnsetToleranceSeconds) j++;
                largestChord = Math.Max(largestChord, i - j + 1);
            }
        }

        // Average jump of each hand between consecutive onsets (lowest note of each onset group).
        double leapTotal = 0;
        int leapCount = 0;
        foreach (var hand in new[] { true, false })
        {
            int? previous = null;
            foreach (var group in GroupOnsets(sorted.Where(n => n.IsRightHand == hand)))
            {
                int pitch = hand ? group.Max(n => n.NoteNumber) : group.Min(n => n.NoteNumber);
                if (previous is { } p)
                {
                    leapTotal += Math.Abs(pitch - p);
                    leapCount++;
                }
                previous = pitch;
            }
        }
        double averageLeap = leapCount > 0 ? leapTotal / leapCount : 0;

        double octaveSpan = (notes.Max(n => n.NoteNumber) - notes.Min(n => n.NoteNumber)) / 12.0;

        double raw = 1
            + 3.0 * Scale(notesPerSecond, 1, 12)
            + 2.0 * Scale(peakNotesPerSecond, 2, 20)
            + 1.5 * Scale(largestChord, 2, 6)
            + 1.5 * Scale(averageLeap, 2, 12)
            + 1.0 * Scale(octaveSpan, 2, 6);
        int score = Math.Clamp((int)Math.Round(raw), 1, MaximumScore);

        return new DifficultyRating(score, notes.Count, notesPerSecond, peakNotesPerSecond,
            largestChord, octaveSpan, averageLeap);
    }

    /// <summary>Word for the score, e.g. "Intermediate".</summary>
    public string Level => Score switch
    {
        <= 2 => "Beginner",
        <= 4 => "Easy",
        <= 6 => "Intermediate",
        <= 8 => "Advanced",
        _ => "Expert"
    };

    private static double Scale(double value, double easy, double hard) =>
        Math.Clamp((value - easy) / (hard - easy), 0, 1);

    private static IEnumerable<List<PianoNote>> GroupOnsets(IEnumerable<PianoNote> notesByStart)
    {
        List<PianoNote>? group = null;
        foreach (var note in notesByStart)
        {
            if (group != null && note.StartTimeSeconds - group[0].StartTimeSeconds > ChordOnsetToleranceSeconds)
            {
                yield return group;
                group = null;
            }
            (group ??= new List<PianoNote>()).Add(note);
        }
        if (group != null)
            yield return group;
    }
}
