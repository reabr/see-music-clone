using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Analysis;

/// <summary>A chord heard from <see cref="StartSeconds"/> until <see cref="EndSeconds"/>.</summary>
public sealed record ChordSpan(double StartSeconds, double EndSeconds, string Name);

/// <summary>
/// Names the chords of a song from its notes, for on-screen chord labels. Every
/// <see cref="StepSeconds"/> it collects the pitch classes sounding in a short window, weighted by
/// how long they sound there (so broken chords and pedalled bass count) and more for notes struck
/// inside the window than for ones held over from before (so changes are caught on time). It
/// matches them against chord shapes in all 12 keys, takes a majority vote over neighbouring
/// steps, folds away short flickers and joins equal neighbours.
/// </summary>
public static class ChordDetector
{
    public const double StepSeconds = 0.25;
    private const double WindowSeconds = 1.0;

    // Notes still ringing from before the window count this much (pedal, held chords).
    private const double HeldOverWeight = 0.35;

    // A chord made only of its neighbours' notes and no longer than this is a blend between them.
    private const double MaximumBlendSeconds = 1.0;

    // Chords shorter than this are folded into the one before (passing harmony, flicker).
    private const double MinimumChordSeconds = 0.6;

    // A chord stays on screen across a gap without one up to this long.
    private const double MaximumBridgedGapSeconds = 1.5;

    // Below this score the notes do not spell a clear chord (single melody line, clusters...).
    private const double MinimumScore = 0.55;

    // Weight of notes outside the chord: they count against it.
    private const double ForeignTonePenalty = 0.7;

    // The lowest note being the root confirms the chord (and decides C vs Am-like ties).
    private const double RootInBassBonus = 0.12;

    private static readonly string[] NoteNames = { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };

    // Suffix, intervals above the root, and a small cost so plain triads win unless the extra
    // tone is clearly there.
    private static readonly (string Suffix, int[] Intervals, double Cost)[] Shapes =
    {
        ("", new[] { 0, 4, 7 }, 0.00),
        ("m", new[] { 0, 3, 7 }, 0.01),
        ("7", new[] { 0, 4, 7, 10 }, 0.06),
        ("maj7", new[] { 0, 4, 7, 11 }, 0.06),
        ("m7", new[] { 0, 3, 7, 10 }, 0.06),
        ("dim", new[] { 0, 3, 6 }, 0.08),
        ("sus4", new[] { 0, 5, 7 }, 0.08),
        ("sus2", new[] { 0, 2, 7 }, 0.10),
    };

    public static IReadOnlyList<ChordSpan> Detect(IReadOnlyList<PianoNote> notes)
    {
        if (notes.Count == 0)
            return Array.Empty<ChordSpan>();

        double songStart = notes.Min(n => n.StartTimeSeconds);
        double songEnd = notes.Max(n => n.EndTimeSeconds);
        var sorted = notes.OrderBy(n => n.StartTimeSeconds).ToArray();

        var steps = new List<(double Time, string? Name)>();
        var tonesByName = new Dictionary<string, int>();
        for (double t = songStart; t < songEnd; t += StepSeconds)
        {
            var match = Match(sorted, t, t + WindowSeconds);
            if (match is { } m) tonesByName[m.Name] = m.Tones;
            steps.Add((t, match?.Name));
        }
        steps = Smooth(steps);

        // Runs of the same name become spans.
        var spans = new List<ChordSpan>();
        for (int i = 0; i < steps.Count;)
        {
            int j = i;
            while (j + 1 < steps.Count && steps[j + 1].Name == steps[i].Name) j++;
            double end = j + 1 < steps.Count ? steps[j + 1].Time : songEnd;
            if (steps[i].Name is { } name)
                spans.Add(new ChordSpan(steps[i].Time, end, name));
            i = j + 1;
        }

        RemoveBlends(spans, tonesByName);

        // Fold short chords into the one before, bridge short gaps, and join equal neighbours.
        var result = new List<ChordSpan>();
        foreach (var span in spans)
        {
            bool isShort = span.EndSeconds - span.StartSeconds < MinimumChordSeconds;
            bool touchesPrevious = result.Count > 0 && span.StartSeconds - result[^1].EndSeconds <= MaximumBridgedGapSeconds;
            if (touchesPrevious && (result[^1].Name == span.Name || isShort))
            {
                result[^1] = result[^1] with { EndSeconds = span.EndSeconds };
                continue;
            }
            if (isShort)
                continue;
            if (touchesPrevious)
                result[^1] = result[^1] with { EndSeconds = span.StartSeconds };
            result.Add(span);
        }

        return result;
    }

