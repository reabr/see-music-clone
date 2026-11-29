using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Shared note layout rules for the live view and video export.
/// </summary>
public static class NoteRenderStyle
{
    public const double MinSameKeyGapPixels = 6.0;

    public static Dictionary<PianoNote, double> BuildNextSameKeyStartTimes(IReadOnlyList<PianoNote> notes)
    {
        var nextStartTimes = new Dictionary<PianoNote, double>();

        foreach (var group in notes.GroupBy(n => n.NoteNumber))
        {
            var sameKeyNotes = group.OrderBy(n => n.StartTimeSeconds).ToArray();
            for (int i = 0; i < sameKeyNotes.Length - 1; i++)
                nextStartTimes[sameKeyNotes[i]] = sameKeyNotes[i + 1].StartTimeSeconds;
        }

        return nextStartTimes;
    }

    public static double GetSameKeyGapTrim(
        PianoNote note,
        IReadOnlyDictionary<PianoNote, double> nextSameKeyStartTimes,
        double noteSpeed,
        double fullHeightPx)
    {
        if (!nextSameKeyStartTimes.TryGetValue(note, out double nextStartTime))
            return 0;

        double existingGapPx = (nextStartTime - note.EndTimeSeconds) * noteSpeed;
        double trimPx = MinSameKeyGapPixels - existingGapPx;
        if (trimPx <= 0)
            return 0;

        return Math.Min(trimPx, Math.Max(0, fullHeightPx - 1));
    }
}
