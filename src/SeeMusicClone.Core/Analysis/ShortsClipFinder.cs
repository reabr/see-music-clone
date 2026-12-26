using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Analysis;

/// <summary>A section of a song to export: start time and length in seconds.</summary>
public sealed record ShortsClip(double StartSeconds, double DurationSeconds)
{
    public double EndSeconds => StartSeconds + DurationSeconds;
}

/// <summary>
/// Picks the most interesting section of a song for a short video (Shorts, Reels, TikTok).
/// Favours dense, chordal playing with both hands, notes covering the section (not long
/// silences), and starts a second before the first note so it has room to fall in.
/// </summary>
public static class ShortsClipFinder
{
    /// <summary>How far before the first note of a candidate section the clip starts.</summary>
    public const double LeadInSeconds = 1.0;

    /// <summary>Notes starting within this many seconds of each other count as one chord.</summary>
    private const double OnsetGroupSeconds = 0.05;

    public static ShortsClip Find(MidiSong song, double targetSeconds)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (double.IsNaN(targetSeconds) || targetSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetSeconds), "Clip length must be positive.");

        double duration = Math.Max(song.DurationSeconds, song.Notes.Count > 0 ? song.Notes.Max(n => n.EndTimeSeconds) : 0);
        if (duration <= 0)
            return new ShortsClip(0, 0);
        if (duration <= targetSeconds)
            return new ShortsClip(0, duration);

        var notes = song.Notes.OrderBy(n => n.StartTimeSeconds).ToList();
        if (notes.Count == 0)
            return new ShortsClip(0, targetSeconds);

        var groups = BuildOnsetGroups(notes);
        var starts = CandidateStarts(groups, duration, targetSeconds);

        double bestStart = 0;
        double bestScore = double.NegativeInfinity;
        foreach (double start in starts)
        {
            double score = Score(notes, groups, start, targetSeconds, duration);
            // Strictly greater keeps the earliest section when two score the same.
            if (score > bestScore + 1e-9)
            {
                bestScore = score;
                bestStart = start;
            }
        }

        bestStart = Math.Clamp(bestStart, 0, Math.Max(0, duration - targetSeconds));
        double clipLength = Math.Min(targetSeconds, duration - bestStart);
        return new ShortsClip(bestStart, clipLength);
    }

    private sealed class OnsetGroup
    {
        public double Time { get; init; }
        public int NoteCount { get; set; }
        public bool HasRight { get; set; }
        public bool HasLeft { get; set; }
        public double VelocitySum { get; set; }
    }

    private static List<OnsetGroup> BuildOnsetGroups(List<PianoNote> notes)
    {
        var groups = new List<OnsetGroup>();
        foreach (var note in notes)
        {
            OnsetGroup? last = groups.Count > 0 ? groups[^1] : null;
            if (last == null || note.StartTimeSeconds - last.Time > OnsetGroupSeconds)
            {
                last = new OnsetGroup { Time = note.StartTimeSeconds };
                groups.Add(last);
            }

            last.NoteCount++;
            last.VelocitySum += note.Velocity;
            if (note.IsRightHand) last.HasRight = true;
            else last.HasLeft = true;
        }

        return groups;
    }

    private static List<double> CandidateStarts(List<OnsetGroup> groups, double duration, double targetSeconds)
    {
        var starts = new List<double> { 0 };
        foreach (var group in groups)
        {
            double start = Math.Max(0, group.Time - LeadInSeconds);
            // A section near the end keeps the full length by moving back from the end.
            if (start + targetSeconds > duration)
                start = Math.Max(0, duration - targetSeconds);

            if (starts.All(s => Math.Abs(s - start) > 0.25))
                starts.Add(start);
        }

        return starts;
    }

    private static double Score(List<PianoNote> notes, List<OnsetGroup> groups, double start, double targetSeconds, double duration)
    {
        double end = Math.Min(duration, start + targetSeconds);
        double length = end - start;
        if (length <= 0)
            return double.NegativeInfinity;

        double weightedOnsets = 0;
        double velocitySum = 0;
        int groupCount = 0;
        int rightGroups = 0;
        int leftGroups = 0;
        double firstGroupTime = double.NaN;
        double lastGroupTime = double.NaN;
        double maxGap = 0;

        foreach (var group in groups)
        {
            if (group.Time < start) continue;
            if (group.Time >= end) break;
            if (double.IsNaN(firstGroupTime))
            {
                firstGroupTime = group.Time;
                maxGap = group.Time - start;
            }
            else
            {
                maxGap = Math.Max(maxGap, group.Time - lastGroupTime);
            }
            lastGroupTime = group.Time;

            // A chord counts more than a single note, but with diminishing returns.
            weightedOnsets += 1.0 + 0.6 * Math.Min(group.NoteCount - 1, 4);
            velocitySum += group.VelocitySum / group.NoteCount;
            groupCount++;
            if (group.HasRight) rightGroups++;
            if (group.HasLeft) leftGroups++;
        }

        if (groupCount == 0)
            return double.NegativeInfinity;

        maxGap = Math.Max(maxGap, end - lastGroupTime);

        double density = weightedOnsets / length;
        double coverage = CoveredFraction(notes, start, end);
        double averageVelocity = velocitySum / groupCount / 127.0;
        double handBalance = 1.0 - Math.Abs(rightGroups - leftGroups) / (double)(rightGroups + leftGroups);
        double gapPenalty = Math.Max(0, maxGap - 1.5) * 0.25;

        return density + 1.2 * coverage + 0.4 * averageVelocity + 0.25 * handBalance - gapPenalty;
    }

    /// <summary>Fraction of the section during which at least one note is sounding.</summary>
    private static double CoveredFraction(List<PianoNote> notes, double start, double end)
    {
        double covered = 0;
        double currentStart = double.NaN;
        double currentEnd = double.NaN;

        foreach (var note in notes)
        {
            if (note.StartTimeSeconds >= end) break;
            double s = Math.Max(start, note.StartTimeSeconds);
            double e = Math.Min(end, note.EndTimeSeconds);
            if (e <= s) continue;

            if (double.IsNaN(currentStart))
            {
                currentStart = s;
                currentEnd = e;
            }
            else if (s > currentEnd)
            {
                covered += currentEnd - currentStart;
                currentStart = s;
                currentEnd = e;
            }
            else
            {
                currentEnd = Math.Max(currentEnd, e);
            }
        }

        if (!double.IsNaN(currentStart))
            covered += currentEnd - currentStart;

        return Math.Clamp(covered / (end - start), 0, 1);
    }
}
