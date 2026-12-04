using SeeMusicClone.Core.Audio;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class BundledSoundFontTests
{
    [Fact]
    public void Resolve_PrefersChosenSoundFontThatExists()
    {
        var chosen = Path.GetTempFileName();
        try
        {
            Assert.Equal(chosen, BundledSoundFont.Resolve(chosen));
        }
        finally
        {
            File.Delete(chosen);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"Z:\missing\nothing.sf2")]
    public void Resolve_FallsBackToBundledWhenNoneChosen(string? chosen)
    {
        var expected = BundledSoundFont.Exists ? BundledSoundFont.FilePath : null;

        Assert.Equal(expected, BundledSoundFont.Resolve(chosen));
    }

    [Fact]
    public void FilePath_IsNextToTheApp()
    {
        Assert.Equal(
            Path.Combine(AppContext.BaseDirectory, "SoundFonts", "piano.sf2"),
            BundledSoundFont.FilePath);
    }
}
