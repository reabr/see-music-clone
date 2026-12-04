namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// Which background picture shows at a given time when a video has several: each picture stays
/// for <c>slideSeconds</c>, then cross-fades into the next one. The last picture stays to the end.
/// </summary>
public static class BackgroundSlideshow
{
    /// <summary>Longest cross-fade between two pictures.</summary>
    public const double MaxFadeSeconds = 1.5;

    /// <summary>
    /// Seconds each of <paramref name="pictureCount"/> pictures stays so the pictures share the
    /// song evenly and each shows once.
    /// </summary>
    public static double GetSlideSeconds(double songSeconds, int pictureCount) =>
        pictureCount <= 1 ? double.PositiveInfinity : Math.Max(1.0, songSeconds) / pictureCount;

    /// <summary>
    /// The picture shown at <paramref name="timeSeconds"/>, the next one fading in, and how far that
    /// fade is (0 = only <c>Current</c>, 1 = only <c>Next</c>).
    /// </summary>
    public static (int Current, int Next, float Blend) GetSlide(double timeSeconds, int pictureCount, double slideSeconds)
    {
        if (pictureCount <= 1 || double.IsInfinity(slideSeconds) || slideSeconds <= 0)
            return (0, 0, 0f);

        int current = (int)Math.Clamp(Math.Floor(Math.Max(0, timeSeconds) / slideSeconds), 0, pictureCount - 1);
        if (current == pictureCount - 1)
            return (current, current, 0f);

        double fade = Math.Min(MaxFadeSeconds, slideSeconds * 0.5);
        double fadeStart = (current + 1) * slideSeconds - fade;
        if (timeSeconds <= fadeStart)
            return (current, current, 0f);

        double x = Math.Clamp((timeSeconds - fadeStart) / fade, 0, 1);
        float eased = (float)(x * x * (3 - 2 * x)); // smoothstep: gentle start and end
        return (current, current + 1, eased);
    }
}
