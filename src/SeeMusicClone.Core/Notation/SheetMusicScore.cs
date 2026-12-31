using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>Which staff a note is written on: right hand in treble, left hand in bass.</summary>
public enum SheetStaff
{
    Treble,
    Bass
}

/// <summary>One note head on a staff, with where it sits on the printed staff.</summary>
public sealed class SheetNoteHead
{
    public PianoNote Note { get; init; } = null!;

    public SheetStaff Staff { get; init; }

    /// <summary>Letter step 0..6 (C..B), spelled the way the score's key signature spells it.</summary>
    public int Step { get; init; }

    public int Octave { get; init; }

    /// <summary>-1 flat, 0 natural, +1 sharp.</summary>
    public int Alter { get; init; }

    public bool IsSharp => Alter > 0;

    public bool IsFlat => Alter < 0;

    /// <summary>
    /// Sign to print beside the head: none when the key signature, or an earlier accidental for the
    /// same letter and octave in the same measure on the same staff, already covers the note.
    /// </summary>
    public NoteAccidental Accidental { get; init; }

    /// <summary>
    /// True when this head continues a note tied over the bar line from the previous measure: the
    /// note is written again at the start of this measure, tied to where it began, with no new sign.
    /// </summary>
    public bool TiedFromPrevious { get; init; }

    /// <summary>True when the note is held over the bar line: the tie starts at this head and stops at its continuation.</summary>
    public bool TiedToNext { get; init; }

    /// <summary>Diatonic steps above the staff's bottom line: 0 and 8 are the outer lines, -2 and 10 the first ledger lines.</summary>
    public int StaffPosition { get; init; }

    public string LetterName => PitchSpelling.LetterAt(Step);

    /// <summary>True while the real note is sounding, so the view highlights in step with playback.</summary>
    public bool IsActiveAt(double timeSeconds) =>
        timeSeconds >= Note.StartTimeSeconds && timeSeconds < Note.EndTimeSeconds;
}

/// <summary>Notes struck together on one staff: one stem, one x-position on the staff.</summary>
public sealed class SheetChord
{
    public SheetStaff Staff { get; init; }

    /// <summary>Start within the measure, in divisions from the bar line.</summary>
    public int StartDivision { get; init; }

    /// <summary>Written length in divisions: the shortest note, clipped to the end of the measure.</summary>
    public int LengthDivisions { get; init; }

    /// <summary>Start of the chord on the song's timeline, in seconds (not the quantized grid).</summary>
    public double StartSeconds { get; init; }

    public double DurationSeconds => LengthDivisions * SheetMusicScore.DivisionSeconds;

    public IReadOnlyList<SheetNoteHead> Heads { get; init; } = Array.Empty<SheetNoteHead>();

    /// <summary>Written value without the dot: 1920 whole, 960 half, 480 quarter, 240 eighth, 120 16th, 60 32nd.</summary>
    public int BaseDivisions { get; internal set; }

    /// <summary>True for dotted values (half + dot = 1440, dotted quarter = 720, dotted eighth = 360 ...).</summary>
    public bool IsDotted { get; internal set; }

    /// <summary>True when the stem points up (the notes sit below the middle line, or the beam group does).</summary>
    public bool StemUp { get; internal set; }

    /// <summary>Number of beams joining this chord to neighbours (0 = not beamed: a flag or no stem).</summary>
    public int BeamLevel { get; internal set; }

    /// <summary>True while any of its real notes sounds.</summary>
    public bool IsActiveAt(double timeSeconds) => Heads.Any(h => h.IsActiveAt(timeSeconds));
}

/// <summary>Eighth notes or shorter joined by beams within one beat of the same staff.</summary>
public sealed class SheetBeamGroup
{
    public SheetStaff Staff { get; init; }

    /// <summary>The beamed chords in time order (at least two).</summary>
    public IReadOnlyList<SheetChord> Chords { get; init; } = Array.Empty<SheetChord>();

    /// <summary>Number of beams across the group: 1 (eighths), 2 (sixteenths) or 3 (thirty-seconds).</summary>
    public int Beams { get; init; }

    /// <summary>Shared stem direction of the group.</summary>
    public bool StemUp { get; init; }
}

