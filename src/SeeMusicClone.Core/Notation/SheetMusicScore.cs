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

    /// <summary>Letter step 0..6 (C..B); the accidental is always sharp.</summary>
    public int Step { get; init; }

    public int Octave { get; init; }

    public bool IsSharp { get; init; }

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

    /// <summary>True while any of its real notes sounds.</summary>
    public bool IsActiveAt(double timeSeconds) => Heads.Any(h => h.IsActiveAt(timeSeconds));
}

/// <summary>One bar of the sheet: the chords of both hands that start in it.</summary>
public sealed class SheetMeasure
{
    /// <summary>1-based measure number.</summary>
    public int Number { get; init; }

    public double StartSeconds { get; init; }

    public double EndSeconds => StartSeconds + SheetMusicScore.MeasureSeconds;

    public IReadOnlyList<SheetChord> Chords { get; init; } = Array.Empty<SheetChord>();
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

    private SheetMusicScore(IReadOnlyList<SheetMeasure> measures) => Measures = measures;

    public IReadOnlyList<SheetMeasure> Measures { get; }

    /// <summary>Builds the score for a song's notes (the song duration keeps trailing silence as empty bars).</summary>
    public static SheetMusicScore Build(IReadOnlyList<PianoNote> notes, double durationSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(notes);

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

        var measureStartDivisions = Enumerable.Range(0, measureCount).ToDictionary(i => i, i => i * MeasureDivisions);
        var measures = new List<SheetMeasure>(measureCount);
        for (int measure = 0; measure < measureCount; measure++)
        {
            int start = measureStartDivisions[measure];
            int end = start + MeasureDivisions;

            var chords = new List<SheetChord>();
            foreach (var staff in new[] { SheetStaff.Treble, SheetStaff.Bass })
            {
                bool rightHand = staff == SheetStaff.Treble;
                var onsets = events
                    .Where(e => e.Note.IsRightHand == rightHand)
                    .Where(e => e.Start >= start && e.Start < end)
                    .GroupBy(e => e.Start)
                    .OrderBy(g => g.Key);

                foreach (var group in onsets)
                {
                    var chordEvents = group.OrderBy(e => e.Note.NoteNumber).ToList();
                    int length = Math.Max(1, chordEvents.Min(e => Math.Min(e.Length, end - group.Key)));
                    chords.Add(new SheetChord
                    {
                        Staff = staff,
                        StartDivision = group.Key - start,
                        LengthDivisions = length,
                        StartSeconds = measure * MeasureSeconds + (group.Key - start) * DivisionSeconds,
                        Heads = chordEvents.Select(e => CreateHead(e.Note, staff)).ToList()
                    });
                }
            }

            measures.Add(new SheetMeasure
            {
                Number = measure + 1,
                StartSeconds = measure * MeasureSeconds,
                Chords = chords.OrderBy(c => c.StartDivision).ThenBy(c => c.Staff).ToList()
            });
        }

        return new SheetMusicScore(measures);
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

    public static SheetStaff StaffOf(PianoNote note) => note.IsRightHand ? SheetStaff.Treble : SheetStaff.Bass;

    /// <summary>Diatonic steps above the staff's bottom line (0 = bottom line, 8 = top line).</summary>
    public static int StaffPosition(int noteNumber, SheetStaff staff)
    {
        int diatonic = PitchSpelling.FromNoteNumber(noteNumber).DiatonicNumber;
        return diatonic - (staff == SheetStaff.Treble ? TrebleBottomLine : BassBottomLine);
    }

    private static SheetNoteHead CreateHead(PianoNote note, SheetStaff staff)
    {
        var spelling = PitchSpelling.FromNoteNumber(note.NoteNumber);
        return new SheetNoteHead
        {
            Note = note,
            Staff = staff,
            Step = spelling.Step,
            Octave = spelling.Octave,
            IsSharp = spelling.Alter != 0,
            StaffPosition = StaffPosition(note.NoteNumber, staff)
        };
    }

    private static int ToDivision(double seconds) =>
        (int)Math.Round(Math.Max(0, seconds) / DivisionSeconds);
}