namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// A dense time x pitch activation grid, stored flat because the note builder scans it hard.
/// Pitch index 0 is MIDI note 21 (A0); there are 88 pitch columns.
/// </summary>
public sealed class PitchActivationMap
{
    private readonly float[] _values;

    public PitchActivationMap(int frameCount, int pitchCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pitchCount);

        FrameCount = frameCount;
        PitchCount = pitchCount;
        _values = new float[frameCount * pitchCount];
    }

    private PitchActivationMap(int frameCount, int pitchCount, float[] values)
    {
        FrameCount = frameCount;
        PitchCount = pitchCount;
        _values = values;
    }

    public int FrameCount { get; }

    public int PitchCount { get; }

    public float this[int frame, int pitch]
    {
        get => _values[frame * PitchCount + pitch];
        set => _values[frame * PitchCount + pitch] = value;
    }

    public Span<float> AsSpan() => _values;

    public PitchActivationMap Clone() => new(FrameCount, PitchCount, _values.AsSpan().ToArray());

    public float Max()
    {
        var max = 0.0f;
        for (var i = 0; i < _values.Length; i++)
        {
            if (_values[i] > max)
                max = _values[i];
        }

        return max;
    }
}