/// <summary>
/// One bar of the sheet: the chords of both hands that start in it, plus the continuations of
/// notes tied over the previous bar line (written at the start of the measure, division 0).
/// </summary>
public sealed class SheetMeasure
{
    /// <summary>1-based measure number.</summary>
    public int Number { get; init; }

    public double StartSeconds { get; init; }

    public double EndSeconds => StartSeconds + SheetMusicScore.MeasureSeconds;

    public IReadOnlyList<SheetChord> Chords { get; init; } = Array.Empty<SheetChord>();

    /// <summary>Runs of eighth notes or shorter beamed together within a beat.</summary>
    public IReadOnlyList<SheetBeamGroup> BeamGroups { get; init; } = Array.Empty<SheetBeamGroup>();
}

/// <summary>
/// The song laid out as a piano score for the live sheet-music view: right hand on the treble
/// staff, left hand on the bass staff, at 120 BPM in 4/4 (the same grid the MusicXML export
/// writes), with each note's staff position so it can be drawn without a notation library.
/// Times stay in seconds so the view can follow playback and highlight the notes sounding now.
/// </summary>
public sealed class SheetMusicScore
{
    public const int DivisionsPerQuarter = MusicXmlWriter.DivisionsPerQuarter;
    public const double TempoBpm = MusicXmlWriter.TempoBpm;
    public const int BeatsPerMeasure = MusicXmlWriter.BeatsPerMeasure;
    public const int MeasureDivisions = DivisionsPerQuarter * BeatsPerMeasure;
    public const double DivisionSeconds = 60.0 / TempoBpm / DivisionsPerQuarter;

    /// <summary>Length of one 4/4 bar at 120 BPM, in seconds.</summary>
    public const double MeasureSeconds = BeatsPerMeasure * 60.0 / TempoBpm;

    // Diatonic numbers of the bottom staff lines: E4 in treble, G2 in bass.
    private const int TrebleBottomLine = 4 * PitchSpelling.StepsPerOctave + 2; // E4 = 30
    private const int BassBottomLine = 2 * PitchSpelling.StepsPerOctave + 4;   // G2 = 18

    private SheetMusicScore(IReadOnlyList<SheetMeasure> measures, KeySignature key)
    {
        Measures = measures;
        Key = key;
    }

    public IReadOnlyList<SheetMeasure> Measures { get; }

    /// <summary>Key signature the score is spelled and drawn in (detected from the notes).</summary>
    public KeySignature Key { get; }

    /// <summary>Builds the score for a song's notes (the song duration keeps trailing silence as empty bars).</summary>
    public static SheetMusicScore Build(IReadOnlyList<PianoNote> notes, double durationSeconds = 0, KeySignature? key = null)
    {
        ArgumentNullException.ThrowIfNull(notes);
        key ??= KeySignature.Detect(notes);

        var events = notes
            .Where(n => n.NoteNumber is >= 0 and <= 127)
            .Select(note => (
                Note: note,
                Start: ToDivision(note.StartTimeSeconds),
                Length: Math.Max(1, ToDivision(note.DurationSeconds))))
            .ToList();

        double lastEndSeconds = Math.Max(durationSeconds, notes.Count > 0 ? notes.Max(n => n.EndTimeSeconds) : 0);
        int lastDivision = Math.Max(
            ToDivision(lastEndSeconds),
            events.Count > 0 ? events.Max(e => e.Start + e.Length) : 0);
        int measureCount = Math.Max(1, (lastDivision + MeasureDivisions - 1) / MeasureDivisions);

        // A note ringing over a bar line is written in every measure it sounds in: the part in its own
        // measure is tied to a continuation at the start of the next one, and so on until it ends.
        var segments = new List<SheetSegment>();
        foreach (var e in events)
        {
            int end = e.Start + e.Length;
            int cursor = e.Start;
            bool tiedFromPrevious = false;
            while (cursor < end)
            {
                int measure = cursor / MeasureDivisions;
                int barEnd = (measure + 1) * MeasureDivisions;
                int segmentEnd = Math.Min(end, barEnd);
                segments.Add(new SheetSegment(
                    e.Note, measure, cursor - measure * MeasureDivisions, segmentEnd - cursor, tiedFromPrevious, segmentEnd < end));
                tiedFromPrevious = true;
                cursor = segmentEnd;
            }
        }

        var measures = new List<SheetMeasure>(measureCount);
        for (int measure = 0; measure < measureCount; measure++)
        {
            var chords = new List<SheetChord>();
            foreach (var staff in new[] { SheetStaff.Treble, SheetStaff.Bass })
            {
                bool rightHand = staff == SheetStaff.Treble;
                // Accidentals last to the end of the measure for the same letter and octave on this staff.
                var activeAlters = new Dictionary<(int Step, int Octave), int>();
                var onsets = segments
                    .Where(s => s.Measure == measure && s.Note.IsRightHand == rightHand)
                    .GroupBy(s => s.Start)
                    .OrderBy(g => g.Key);

                foreach (var group in onsets)
                {
                    var chordSegments = group.OrderBy(s => s.Note.NoteNumber).ToList();
                    int length = Math.Max(1, chordSegments.Min(s => s.Length));
                    int baseDivisions = BaseValueOf(length, out bool dotted);
                    chords.Add(new SheetChord
                    {
                        Staff = staff,
                        StartDivision = group.Key,
                        LengthDivisions = length,
                        StartSeconds = measure * MeasureSeconds + group.Key * DivisionSeconds,
                        Heads = chordSegments.Select(s => CreateHead(s, staff, key, activeAlters)).ToList(),
                        BaseDivisions = baseDivisions,
                        IsDotted = dotted
                    });
                }
            }

            chords = chords.OrderBy(c => c.StartDivision).ThenBy(c => c.Staff).ToList();
            var beamGroups = AssignStemsAndBeams(chords);

            measures.Add(new SheetMeasure
            {
                Number = measure + 1,
                StartSeconds = measure * MeasureSeconds,
                Chords = chords,
                BeamGroups = beamGroups
            });
        }

        return new SheetMusicScore(measures, key);
    }

