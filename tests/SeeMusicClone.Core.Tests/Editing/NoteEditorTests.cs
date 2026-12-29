using SeeMusicClone.Core.Editing;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Editing;

public class NoteEditorTests
{
    private static PianoNote Note(int number, double start, double duration = 0.5, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 90,
        Hand = hand
    };

    [Fact]
    public void CreateNote_AssignsHandByMiddleC()
    {
        Assert.Equal(Hand.Left, NoteEditor.CreateNote(48, 0, 0.25).Hand);
        Assert.Equal(Hand.Right, NoteEditor.CreateNote(72, 0, 0.25).Hand);
    }

    [Fact]
    public void CreateNote_ClampsToThePianoRangeAndMinimumDuration()
    {
        var low = NoteEditor.CreateNote(5, -3, 0.001);

        Assert.Equal(PianoLayoutHelper.LowestNote, low.NoteNumber);
        Assert.Equal(0, low.StartTimeSeconds);
        Assert.Equal(NoteEditor.MinimumDurationSeconds, low.DurationSeconds);

        Assert.Equal(PianoLayoutHelper.HighestNote, NoteEditor.CreateNote(200, 0, 1).NoteNumber);
    }

    [Fact]
    public void CreateNote_SplitsHandsRightAtMiddleC()
    {
        Assert.Equal(Hand.Right, NoteEditor.CreateNote(61, 1, 1).Hand);
        Assert.Equal(Hand.Left, NoteEditor.CreateNote(59, 1, 1).Hand);
    }

    [Fact]
    public void Add_InsertsTheNoteInStartTimeOrder()
    {
        var a = Note(60, 1.0);
        var b = Note(64, 3.0);
        var added = Note(62, 2.0);

        var result = NoteEditor.Add(new[] { a, b }, added);

        Assert.Equal(new[] { a, added, b }, result);
    }

    [Fact]
    public void Remove_DropsOnlyThatNoteInstance()
    {
        var a = Note(60, 1.0);
        var twin = Note(60, 1.0); // same values, different note
        var b = Note(64, 2.0);

        var result = NoteEditor.Remove(new[] { a, twin, b }, a);

        Assert.Equal(new[] { twin, b }, result);
    }

    [Fact]
    public void MoveNote_ChangesPitchAndStartAndKeepsEverythingElse()
    {
        var original = Note(60, 1.0, duration: 0.75, hand: Hand.Left);

        var moved = NoteEditor.MoveNote(original, 67, 2.5);

        Assert.Equal(67, moved.NoteNumber);
        Assert.Equal(2.5, moved.StartTimeSeconds);
        Assert.Equal(0.75, moved.DurationSeconds);
        Assert.Equal(90, moved.Velocity);
        Assert.Equal(Hand.Left, moved.Hand);
    }

    [Fact]
    public void MoveNote_ClampsPitchAndDoesNotGoBeforeZero()
    {
        var moved = NoteEditor.MoveNote(Note(60, 1.0), 500, -10);

        Assert.Equal(PianoLayoutHelper.HighestNote, moved.NoteNumber);
        Assert.Equal(0, moved.StartTimeSeconds);
    }

    [Fact]
    public void Replace_SwapsTheNoteAndResorts()
    {
        var a = Note(60, 2.0);
        var b = Note(64, 3.0);
        var moved = NoteEditor.MoveNote(a, 60, 1.0);

        var result = NoteEditor.Replace(new[] { a, b }, a, moved);

        Assert.Equal(new[] { moved, b }, result);
        Assert.Same(b, result[1]);
    }

    [Fact]
    public void Quantize_SnapsStartsAndLengthsToTheGrid()
    {
        var notes = new[]
        {
            Note(60, 1.10, 0.4),
            Note(64, 1.62, 0.9)
        };

        var result = NoteEditor.Quantize(notes, 0.25);

        Assert.Equal(1.0, result[0].StartTimeSeconds, 9);
        Assert.Equal(0.5, result[0].DurationSeconds, 9);
        Assert.Equal(1.5, result[1].StartTimeSeconds, 9);
        Assert.Equal(1.0, result[1].DurationSeconds, 9);
        Assert.Equal(60, result[0].NoteNumber);
        Assert.Equal(64, result[1].NoteNumber);
    }

    [Fact]
    public void Quantize_GivesAVeryShortNoteAtLeastOneGridStep()
    {
        var result = NoteEditor.Quantize(new[] { Note(60, 1.0, 0.01) }, 0.25);

        Assert.Equal(0.25, result[0].DurationSeconds, 9);
    }

    [Fact]
    public void Quantize_KeepsHandsAndVelocity()
    {
        var result = NoteEditor.Quantize(new[] { Note(40, 0.3, 0.4, Hand.Left) }, 0.5);

        Assert.Equal(Hand.Left, result[0].Hand);
        Assert.Equal(90, result[0].Velocity);
    }

    [Theory]
    [InlineData(1.13, 0.25, 1.25)]
    [InlineData(1.10, 0.25, 1.0)]
    [InlineData(-0.4, 0.25, 0.0)]
    [InlineData(2.3, 0, 2.3)]
    public void SnapToGrid_RoundsToTheNearestLine(double seconds, double grid, double expected)
    {
        Assert.Equal(expected, NoteEditor.SnapToGrid(seconds, grid), 9);
    }
}
