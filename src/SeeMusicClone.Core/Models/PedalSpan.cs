namespace SeeMusicClone.Core.Models;

/// <summary>
/// A stretch of time when the sustain pedal is held down, in seconds. While it is down, released
/// keys keep ringing, which is how most piano music is played; without it the synthesized piano
/// stops every note as soon as its key lifts and sounds tapped.
/// </summary>
public sealed record PedalSpan(double StartTimeSeconds, double EndTimeSeconds)
{
    public double DurationSeconds => EndTimeSeconds - StartTimeSeconds;

    /// <summary>Sorted spans with overlapping or touching ones joined and empty ones dropped.</summary>
    public static IReadOnlyList<PedalSpan> Normalize(IEnumerable<PedalSpan> spans)
    {
        var result = new List<PedalSpan>();
        foreach (var span in spans.Where(s => s.EndTimeSeconds > s.StartTimeSeconds).OrderBy(s => s.StartTimeSeconds))
        {
            if (result.Count > 0 && span.StartTimeSeconds <= result[^1].EndTimeSeconds)
            {
                var last = result[^1];
                result[^1] = last with { EndTimeSeconds = Math.Max(last.EndTimeSeconds, span.EndTimeSeconds) };
            }
            else
            {
                result.Add(span);
            }
        }

        return result;
    }
}
