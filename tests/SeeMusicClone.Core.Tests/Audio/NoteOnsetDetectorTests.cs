using SeeMusicClone.Core.Audio;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class NoteOnsetDetectorTests
{
    [Fact]
    public void Update_FiresOnRisingEnergyAndDebouncesSustain()
    {
        var detector = new NoteOnsetDetector(
            minimumRms: 0.01,
            riseRatio: 1.4,
            debounceDuration: TimeSpan.FromMilliseconds(100));
        var now = DateTime.UtcNow;

        Assert.False(detector.Update(CreateSamples(0.002), now));
        Assert.True(detector.Update(CreateSamples(0.08), now.AddMilliseconds(20)));
        Assert.False(detector.Update(CreateSamples(0.08), now.AddMilliseconds(40)));
        Assert.False(detector.Update(CreateSamples(0.08), now.AddMilliseconds(140)));
    }

    [Fact]
    public void Update_CanFireAgainAfterEnergyFallsAndRises()
    {
        var detector = new NoteOnsetDetector(
            minimumRms: 0.01,
            riseRatio: 1.4,
            debounceDuration: TimeSpan.FromMilliseconds(80));
        var now = DateTime.UtcNow;

        Assert.True(detector.Update(CreateSamples(0.08), now));

        for (var i = 1; i <= 10; i++)
            detector.Update(CreateSamples(0.001), now.AddMilliseconds(i * 20));

        Assert.True(detector.Update(CreateSamples(0.08), now.AddMilliseconds(240)));
    }

    private static float[] CreateSamples(double amplitude)
    {
        return Enumerable.Range(0, 512)
            .Select(i => (float)(amplitude * Math.Sin(i)))
            .ToArray();
    }
}
