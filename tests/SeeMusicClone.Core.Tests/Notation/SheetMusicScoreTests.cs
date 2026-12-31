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
    public void Build_NoteCrossingABarLine_IsSplitAtTheBarLineAndTied()
    {
        var score = SheetMusicScore.Build(new[] { Note(60, 1.9, 0.5, Hand.Right) });

        var first = Assert.Single(score.Measures[0].Chords);
        Assert.Equal(1824, first.StartDivision); // 1.9 s on the 960 divisions-per-second grid
        Assert.Equal(96, first.LengthDivisions); // up to 1920 divisions (2.0 s)
        var start = Assert.Single(first.Heads);
        Assert.True(start.TiedToNext);
        Assert.False(start.TiedFromPrevious);

        var second = Assert.Single(score.Measures[1].Chords);
        Assert.Equal(0, second.StartDivision);
        Assert.Equal(384, second.LengthDivisions); // 2.0 s to 2.4 s
        var stop = Assert.Single(second.Heads);
        Assert.True(stop.TiedFromPrevious);
        Assert.False(stop.TiedToNext);
        Assert.Same(start.Note, stop.Note);
    }

    [Fact]
    public void Build_NoteHeldOverTwoBarLines_ChainsTheTieThroughTheMiddleMeasure()
    {
        // 0.5 s for 5.0 s (to 5.5 s): a dotted half in measure 1, the whole of measure 2, a dotted half in measure 3.
        var score = SheetMusicScore.Build(new[] { Note(60, 0.5, 5.0, Hand.Right) });

        Assert.Equal(3, score.Measures.Count);
        var heads = score.Measures.Select(m => Assert.Single(Assert.Single(m.Chords).Heads)).ToList();
        Assert.Equal(
            new[] { (false, true), (true, true), (true, false) },
            heads.Select(h => (h.TiedFromPrevious, h.TiedToNext)));
        Assert.Equal(new[] { 1440, 1920, 1440 }, score.Measures.Select(m => m.Chords[0].LengthDivisions));
    }

    [Fact]
    public void Build_TieContinuationWithAnAccidental_PrintsNoNewSign()
    {
        // C sharp 4 from 1.5 s to 2.5 s: the sharp is printed in measure 1, not again on the continuation.
        var score = SheetMusicScore.Build(new[] { Note(61, 1.5, 1.0, Hand.Right) }, key: KeySignature.CMajor);

        Assert.Equal(NoteAccidental.Sharp, score.Measures[0].Chords[0].Heads[0].Accidental);
        Assert.Equal(NoteAccidental.None, score.Measures[1].Chords[0].Heads[0].Accidental);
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

    [Theory]
    [InlineData(1920, 1920, false)] // whole
    [InlineData(1440, 960, true)]   // dotted half
    [InlineData(960, 960, false)]   // half
    [InlineData(720, 480, true)]    // dotted quarter
    [InlineData(480, 480, false)]   // quarter
    [InlineData(360, 240, true)]    // dotted eighth
    [InlineData(240, 240, false)]   // eighth
    [InlineData(180, 120, true)]    // dotted 16th
    [InlineData(120, 120, false)]   // 16th
    [InlineData(90, 60, true)]      // dotted 32nd
    [InlineData(60, 60, false)]     // 32nd
    [InlineData(100, 100, false)]   // off-grid length keeps its own value
    public void BaseValueOf_MatchesNoteValuesAndDots(int length, int expectedBase, bool expectedDotted)
    {
        Assert.Equal(expectedBase, SheetMusicScore.BaseValueOf(length, out bool dotted));
        Assert.Equal(expectedDotted, dotted);
    }

    [Fact]
    public void Build_DottedQuarter_IsMarkedDotted()
    {
        var score = SheetMusicScore.Build(new[] { Note(60, 0.0, 0.75, Hand.Right) }); // 0.75 s = 720 divisions

        var chord = Assert.Single(score.Measures[0].Chords);
        Assert.Equal(720, chord.LengthDivisions);
        Assert.Equal(480, chord.BaseDivisions);
        Assert.True(chord.IsDotted);
    }

    [Fact]
    public void Build_TwoEighthsInOneBeat_FormOneBeamGroup()
    {
        // 0.25 s = eighth note at 120 BPM; two of them fill the first beat (0.5 s).
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.25, Hand.Right),
            Note(62, 0.25, 0.25, Hand.Right)
        });

        var measure = score.Measures[0];
        var group = Assert.Single(measure.BeamGroups);
        Assert.Equal(SheetStaff.Treble, group.Staff);
        Assert.Equal(1, group.Beams);
        Assert.Equal(new[] { 0, 240 }, group.Chords.Select(c => c.StartDivision));
        Assert.All(measure.Chords, c => Assert.Equal(1, c.BeamLevel));
    }

    [Fact]
    public void Build_FourEighths_AreBeamedPerBeat()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.25, Hand.Right),
            Note(62, 0.25, 0.25, Hand.Right),
            Note(64, 0.5, 0.25, Hand.Right),
            Note(65, 0.75, 0.25, Hand.Right)
        });

        var groups = score.Measures[0].BeamGroups;
        Assert.Equal(2, groups.Count);
        Assert.Equal(new[] { 0, 240 }, groups[0].Chords.Select(c => c.StartDivision));
        Assert.Equal(new[] { 480, 720 }, groups[1].Chords.Select(c => c.StartDivision));
    }

    [Fact]
    public void Build_SixteenthRun_HasTwoBeams()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.125, Hand.Right),
            Note(62, 0.125, 0.125, Hand.Right),
            Note(64, 0.25, 0.125, Hand.Right),
            Note(65, 0.375, 0.125, Hand.Right)
        });

        var group = Assert.Single(score.Measures[0].BeamGroups);
        Assert.Equal(2, group.Beams);
        Assert.All(score.Measures[0].Chords, c => Assert.Equal(2, c.BeamLevel));
        Assert.Equal(120, score.Measures[0].Chords[0].BaseDivisions);
    }

    [Fact]
    public void Build_MixedEighthAndSixteenths_KeepPerChordBeamLevels()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.25, Hand.Right),   // eighth
            Note(62, 0.25, 0.125, Hand.Right), // 16th
            Note(64, 0.375, 0.125, Hand.Right) // 16th
        });

        var group = Assert.Single(score.Measures[0].BeamGroups);
        Assert.Equal(3, group.Chords.Count);
        Assert.Equal(2, group.Beams);
        Assert.Equal(new[] { 1, 2, 2 }, group.Chords.Select(c => c.BeamLevel));
    }

    [Fact]
    public void Build_DottedEighthAndSixteenth_ShareOneBeamGroup()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.375, Hand.Right),  // dotted eighth = 360
            Note(62, 0.375, 0.125, Hand.Right) // 16th = 120
        });

        var group = Assert.Single(score.Measures[0].BeamGroups);
        Assert.Equal(new[] { 1, 2 }, group.Chords.Select(c => c.BeamLevel));
        Assert.True(group.Chords[0].IsDotted);
        Assert.False(group.Chords[1].IsDotted);
    }

    [Fact]
    public void Build_LoneShortNoteOrGap_IsNotBeamed()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.25, Hand.Right),   // eighth, alone in beat 1
            Note(62, 0.75, 0.25, Hand.Right),  // eighth, alone in beat 2
            Note(64, 1.0, 0.25, Hand.Right),   // eighth, beat 3
            Note(65, 1.5, 0.125, Hand.Right)   // 16th after a gap, in the next beat
        });

        Assert.Empty(score.Measures[0].BeamGroups);
        Assert.All(score.Measures[0].Chords, c => Assert.Equal(0, c.BeamLevel));
    }

    [Fact]
    public void Build_RightAndLeftHandEighths_AreNotBeamedTogether()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.25, Hand.Right),
            Note(48, 0.25, 0.25, Hand.Left)
        });

        Assert.Empty(score.Measures[0].BeamGroups);
    }

    [Fact]
    public void Build_ShortNotesAfterAQuarter_BeamWithinTheirBeat()
    {
        // A quarter note fills beat 1; the two 16ths that follow it share beat 2 and are beamed.
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.5, Hand.Right),   // quarter
            Note(62, 0.5, 0.125, Hand.Right), // 16th
            Note(64, 0.625, 0.125, Hand.Right) // 16th
        });

        var group = Assert.Single(score.Measures[0].BeamGroups);
        Assert.Equal(new[] { 480, 600 }, group.Chords.Select(c => c.StartDivision));
        Assert.Equal(2, group.Beams);
    }

    [Fact]
    public void Build_StemDirection_PointsAwayFromTheMiddleLine()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(60, 0.0, 0.5, Hand.Right), // C4, well below the treble staff: stem up
            Note(81, 1.0, 0.5, Hand.Right)  // A5, on a ledger line above: stem down
        });

        var chords = score.Measures[0].Chords;
        Assert.True(chords[0].StemUp);
        Assert.False(chords[1].StemUp);
    }

    [Fact]
    public void Build_BeamGroup_SharesTheStemDirectionOfItsFarthestNote()
    {
        var score = SheetMusicScore.Build(new[]
        {
            Note(74, 0.0, 0.25, Hand.Right), // D5, above the middle line: stem down
            Note(77, 0.25, 0.25, Hand.Right) // F5, top line
        });

        var group = Assert.Single(score.Measures[0].BeamGroups);
        Assert.False(group.StemUp);
        Assert.All(group.Chords, c => Assert.False(c.StemUp));
    }

    [Fact]
    public void Build_InFMajor_SpellsBlackKeysAsFlatsOnTheirOwnStaffPosition()
    {
        // An F major scale as the song: Bb4 sits on the middle line (the B line), not on the A space.
        var notes = new[] { 65, 67, 69, 70, 72, 74, 76, 77 }
            .Select((n, i) => Note(n, i * 0.5, 0.25, Hand.Right)).ToList();

        var score = SheetMusicScore.Build(notes);

        Assert.Equal("F major", score.Key.Name);
        var bFlat = score.Measures.SelectMany(m => m.Chords).SelectMany(c => c.Heads)
            .Single(h => h.Note.NoteNumber == 70);
        Assert.Equal(6, bFlat.Step);       // B
        Assert.Equal(4, bFlat.Octave);
        Assert.True(bFlat.IsFlat);
        Assert.False(bFlat.IsSharp);
        Assert.Equal(NoteAccidental.None, bFlat.Accidental); // covered by the key signature
        Assert.Equal(4, bFlat.StaffPosition);               // middle line, where B sits
    }

    [Fact]
    public void Build_InGSharpKey_ShowsOnlyAccidentalsTheSignatureDoesNotCover()
    {
        var notes = new[] { 67, 69, 71, 72, 74, 76, 78, 79 }
            .Select((n, i) => Note(n, i * 0.5, 0.25, Hand.Right))
            .Append(Note(65, 4.0, 0.25, Hand.Right)) // F natural: the signature sharpens F
            .Append(Note(68, 4.5, 0.25, Hand.Right)) // G sharp: not in the signature
            .ToList();

        var score = SheetMusicScore.Build(notes);

        Assert.Equal("G major", score.Key.Name);
        var heads = score.Measures.SelectMany(m => m.Chords).SelectMany(c => c.Heads).ToList();
        Assert.Equal(NoteAccidental.None, heads.Single(h => h.Note.NoteNumber == 78).Accidental);    // F#5, in the key
        Assert.Equal(NoteAccidental.Natural, heads.Single(h => h.Note.NoteNumber == 65).Accidental); // F natural
        Assert.Equal(NoteAccidental.Sharp, heads.Single(h => h.Note.NoteNumber == 68).Accidental);   // G#
    }

    [Fact]
    public void MeasuresFrom_ReturnsThePageStartingAtTheCurrentMeasure()
    {
        // Five bars: a note at the start of bars 1, 2, 3, 4 and 5.
        var notes = new[] { 0.0, 2.0, 4.0, 6.0, 8.0 }.Select(t => Note(60, t, 0.5, Hand.Right)).ToList();
        var score = SheetMusicScore.Build(notes);
        Assert.Equal(5, score.Measures.Count);

        Assert.Equal(new[] { 1, 2, 3 }, score.MeasuresFrom(0, 3).Select(m => m.Number));
        Assert.Equal(new[] { 2, 3, 4 }, score.MeasuresFrom(1, 3).Select(m => m.Number));
        Assert.Equal(new[] { 4, 5 }, score.MeasuresFrom(3, 3).Select(m => m.Number)); // fewer at the end
        Assert.Equal(new[] { 5 }, score.MeasuresFrom(4, 3).Select(m => m.Number));
        Assert.Equal(new[] { 5 }, score.MeasuresFrom(9, 3).Select(m => m.Number));    // index clamped to the last bar
        Assert.Empty(score.MeasuresFrom(0, 0));
    }

    [Fact]
    public void MeasuresFrom_SingleBarScore_StillShowsThatBar()
    {
        var score = SheetMusicScore.Build(Array.Empty<PianoNote>(), durationSeconds: 0);

        Assert.Single(score.Measures);
        Assert.Equal(new[] { 1 }, score.MeasuresFrom(0, 3).Select(m => m.Number));
    }

    [Fact]
    public void Build_Accidental_HoldsForTheRestOfTheMeasureOnThatPitch()
    {
        var score = SheetMusicScore.Build(
            new[]
            {
                Note(61, 0.25, 0.25, Hand.Right), // C#4: sharp
                Note(61, 0.5, 0.25, Hand.Right),  // C#4 again: the sharp still holds
                Note(60, 0.75, 0.25, Hand.Right), // C4: a natural cancels it
                Note(61, 1.0, 0.25, Hand.Right),  // C#4: sharp again
                Note(61, 2.0, 0.25, Hand.Right)   // next measure: the sharp is printed again
            },
            key: KeySignature.CMajor);

        var heads = score.Measures.SelectMany(m => m.Chords).SelectMany(c => c.Heads).ToList();
        Assert.Equal(
            new[] { NoteAccidental.Sharp, NoteAccidental.None, NoteAccidental.Natural, NoteAccidental.Sharp, NoteAccidental.Sharp },
            heads.Select(h => h.Accidental));
    }

    [Fact]
    public void Build_Accidental_IsNotSharedAcrossStavesOrOctaves()
    {
        var score = SheetMusicScore.Build(
            new[]
            {
                Note(61, 0.25, 0.25, Hand.Right), // C#4 treble
                Note(60, 0.5, 0.25, Hand.Right),  // C4 treble: natural
                Note(72, 0.75, 0.25, Hand.Right), // C5 treble, another octave: plain C
                Note(48, 1.0, 0.25, Hand.Left)    // C3 bass, another staff: plain C
            },
            key: KeySignature.CMajor);

        var heads = score.Measures.SelectMany(m => m.Chords).SelectMany(c => c.Heads).ToList();
        Assert.Equal(
            new[] { NoteAccidental.Sharp, NoteAccidental.Natural, NoteAccidental.None, NoteAccidental.None },
            heads.Select(h => h.Accidental));
    }
}