using SeeMusicClone.Core.Analysis;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Analysis;

public class DifficultyRatingTests
{
    private static PianoNote Note(int noteNumber, double start, double duration = 0.4, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 80,
        Hand = hand
    };

    [Fact]
    public void Compute_SlowMelody_IsBeginner()
    {
        // One note per second, stepping around middle C.
        var notes = Enumerable.Range(0, 30).Select(i => Note(60 + i % 5, i, 0.9)).ToList();

        var rating = DifficultyRating.Compute(notes);

        Assert.InRange(rating.Score, 1, 2);
        Assert.Equal("Beginner", rating.Level);
        Assert.Equal(30, rating.NoteCount);
    }

    [Fact]
    public void Compute_FastWideChordsAndLeaps_IsExpert()
    {
        // 16 notes per second over five octaves, big jumps and five-note chords in each hand.
        var notes = new List<PianoNote>();
        for (int beat = 0; beat < 40; beat++)
        {
            double t = beat * 0.5;
            int lowBase = beat % 2 == 0 ? 33 : 45;
            int highBase = beat % 2 == 0 ? 72 : 88;
            foreach (var offset in new[] { 0, 4, 7, 10, 12 })
            {
                notes.Add(Note(lowBase + offset, t, 0.2, Hand.Left));
                notes.Add(Note(highBase + offset, t, 0.2, Hand.Right));
            }
        }
        // Fast runs between the chords.
        for (int i = 0; i < 160; i++)
            notes.Add(Note(72 + i % 24, i * 0.125 + 0.06, 0.1, Hand.Right));

        var rating = DifficultyRating.Compute(notes);

        Assert.InRange(rating.Score, 9, 10);
        Assert.Equal("Expert", rating.Level);
        Assert.Equal(5, rating.LargestChord);
    }

    [Fact]
    public void Compute_MoreNotesPerSecond_NeverRatesEasier()
    {
        var slow = Enumerable.Range(0, 40).Select(i => Note(60 + i % 7, i * 0.5)).ToList();
        var fast = Enumerable.Range(0, 40).Select(i => Note(60 + i % 7, i * 0.125)).ToList();

        Assert.True(DifficultyRating.Compute(fast).Score >= DifficultyRating.Compute(slow).Score);
    }

    [Fact]
    public void Compute_NoNotes_IsOne()
    {
        Assert.Equal(1, DifficultyRating.Compute(Array.Empty<PianoNote>()).Score);
    }
}