    /// <summary>Index into <see cref="Measures"/> at a playback time, clamped to the score.</summary>
    public int MeasureIndexAt(double timeSeconds)
    {
        if (timeSeconds <= 0 || Measures.Count == 0)
            return 0;

        int index = (int)Math.Floor(timeSeconds / MeasureSeconds);
        return Math.Min(index, Measures.Count - 1);
    }

    public SheetMeasure MeasureAt(double timeSeconds) => Measures[MeasureIndexAt(timeSeconds)];

    /// <summary>
    /// The measures shown together on one page of systems: the measure at <paramref name="index"/>
    /// on top, followed by up to <paramref name="count"/> - 1 later measures (fewer at the end of the song).
    /// </summary>
    public IReadOnlyList<SheetMeasure> MeasuresFrom(int index, int count)
    {
        if (Measures.Count == 0 || count <= 0)
            return Array.Empty<SheetMeasure>();

        int start = Math.Clamp(index, 0, Measures.Count - 1);
        return Measures.Skip(start).Take(count).ToArray();
    }

    public static SheetStaff StaffOf(PianoNote note) => note.IsRightHand ? SheetStaff.Treble : SheetStaff.Bass;

    /// <summary>Diatonic steps above the staff's bottom line (0 = bottom line, 8 = top line).</summary>
    public static int StaffPosition(int noteNumber, SheetStaff staff)
    {
        int diatonic = PitchSpelling.FromNoteNumber(noteNumber).DiatonicNumber;
        return StaffPositionOf(diatonic, staff);
    }

    private static int StaffPositionOf(int diatonicNumber, SheetStaff staff) =>
        diatonicNumber - (staff == SheetStaff.Treble ? TrebleBottomLine : BassBottomLine);

    /// <summary>One note's written part within one measure.</summary>
    private readonly record struct SheetSegment(
        PianoNote Note, int Measure, int Start, int Length, bool TiedFromPrevious, bool TiedToNext);

    private static SheetNoteHead CreateHead(
        SheetSegment segment, SheetStaff staff, KeySignature key, Dictionary<(int Step, int Octave), int> activeAlters)
    {
        var note = segment.Note;
        var spelling = key.Spell(note.NoteNumber);
        var pitch = (spelling.Step, spelling.Octave);
        NoteAccidental accidental;
        if (segment.TiedFromPrevious)
        {
            // The sign was printed beside the note where it started; the tie carries it over the bar line.
            accidental = NoteAccidental.None;
        }
        else
        {
            int activeAlter = activeAlters.TryGetValue(pitch, out int altered) ? altered : key.AlterOf(spelling.Step);
            activeAlters[pitch] = spelling.Alter;
            accidental = key.AccidentalFor(spelling, activeAlter);
        }

        return new SheetNoteHead
        {
            Note = note,
            Staff = staff,
            Step = spelling.Step,
            Octave = spelling.Octave,
            Alter = spelling.Alter,
            Accidental = accidental,
            TiedFromPrevious = segment.TiedFromPrevious,
            TiedToNext = segment.TiedToNext,
            StaffPosition = StaffPositionOf(spelling.DiatonicNumber, staff)
        };
    }

