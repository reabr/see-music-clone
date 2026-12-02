using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

public readonly struct KeyRect
{
    public int NoteNumber { get; init; }
    public double X { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public bool IsBlack { get; init; }
}

/// <summary>
/// Computes pixel positions for the 88 keys (or a smaller range of them) given a total width. Both the
/// PianoKeyboardControl (live) and the FrameRenderer (batch/video) use this
/// so the falling notes always line up with the keys exactly.
/// </summary>
public static class PianoLayout
{
    // A fitted keyboard never shrinks below two octaves, so short melodies don't get huge keys.
    private const int MinimumFittedKeys = 24;

    public static List<KeyRect> Compute(
        double totalWidth,
        double whiteKeyHeight,
        double blackKeyHeightRatio = 0.62,
        int lowestNote = PianoLayoutHelper.LowestNote,
        int highestNote = PianoLayoutHelper.HighestNote)
    {
        var whiteKeys = new List<int>();
        for (int n = lowestNote; n <= highestNote; n++)
            if (!PianoLayoutHelper.IsBlackKey(n)) whiteKeys.Add(n);

        double whiteKeyWidth = totalWidth / whiteKeys.Count;
        var result = new List<KeyRect>(highestNote - lowestNote + 1);
        var whiteX = new Dictionary<int, double>();

        for (int i = 0; i < whiteKeys.Count; i++)
        {
            int note = whiteKeys[i];
            double x = i * whiteKeyWidth;
            whiteX[note] = x;
            result.Add(new KeyRect
            {
                NoteNumber = note,
                X = x,
                Width = whiteKeyWidth,
                Height = whiteKeyHeight,
                IsBlack = false
            });
        }

        double blackWidth = whiteKeyWidth * 0.62;
        for (int n = lowestNote; n <= highestNote; n++)
        {
            if (!PianoLayoutHelper.IsBlackKey(n)) continue;

            // Black key sits between the previous and next white key, offset toward the next one.
            int prevWhite = n - 1;
            while (PianoLayoutHelper.IsBlackKey(prevWhite)) prevWhite--;

            double baseX = whiteX.TryGetValue(prevWhite, out var px) ? px : 0;
            double x = baseX + whiteKeyWidth - blackWidth / 2;

            result.Add(new KeyRect
            {
                NoteNumber = n,
                X = x,
                Width = blackWidth,
                Height = whiteKeyHeight * blackKeyHeightRatio,
                IsBlack = true
            });
        }

        return result;
    }

    /// <summary>
    /// The smallest key range that holds every note plus one spare white key on each side,
    /// at least two octaves wide and clamped to the 88 keys. Both ends are white keys, so no
    /// half black key sits on the edge. No notes gives the full keyboard.
    /// </summary>
    public static (int Lowest, int Highest) GetFittedRange(IEnumerable<int> noteNumbers)
    {
        int min = int.MaxValue, max = int.MinValue;
        foreach (var n in noteNumbers)
        {
            if (n < PianoLayoutHelper.LowestNote || n > PianoLayoutHelper.HighestNote) continue;
            min = Math.Min(min, n);
            max = Math.Max(max, n);
        }

        if (min > max)
            return (PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote);

        // One white key of breathing room past the outermost notes.
        int low = PreviousWhiteKey(min);
        int high = NextWhiteKey(max);

        // Widen one white key at a time, alternating above and below, until two octaves are shown.
        bool addAbove = true;
        while (high - low + 1 < MinimumFittedKeys)
        {
            bool canAbove = high < PianoLayoutHelper.HighestNote;
            bool canBelow = low > PianoLayoutHelper.LowestNote;
            if (!canAbove && !canBelow) break;
            if (canAbove && (addAbove || !canBelow))
                high = NextWhiteKey(high);
            else
                low = PreviousWhiteKey(low);
            addAbove = !addAbove;
        }

        return (low, high);
    }

    // The white key below (or A0), skipping black keys.
    private static int PreviousWhiteKey(int note)
    {
        int n = note - 1;
        while (n > PianoLayoutHelper.LowestNote && PianoLayoutHelper.IsBlackKey(n)) n--;
        return Math.Max(PianoLayoutHelper.LowestNote, n);
    }

    // The white key above (or C8), skipping black keys.
    private static int NextWhiteKey(int note)
    {
        int n = note + 1;
        while (n < PianoLayoutHelper.HighestNote && PianoLayoutHelper.IsBlackKey(n)) n++;
        return Math.Min(PianoLayoutHelper.HighestNote, n);
    }
}
