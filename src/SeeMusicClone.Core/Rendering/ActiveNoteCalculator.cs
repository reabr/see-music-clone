using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

public static class ActiveNoteCalculator
{
    private const double PressInSeconds = 0.045;
    private const double ReleaseSeconds = 0.18;
    private const double StaccatoFlashSeconds = 0.08;
    private const double StaccatoPressAmount = 0.82;

    public static HashSet<int> GetActiveNotes(
        IReadOnlyList<PianoNote> notes,
        double currentTimeSeconds,
        double noteSpeedPixelsPerSecond,
        double fallAreaHeight)
    {
        var active = new HashSet<int>();
        foreach (var note in notes)
            if (currentTimeSeconds >= note.StartTimeSeconds && currentTimeSeconds <= note.EndTimeSeconds)
                active.Add(note.NoteNumber);

        return active;
    }

    public static IReadOnlyDictionary<int, ActiveKeyState> GetActiveKeyStates(
        IReadOnlyList<PianoNote> notes,
        double currentTimeSeconds)
    {
        var states = new Dictionary<int, ActiveKeyState>();

        foreach (var note in notes)
        {
            var state = CreateState(note, currentTimeSeconds);
            if (state == null)
                continue;

            if (!states.TryGetValue(note.NoteNumber, out var existing) ||
                state.PressAmount > existing.PressAmount ||
                state.GlowAmount > existing.GlowAmount)
            {
                states[note.NoteNumber] = state;
            }
        }

        return states;
    }

    private static ActiveKeyState? CreateState(PianoNote note, double currentTimeSeconds)
    {
        if (currentTimeSeconds < note.StartTimeSeconds)
            return null;

        double pressAmount;
        double glowAmount;

        if (currentTimeSeconds <= note.EndTimeSeconds)
        {
            pressAmount = GetPressAmountDuringNote(note, currentTimeSeconds);
            glowAmount = Math.Max(pressAmount, 0.72);
        }
        else
        {
            var releaseProgress = (currentTimeSeconds - note.EndTimeSeconds) / ReleaseSeconds;
            if (releaseProgress >= 1.0)
                return null;

            var releaseAmount = 1.0 - EaseOutCubic(Math.Clamp(releaseProgress, 0.0, 1.0));
            var peakPressAmount = GetPressAmountDuringNote(note, note.EndTimeSeconds);
            pressAmount = peakPressAmount * releaseAmount;
            glowAmount = peakPressAmount * releaseAmount;
        }

        return new ActiveKeyState
        {
            NoteNumber = note.NoteNumber,
            IsRightHand = note.NoteNumber >= NoteColorPalette.HandSplitNoteNumber,
            PressAmount = Math.Clamp(pressAmount, 0.0, 1.0),
            GlowAmount = Math.Clamp(glowAmount, 0.0, 1.0)
        };
    }

    private static double GetPressAmountDuringNote(PianoNote note, double currentTimeSeconds)
    {
        if (note.DurationSeconds <= StaccatoFlashSeconds)
            return StaccatoPressAmount;

        var attackProgress = (currentTimeSeconds - note.StartTimeSeconds) / PressInSeconds;
        return EaseInCubic(Math.Clamp(attackProgress, 0.0, 1.0));
    }

    private static double EaseInCubic(double value) => value * value * value;

    private static double EaseOutCubic(double value)
    {
        var inverse = 1.0 - value;
        return 1.0 - inverse * inverse * inverse;
    }
}
