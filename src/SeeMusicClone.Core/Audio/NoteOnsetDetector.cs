namespace SeeMusicClone.Core.Audio;

public sealed class NoteOnsetDetector
{
    private readonly double _minimumRms;
    private readonly double _riseRatio;
    private readonly TimeSpan _debounceDuration;
    private readonly double _fastEnvelopeFactor;
    private readonly double _slowEnvelopeFactor;

    private double _fastEnvelope;
    private double _slowEnvelope;
    private DateTime _lastOnsetUtc = DateTime.MinValue;
    private bool _isArmed = true;

    public NoteOnsetDetector(
        double minimumRms = 0.018,
        double riseRatio = 1.65,
        TimeSpan? debounceDuration = null,
        double fastEnvelopeFactor = 0.55,
        double slowEnvelopeFactor = 0.08)
    {
        if (minimumRms < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumRms));
        if (riseRatio <= 1)
            throw new ArgumentOutOfRangeException(nameof(riseRatio));
        if (fastEnvelopeFactor is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(fastEnvelopeFactor));
        if (slowEnvelopeFactor is <= 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(slowEnvelopeFactor));

        _minimumRms = minimumRms;
        _riseRatio = riseRatio;
        _debounceDuration = debounceDuration ?? TimeSpan.FromMilliseconds(90);
        _fastEnvelopeFactor = fastEnvelopeFactor;
        _slowEnvelopeFactor = slowEnvelopeFactor;
    }

    public bool Update(IReadOnlyList<float> samples, DateTime timestampUtc)
    {
        var rms = CalculateRms(samples);
        var previousSlow = _slowEnvelope;

        _fastEnvelope = Blend(_fastEnvelope, rms, _fastEnvelopeFactor);
        _slowEnvelope = Blend(_slowEnvelope, rms, _slowEnvelopeFactor);

        if (!_isArmed && _fastEnvelope < _minimumRms * 0.75)
            _isArmed = true;

        var hasEnoughEnergy = _fastEnvelope >= _minimumRms;
        var roseQuickly = previousSlow <= 0.000001
            ? _fastEnvelope >= _minimumRms * _riseRatio
            : _fastEnvelope >= previousSlow * _riseRatio;
        var debounced = timestampUtc - _lastOnsetUtc >= _debounceDuration;

        if (!_isArmed || !hasEnoughEnergy || !roseQuickly || !debounced)
            return false;

        _lastOnsetUtc = timestampUtc;
        _isArmed = false;
        return true;
    }

    public void Reset()
    {
        _fastEnvelope = 0;
        _slowEnvelope = 0;
        _lastOnsetUtc = DateTime.MinValue;
        _isArmed = true;
    }

    private static double Blend(double current, double next, double factor)
    {
        return current * (1.0 - factor) + next * factor;
    }

    private static double CalculateRms(IReadOnlyList<float> samples)
    {
        if (samples.Count == 0)
            return 0;

        var sum = 0.0;
        for (var i = 0; i < samples.Count; i++)
            sum += samples[i] * samples[i];

        return Math.Sqrt(sum / samples.Count);
    }
}
