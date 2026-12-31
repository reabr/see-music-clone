using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Tests.Notation;

public class KeySignatureTests
{
    private static PianoNote Note(int noteNumber, double start = 0, double duration = 0.5) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Hand = Hand.Right
    };

    // A scale up and down from a mid-range octave, the simplest key-defining phrase.
    private static IEnumerable<PianoNote> Scale(params int[] noteNumbers)
    {
        double t = 0;
        foreach (int n in noteNumbers)
        {
            yield return Note(n, t);
            t += 0.5;
        }
    }

    [Fact]
    public void Detect_NoNotes_IsCMajor()
    {
        var key = KeySignature.Detect(Array.Empty<PianoNote>());

        Assert.Equal("C major", key.Name);
        Assert.Equal(0, key.AccidentalCount);
    }

    [Fact]
    public void Detect_WhiteKeyScale_IsCMajor()
    {
        var key = KeySignature.Detect(Scale(60, 62, 64, 65, 67, 69, 71, 72));

        Assert.Equal("C major", key.Name);
        Assert.Equal(0, key.Sharps);
        Assert.Equal(0, key.Flats);
        Assert.False(key.IsFlatKey);
    }

    [Fact]
    public void Detect_GMajorScale_IsGWithOneSharp()
    {
        var key = KeySignature.Detect(Scale(67, 69, 71, 72, 74, 76, 78, 79));

        Assert.Equal("G major", key.Name);
        Assert.Equal(1, key.Sharps);
        Assert.Equal(0, key.Flats);
        Assert.Equal(new[] { 3 }, key.AlteredSteps); // F#
    }

    [Fact]
    public void Detect_DMajorScale_IsDWithTwoSharps()
    {
        var key = KeySignature.Detect(Scale(62, 64, 66, 67, 69, 71, 73, 74));

        Assert.Equal("D major", key.Name);
        Assert.Equal(2, key.Sharps);
        Assert.Equal(new[] { 3, 0 }, key.AlteredSteps); // F#, C#
    }

    [Fact]
    public void Detect_FMajorScale_IsFWithOneFlat()
    {
        var key = KeySignature.Detect(Scale(65, 67, 69, 70, 72, 74, 76, 77));

        Assert.Equal("F major", key.Name);
        Assert.Equal(1, key.Flats);
        Assert.True(key.IsFlatKey);
        Assert.Equal(new[] { 6 }, key.AlteredSteps); // Bb
    }

    [Fact]
    public void Detect_BbMajorScale_IsBbWithTwoFlats()
    {
        var key = KeySignature.Detect(Scale(58, 60, 62, 63, 65, 67, 69, 70));

        Assert.Equal("Bb major", key.Name);
        Assert.Equal(2, key.Flats);
        Assert.Equal(new[] { 6, 2 }, key.AlteredSteps); // Bb, Eb
    }

    [Fact]
    public void Detect_AMinorScale_SharesTheCMajorSignature()
    {
        var key = KeySignature.Detect(Scale(57, 59, 60, 62, 64, 65, 67, 69));

        Assert.Equal("C", key.TonicName);
        Assert.Equal("C major", key.Name);
        Assert.Equal(0, key.AccidentalCount);
    }

    [Fact]
    public void Detect_EMinorScale_SharesTheGMajorSignature()
    {
        var key = KeySignature.Detect(Scale(64, 66, 67, 69, 71, 72, 74, 76));

        Assert.Equal("G", key.TonicName);
        Assert.Equal(1, key.Sharps);
    }

    [Theory]
    [InlineData(66, 3, 1)]  // F#4
    [InlineData(61, 0, 1)]  // C#4
    [InlineData(70, 5, 1)]  // A#4 (sharp key keeps sharps)
    public void Spell_SharpKey_UsesSharps(int noteNumber, int step, int alter)
    {
        var spelling = KeySignature.Detect(Scale(62, 64, 66, 67, 69, 71, 73, 74)).Spell(noteNumber);

        Assert.Equal(step, spelling.Step);
        Assert.Equal(alter, spelling.Alter);
    }

    [Theory]
    [InlineData(70, 6, -1)] // Bb4, in the F major signature
    [InlineData(61, 1, -1)] // Db4, a flat key spells every black key flat
    [InlineData(68, 5, -1)] // Ab4
    [InlineData(66, 4, -1)] // Gb4 (F# written as Gb in a flat key)
    public void Spell_FMajor_UsesFlats(int noteNumber, int step, int alter)
    {
        var spelling = KeySignature.Detect(Scale(65, 67, 69, 70, 72, 74, 76, 77)).Spell(noteNumber);

        Assert.Equal(step, spelling.Step);
        Assert.Equal(alter, spelling.Alter);
    }

    [Fact]
    public void Spell_WhiteKeys_AreUnaffectedByTheKey()
    {
        var key = KeySignature.Detect(Scale(65, 67, 69, 70, 72, 74, 76, 77)); // F major

        var c = key.Spell(60);
        Assert.Equal(0, c.Step);
        Assert.Equal(4, c.Octave);
        Assert.Equal(0, c.Alter);
    }

    [Fact]
    public void AccidentalFor_NoteInTheSignature_GetsNoSign()
    {
        var key = KeySignature.Detect(Scale(67, 69, 71, 72, 74, 76, 78, 79)); // G major: F#

        var fSharp = key.Spell(66);
        Assert.Equal(NoteAccidental.None, key.AccidentalFor(fSharp));
    }

    [Fact]
    public void AccidentalFor_FNaturalInASharpKey_GetsANatural()
    {
        var key = KeySignature.Detect(Scale(67, 69, 71, 72, 74, 76, 78, 79)); // G major: F#

        var fNatural = key.Spell(65);
        Assert.Equal(0, fNatural.Alter);
        Assert.Equal(NoteAccidental.Natural, key.AccidentalFor(fNatural));
    }

    [Fact]
    public void AccidentalFor_BlackKeyOutsideTheKey_GetsItsSign()
    {
        var key = KeySignature.Detect(Scale(67, 69, 71, 72, 74, 76, 78, 79)); // G major: F#

        var gSharp = key.Spell(68);
        Assert.Equal(1, gSharp.Alter);
        Assert.Equal(NoteAccidental.Sharp, key.AccidentalFor(gSharp));

        var fMajor = KeySignature.Detect(Scale(65, 67, 69, 70, 72, 74, 76, 77)); // F major: Bb
        var bFlat = fMajor.Spell(70);
        Assert.Equal(NoteAccidental.None, fMajor.AccidentalFor(bFlat));
        var eFlat = fMajor.Spell(63);
        Assert.Equal(NoteAccidental.Flat, fMajor.AccidentalFor(eFlat));
    }

    [Theory]
    [InlineData("C", 0, 0)]
    [InlineData("G", 1, 0)]
    [InlineData("D", 2, 0)]
    [InlineData("A", 3, 0)]
    [InlineData("E", 4, 0)]
    [InlineData("B", 5, 0)]
    [InlineData("F#", 6, 0)]
    [InlineData("Db", 0, 5)]
    [InlineData("Ab", 0, 4)]
    [InlineData("Eb", 0, 3)]
    [InlineData("Bb", 0, 2)]
    [InlineData("F", 0, 1)]
    public void Detect_MajorScale_MatchesTheCircleOfFifths(string tonicName, int sharps, int flats)
    {
        int[] intervals = { 0, 2, 4, 5, 7, 9, 11, 12 };
        int tonicPc = sharps > 0
            ? new[] { 0, 7, 2, 9, 4, 11, 6 }[sharps]
            : new[] { 0, 5, 10, 3, 8, 1, 6 }[flats];
        var notes = intervals.Select((i, index) => Note(48 + tonicPc + i, index * 0.5)).ToList();

        var key = KeySignature.Detect(notes);

        Assert.Equal(tonicName, key.TonicName);
        Assert.Equal(sharps, key.Sharps);
        Assert.Equal(flats, key.Flats);
        Assert.Equal(sharps + flats, key.AccidentalCount);
    }
}
