using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Reads MusicXML (.musicxml / .xml, or compressed .mxl) sheet music into absolute-time piano notes.
/// Handles chords, ties, multiple parts and staves, backup/forward, transposing instruments, tempo
/// and dynamics marks, and simple repeats with first/second endings. D.C./D.S./Coda jumps are not
/// followed: the score plays straight through after its repeats.
/// </summary>
public static class MusicXmlLoader
{
    public const double DefaultBeatsPerMinute = 120.0;
    private const int DefaultVelocity = 80;

    // Guards against malformed repeat structures unrolling forever.
    private const int MaxPlayedMeasures = 20_000;

    public static readonly IReadOnlyList<string> Extensions = new[] { ".musicxml", ".mxl", ".xml" };

    public static bool IsMusicXmlFile(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return Extensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    public static MidiSong Load(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var document = LoadDocument(filePath);
        return Parse(document, filePath);
    }

    public static XDocument LoadDocument(string filePath)
    {
        if (Path.GetExtension(filePath).Equals(".mxl", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(filePath);
            var entry = FindRootEntry(archive)
                ?? throw new InvalidDataException("The .mxl file does not contain a MusicXML score.");
            using var stream = entry.Open();
            return ReadXml(stream);
        }

        using var file = File.OpenRead(filePath);
        return ReadXml(file);
    }

    public static MidiSong Parse(XDocument document, string sourcePath)
    {
        var root = document.Root ?? throw new InvalidDataException("Empty MusicXML document.");
        if (root.Name.LocalName == "score-timewise")
            throw new NotSupportedException("Timewise MusicXML is not supported. Re-export the score as partwise MusicXML.");
        if (root.Name.LocalName != "score-partwise")
            throw new InvalidDataException("This file is not a MusicXML score.");

        var parts = Children(root, "part").ToList();
        if (parts.Count == 0)
            throw new InvalidDataException("The score has no parts.");

        var playOrder = ComputeMeasureOrder(Children(parts[0], "measure").ToList());
        var rawNotes = new List<RawNote>();
        var tempos = new List<(double Beat, double Bpm)>();
        double scoreEndBeat = 0;

        foreach (var part in parts)
        {
            var measures = Children(part, "measure").ToList();
            scoreEndBeat = Math.Max(scoreEndBeat, ReadPart(measures, playOrder, rawNotes, tempos));
        }

        var tempoMap = new TempoMap(tempos);
        var notes = rawNotes
            .Where(n => n.DurationBeats > 0 && n.NoteNumber is >= 0 and <= 127)
            .Select(n =>
            {
                var start = tempoMap.ToSeconds(n.StartBeat);
                var end = tempoMap.ToSeconds(n.StartBeat + n.DurationBeats);
                return new PianoNote
                {
                    NoteNumber = n.NoteNumber,
                    StartTimeSeconds = start,
                    DurationSeconds = end - start,
                    Velocity = n.Velocity,
                    // Staff 1 / 2 map to channels 0 / 1. Channel 9 is drums in General MIDI, so never use it.
                    Channel = Math.Clamp(n.Staff - 1, 0, 8),
                    // Grand staff: top staff = right hand, lower staves = left hand.
                    Hand = n.Staves < 2 ? Hand.Unknown : n.Staff <= 1 ? Hand.Right : Hand.Left
                };
            })
            .OrderBy(n => n.StartTimeSeconds)
            .ThenBy(n => n.NoteNumber)
            .ToList();

        double lastNoteEnd = notes.Count == 0 ? 0 : notes.Max(n => n.EndTimeSeconds);
        return new MidiSong
        {
            FilePath = sourcePath,
            Notes = notes,
            DurationSeconds = Math.Max(lastNoteEnd, tempoMap.ToSeconds(scoreEndBeat)),
            SourceType = SongSourceType.Midi
        };
    }

    /// <summary>
    /// Unrolls repeat barlines and numbered endings into the order measures are actually played.
    /// Uses the first part's barlines; all parts share measure indices.
    /// </summary>
    public static IReadOnlyList<int> ComputeMeasureOrder(IReadOnlyList<XElement> measures)
    {
        var order = new List<int>();
        var timesRepeated = new Dictionary<int, int>();
        int repeatStart = 0;
        int pass = 1;
        int i = 0;

        while (i < measures.Count && order.Count < MaxPlayedMeasures)
        {
            var barlines = Children(measures[i], "barline").ToList();

            if (barlines.Any(b => RepeatDirection(b) == "forward") && repeatStart != i)
            {
                repeatStart = i;
                pass = 1;
            }

            var endingStart = barlines
                .Select(b => Child(b, "ending"))
                .FirstOrDefault(e => e != null && (string?)e.Attribute("type") == "start");

            if (endingStart != null && !ParseEndingNumbers((string?)endingStart.Attribute("number")).Contains(pass))
            {
                // Not this pass's ending: skip to the measure that closes it.
                i = FindEndingEnd(measures, i) + 1;
                continue;
            }

            order.Add(i);

            var backward = barlines.FirstOrDefault(b => RepeatDirection(b) == "backward");
            if (backward != null)
            {
                int times = ParseInt((string?)Child(backward, "repeat")!.Attribute("times")) ?? 2;
                timesRepeated.TryGetValue(i, out var done);
                if (done < times - 1)
                {
                    timesRepeated[i] = done + 1;
                    pass++;
                    i = repeatStart;
                    continue;
                }

                timesRepeated[i] = 0;
                pass = 1;
                repeatStart = i + 1;
            }
            else if (barlines.Any(b => IsEndingClose(Child(b, "ending"))))
            {
                // A final ending (no repeat sign) closes the repeated section.
                pass = 1;
                repeatStart = i + 1;
            }

            i++;
        }

        return order;
    }

    public static IReadOnlyList<int> ParseEndingNumbers(string? text)
    {
        var numbers = new List<int>();
        if (string.IsNullOrWhiteSpace(text))
            return numbers;

        foreach (var token in text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var range = token.Split('-');
            if (range.Length == 2 && ParseInt(range[0]) is { } from && ParseInt(range[1]) is { } to && to >= from)
                numbers.AddRange(Enumerable.Range(from, to - from + 1));
            else if (ParseInt(token.TrimEnd('.')) is { } n)
                numbers.Add(n);
        }

        return numbers;
    }

    private static double ReadPart(
        IReadOnlyList<XElement> measures,
        IReadOnlyList<int> playOrder,
        List<RawNote> output,
        List<(double Beat, double Bpm)> tempos)
    {
        double divisions = 1;
        int staves = 1;
        int transpose = 0;
        int velocity = DefaultVelocity;
        double measureStart = 0;
        var openTies = new Dictionary<(int NoteNumber, int Staff), RawNote>();

        foreach (var index in playOrder)
        {
            if (index >= measures.Count)
                continue;

            double cursor = 0;
            double measureEnd = 0;
            double lastNoteStart = 0;

            foreach (var element in measures[index].Elements())
            {
                switch (element.Name.LocalName)
                {
                    case "attributes":
                        if (ParseDouble(ChildValue(element, "divisions")) is > 0 and var d)
                            divisions = d;
                        if (ParseInt(ChildValue(element, "staves")) is > 0 and var st)
                            staves = st;
                        if (Child(element, "transpose") is { } t)
                            transpose = (ParseInt(ChildValue(t, "chromatic")) ?? 0) +
                                        12 * (ParseInt(ChildValue(t, "octave-change")) ?? 0);
                        break;

                    case "backup":
                        cursor = Math.Max(0, cursor - DurationBeats(element, divisions));
                        break;

                    case "forward":
                        cursor += DurationBeats(element, divisions);
                        measureEnd = Math.Max(measureEnd, cursor);
                        break;

                    case "direction":
                        ReadDirection(element, measureStart + cursor, tempos, ref velocity);
                        break;

                    case "sound":
                        ReadSound(element, measureStart + cursor, tempos, ref velocity);
                        break;

                    case "note":
                        ReadNote(element, divisions, transpose, velocity, staves, measureStart,
                            ref cursor, ref lastNoteStart, openTies, output);
                        measureEnd = Math.Max(measureEnd, cursor);
                        break;
                }
            }

            measureStart += measureEnd;
        }

        return measureStart;
    }

    private static void ReadNote(
        XElement note,
        double divisions,
        int transpose,
        int velocity,
        int staves,
        double measureStart,
        ref double cursor,
        ref double lastNoteStart,
        Dictionary<(int NoteNumber, int Staff), RawNote> openTies,
        List<RawNote> output)
    {
        // Grace and cue notes take no time in the written rhythm.
        if (Child(note, "grace") != null || Child(note, "cue") != null)
            return;

        bool isChord = Child(note, "chord") != null;
        double duration = DurationBeats(note, divisions);
        double start = isChord ? lastNoteStart : cursor;
        if (!isChord)
        {
            lastNoteStart = cursor;
            cursor += duration;
        }

        var pitch = Child(note, "pitch");
        if (Child(note, "rest") != null || pitch == null)
            return;

        int? noteNumber = ToMidiNoteNumber(
            ChildValue(pitch, "step"),
            ParseDouble(ChildValue(pitch, "alter")) ?? 0,
            ParseInt(ChildValue(pitch, "octave")));
        if (noteNumber == null)
            return;

        int midi = noteNumber.Value + transpose;
        int staff = ParseInt(ChildValue(note, "staff")) ?? 1;
        double absoluteStart = measureStart + start;
        int noteVelocity = ParseDouble((string?)note.Attribute("dynamics")) is { } dyn
            ? DynamicsToVelocity(dyn)
            : velocity;

        var tieTypes = Children(note, "tie").Select(t => (string?)t.Attribute("type")).ToList();
        bool tieStart = tieTypes.Contains("start");
        bool tieStop = tieTypes.Contains("stop");
        var key = (midi, staff);

        if (tieStop && openTies.TryGetValue(key, out var tied) &&
            Math.Abs(tied.StartBeat + tied.DurationBeats - absoluteStart) < 1e-3)
        {
            tied.DurationBeats += duration;
            if (!tieStart)
                openTies.Remove(key);
            return;
        }

        var raw = new RawNote
        {
            NoteNumber = midi,
            StartBeat = absoluteStart,
            DurationBeats = duration,
            Velocity = noteVelocity,
            Staff = staff,
            Staves = staves
        };
        output.Add(raw);

        if (tieStart)
            openTies[key] = raw;
        else
            openTies.Remove(key);
    }

    private static void ReadDirection(
        XElement direction,
        double beat,
        List<(double Beat, double Bpm)> tempos,
        ref int velocity)
    {
        if (Child(direction, "sound") is { } sound && sound.Attribute("tempo") != null)
        {
            ReadSound(sound, beat, tempos, ref velocity);
            return;
        }

        if (Child(direction, "sound") is { } dynamicsSound)
            ReadSound(dynamicsSound, beat, tempos, ref velocity);

        // No explicit playback tempo: fall back to a printed metronome mark such as "♩ = 90".
        var metronome = direction.Descendants().FirstOrDefault(e => e.Name.LocalName == "metronome");
        if (metronome != null &&
            ParseDouble(ChildValue(metronome, "per-minute")) is > 0 and var perMinute)
        {
            double unit = BeatUnitInQuarters(ChildValue(metronome, "beat-unit"));
            if (Child(metronome, "beat-unit-dot") != null)
                unit *= 1.5;
            tempos.Add((beat, perMinute * unit));
        }
    }

    private static void ReadSound(
        XElement sound,
        double beat,
        List<(double Beat, double Bpm)> tempos,
        ref int velocity)
    {
        if (ParseDouble((string?)sound.Attribute("tempo")) is > 0 and var bpm)
            tempos.Add((beat, bpm));
        if (ParseDouble((string?)sound.Attribute("dynamics")) is { } dynamics)
            velocity = DynamicsToVelocity(dynamics);
    }

    /// <summary>MusicXML dynamics are a percentage of forte (MIDI velocity 90).</summary>
    private static int DynamicsToVelocity(double dynamics) =>
        Math.Clamp((int)Math.Round(dynamics * 90.0 / 100.0), 1, 127);

    public static int? ToMidiNoteNumber(string? step, double alter, int? octave)
    {
        if (string.IsNullOrWhiteSpace(step) || octave == null)
            return null;

        int? semitone = step.Trim().ToUpperInvariant() switch
        {
            "C" => 0,
            "D" => 2,
            "E" => 4,
            "F" => 5,
            "G" => 7,
            "A" => 9,
            "B" => 11,
            _ => null
        };
        if (semitone == null)
            return null;

        return (octave.Value + 1) * 12 + semitone.Value + (int)Math.Round(alter);
    }

    private static double BeatUnitInQuarters(string? unit) => unit switch
    {
        "whole" => 4,
        "half" => 2,
        "quarter" => 1,
        "eighth" => 0.5,
        "16th" => 0.25,
        "32nd" => 0.125,
        _ => 1
    };

    private static double DurationBeats(XElement element, double divisions) =>
        (ParseDouble(ChildValue(element, "duration")) ?? 0) / divisions;

    private static int FindEndingEnd(IReadOnlyList<XElement> measures, int from)
    {
        for (int j = from; j < measures.Count; j++)
        {
            if (Children(measures[j], "barline").Any(b => IsEndingClose(Child(b, "ending"))))
                return j;
        }

        return from;
    }

    private static bool IsEndingClose(XElement? ending)
    {
        var type = (string?)ending?.Attribute("type");
        return type is "stop" or "discontinue";
    }

    private static string? RepeatDirection(XElement barline) =>
        (string?)Child(barline, "repeat")?.Attribute("direction");

    private static ZipArchiveEntry? FindRootEntry(ZipArchive archive)
    {
        var container = archive.GetEntry("META-INF/container.xml");
        if (container != null)
        {
            using var stream = container.Open();
            var rootFile = ReadXml(stream).Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "rootfile");
            var fullPath = (string?)rootFile?.Attribute("full-path");
            if (!string.IsNullOrWhiteSpace(fullPath) && archive.GetEntry(fullPath) is { } entry)
                return entry;
        }

        return archive.Entries.FirstOrDefault(e =>
            !e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
            (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
             e.FullName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)));
    }