    /// <summary>
    /// Where one chord changes to the next, the window briefly hears both, which can spell a third
    /// chord (Am then F gives Fmaj7). A short chord whose notes all belong to its two neighbours
    /// is such a blend: the chord before keeps its place until the blend ends.
    /// </summary>
    private static void RemoveBlends(List<ChordSpan> spans, Dictionary<string, int> tonesByName)
    {
        for (int i = 1; i + 1 < spans.Count; i++)
        {
            var (before, blend, after) = (spans[i - 1], spans[i], spans[i + 1]);
            bool touching = Math.Abs(before.EndSeconds - blend.StartSeconds) < 1e-6 &&
                            Math.Abs(blend.EndSeconds - after.StartSeconds) < 1e-6;
            if (!touching || blend.EndSeconds - blend.StartSeconds > MaximumBlendSeconds)
                continue;

            int neighbours = tonesByName[before.Name] | tonesByName[after.Name];
            if ((tonesByName[blend.Name] & ~neighbours) != 0)
                continue;

            spans[i - 1] = before with { EndSeconds = blend.EndSeconds };
            spans.RemoveAt(i);
            i--;
        }
    }

    /// <summary>
    /// Majority vote over each step and its two neighbours on either side, so one odd window
    /// (a passing note, a pedal change) does not break a chord into flickering pieces.
    /// </summary>
    private static List<(double Time, string? Name)> Smooth(List<(double Time, string? Name)> steps)
    {
        const int radius = 2;
        var smoothed = new List<(double Time, string? Name)>(steps.Count);
        for (int i = 0; i < steps.Count; i++)
        {
            var votes = new Dictionary<string, int>();
            for (int k = Math.Max(0, i - radius); k <= Math.Min(steps.Count - 1, i + radius); k++)
                if (steps[k].Name is { } name)
                    votes[name] = votes.GetValueOrDefault(name) + 1;

            string? winner = steps[i].Name;
            int best = winner != null ? votes.GetValueOrDefault(winner) : 0;
            foreach (var (name, count) in votes)
                if (count > best) { winner = name; best = count; }
            smoothed.Add((steps[i].Time, best >= 2 ? winner : steps[i].Name));
        }
        return smoothed;
    }

    /// <summary>The chord at <paramref name="timeSeconds"/>, or null between chords.</summary>
    public static ChordSpan? At(IReadOnlyList<ChordSpan> chords, double timeSeconds)
    {
        foreach (var chord in chords)
            if (timeSeconds >= chord.StartSeconds && timeSeconds < chord.EndSeconds)
                return chord;
        return null;
    }

    /// <summary>The first chord starting after <paramref name="timeSeconds"/>, or null.</summary>
    public static ChordSpan? Next(IReadOnlyList<ChordSpan> chords, double timeSeconds)
    {
        foreach (var chord in chords)
            if (chord.StartSeconds > timeSeconds)
                return chord;
        return null;
    }

    /// <summary>Names the chord spelled by the notes sounding between the two times, or null.</summary>
    public static string? NameAt(IReadOnlyList<PianoNote> notesByStart, double from, double to) =>
        Match(notesByStart, from, to)?.Name;

    /// <summary>Best chord for the notes between the two times, with its pitch classes as a 12-bit mask.</summary>
    private static (string Name, int Tones)? Match(IReadOnlyList<PianoNote> notesByStart, double from, double to)
    {
        var chroma = new double[12];
        int lowestNote = int.MaxValue;
        double total = 0;

        foreach (var note in notesByStart)
        {
            if (note.StartTimeSeconds >= to) break;
            double overlap = Math.Min(to, note.EndTimeSeconds) - Math.Max(from, note.StartTimeSeconds);
            if (overlap <= 0) continue;

            double weight = overlap * (note.StartTimeSeconds >= from ? 1.0 : HeldOverWeight);
            chroma[note.NoteNumber % 12] += weight;
            total += weight;
            lowestNote = Math.Min(lowestNote, note.NoteNumber);
        }

        if (total <= 0)
            return null;
        for (int p = 0; p < 12; p++) chroma[p] /= total;

        // A chord needs at least three pitch classes with real weight, or a root and fifth.
        int strongClasses = chroma.Count(w => w >= 0.06);
        if (strongClasses < 2)
            return null;

        int bass = lowestNote % 12;
        string? bestName = null;
        int bestTones = 0;
        double bestScore = double.NegativeInfinity;

        foreach (var (suffix, intervals, cost) in Shapes)
        {
            for (int root = 0; root < 12; root++)
            {
                double inside = 0;
                foreach (var interval in intervals)
                    inside += chroma[(root + interval) % 12];
                double score = inside - ForeignTonePenalty * (1 - inside) - cost;

                // Every chord tone should actually be heard; a missing third or seventh is not that
                // chord. Only the fifth of a chord with a third may be left out, as pianists often do.
                bool hasThird = intervals.Contains(3) || intervals.Contains(4);
                bool allTonesHeard = intervals.All(iv => (iv == 7 && hasThird) || chroma[(root + iv) % 12] >= 0.04);
                if (!allTonesHeard) continue;
                if (bass == root) score += RootInBassBonus;

                if (score > bestScore + 1e-9)
                {
                    bestScore = score;
                    bestTones = intervals.Aggregate(0, (mask, iv) => mask | 1 << ((root + iv) % 12));
                    bestName = NoteNames[root] + suffix +
                        (bass != root && intervals.Any(iv => (root + iv) % 12 == bass) ? "/" + NoteNames[bass] : "");
                }
            }
        }

        return bestScore >= MinimumScore && bestName != null ? (bestName, bestTones) : null;
    }
}
