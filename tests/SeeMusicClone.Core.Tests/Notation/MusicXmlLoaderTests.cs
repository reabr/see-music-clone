using System.IO.Compression;
using System.Xml.Linq;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Tests.Notation;

public sealed class MusicXmlLoaderTests
{
    private const string DocType =
        "<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 4.0 Partwise//EN\" " +
        "\"http://www.musicxml.org/dtds/partwise.dtd\">";

    private static string Score(params string[] measures) => Score(new[] { measures });

    private static string Score(params string[][] parts)
    {
        var partXml = parts.Select((measures, p) =>
            $"<part id=\"P{p + 1}\">" +
            string.Concat(measures.Select((m, i) => $"<measure number=\"{i + 1}\">{m}</measure>")) +
            "</part>");
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + DocType +
               "<score-partwise version=\"4.0\"><part-list/>" + string.Concat(partXml) + "</score-partwise>";
    }

    private static string Note(string step, int octave, int duration, string extra = "", int alter = 0) =>
        $"<note>{extra}<pitch><step>{step}</step>{(alter != 0 ? $"<alter>{alter}</alter>" : "")}" +
        $"<octave>{octave}</octave></pitch><duration>{duration}</duration></note>";

    private static string Rest(int duration) => $"<note><rest/><duration>{duration}</duration></note>";

    private const string Divisions1 = "<attributes><divisions>1</divisions></attributes>";

    private static Models.MidiSong Parse(string xml) =>
        MusicXmlLoader.Parse(XDocument.Parse(xml.Replace(DocType, string.Empty)), "test.musicxml");

    [Fact]
    public void Parse_QuarterNotesAtDefaultTempo_LaysThemOutHalfASecondApart()
    {
        var song = Parse(Score(Divisions1 + Note("C", 4, 1) + Note("D", 4, 1) + Note("E", 4, 1) + Rest(1)));

        Assert.Equal(new[] { 60, 62, 64 }, song.Notes.Select(n => n.NoteNumber));
        Assert.Equal(new[] { 0.0, 0.5, 1.0 }, song.Notes.Select(n => Math.Round(n.StartTimeSeconds, 6)));
        Assert.All(song.Notes, n => Assert.Equal(0.5, n.DurationSeconds, precision: 6));
        Assert.Equal(2.0, song.DurationSeconds, precision: 6);
    }

    [Fact]
    public void Parse_ChordNotes_StartTogether()
    {
        var song = Parse(Score(Divisions1 + Note("C", 4, 2) + Note("E", 4, 2, "<chord/>") + Note("G", 4, 2, "<chord/>") +
                               Note("C", 5, 2)));

        Assert.Equal(3, song.Notes.Count(n => n.StartTimeSeconds == 0));
        Assert.Equal(1.0, song.Notes.Single(n => n.NoteNumber == 72).StartTimeSeconds, precision: 6);
    }

    [Fact]
    public void Parse_TiedNotes_BecomeOneLongNote()
    {
        var song = Parse(Score(
            Divisions1 + Note("G", 4, 2) + Note("C", 5, 2, "<tie type=\"start\"/>"),
            Note("C", 5, 2, "<tie type=\"stop\"/>") + Note("D", 5, 2)));

        var tied = song.Notes.Single(n => n.NoteNumber == 72);
        Assert.Equal(1.0, tied.StartTimeSeconds, precision: 6);
        Assert.Equal(2.0, tied.DurationSeconds, precision: 6);
        Assert.Equal(3, song.Notes.Count);
    }

    [Fact]
    public void Parse_TempoMark_ChangesSecondsPerBeat()
    {
        var song = Parse(Score(
            Divisions1 + "<direction><sound tempo=\"60\"/></direction>" + Note("C", 4, 1) + Note("D", 4, 1),
            "<sound tempo=\"120\"/>" + Note("E", 4, 1) + Note("F", 4, 1)));

        Assert.Equal(new[] { 0.0, 1.0, 2.0, 2.5 }, song.Notes.Select(n => Math.Round(n.StartTimeSeconds, 6)));
    }