    private static XDocument ReadXml(Stream stream)
    {
        // MusicXML files reference a remote DTD. Never fetch it: ignore the DOCTYPE entirely.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        };
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader);
    }

    private static IEnumerable<XElement> Children(XElement parent, string localName) =>
        parent.Elements().Where(e => e.Name.LocalName == localName);

    private static XElement? Child(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string? ChildValue(XElement parent, string localName) => Child(parent, localName)?.Value;

    private static int? ParseInt(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static double? ParseDouble(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private sealed class RawNote
    {
        public int NoteNumber { get; init; }
        public double StartBeat { get; init; }
        public double DurationBeats { get; set; }
        public int Velocity { get; init; }
        public int Staff { get; init; }
        public int Staves { get; init; }
    }

    /// <summary>Converts quarter-note beats to seconds across tempo changes.</summary>
    private sealed class TempoMap
    {
        private readonly List<(double Beat, double Bpm)> _changes;

        public TempoMap(IEnumerable<(double Beat, double Bpm)> changes)
        {
            // Last mark at a given beat wins (parts often repeat the same tempo mark).
            _changes = changes
                .GroupBy(c => Math.Round(c.Beat, 6))
                .Select(g => g.Last())
                .OrderBy(c => c.Beat)
                .ToList();

            if (_changes.Count == 0 || _changes[0].Beat > 0)
            {
                double initial = _changes.Count == 0 ? DefaultBeatsPerMinute : _changes[0].Bpm;
                _changes.Insert(0, (0, initial));
            }
        }

        public double ToSeconds(double beat)
        {
            double seconds = 0;
            for (int i = 0; i < _changes.Count; i++)
            {
                var (segmentStart, bpm) = _changes[i];
                if (beat <= segmentStart)
                    break;

                double segmentEnd = i + 1 < _changes.Count ? Math.Min(beat, _changes[i + 1].Beat) : beat;
                seconds += (segmentEnd - segmentStart) * 60.0 / bpm;
            }

            return seconds;
        }
    }
}
