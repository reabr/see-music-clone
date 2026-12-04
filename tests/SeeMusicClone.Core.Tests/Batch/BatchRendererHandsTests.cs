using SeeMusicClone.Core.Batch;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Batch;

/// <summary>One-hand exports keep only that hand's notes.</summary>
public sealed class BatchRendererHandsTests
{
    private static MidiSong Song() => new()
    {
        FilePath = @"C:\music\song.mid",
        DurationSeconds = 10,
        Notes = new[]
        {
            new PianoNote { NoteNumber = 48, StartTimeSeconds = 0, DurationSeconds = 1, Hand = Hand.Left },
            new PianoNote { NoteNumber = 72, StartTimeSeconds = 0, DurationSeconds = 1, Hand = Hand.Right },
            // Left hand crossing above middle C stays left.
            new PianoNote { NoteNumber = 64, StartTimeSeconds = 1, DurationSeconds = 1, Hand = Hand.Left },
            // Unknown hand goes by the middle-C split.
            new PianoNote { NoteNumber = 50, StartTimeSeconds = 2, DurationSeconds = 1 },
            new PianoNote { NoteNumber = 76, StartTimeSeconds = 2, DurationSeconds = 1 }
        }
    };

    [Fact]
    public void Both_ReturnsSongUnchanged()
    {
        var song = Song();
        Assert.Same(song, BatchRenderer.SelectHands(song, ExportHands.Both));
    }

    [Fact]
    public void RightOnly_KeepsRightHandNotes()
    {
        var right = BatchRenderer.SelectHands(Song(), ExportHands.RightOnly);

        Assert.Equal(new[] { 72, 76 }, right.Notes.Select(n => n.NoteNumber));
        Assert.Equal(10, right.DurationSeconds);
    }

    [Fact]
    public void LeftOnly_KeepsLeftHandNotes()
    {
        var left = BatchRenderer.SelectHands(Song(), ExportHands.LeftOnly);

        Assert.Equal(new[] { 48, 64, 50 }, left.Notes.Select(n => n.NoteNumber));
    }
}
