namespace SeeMusicClone.Core.Practice;

/// <summary>
/// An A-B section of the song to repeat while practising. A and B are set from the playback
/// position; moving A past B drops B, and B must come after A.
/// </summary>
public sealed class PracticeLoop
{
    public double? StartSeconds { get; private set; }
    public double? EndSeconds { get; private set; }

    /// <summary>Whether looping is switched on. It only does anything once A and B are both set.</summary>
    public bool IsEnabled { get; set; }

    public bool IsRangeSet => StartSeconds.HasValue && EndSeconds.HasValue;

    public bool IsActive => IsEnabled && IsRangeSet;

    public void SetStart(double seconds)
    {
        StartSeconds = Math.Max(0, seconds);
        if (EndSeconds.HasValue && EndSeconds.Value <= StartSeconds.Value)
            EndSeconds = null;
    }

    /// <summary>Sets B. Returns false (and changes nothing) when B is not after A.</summary>
    public bool SetEnd(double seconds)
    {
        var end = Math.Max(0, seconds);
        var start = StartSeconds ?? 0;
        if (end <= start)
            return false;

        StartSeconds = start;
        EndSeconds = end;
        return true;
    }

    public void Clear()
    {
        StartSeconds = null;
        EndSeconds = null;
    }

    public bool Contains(double timeSeconds) =>
        IsRangeSet && timeSeconds >= StartSeconds!.Value && timeSeconds < EndSeconds!.Value;

    /// <summary>True when playback has reached B and should jump back to A.</summary>
    public bool ReachedEnd(double currentTimeSeconds) =>
        IsActive && currentTimeSeconds >= EndSeconds!.Value;
}
