using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Shared note layout rules for the live view and video export.
/// </summary>
public static class NoteRenderStyle
{
    public const double MinSameKeyGapPixels = 6.0;

    /// <summary>Width of a falling note as a share of its key; the rest of the key stays open as a gap beside the note.</summary>
    public const double NoteWidthOfKey = 0.8;

    /// <summary>Width of a black-key note in tall frames, as a share of a white key, before <see cref="NoteWidthOfKey"/> is taken.</summary>
    public const double PortraitBlackNoteWidthOfWhiteKey = 0.8;

    /// <summary>
    /// Left edge and width of the note on a key: centred on the key and <see cref="NoteWidthOfKey"/>
    /// of its width, so neighbouring notes keep a gap. In tall frames (Shorts) the keys are narrow,
    /// so a black-key note is at least <see cref="PortraitBlackNoteWidthOfWhiteKey"/> of a white key
    /// wide before that share, so it reads as clearly as a white-key note.
    /// </summary>
    public static (double X, double Width) GetNoteColumn(
        double keyX,
        double keyWidth,
        bool isBlack,
        double whiteKeyWidth,
        bool tallFrame)
    {
        double column = isBlack && tallFrame
            ? Math.Max(keyWidth, whiteKeyWidth * PortraitBlackNoteWidthOfWhiteKey)
            : keyWidth;
        double width = column * NoteWidthOfKey;
        return (keyX + (keyWidth - width) / 2, width);
    }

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