    [Fact]
    public void Parse_MetronomeMarkWithoutSound_IsUsedAsTempo()
    {
        var metronome = "<direction><direction-type><metronome><beat-unit>half</beat-unit>" +
                        "<per-minute>30</per-minute></metronome></direction-type></direction>";
        var song = Parse(Score(Divisions1 + metronome + Note("C", 4, 1) + Note("D", 4, 1)));

        // Half note = 30 means quarter = 60, so one second per quarter.
        Assert.Equal(1.0, song.Notes[1].StartTimeSeconds, precision: 6);
    }

    [Fact]
    public void Parse_BackupToSecondStaff_StartsLeftHandWithRightHand()
    {
        var song = Parse(Score(
            "<attributes><divisions>2</divisions><staves>2</staves></attributes>" +
            "<note><pitch><step>E</step><octave>5</octave></pitch><duration>4</duration><staff>1</staff></note>" +
            "<backup><duration>4</duration></backup>" +
            "<note><pitch><step>C</step><octave>3</octave></pitch><duration>4</duration><staff>2</staff></note>"));

        Assert.Equal(2, song.Notes.Count);
        Assert.All(song.Notes, n => Assert.Equal(0, n.StartTimeSeconds, precision: 6));
        Assert.Equal(1, song.Notes.Single(n => n.NoteNumber == 48).Channel);
        Assert.Equal(0, song.Notes.Single(n => n.NoteNumber == 76).Channel);
        // Grand staff: top staff is the right hand, bottom staff the left.
        Assert.Equal(Models.Hand.Left, song.Notes.Single(n => n.NoteNumber == 48).Hand);
        Assert.Equal(Models.Hand.Right, song.Notes.Single(n => n.NoteNumber == 76).Hand);
    }

    [Fact]
    public void Parse_AccidentalsAndTransposingInstrument_GiveSoundingPitch()
    {
        var song = Parse(Score(
            "<attributes><divisions>1</divisions><transpose><diatonic>-1</diatonic><chromatic>-2</chromatic></transpose></attributes>" +
            Note("D", 4, 1) + Note("F", 4, 1, alter: 1)));

        Assert.Equal(new[] { 60, 64 }, song.Notes.Select(n => n.NoteNumber));
    }

    [Fact]
    public void Parse_GraceNotes_AreSkipped()
    {
        var grace = "<note><grace/><pitch><step>B</step><octave>3</octave></pitch></note>";
        var song = Parse(Score(Divisions1 + grace + Note("C", 4, 1)));

        Assert.Single(song.Notes);
        Assert.Equal(0, song.Notes[0].StartTimeSeconds);
    }

    [Fact]
    public void Parse_DynamicsSound_SetsVelocity()
    {
        var song = Parse(Score(Divisions1 + "<direction><sound dynamics=\"50\"/></direction>" + Note("C", 4, 1)));

        Assert.Equal(45, song.Notes[0].Velocity);
    }

    [Fact]
    public void Parse_SimpleRepeat_PlaysSectionTwice()
    {
        var backward = "<barline location=\"right\"><repeat direction=\"backward\"/></barline>";
        var song = Parse(Score(
            Divisions1 + Note("C", 4, 1),
            Note("D", 4, 1) + backward,
            Note("E", 4, 1)));

        Assert.Equal(new[] { 60, 62, 60, 62, 64 }, song.Notes.Select(n => n.NoteNumber));
        Assert.Equal(2.0, song.Notes[^1].StartTimeSeconds, precision: 6);
    }

    [Fact]
    public void Parse_FirstAndSecondEndings_TakeTheRightEndingOnEachPass()
    {
        var forward = "<barline location=\"left\"><repeat direction=\"forward\"/></barline>";
        var ending1 = "<barline location=\"left\"><ending number=\"1\" type=\"start\"/></barline>";
        var ending1End = "<barline location=\"right\"><ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/></barline>";
        var ending2 = "<barline location=\"left\"><ending number=\"2\" type=\"start\"/></barline>";
        var ending2End = "<barline location=\"right\"><ending number=\"2\" type=\"discontinue\"/></barline>";

        var song = Parse(Score(
            Divisions1 + Note("C", 4, 1),
            forward + Note("D", 4, 1),
            ending1 + Note("E", 4, 1) + ending1End,
            ending2 + Note("F", 4, 1) + ending2End,
            Note("G", 4, 1)));

        Assert.Equal(new[] { 60, 62, 64, 62, 65, 67 }, song.Notes.Select(n => n.NoteNumber));
    }

