using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Tests.Notation;

public class SheetMusicScoreTests
{
    private static PianoNote Note(int noteNumber, double start, double duration = 0.5, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Hand = hand
    };

    [Fact]
    public void Build_EmptyNotes_StillHasOneMeasure()
    {
        var score = SheetMusicScore.Build(Array.Empty<PianoNote>());

        Assert.Single(score.Measures);
        Assert.Empty(score.Measures[0].Chords);
        Assert.Equal(1, score.Measures[0].Number);
    }

    [Fact]
    public void Build_SingleRightHandNote_IsOnTheTrebleStaff()
    {
        var score = SheetMusicScore.Build(new[] { Note(60, 0.0, 0.5, Hand.Right) });

        var measure = score.Measures[0];
        var chord = Assert.Single(measure.Chords);
        Assert.Equal(SheetStaff.Treble, chord.Staff);
        Assert.Equal(0, chord.StartDivision);
        Assert.Equal(480, chord.LengthDivisions); // 0.5 s = one quarter at 120 BPM
        var head = Assert.Single(chord.Heads);
        Assert.Equal(0, head.Step);       // C
        Assert.Equal(4, head.Octave);
        Assert.False(head.IsSharp);
        Assert.Equal(-2, head.StaffPosition); // one ledger line below the treble staff
        Assert.Equal("C", head.LetterName);
    }

    [Fact]
    public void Build_LeftHandNote_IsOnTheBassStaff()
    {
        var score = SheetMusicScore.Build(new[] { Note(48, 0.0, 1.0, Hand.Left) });

        var chord = Assert.Single(score.Measures[0].Chords);
        Assert.Equal(SheetStaff.Bass, chord.Staff);
        Assert.Equal(SheetMusicScore.StaffPosition(48, SheetStaff.Bass), chord.Heads[0].StaffPosition);
    }

    [Fact]
    public void UnknownHands_FollowTheMiddleCSplit()
    {
        var score = SheetMusicScore.Build(new[] { Note(59, 0.0), Note(60, 0.0) });

        var ch = Assert.Single(score.Measures[0].Chords, c => c.StartDivision == 0 && c.Staff == SheetStaff.Bass);
        Assert.Equal(59, ch.Heads[0].Note.NoteNumber);
        var treble = Assert.Single(score.Measures[0].Chords, c => c.Staff == SheetStaff.Treble);
        Assert.Equal(60, treble.Heads[0].Note.NoteNumber);
    }

    [Theory]
    [InlineData(64, SheetStaff.Treble, 0)]   // E4 bottom line
    [InlineData(77, SheetStaff.Treble, 8)]   // F5 top line
    [InlineData(60, SheetStaff.Treble, -2)]  // middle C ledger line below
    [InlineData(81, SheetStaff.Treble, 10)]  // A5 ledger line above
    [InlineData(43, SheetStaff.Bass, 0)]     // G2 bottom line
    [InlineData(57, SheetStaff.Bass, 8)]     // A3 top line
    [InlineData(60, SheetStaff.Bass, 10)]    // middle C ledger line above bass staff
    public void StaffPosition_MatchesThePrintedStaff(int noteNumber, SheetStaff staff, int expected)
    {
        Assert.Equal(expected, SheetMusicScore.StaffPosition(noteNumber, staff));
    }

    [Theory]
    [InlineData(60, 0, 4, false)]
    [InlineData(61, 0, 4, true)]
    [InlineData(66, 3, 4, true)]
    [InlineData(71, 6, 4, false)]
    [InlineData(21, 5, 0, false)] // A0
    [InlineData(108, 0, 8, false)] // C8
    public void Spelling_MatchesMusicXmlSharps(int noteNumber, int step, int octave, bool isSharp)
    {
        var spelling = PitchSpelling.FromNoteNumber(noteNumber);

        Assert.Equal(step, spelling.Step);
        Assert.Equal(octave, spelling.Octave);
        Assert.Equal(isSharp, spelling.Alter != 0);
    }