    private static int ToDivision(double seconds) =>
        (int)Math.Round(Math.Max(0, seconds) / DivisionSeconds);

    // Plain note values in divisions, longest first.
    private static readonly int[] NoteValues = { 1920, 960, 480, 240, 120, 60 };

    /// <summary>
    /// The undotted value of a written length (e.g. 720 is a dotted quarter, 720 = 480 + 240 → 480),
    /// and whether the length is dotted. Lengths that match no standard value keep their own length.
    /// </summary>
    public static int BaseValueOf(int lengthDivisions, out bool dotted)
    {
        dotted = false;
        foreach (int value in NoteValues)
        {
            if (lengthDivisions == value)
                return value;
            if (lengthDivisions == value + value / 2)
            {
                dotted = true;
                return value;
            }
        }
        return lengthDivisions;
    }

    private static int BeamLevelOf(int baseDivisions) =>
        baseDivisions >= DivisionsPerQuarter ? 0
        : baseDivisions >= 240 ? 1
        : baseDivisions >= 120 ? 2
        : 3;

    /// <summary>
    /// Sets the stem direction of every chord and beams runs of eighth notes or shorter that follow
    /// each other without a gap inside one beat of the same staff.
    /// </summary>
    private static List<SheetBeamGroup> AssignStemsAndBeams(List<SheetChord> chords)
    {
        var beamGroups = new List<SheetBeamGroup>();

        foreach (var staff in new[] { SheetStaff.Treble, SheetStaff.Bass })
        {
            var staffChords = chords.Where(c => c.Staff == staff).OrderBy(c => c.StartDivision).ToList();
            int i = 0;
            while (i < staffChords.Count)
            {
                var first = staffChords[i];
                if (BeamLevelOf(first.BaseDivisions) == 0 || IsTieContinuation(first))
                {
                    first.StemUp = StemUpFor(first.Heads);
                    i++;
                    continue;
                }

                int j = i + 1;
                int beat = first.StartDivision / DivisionsPerQuarter;
                int expectedStart = first.StartDivision + first.LengthDivisions;
                while (j < staffChords.Count
                       && BeamLevelOf(staffChords[j].BaseDivisions) > 0
                       && !IsTieContinuation(staffChords[j])
                       && staffChords[j].StartDivision == expectedStart
                       && staffChords[j].StartDivision / DivisionsPerQuarter == beat)
                {
                    expectedStart = staffChords[j].StartDivision + staffChords[j].LengthDivisions;
                    j++;
                }

                if (j - i == 1)
                {
                    first.StemUp = StemUpFor(first.Heads);
                    i++;
                    continue;
                }

                var group = staffChords.GetRange(i, j - i);
                var heads = group.SelectMany(c => c.Heads).ToList();
                bool stemUp = StemUpFor(heads);
                int beams = 0;
                foreach (var chord in group)
                {
                    chord.StemUp = stemUp;
                    chord.BeamLevel = BeamLevelOf(chord.BaseDivisions);
                    beams = Math.Max(beams, chord.BeamLevel);
                }

                beamGroups.Add(new SheetBeamGroup { Staff = staff, Chords = group, Beams = beams, StemUp = stemUp });
                i = j;
            }
        }

        return beamGroups;
    }

    /// <summary>A chord written only for notes tied over the bar line: it belongs to the tie, not to a beam group.</summary>
    private static bool IsTieContinuation(SheetChord chord) => chord.Heads.All(h => h.TiedFromPrevious);

    /// <summary>Stems point away from the middle line; the note farthest from it decides the direction.</summary>
    private static bool StemUpFor(IReadOnlyList<SheetNoteHead> heads)
    {
        int min = heads.Min(h => h.StaffPosition);
        int max = heads.Max(h => h.StaffPosition);
        return 4 - min >= max - 4;
    }
}