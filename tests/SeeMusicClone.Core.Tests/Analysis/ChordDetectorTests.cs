using SeeMusicClone.Core.Analysis;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Analysis;

public class ChordDetectorTests
{
    private static IEnumerable<PianoNote> Block(double start, double duration, params int[] noteNumbers) =>
        noteNumbers.Select(n => new PianoNote
        {
            NoteNumber = n,
            StartTimeSeconds = start,
            DurationSeconds = duration,
            Velocity = 80
        });

    // Broken chord with the pedal down: bass, then the upper notes in eighths, all held until the
    // chord changes two seconds later (common left-hand pattern at 120 BPM).
    private static IEnumerable<PianoNote> Arpeggio(double start, double step, params int[] noteNumbers) =>
        noteNumbers.Select((n, i) => new PianoNote
        {
            NoteNumber = n,
            StartTimeSeconds = start + i * step,
            DurationSeconds = 2.0 - i * step,
            Velocity = 80
        });

    [Theory]
    [InlineData(new[] { 48, 52, 55 }, "C")]
    [InlineData(new[] { 57, 60, 64 }, "Am")]
    [InlineData(new[] { 43, 47, 50, 53 }, "G7")]
    [InlineData(new[] { 53, 57, 60, 64 }, "Fmaj7")]
    [InlineData(new[] { 50, 53, 57, 60 }, "Dm7")]
    [InlineData(new[] { 52, 55, 60 }, "C/E")]
    [InlineData(new[] { 46, 50, 53 }, "Bb")]
    public void NameAt_NamesBlockChords(int[] noteNumbers, string expected)
    {
        var notes = Block(0, 2, noteNumbers).ToList();

        Assert.Equal(expected, ChordDetector.NameAt(notes, 0, 0.75));
    }

    [Fact]
    public void NameAt_SingleMelodyNote_IsNotAChord()
    {
        var notes = Block(0, 2, 72).ToList();

        Assert.Null(ChordDetector.NameAt(notes, 0, 0.75));
    }

    [Fact]
    public void Detect_FollowsAProgressionOfBrokenChords()
    {
        // Am | F | C | G, two seconds each, as left-hand arpeggios.
        var notes = new List<PianoNote>();
        notes.AddRange(Arpeggio(0, 0.25, 45, 52, 57, 60));
        notes.AddRange(Arpeggio(2, 0.25, 41, 48, 53, 57));
        notes.AddRange(Arpeggio(4, 0.25, 48, 55, 60, 64));
        notes.AddRange(Arpeggio(6, 0.25, 43, 50, 55, 59));

        var chords = ChordDetector.Detect(notes);

        Assert.Equal(new[] { "Am", "F", "C", "G" }, chords.Select(c => c.Name).ToArray());
        // Changes land on the beat where the new bass note is struck, not early or late.
        Assert.Equal(new[] { 0.0, 2.0, 4.0, 6.0 }, chords.Select(c => Math.Round(c.StartSeconds, 2)).ToArray());
    }

    [Fact]
    public void Detect_SpansCoverTheSongWithoutOverlaps()
    {
        var notes = Block(0, 2, 48, 52, 55).Concat(Block(2, 2, 43, 47, 50)).ToList();

        var chords = ChordDetector.Detect(notes);

        Assert.Equal(2, chords.Count);
        Assert.True(chords[0].EndSeconds <= chords[1].StartSeconds + 1e-9);
        Assert.Equal("C", ChordDetector.At(chords, 1.0)?.Name);
        Assert.Equal("G", ChordDetector.Next(chords, 1.0)?.Name);
        Assert.Null(ChordDetector.Next(chords, 3.0));
    }

    [Fact]
    public void Detect_NoNotes_ReturnsEmpty()
    {
        Assert.Empty(ChordDetector.Detect(Array.Empty<PianoNote>()));
    }
}