    [Fact]
    public void Build_NotesAtTheSameTime_FormOneChordOrderedLowToHigh()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(67, 0.0, 0.5, Hand.Right),
            Note(60, 0.0, 0.5, Hand.Right),
            Note(64, 0.0, 0.5, Hand.Right)
        });

        var chord = Assert.Single(score.Measures[0].Chords);
        Assert.Equal(new[] { 60, 64, 67 }, chord.Heads.Select(h => h.Note.NoteNumber));
    }

    [Fact]
    public void Build_TrebleAndBassChordsInOneMeasure_AreOrderedByTimeThenStaff()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(48, 1.0, 0.5, Hand.Left),
            Note(60, 0.0, 0.5, Hand.Right),
            Note(72, 1.0, 0.5, Hand.Right)
        });

        var chords = score.Measures[0].Chords;
        Assert.Equal(3, chords.Count);
        Assert.Equal(0, chords[0].StartDivision);
        Assert.Equal(960, chords[1].StartDivision);
        Assert.Equal(960, chords[2].StartDivision);
        Assert.Equal(SheetStaff.Treble, chords[1].Staff);
        Assert.Equal(SheetStaff.Bass, chords[2].Staff);
    }

    [Fact]
    public void Build_NoteCrossingABarLine_StopsAtTheBarLine()
    {
        var score = SheetMusicScore.Build(new[] { Note(60, 1.9, 0.5, Hand.Right) });

        var chord = Assert.Single(score.Measures[0].Chords);
        Assert.Equal(1824, chord.StartDivision); // 1.9 s on the 960 divisions-per-second grid
        Assert.Equal(96, chord.LengthDivisions); // clipped at 1920 divisions (2.0 s)
    }

    [Fact]
    public void Build_ChordsLength_IsTheShortestNote()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 1.0, Hand.Right),
            Note(64, 0.0, 0.25, Hand.Right)
        });

        Assert.Equal(240, Assert.Single(score.Measures[0].Chords).LengthDivisions); // eighth note
    }

    [Fact]
    public void Build_NoteAtTheNextMeasure_StartsInMeasureTwo()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.5, Hand.Right),
            Note(64, 2.0, 0.5, Hand.Right)
        });

        Assert.Equal(2, score.Measures.Count);
        Assert.Equal(1, score.Measures[0].Number);
        Assert.Equal(2, score.Measures[1].Number);
        Assert.Equal(0, Assert.Single(score.Measures[1].Chords).StartDivision);
        Assert.Equal(2.0, score.Measures[1].StartSeconds);
    }

    [Fact]
    public void Build_SilentMeasuresBetweenNotes_AreKeptAsEmptyBars()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.5, Hand.Right),
            Note(64, 4.5, 0.5, Hand.Right)
        });

        Assert.Equal(3, score.Measures.Count);
        Assert.Empty(score.Measures[1].Chords);
        Assert.Equal(480, Assert.Single(score.Measures[2].Chords).StartDivision);
    }

    [Fact]
    public void Build_TrailingSilence_FromDuration_KeepsEmptyMeasures()
    {
        var score = SheetMusicScore.Build(Array.Empty<PianoNote>(), durationSeconds: 5.0);

        Assert.Equal(3, score.Measures.Count); // 5 s = 3 bars of 2 s
    }

    [Fact]
    public void MeasureIndexAt_FollowsTheMeasureBoundaries()
    {
        var score = SheetMusicScore.Build(new[] { Note(60, 0.0, 0.5), Note(64, 4.5, 0.5) });

        Assert.Equal(0, score.MeasureIndexAt(-1));
        Assert.Equal(0, score.MeasureIndexAt(0));
        Assert.Equal(0, score.MeasureIndexAt(1.999));
        Assert.Equal(1, score.MeasureIndexAt(2.0));
        Assert.Equal(2, score.MeasureIndexAt(4.0));
        Assert.Equal(2, score.MeasureIndexAt(100)); // clamped to the last measure
        Assert.Equal(2, score.MeasureAt(2.5).Number); // second measure, 2.0-4.0 s
    }

    [Fact]
    public void Chord_IsActive_WhileAnyOfItsRealNotesSounds()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.5, 0.25, Hand.Right),
            Note(64, 0.5, 0.5, Hand.Right)
        });
        var chord = Assert.Single(score.Measures[0].Chords);

        Assert.False(chord.IsActiveAt(0.49));
        Assert.True(chord.IsActiveAt(0.5));
        Assert.True(chord.IsActiveAt(0.75)); // the longer note is still sounding
        Assert.False(chord.IsActiveAt(1.0));
        Assert.Equal(0.5, chord.StartSeconds);
        Assert.Equal(0.25, chord.DurationSeconds);
    }
}