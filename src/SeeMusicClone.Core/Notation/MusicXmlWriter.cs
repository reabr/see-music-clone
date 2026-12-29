using System.Globalization;
using System.Text;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Writes a song's notes as a MusicXML piano score (two staves: right hand in treble, left hand
/// in bass) that MuseScore and other notation programs open and print. Timing is written at
/// 120 BPM in 4/4 with 480 divisions per quarter, so note starts and lengths keep their seconds
/// to within a millisecond.
/// </summary>
public static class MusicXmlWriter
{
    public const int DivisionsPerQuarter = 480;
    public const double TempoBpm = 120.0;
    public const int BeatsPerMeasure = 4;

    private const int MeasureDivisions = DivisionsPerQuarter * BeatsPerMeasure;
    private static readonly double DivisionSeconds = 60.0 / TempoBpm / DivisionsPerQuarter;

    private static readonly (string Step, int Alter)[] PitchClasses =
    {
        ("C", 0), ("C", 1), ("D", 0), ("D", 1), ("E", 0), ("F", 0),
        ("F", 1), ("G", 0), ("G", 1), ("A", 0), ("A", 1), ("B", 0)
    };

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

        var events = song.Notes
            .Select(note => (Note: note, Start: ToDivision(note.StartTimeSeconds), Length: Math.Max(1, ToDivision(note.DurationSeconds))))
            .ToList();

        double lastEndSeconds = Math.Max(
            song.DurationSeconds,
            song.Notes.Count > 0 ? song.Notes.Max(n => n.EndTimeSeconds) : 0);
        int lastDivision = Math.Max(
            ToDivision(lastEndSeconds),
            events.Count > 0 ? events.Max(e => e.Start + e.Length) : 0);
        int measureCount = Math.Max(1, (lastDivision + MeasureDivisions - 1) / MeasureDivisions);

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

        for (int measure = 0; measure < measureCount; measure++)
        {
            sb.AppendLine($"    <measure number=\"{measure + 1}\">");
            if (measure == 0)
                AppendAttributesAndTempo(sb);

            int rightCursor = AppendStaff(sb, events, staff: 1, voice: 1, measure);
            if (rightCursor > 0)
                sb.AppendLine($"      <backup><duration>{rightCursor}</duration></backup>");
            AppendStaff(sb, events, staff: 2, voice: 2, measure);

            sb.AppendLine("    </measure>");
        }

        sb.AppendLine("  </part>");
        sb.AppendLine("</score-partwise>");
        return sb.ToString();
    }

    public static void WriteToFile(MidiSong song, string filePath) =>
        File.WriteAllText(filePath, Write(song), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static void AppendAttributesAndTempo(StringBuilder sb)
    {
        sb.AppendLine("      <attributes>");
        sb.AppendLine($"        <divisions>{DivisionsPerQuarter}</divisions>");
        sb.AppendLine("        <key><fifths>0</fifths></key>");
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
    private static int AppendStaff(
        StringBuilder sb,
        List<(PianoNote Note, int Start, int Length)> events,
        int staff,
        int voice,
        int measureIndex)
    {
        int measureStart = measureIndex * MeasureDivisions;
        int measureEnd = measureStart + MeasureDivisions;

        var onsets = events
            .Where(e => (staff == 1) == e.Note.IsRightHand)
            .Where(e => e.Start >= measureStart && e.Start < measureEnd)
            .GroupBy(e => e.Start)
            .OrderBy(g => g.Key);

        int cursor = 0; // divisions from the start of the measure
        foreach (var group in onsets)
        {
            int position = group.Key - measureStart;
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
            var chord = group.OrderBy(e => e.Note.NoteNumber).ToList();
            int length = chord.Min(e => Math.Min(e.Length, measureEnd - group.Key));
            length = Math.Max(1, length);

            for (int i = 0; i < chord.Count; i++)
                AppendNote(sb, chord[i].Note, length, isChord: i > 0, staff, voice);

            cursor += length;
        }

        return cursor;
    }

    private static void AppendNote(StringBuilder sb, PianoNote note, int duration, bool isChord, int staff, int voice)
    {
        int pitchClass = ((note.NoteNumber % 12) + 12) % 12;
        var (step, alter) = PitchClasses[pitchClass];
        int octave = note.NoteNumber / 12 - 1;

        sb.Append("      <note>");
        if (isChord)
            sb.Append("<chord/>");
        sb.Append($"<pitch><step>{step}</step>");
        if (alter != 0)
            sb.Append($"<alter>{alter}</alter>");
        sb.Append($"<octave>{octave}</octave></pitch>");
        sb.Append($"<duration>{duration}</duration>");
        sb.Append($"<voice>{voice}</voice>");
        if (FindNoteValue(duration) is { } value)
        {
            sb.Append($"<type>{value.Type}</type>");
            for (int dot = 0; dot < value.Dots; dot++)
                sb.Append("<dot/>");
        }

        sb.Append($"<staff>{staff}</staff>");
        sb.AppendLine("</note>");
    }

    private static (string Type, int Dots)? FindNoteValue(int duration)
    {
        foreach (var value in NoteValues)
        {
            if (value.Divisions == duration)
                return (value.Type, value.Dots);
        }

        return null;
    }

    private static int ToDivision(double seconds) =>
        (int)Math.Round(Math.Max(0, seconds) / DivisionSeconds);

    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
