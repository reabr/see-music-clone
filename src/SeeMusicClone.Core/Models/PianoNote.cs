namespace SeeMusicClone.Core.Models;

/// <summary>
/// A single note, flattened out of a MIDI file, in absolute seconds.
/// </summary>
public sealed class PianoNote
{
    /// <summary>MIDI note number, 0-127. Piano range used here is 21 (A0) - 108 (C8), 88 keys.</summary>
    public int NoteNumber { get; init; }

    public double StartTimeSeconds { get; init; }

    public double DurationSeconds { get; init; }

    public double EndTimeSeconds => StartTimeSeconds + DurationSeconds;

    public int Velocity { get; init; }

    public int Channel { get; init; }

    /// <summary>Hand that plays the note, from the score, the MIDI tracks, or <c>HandAssigner</c>.</summary>
    public Hand Hand { get; init; }

    /// <summary>Right hand if known; otherwise the classic split at middle C.</summary>
    public bool IsRightHand => Hand switch
    {
        Hand.Right => true,
        Hand.Left => false,
        _ => NoteNumber >= PianoLayoutHelper.MiddleC
    };

    public bool IsBlackKey => PianoLayoutHelper.IsBlackKey(NoteNumber);

    /// <summary>Same note with a different hand (notes are immutable).</summary>
    public PianoNote WithHand(Hand hand) => new()
    {
        NoteNumber = NoteNumber,
        StartTimeSeconds = StartTimeSeconds,
        DurationSeconds = DurationSeconds,
        Velocity = Velocity,
        Channel = Channel,
        Hand = hand
    };
}

/// <summary>Small static helper shared by layout/rendering code.</summary>
public static class PianoLayoutHelper
{
    private static readonly bool[] BlackKeyPattern =
    {
        false, true, false, true, false, false, true, false, true, false, true, false
    };

    private static readonly string[] NoteLetterNames =
    {
        "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"
    };

    private static readonly string[] SolfegeNames =
    {
        "Do", "Do#", "Re", "Re#", "Mi", "Fa", "Fa#", "Sol", "Sol#", "La", "La#", "Si"
    };

    public static bool IsBlackKey(int midiNoteNumber) => BlackKeyPattern[midiNoteNumber % 12];

    /// <summary>Letter name only (e.g. "C", "F#"), no octave — used for on-key labels.</summary>
    public static string GetNoteLetterName(int midiNoteNumber) => NoteLetterNames[midiNoteNumber % 12];

    /// <summary>Solfège name only (e.g. "Do", "Fa#"), fixed-do, no octave.</summary>
    public static string GetNoteSolfegeName(int midiNoteNumber) => SolfegeNames[midiNoteNumber % 12];

    /// <summary>The label for a key in the chosen style; empty for <see cref="NoteLabelStyle.None"/>.</summary>
    public static string GetNoteLabel(int midiNoteNumber, NoteLabelStyle style) => style switch
    {
        NoteLabelStyle.Letter => GetNoteLetterName(midiNoteNumber),
        NoteLabelStyle.Solfege => GetNoteSolfegeName(midiNoteNumber),
        _ => string.Empty
    };

    public const int MiddleC = 60;      // C4
    public const int LowestNote = 21;  // A0
    public const int HighestNote = 108; // C8
    public const int KeyCount = HighestNote - LowestNote + 1; // 88
}
