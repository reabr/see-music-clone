using System.Globalization;
using System.Text;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Writes a song's notes as a MusicXML piano score (two staves: right hand in treble, left hand
/// in bass) that MuseScore and other notation programs open and print. It lays the song out with
/// the same <see cref="SheetMusicScore"/> the live sheet-music view shows: 120 BPM in 4/4 with
/// 480 divisions per quarter, spelled in the key signature detected from the notes (one sharp or
/// flat per signature accidental, flats in flat keys). An accidental holds to the end of its
/// measure on that letter and octave of that staff, and a note held over a bar line is written as
/// two tied notes: one up to the bar line, one at the start of the next measure.
/// </summary>
public static class MusicXmlWriter
{
    public const int DivisionsPerQuarter = 480;
    public const double TempoBpm = 120.0;
    public const int BeatsPerMeasure = 4;

    // Exact note values in divisions: (type, number of dots).
    private static readonly (int Divisions, string Type, int Dots)[] NoteValues =
    {
        (1920, "whole", 0), (1440, "half", 1), (960, "half", 0), (720, "quarter", 1), (480, "quarter", 0),
        (360, "eighth", 1), (240, "eighth", 0), (180, "16th", 1), (120, "16th", 0), (60, "32nd", 0), (30, "64th", 0)
    };

    /// <summary>The score as MusicXML text, titled with the song's file name.</summary>
    public static string Write(MidiSong song) => Write(song, Path.GetFileNameWithoutExtension(song.FileName));

    /// <summary>The score as MusicXML text with the given title.</summary>
    public static string Write(MidiSong song, string? title)
    {
        ArgumentNullException.ThrowIfNull(song);

        var score = SheetMusicScore.Build(song.Notes, song.DurationSeconds);

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<score-partwise version=\"4.0\">");
        sb.AppendLine("  <work>");
        sb.AppendLine($"    <work-title>{Escape(title ?? string.Empty)}</work-title>");
        sb.AppendLine("  </work>");
        sb.AppendLine("  <identification>");
        sb.AppendLine("    <encoding><software>See Music Clone</software></encoding>");
        sb.AppendLine("  </identification>");
        sb.AppendLine("  <part-list>");
        sb.AppendLine("    <score-part id=\"P1\"><part-name>Piano</part-name></score-part>");
        sb.AppendLine("  </part-list>");
        sb.AppendLine("  <part id=\"P1\">");

        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            var measure = score.Measures[measureIndex];
            sb.AppendLine($"    <measure number=\"{measure.Number}\">");
            if (measureIndex == 0)
                AppendAttributesAndTempo(sb, score.Key);

            int rightCursor = AppendStaff(sb, measure, SheetStaff.Treble, staff: 1, voice: 1);
            if (rightCursor > 0)
                sb.AppendLine($"      <backup><duration>{rightCursor}</duration></backup>");
            AppendStaff(sb, measure, SheetStaff.Bass, staff: 2, voice: 2);

