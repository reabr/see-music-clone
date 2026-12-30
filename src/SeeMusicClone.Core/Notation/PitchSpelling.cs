using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Spells a MIDI note number as a letter name, octave and accidental (sharps), the same
/// spelling the MusicXML export writes: C, C#, D ... B.
/// </summary>
public readonly record struct PitchSpelling(int Step, int Octave, int Alter)
{
    private static readonly (int Step, int Alter)[] ByPitchClass =
    {
        (0, 0), (0, 1), (1, 0), (1, 1), (2, 0), (3, 0),
        (3, 1), (4, 0), (4, 1), (5, 0), (5, 1), (6, 0)
    };

    /// <summary>Diatonic steps per octave: C D E F G A B.</summary>
    public const int StepsPerOctave = 7;

    public static PitchSpelling FromNoteNumber(int noteNumber)
    {
        var (step, alter) = ByPitchClass[((noteNumber % 12) + 12) % 12];
        return new PitchSpelling(step, noteNumber / 12 - 1, alter);
    }

    /// <summary>Letter name without accidental: "C" ... "B".</summary>
    public string LetterName => LetterAt(Step);

    /// <summary>Absolute diatonic position: C0 is 0, D0 is 1 ... B0 is 6, C1 is 7.</summary>
    public int DiatonicNumber => Octave * StepsPerOctave + Step;

    public static string LetterAt(int step) => "CDEFGAB"[step].ToString();

    public static bool IsSharp(int noteNumber) => FromNoteNumber(noteNumber).Alter != 0;
}