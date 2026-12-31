using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>Accidental sign printed beside a note head; None when the key signature already covers the note.</summary>
public enum NoteAccidental
{
    None,
    Sharp,
    Flat,
    Natural
}

/// <summary>
/// The key signature of a score and the note spelling that follows from it. The key is detected from
/// the notes with the Krumhansl-Schmuckler key profiles (major and minor); minor keys use the
/// signature of their relative major. Sharp keys spell the black keys with sharps (C#, F# ...),
/// flat keys with flats (Db, Bb ...); a note whose accidental is part of the signature gets no sign.
/// </summary>
public sealed class KeySignature
{
    // Letter steps raised in sharp order (F C G D A E B) and lowered in flat order (B E A D G C F).
    private static readonly int[] SharpSteps = { 3, 0, 4, 1, 5, 2, 6 };
    private static readonly int[] FlatSteps = { 6, 2, 5, 1, 4, 0, 3 };

    // Major key for each tonic pitch class; Db (5 flats) stands in for C# and F# (6 sharps) for Gb.
    private static readonly (string Tonic, int Sharps, int Flats)[] MajorByTonic =
    {
        ("C", 0, 0), ("Db", 0, 5), ("D", 2, 0), ("Eb", 0, 3), ("E", 4, 0), ("F", 0, 1),
        ("F#", 6, 0), ("G", 1, 0), ("Ab", 0, 4), ("A", 3, 0), ("Bb", 0, 2), ("B", 5, 0)
    };

    // Krumhansl-Schmuckler probe-tone ratings, starting on the tonic.
    private static readonly double[] MajorProfile =
        { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 };
    private static readonly double[] MinorProfile =
        { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };

    private KeySignature(string tonicName, int sharps, int flats)
    {
        TonicName = tonicName;
        Sharps = sharps;
        Flats = flats;
    }

    /// <summary>C major: no accidentals in the signature.</summary>
    public static KeySignature CMajor { get; } = new("C", 0, 0);

    /// <summary>Name of the major key whose signature this is, e.g. "G", "Bb", "C".</summary>
    public string TonicName { get; }

    public int Sharps { get; }

    public int Flats { get; }

    /// <summary>Name of the key, e.g. "G major".</summary>
    public string Name => $"{TonicName} major";

    /// <summary>Number of accidentals printed after the clef (sharps or flats, never both).</summary>
    public int AccidentalCount => Sharps + Flats;

    public bool IsFlatKey => Flats > 0;

    /// <summary>The letter steps that carry the signature's accidentals, in print order (F C G D A E B or B E A D G C F).</summary>
    public IReadOnlyList<int> AlteredSteps =>
        IsFlatKey ? FlatSteps.Take(Flats).ToArray() : SharpSteps.Take(Sharps).ToArray();

    /// <summary>The sign the signature puts on a letter: +1 sharp, -1 flat, 0 none.</summary>
    public int AlterOf(int step)
    {
        int count = AccidentalCount;
        if (count == 0)
            return 0;

        int sign = IsFlatKey ? -1 : 1;
        var order = IsFlatKey ? FlatSteps : SharpSteps;
        for (int i = 0; i < count; i++)
        {
            if (order[i] == step)
                return sign;
        }
        return 0;
    }

    /// <summary>
    /// Spells a MIDI note number for this key: white keys as themselves, and the black keys as
    /// flats in a flat key (Bb, Eb, Ab, Db, Gb) or as sharps in a sharp key (C#, D#, F#, G#, A#).
    /// </summary>
    public PitchSpelling Spell(int noteNumber)
    {
        var sharp = PitchSpelling.FromNoteNumber(noteNumber);
        if (sharp.Alter == 0 || !IsFlatKey)
            return sharp;

        int flatStep = (sharp.Step + 1) % PitchSpelling.StepsPerOctave;
        return new PitchSpelling(flatStep, sharp.Octave, -1);
    }

    /// <summary>The sign to print beside a spelled note: none when the signature already covers it.</summary>
    public NoteAccidental AccidentalFor(PitchSpelling spelling) => AccidentalFor(spelling, AlterOf(spelling.Step));

    /// <summary>
    /// The sign to print beside a spelled note when <paramref name="activeAlter"/> is the alteration
    /// already in force for its pitch: the key signature's, or an earlier accidental for the same
    /// letter and octave in the same measure on the same staff.
    /// </summary>
    public NoteAccidental AccidentalFor(PitchSpelling spelling, int activeAlter)
    {
        if (spelling.Alter == activeAlter)
            return NoteAccidental.None;

        return spelling.Alter switch
        {
            > 0 => NoteAccidental.Sharp,
            < 0 => NoteAccidental.Flat,
            _ => NoteAccidental.Natural
        };
    }

    /// <summary>Detects the key from the song's notes; no notes means C major.</summary>
    public static KeySignature Detect(IEnumerable<PianoNote> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var histogram = new double[12];
        foreach (var note in notes)
            histogram[((note.NoteNumber % 12) + 12) % 12] += Math.Max(0.05, note.DurationSeconds);

        if (histogram.Sum() <= 0)
            return CMajor;

        double best = double.NegativeInfinity;
        int bestTonic = 0;
        for (int tonic = 0; tonic < 12; tonic++)
        {
            double major = Correlation(histogram, MajorProfile, tonic);
            if (major > best)
            {
                best = major;
                bestTonic = tonic;
            }

            double minor = Correlation(histogram, MinorProfile, tonic);
            if (minor > best)
            {
                best = minor;
                bestTonic = (tonic + 3) % 12; // relative major shares the signature
            }
        }

        var (name, sharps, flats) = MajorByTonic[bestTonic];
        return new KeySignature(name, sharps, flats);
    }

    // Pearson correlation of the pitch-class histogram against a profile starting on the tonic.
    private static double Correlation(double[] histogram, double[] profile, int tonic)
    {
        const int n = 12;
        double sumX = 0, sumY = 0, sumXY = 0, sumXX = 0, sumYY = 0;
        for (int i = 0; i < n; i++)
        {
            double x = histogram[(tonic + i) % n];
            double y = profile[i];
            sumX += x;
            sumY += y;
            sumXY += x * y;
            sumXX += x * x;
            sumYY += y * y;
        }

        double covariance = sumXY - sumX * sumY / n;
        double varianceX = sumXX - sumX * sumX / n;
        double varianceY = sumYY - sumY * sumY / n;
        return varianceX <= 0 || varianceY <= 0 ? 0 : covariance / Math.Sqrt(varianceX * varianceY);
    }
}
