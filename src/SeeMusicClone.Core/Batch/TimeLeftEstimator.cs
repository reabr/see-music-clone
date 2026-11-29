namespace SeeMusicClone.Core.Batch;

/// <summary>
/// Estimates the time left from progress reports. The clock starts at the first report, not at
/// the start of the job, so one-off setup (decoding the file, loading a model) does not inflate
/// the estimate: only the steady work between reports is extrapolated.
/// </summary>
public sealed class TimeLeftEstimator
{
    private double? _firstFraction;
    private double _firstSeconds;

    /// <summary>
    /// Records a report and returns the seconds left, or null until there is enough to go on
    /// (at least 2% more work done and one second elapsed since the first report).
    /// </summary>
    public double? Report(double fractionComplete, double elapsedSeconds)
    {
        if (fractionComplete >= 1.0)
            return 0;

        if (_firstFraction is not { } startFraction)
        {
            _firstFraction = fractionComplete;
            _firstSeconds = elapsedSeconds;
            return null;
        }

        double done = fractionComplete - startFraction;
        double seconds = elapsedSeconds - _firstSeconds;
        if (done < 0.02 || seconds < 1.0)
            return null;

        return seconds * (1.0 - fractionComplete) / done;
    }
}