    [Fact]
    public void Parse_RepeatTimesAttribute_IsHonoured()
    {
        var backward = "<barline location=\"right\"><repeat direction=\"backward\" times=\"3\"/></barline>";
        var song = Parse(Score(Divisions1 + Note("C", 4, 1) + backward));

        Assert.Equal(3, song.Notes.Count);
    }

    [Fact]
    public void Parse_TwoParts_AreMergedOnTheSameTimeline()
    {
        var song = Parse(Score(
            new[] { Divisions1 + Note("C", 5, 1) + Note("D", 5, 1) },
            new[] { Divisions1 + Note("C", 3, 2) }));

        Assert.Equal(3, song.Notes.Count);
        Assert.Equal(2, song.Notes.Count(n => n.StartTimeSeconds == 0));
    }

    [Fact]
    public void Parse_TimewiseScore_IsRejectedWithAClearMessage()
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            MusicXmlLoader.Parse(XDocument.Parse("<score-timewise/>"), "x.musicxml"));
        Assert.Contains("partwise", ex.Message);
    }

    [Theory]
    [InlineData("1", new[] { 1 })]
    [InlineData("1, 2", new[] { 1, 2 })]
    [InlineData("1-3", new[] { 1, 2, 3 })]
    [InlineData("", new int[0])]
    public void ParseEndingNumbers_ReadsListsAndRanges(string text, int[] expected)
    {
        Assert.Equal(expected, MusicXmlLoader.ParseEndingNumbers(text));
    }

    [Theory]
    [InlineData("C", 0, 4, 60)]
    [InlineData("A", 0, 4, 69)]
    [InlineData("B", -1, 3, 58)]
    [InlineData("A", 0, 0, 21)]
    public void ToMidiNoteNumber_ConvertsPitch(string step, double alter, int octave, int expected)
    {
        Assert.Equal(expected, MusicXmlLoader.ToMidiNoteNumber(step, alter, octave));
    }

    [Fact]
    public void Load_FileWithRemoteDoctype_DoesNotFetchTheDtd()
    {
        var path = Path.Combine(Path.GetTempPath(), $"smc-{Guid.NewGuid():N}.musicxml");
        try
        {
            File.WriteAllText(path, Score(Divisions1 + Note("C", 4, 1)));

            var song = MusicXmlLoader.Load(path);

            Assert.Single(song.Notes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_CompressedMxl_ReadsTheRootFileFromTheContainer()
    {
        var path = Path.Combine(Path.GetTempPath(), $"smc-{Guid.NewGuid():N}.mxl");
        try
        {
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "META-INF/container.xml",
                    "<container><rootfiles><rootfile full-path=\"music/score.xml\"/></rootfiles></container>");
                WriteEntry(archive, "music/score.xml", Score(Divisions1 + Note("A", 4, 1) + Note("B", 4, 1)));
            }

            var song = MusicXmlLoader.Load(path);

            Assert.Equal(new[] { 69, 71 }, song.Notes.Select(n => n.NoteNumber));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ImportToMidi_JoinsScoresAndWritesAPlayableMidiFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"smc-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var first = Path.Combine(folder, "a.musicxml");
            var second = Path.Combine(folder, "b.musicxml");
            File.WriteAllText(first, Score(Divisions1 + Note("C", 4, 2)));
            File.WriteAllText(second, Score(Divisions1 + Note("G", 4, 2)));
            var midiPath = Path.Combine(folder, "out.mid");

            var song = SheetMusicImporter.ImportToMidi(new[] { first, second }, midiPath);
            var reloaded = MidiLoader.Load(midiPath);

            Assert.Equal(midiPath, song.FilePath);
            Assert.Equal(1.0, song.Notes.Single(n => n.NoteNumber == 67).StartTimeSeconds, precision: 6);
            Assert.Equal(new[] { 60, 67 }, reloaded.Notes.Select(n => n.NoteNumber));
            Assert.Equal(1.0, reloaded.Notes[1].StartTimeSeconds, precision: 3);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ImportToMidi_ScoreWithOnlyRests_Throws()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"smc-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var score = Path.Combine(folder, "rests.musicxml");
            File.WriteAllText(score, Score(Divisions1 + Rest(4)));

            Assert.Throws<InvalidDataException>(() =>
                SheetMusicImporter.ImportToMidi(new[] { score }, Path.Combine(folder, "out.mid")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }
}
