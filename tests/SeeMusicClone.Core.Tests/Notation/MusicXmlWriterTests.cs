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
    public void Write_SharpNotesUseAnAlter()
    {
        var xml = MusicXmlWriter.Write(Song(Note(61, 0, 0.5, Hand.Right)));

        var pitch = Parse(xml).Descendants("pitch").First();
        Assert.Equal("C", pitch.Element("step")!.Value);
        Assert.Equal("1", pitch.Element("alter")!.Value);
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
    public void Write_ANoteHeldAcrossTheBarLineStopsAtTheMeasureEnd()
    {
        var xml = MusicXmlWriter.Write(Song(Note(60, 1.0, 3.0, Hand.Right)));

        var firstMeasureNote = Parse(xml).Descendants("measure").First().Elements("note").First();
        Assert.Equal("960", firstMeasureNote.Element("duration")!.Value); // 1.0 s to the 2.0 s bar line
        Assert.Equal("half", firstMeasureNote.Element("type")!.Value);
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
}