            sb.AppendLine("    </measure>");
        }

        sb.AppendLine("  </part>");
        sb.AppendLine("</score-partwise>");
        return sb.ToString();
    }

    public static void WriteToFile(MidiSong song, string filePath) =>
        File.WriteAllText(filePath, Write(song), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static void AppendAttributesAndTempo(StringBuilder sb, KeySignature key)
    {
        sb.AppendLine("      <attributes>");
        sb.AppendLine($"        <divisions>{DivisionsPerQuarter}</divisions>");
        sb.AppendLine($"        <key><fifths>{key.Sharps - key.Flats}</fifths></key>");
        sb.AppendLine($"        <time><beats>{BeatsPerMeasure}</beats><beat-type>4</beat-type></time>");
        sb.AppendLine("        <staves>2</staves>");
        sb.AppendLine("        <clef number=\"1\"><sign>G</sign><line>2</line></clef>");
        sb.AppendLine("        <clef number=\"2\"><sign>F</sign><line>4</line></clef>");
        sb.AppendLine("      </attributes>");
        var tempo = TempoBpm.ToString("0.###", CultureInfo.InvariantCulture);
        sb.AppendLine("      <direction placement=\"above\">");
        sb.AppendLine($"        <direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>{tempo}</per-minute></metronome></direction-type>");
        sb.AppendLine($"        <sound tempo=\"{tempo}\"/>");
        sb.AppendLine("      </direction>");
    }

    /// <summary>
    /// Writes one hand's notes in this measure, using forward/backup so notes that overlap or
    /// ring across each other are all kept. Returns the cursor position at the end, in divisions
    /// from the start of the measure.
    /// </summary>
    private static int AppendStaff(StringBuilder sb, SheetMeasure measure, SheetStaff onStaff, int staff, int voice)
    {
        int cursor = 0; // divisions from the start of the measure
        foreach (var chord in measure.Chords.Where(c => c.Staff == onStaff).OrderBy(c => c.StartDivision))
        {
            int position = chord.StartDivision;
            if (position > cursor)
            {
                sb.AppendLine($"      <forward><duration>{position - cursor}</duration><voice>{voice}</voice><staff>{staff}</staff></forward>");
                cursor = position;
            }
            else if (position < cursor)
            {
                sb.AppendLine($"      <backup><duration>{cursor - position}</duration></backup>");
                cursor = position;
            }

            // Notes struck together form a chord, written as long as its shortest note.
            for (int i = 0; i < chord.Heads.Count; i++)
                AppendNote(sb, chord.Heads[i], chord.LengthDivisions, isChord: i > 0, staff, voice);

            cursor += chord.LengthDivisions;
        }

        return cursor;
    }

    private static void AppendNote(StringBuilder sb, SheetNoteHead head, int duration, bool isChord, int staff, int voice)
    {
        sb.Append("      <note>");
        if (isChord)
            sb.Append("<chord/>");
        sb.Append($"<pitch><step>{PitchSpelling.LetterAt(head.Step)}</step>");
        if (head.Alter != 0)
            sb.Append($"<alter>{head.Alter}</alter>");
        sb.Append($"<octave>{head.Octave}</octave></pitch>");
        sb.Append($"<duration>{duration}</duration>");
        // Sounding tie: stop joins this note to the one before the bar line, start holds it into the next measure.
        if (head.TiedFromPrevious)
            sb.Append("<tie type=\"stop\"/>");
        if (head.TiedToNext)
            sb.Append("<tie type=\"start\"/>");
        sb.Append($"<voice>{voice}</voice>");
        if (FindNoteValue(duration) is { } value)
        {
            sb.Append($"<type>{value.Type}</type>");
            for (int dot = 0; dot < value.Dots; dot++)
                sb.Append("<dot/>");
        }

        // Printed sign for the eye; the sounding pitch is already in <alter> above.
        if (AccidentalName(head.Accidental) is { } accidental)
            sb.Append($"<accidental>{accidental}</accidental>");

        sb.Append($"<staff>{staff}</staff>");
        if (head.TiedFromPrevious || head.TiedToNext)
        {
            sb.Append("<notations>");
            if (head.TiedFromPrevious)
                sb.Append("<tied type=\"stop\"/>");
            if (head.TiedToNext)
                sb.Append("<tied type=\"start\"/>");
            sb.Append("</notations>");
        }
        sb.AppendLine("</note>");
    }

    private static string? AccidentalName(NoteAccidental accidental) => accidental switch
    {
        NoteAccidental.Sharp => "sharp",
        NoteAccidental.Flat => "flat",
        NoteAccidental.Natural => "natural",
        _ => null
    };

    private static (string Type, int Dots)? FindNoteValue(int duration)
    {
        foreach (var value in NoteValues)
        {
            if (value.Divisions == duration)
                return (value.Type, value.Dots);
        }

        return null;
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
