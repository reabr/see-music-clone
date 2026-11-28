namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>A note event while Transkun segments are decoded and joined (times in seconds).</summary>
public sealed class TranskunEvent
{
    public double Start { get; set; }
    public double End { get; set; }
    public int Pitch { get; init; }
    public int Velocity { get; init; }
    public bool HasOnset { get; init; }
    public bool HasOffset { get; set; }

    public override string ToString() => $"{Pitch} {Start:F3}-{End:F3} v{Velocity}";
}

/// <summary>
/// Pure C# port of Transkun's decoding (CRF/NeuralSemiCRFInterval.viterbiBackward and the
/// read-out in ModelTransformer.transcribeFrames / transcribe / Data.resolveOverlapping).
/// Kept free of the model so it can be unit tested.
/// </summary>
public static class TranskunDecoder
{
    /// <summary>
    /// Best set of non-overlapping intervals for one track. <paramref name="score"/> is [end, begin]
    /// (T × T); the diagonal scores single-frame notes and the skip score is zero (Transkun's
    /// noise score is always zero). Backtracking starts at <paramref name="forcedStart"/>, which
    /// is how a segment continues the previous one.
    /// </summary>
    public static List<(int Begin, int End)> DecodeTrack(ReadOnlySpan<float> score, int frameCount, int forcedStart)
    {
        int t = frameCount;
        if (score.Length != t * t) throw new ArgumentException("Score must be T x T.", nameof(score));

        var q = new float[t];
        var pointer = new int[t]; // pointer[p]: -1 = skip frame p, else end frame of the interval starting at p
        float last = score[(t - 1) * t + (t - 1)];
        q[t - 1] = last > 0 ? last : 0f;

        for (int p = t - 2; p >= 0; p--)
        {
            // Candidates in torch order: skip first, then intervals ending at p+1, p+2, ...
            // torch.max keeps the first maximum, so only a strictly larger value replaces it.
            float best = q[p + 1];
            int selection = -1;
            for (int e = p + 1; e < t; e++)
            {
                float v = q[e] + score[e * t + p];
                if (v > best)
                {
                    best = v;
                    selection = e;
                }
            }

            pointer[p] = selection;
            float diag = score[p * t + p];
            q[p] = best + (diag > 0 ? diag : 0f);
        }

        var result = new List<(int, int)>();
        int j = forcedStart;
        while (j < t - 1)
        {
            if (score[j * t + j] > 0) result.Add((j, j));

            int end = pointer[j];
            if (end < 0)
            {
                j++;
            }
            else
            {
                result.Add((j, end));
                j = end;
            }
        }

        if (last > 0) result.Add((t - 1, t - 1));
        return result;
    }

    /// <summary>Mean of a continuous Bernoulli distribution given its logit, as torch computes it.</summary>
    public static double ContinuousBernoulliMean(float logit)
    {
        const float eps = 1.1920929e-07f; // float32 machine epsilon, torch clamp_probs
        float p = 1f / (1f + MathF.Exp(-logit));
        p = Math.Clamp(p, eps, 1f - eps);

        bool outsideUnstable = p <= 0.499f || p > 0.501f;
        if (outsideUnstable)
            return p / (2.0 * p - 1.0) + 1.0 / (Math.Log(1.0 - p) - Math.Log(p));

        double x = p - 0.5;
        return 0.5 + (1.0 / 3.0 + 16.0 / 45.0 * x * x) * x;
    }

    /// <summary>Onset or offset shift in frames from the refinement logit, clamped to ±0.5.</summary>
    public static double TimingShift(float logit) =>
        Math.Clamp((ContinuousBernoulliMean(logit) - 0.5) / 0.99, -0.5, 0.5);

    /// <summary>
    /// Joins one segment's events (already shifted to song time) into the per-pitch event lists,
    /// as Transkun.transcribe does with mergeIncompleteEvent: a note cut at a segment edge is
    /// continued by the overlapping note of the next segment.
    /// </summary>
    public static void MergeSegment(Dictionary<int, List<TranskunEvent>> eventsByPitch, List<int> pitchOrder, IEnumerable<TranskunEvent> segmentEvents)
    {
        foreach (var e in segmentEvents)
        {
            if (!eventsByPitch.TryGetValue(e.Pitch, out var list))
            {
                list = new List<TranskunEvent>();
                eventsByPitch[e.Pitch] = list;
                pitchOrder.Add(e.Pitch);
            }

            if (list.Count > 0)
            {
                var lastEvent = list[^1];
                if (e.Start < lastEvent.End)
                {
                    if (e.HasOnset)
                    {
                        list[^1] = e;
                    }
                    else
                    {
                        lastEvent.HasOffset = e.HasOffset;
                        lastEvent.End = Math.Max(e.End, lastEvent.End);
                    }

                    continue;
                }
            }

            if (e.HasOnset) list.Add(e);
        }
    }

    /// <summary>Final clean-up: the last note of each pitch ends, cut-off notes go, overlaps are trimmed.</summary>
    public static List<TranskunEvent> Finish(Dictionary<int, List<TranskunEvent>> eventsByPitch, List<int> pitchOrder)
    {
        foreach (var list in eventsByPitch.Values)
            if (list.Count > 0) list[^1].HasOffset = true;

        var all = pitchOrder.SelectMany(p => eventsByPitch[p]).Where(e => e.HasOffset).ToList();
        return ResolveOverlapping(all);
    }

    /// <summary>Port of Data.resolveOverlapping: a note of the same pitch ends where the next one starts.</summary>
    public static List<TranskunEvent> ResolveOverlapping(List<TranskunEvent> events)
    {
        var sorted = events.OrderBy(e => e.Start).ThenBy(e => e.End).ThenBy(e => e.Pitch).ToList();
        var lastByPitch = new Dictionary<int, TranskunEvent>();
        foreach (var e in sorted)
        {
            if (lastByPitch.TryGetValue(e.Pitch, out var previous) && previous.End > e.Start)
                previous.End = e.Start;
            lastByPitch[e.Pitch] = e;
        }

        return sorted
            .Where(e => e.Start < e.End)
            .OrderBy(e => e.Start).ThenBy(e => e.End).ThenBy(e => e.Pitch)
            .ToList();
    }
}
