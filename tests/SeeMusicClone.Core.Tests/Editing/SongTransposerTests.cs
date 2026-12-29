using SeeMusicClone.Core.Editing;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Editing;

public class SongTransposerTests
{
    private static PianoNote Note(int number, double start = 1.0, double duration = 0.5, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 88,
        Hand = hand
    };

    [Fact]
    public void Transpose_ShiftsEveryNoteByTheGivenSemitones()
    {
        var result = SongTransposer.Transpose(new[] { Note(60), Note(64), Note(67) }, 2);

        Assert.Equal(new[] { 62, 66, 69 }, result.Select(n => n.NoteNumber));
    }

    [Fact]
    public void Transpose_NegativeShiftGoesDown()
    {
        var result = SongTransposer.Transpose(new[] { Note(60) }, -5);

        Assert.Equal(55, result.Single().NoteNumber);
    }

    [Fact]
    public void Transpose_KeepsTimingVelocityAndHand()
    {
        var original = Note(60, start: 1.25, duration: 0.75, hand: Hand.Right);

        var moved = SongTransposer.Transpose(new[] { original }, 7).Single();

        Assert.Equal(67, moved.NoteNumber);
        Assert.Equal(1.25, moved.StartTimeSeconds);
        Assert.Equal(0.75, moved.DurationSeconds);
        Assert.Equal(88, moved.Velocity);
        Assert.Equal(Hand.Right, moved.Hand);
    }

    [Fact]
    public void Transpose_DropsNotesThatWouldLeaveTheKeyboard()
    {
        var notes = new[] { Note(PianoLayoutHelper.LowestNote), Note(60), Note(PianoLayoutHelper.HighestNote) };

        var result = SongTransposer.Transpose(notes, 1);

        // A0 (21) + 1 = A#0 is still on the keyboard; C8 (108) + 1 is not.
        Assert.Equal(new[] { PianoLayoutHelper.LowestNote + 1, 61 }, result.Select(n => n.NoteNumber));

        var down = SongTransposer.Transpose(notes, -1);
        Assert.Equal(new[] { 59, PianoLayoutHelper.HighestNote - 1 }, down.Select(n => n.NoteNumber));
    }

    [Fact]
    public void Transpose_ZeroReturnsACopyOfAllNotes()
    {
        var notes = new[] { Note(60), Note(130 - 22) };

        var result = SongTransposer.Transpose(notes, 0);

        Assert.Equal(notes.Select(n => n.NoteNumber), result.Select(n => n.NoteNumber));
        Assert.NotSame(notes, result);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    [InlineData(12, 1)]
    public void CountOutOfRange_CountsDroppedNotes(int semitones, int expected)
    {
        var notes = new[] { Note(PianoLayoutHelper.LowestNote), Note(60), Note(PianoLayoutHelper.HighestNote) };

        Assert.Equal(expected, SongTransposer.CountOutOfRange(notes, semitones));
    }
}
