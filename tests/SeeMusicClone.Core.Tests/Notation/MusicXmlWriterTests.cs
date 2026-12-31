using System.Xml.Linq;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Tests.Notation;

public sealed class MusicXmlWriterTests
{
    private static PianoNote Note(int number, double start, double duration, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 90,
        Hand = hand
    };

    private static MidiSong Song(params PianoNote[] notes) => new()
    {
        FilePath = @"C:\music\My Song.mid",
        Notes = notes,
        DurationSeconds = notes.Length > 0 ? notes.Max(n => n.EndTimeSeconds) : 0
    };

    private static XDocument Parse(string xml) => XDocument.Parse(xml);

    [Fact]
    public void Write_ProducesAWellFormedTwoStaffPianoScore()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.5, Hand.Right), Note(48, 0, 1.0, Hand.Left)));

        var doc = Parse(xml);
        Assert.Equal("score-partwise", doc.Root!.Name.LocalName);
        Assert.Equal("480", doc.Descendants("divisions").Single().Value);
        Assert.Equal("2", doc.Descendants("staves").Single().Value);
        Assert.Equal("My Song", doc.Descendants("work-title").Single().Value);
        Assert.Equal("120", doc.Descendants("sound").Single().Attribute("tempo")!.Value);
        Assert.Equal("0", doc.Descendants("key").Elements("fifths").Single().Value); // C major
        Assert.Equal(2, doc.Descendants("clef").Count());
    }

    [Fact]
    public void Write_PutsTheRightHandOnStaffOneAsAQuarterNote()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.5, Hand.Right)));

        var note = Parse(xml).Descendants("note").First();
        Assert.Equal("C", note.Element("pitch")!.Element("step")!.Value);
        Assert.Null(note.Element("pitch")!.Element("alter"));
        Assert.Equal("4", note.Element("pitch")!.Element("octave")!.Value);
        Assert.Equal("480", note.Element("duration")!.Value);
        Assert.Equal("quarter", note.Element("type")!.Value);
        Assert.Equal("1", note.Element("staff")!.Value);
    }

    [Fact]
    public void Write_PutsTheLeftHandOnStaffTwoAfterABackup()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.5, Hand.Right), Note(48, 0, 0.5, Hand.Left)));

        var measure = Parse(xml).Descendants("measure").First();
        var children = measure.Elements().Select(e => e.Name.LocalName).ToList();
        int backup = children.IndexOf("backup");
        Assert.True(backup > 0);

        var leftNote = measure.Elements("note").Last();
        Assert.Equal("C", leftNote.Element("pitch")!.Element("step")!.Value);
        Assert.Equal("3", leftNote.Element("pitch")!.Element("octave")!.Value);
        Assert.Equal("2", leftNote.Element("staff")!.Value);
    }

    [Fact]
    public void Write_NotesStruckTogetherBecomeAChord()
    {
        var song = Song(Note(60, 0, 0.5, Hand.Right), Note(64, 0, 0.5, Hand.Right), Note(67, 0, 0.5, Hand.Right));

        var notes = Parse(MusicXmlWriter.Write(song)).Descendants("note").ToList();

        Assert.Equal(3, notes.Count);
        Assert.Equal(1, notes.Count(n => n.Element("chord") == null));
        Assert.Equal(new[] { "C", "E", "G" }, notes.Select(n => n.Element("pitch")!.Element("step")!.Value));
    }

    [Fact]
    public void Write_DMajorKey_GetsTwoSharpsAndSpellsBlackKeysAsSharps()
    {
        // D major scale: D E F# G A B C# D.
        var song = Song(
            Note(62, 0.0, 0.5, Hand.Right), Note(64, 0.5, 0.5, Hand.Right), Note(66, 1.0, 0.5, Hand.Right),
            Note(67, 1.5, 0.5, Hand.Right), Note(69, 2.0, 0.5, Hand.Right), Note(71, 2.5, 0.5, Hand.Right),
            Note(73, 3.0, 0.5, Hand.Right), Note(74, 3.5, 0.5, Hand.Right));

        var doc = Parse(MusicXmlWriter.Write(song));

        Assert.Equal("2", doc.Descendants("key").Elements("fifths").Single().Value);
        var notes = doc.Descendants("note").ToList();
        var fSharp = notes.Single(n => n.Element("pitch")!.Element("step")!.Value == "F");
        Assert.Equal("1", fSharp.Element("pitch")!.Element("alter")!.Value);
        Assert.Null(fSharp.Element("accidental")); // F# is part of the signature
        var cSharp = notes.Single(n => n.Element("pitch")!.Element("step")!.Value == "C");
        Assert.Equal("1", cSharp.Element("pitch")!.Element("alter")!.Value);
        Assert.Null(cSharp.Element("accidental")); // C# is part of the signature
    }

    [Fact]
    public void Write_FMajorKey_GetsOneFlatAndSpellsBFlatAsBFlat()
    {
        // F major scale: F G A Bb C D E F.
        var song = Song(
            Note(65, 0.0, 0.5, Hand.Right), Note(67, 0.5, 0.5, Hand.Right), Note(69, 1.0, 0.5, Hand.Right),
            Note(70, 1.5, 0.5, Hand.Right), Note(72, 2.0, 0.5, Hand.Right), Note(74, 2.5, 0.5, Hand.Right),
            Note(76, 3.0, 0.5, Hand.Right), Note(77, 3.5, 0.5, Hand.Right));

        var doc = Parse(MusicXmlWriter.Write(song));

        Assert.Equal("-1", doc.Descendants("key").Elements("fifths").Single().Value);
        var bFlat = doc.Descendants("note").Single(n => n.Element("pitch")!.Element("step")!.Value == "B");
        Assert.Equal("-1", bFlat.Element("pitch")!.Element("alter")!.Value);
        Assert.Equal("4", bFlat.Element("pitch")!.Element("octave")!.Value);
        Assert.Null(bFlat.Element("accidental")); // Bb is part of the signature
    }

    [Fact]
    public void Write_NotesOutsideTheKey_GetTheirOwnAccidentals()
    {
        // D major (F# and C# in the signature) with a G sharp and an F natural.
        var song = Song(
            Note(62, 0.0, 0.5, Hand.Right), Note(64, 0.5, 0.5, Hand.Right), Note(66, 1.0, 0.5, Hand.Right),
            Note(67, 1.5, 0.5, Hand.Right), Note(69, 2.0, 0.5, Hand.Right), Note(71, 2.5, 0.5, Hand.Right),
            Note(73, 3.0, 0.5, Hand.Right), Note(74, 3.5, 0.5, Hand.Right),
            Note(68, 4.0, 0.5, Hand.Right), Note(65, 4.5, 0.5, Hand.Right));

        var doc = Parse(MusicXmlWriter.Write(song));

        Assert.Equal("2", doc.Descendants("key").Elements("fifths").Single().Value);
        var notes = doc.Descendants("note").ToList();
        var gSharp = notes.Single(n => n.Element("pitch")!.Element("step")!.Value == "G"
                                       && n.Element("pitch")!.Element("alter")?.Value == "1");
        Assert.Equal("sharp", gSharp.Element("accidental")!.Value);
        Assert.Equal("4", gSharp.Element("pitch")!.Element("octave")!.Value); // G#4, 4.0 s
        var fNatural = notes.Single(n => n.Element("pitch")!.Element("step")!.Value == "F"
                                         && n.Element("pitch")!.Element("alter") == null);
        Assert.Equal("natural", fNatural.Element("accidental")!.Value);
        Assert.Equal("4", fNatural.Element("pitch")!.Element("octave")!.Value); // F4, 4.5 s
        // The F# and C# of the scale are plain sharps from the signature.
        var signatureSharps = notes.Where(n => n.Element("pitch")!.Element("step")!.Value is "F" or "C"
                                               && n.Element("pitch")!.Element("alter")?.Value == "1").ToList();
        Assert.Equal(2, signatureSharps.Count);
        Assert.All(signatureSharps, n => Assert.Null(n.Element("accidental")));
    }

    [Fact]
    public void Write_NotesAfterTwoSecondsLandInMeasureTwo()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.5, Hand.Right), Note(62, 2.5, 0.5, Hand.Right)));

        var measures = Parse(xml).Descendants("measure").ToList();
        Assert.Equal("1", measures[0].Attribute("number")!.Value);
        Assert.Equal("2", measures[1].Attribute("number")!.Value);
        var note = measures[1].Elements("note").Single();
        Assert.Equal("D", note.Element("pitch")!.Element("step")!.Value);
        Assert.Equal("480", measures[1].Element("forward")!.Element("duration")!.Value);
    }

    [Fact]
    public void Write_ANoteHeldAcrossTheBarLine_IsWrittenAsTwoTiedNotes()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 1.0, 3.0, Hand.Right)));
        var measures = Parse(xml).Descendants("measure").ToList();

        var firstMeasureNote = measures[0].Elements("note").First();
        Assert.Equal("960", firstMeasureNote.Element("duration")!.Value); // 1.0 s to the 2.0 s bar line
        Assert.Equal("half", firstMeasureNote.Element("type")!.Value);
        Assert.Equal("start", firstMeasureNote.Elements("tie").Single().Attribute("type")!.Value);
        Assert.Equal("start", firstMeasureNote.Element("notations")!.Element("tied")!.Attribute("type")!.Value);

        var secondMeasureNote = measures[1].Elements("note").Single();
        Assert.Equal("1920", secondMeasureNote.Element("duration")!.Value); // the whole of measure 2
        Assert.Equal("whole", secondMeasureNote.Element("type")!.Value);
        Assert.Equal("stop", secondMeasureNote.Elements("tie").Single().Attribute("type")!.Value);
        Assert.Equal("stop", secondMeasureNote.Element("notations")!.Element("tied")!.Attribute("type")!.Value);
        Assert.Equal("C", secondMeasureNote.Element("pitch")!.Element("step")!.Value);
    }

    [Fact]
    public void Write_NoteHeldOverTwoBarLines_TiesStopThenStartOnTheMiddleMeasure()
    {
        // 0.5 s for 5.0 s (to 5.5 s) spans measures 1, 2 and 3.
        var xml = MusicXmlWriter.Write(Song(Note(60, 0.5, 5.0, Hand.Right)));
        var notes = Parse(xml).Descendants("measure").Select(m => m.Elements("note").Single()).ToList();

        Assert.Equal(3, notes.Count);
        Assert.Equal(new[] { "start" }, notes[0].Elements("tie").Select(t => t.Attribute("type")!.Value));
        Assert.Equal(new[] { "stop", "start" }, notes[1].Elements("tie").Select(t => t.Attribute("type")!.Value));
        Assert.Equal(new[] { "stop" }, notes[2].Elements("tie").Select(t => t.Attribute("type")!.Value));
        Assert.Equal(new[] { "stop", "start" }, notes[1].Element("notations")!.Elements("tied").Select(t => t.Attribute("type")!.Value));
        Assert.Equal(new[] { "1440", "1920", "1440" }, notes.Select(n => n.Element("duration")!.Value));
    }

    [Fact]
    public void RoundTrip_TiedNoteAcrossTheBarLine_ComesBackAsOneNote()
    {
        var song = Song(Note(60, 1.0, 3.0, Hand.Right));

        var loaded = MusicXmlLoader.Parse(Parse(MusicXmlWriter.Write(song)), "test.musicxml");

        var note = Assert.Single(loaded.Notes);
        Assert.Equal(60, note.NoteNumber);
        Assert.Equal(1.0, note.StartTimeSeconds, 2);
        Assert.Equal(3.0, note.DurationSeconds, 2);
    }

    [Fact]
    public void Write_DottedValuesGetADot()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.75, Hand.Right)));

        var note = Parse(xml).Descendants("note").First();
        Assert.Equal("quarter", note.Element("type")!.Value);
        Assert.NotNull(note.Element("dot"));
    }

    [Fact]
    public void WriteTitle_EscapesXmlCharacters()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 0, 0.5, Hand.Right)), "A & B <test>");

        Assert.Equal("A & B <test>", Parse(xml).Descendants("work-title").Single().Value);
    }

    [Fact]
    public void RoundTrip_ThroughTheLoader_KeepsNotesTimesAndHands()
    {
        var song = Song(
            Note(60, 0.0, 0.5, Hand.Right),
            Note(64, 0.0, 0.5, Hand.Right),
            Note(48, 0.0, 1.0, Hand.Left),
            Note(67, 1.0, 0.25, Hand.Right),
            Note(43, 1.25, 0.75, Hand.Left));

        var parsed = MusicXmlLoader.Parse(Parse(MusicXmlWriter.Write(song)), "test.musicxml");

        Assert.Equal(song.Notes.Count, parsed.Notes.Count);
        foreach (var original in song.Notes)
        {
            var loaded = parsed.Notes.Single(n => n.NoteNumber == original.NoteNumber);
            Assert.Equal(original.StartTimeSeconds, loaded.StartTimeSeconds, 2);
            Assert.Equal(original.DurationSeconds, loaded.DurationSeconds, 2);
            Assert.Equal(original.IsRightHand, loaded.IsRightHand);
        }
    }

    [Fact]
    public void Write_RepeatedAccidentalInAMeasure_IsWrittenOnlyOnce()
    {
        // D major scale, then in bar 2: G sharp twice, G natural, G sharp again.
        var song = Song(
            Note(62, 0.0, 0.25, Hand.Right), Note(64, 0.25, 0.25, Hand.Right), Note(66, 0.5, 0.25, Hand.Right),
            Note(67, 0.75, 0.25, Hand.Right), Note(69, 1.0, 0.25, Hand.Right), Note(71, 1.25, 0.25, Hand.Right),
            Note(73, 1.5, 0.25, Hand.Right), Note(74, 1.75, 0.25, Hand.Right),
            Note(68, 2.0, 0.25, Hand.Right), Note(68, 2.5, 0.25, Hand.Right),
            Note(67, 3.0, 0.25, Hand.Right), Note(68, 3.5, 0.25, Hand.Right));

        var doc = Parse(MusicXmlWriter.Write(song));

        Assert.Equal("2", doc.Descendants("key").Elements("fifths").Single().Value);
        var gHeads = doc.Descendants("note")
            .Where(n => n.Element("pitch")!.Element("step")!.Value == "G" && n.Element("pitch")!.Element("octave")!.Value == "4")
            .Select(n => (Alter: n.Element("pitch")!.Element("alter")?.Value, Accidental: n.Element("accidental")?.Value))
            .ToList();
        // the G4 of the scale, then bar 2: G#4, G#4, G4, G#4
        Assert.Equal(
            new (string?, string?)[]
            {
                (null, null), ("1", "sharp"), ("1", null), (null, "natural"), ("1", "sharp")
            },
            gHeads);
    }
}
