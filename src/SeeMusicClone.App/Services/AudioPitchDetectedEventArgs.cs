using SeeMusicClone.Core.Audio;

namespace SeeMusicClone.App.Services;

public sealed class AudioPitchDetectedEventArgs : EventArgs
{
    public AudioPitchDetectedEventArgs(
        PitchDetectionResult? pitch,
        double inputLevel,
        bool isOnset,
        TimeSpan inputLatency)
    {
        Pitch = pitch;
        InputLevel = Math.Clamp(inputLevel, 0.0, 1.0);
        IsOnset = isOnset;
        InputLatency = inputLatency;
    }

    public PitchDetectionResult? Pitch { get; }

    public double InputLevel { get; }

    public bool IsOnset { get; }

    public TimeSpan InputLatency { get; }
}
