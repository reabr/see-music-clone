using SeeMusicClone.Core.Rendering;
using SkiaSharp;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class BackgroundSlideshowTests
{
    [Fact]
    public void GetSlideSeconds_SharesSongEvenly()
    {
        Assert.Equal(20, BackgroundSlideshow.GetSlideSeconds(60, 3), precision: 6);
        Assert.True(double.IsPositiveInfinity(BackgroundSlideshow.GetSlideSeconds(60, 1)));
    }

    [Fact]
    public void GetSlide_SinglePictureNeverChanges()
    {
        Assert.Equal((0, 0, 0f), BackgroundSlideshow.GetSlide(500, 1, double.PositiveInfinity));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(10, 0, 0)]
    [InlineData(18.4, 0, 0)]  // fade starts 1.5 s before the 20 s switch
    [InlineData(20.5, 1, 1)]
    [InlineData(45, 2, 2)]
    [InlineData(999, 2, 2)]   // last picture stays to the end (release tail)
    [InlineData(-3, 0, 0)]
    public void GetSlide_PicksPictureByTime(double time, int current, int next)
    {
        var slide = BackgroundSlideshow.GetSlide(time, 3, 20);

        Assert.Equal(current, slide.Current);
        Assert.Equal(next, slide.Next);
        Assert.Equal(0f, slide.Blend);
    }

    [Fact]
    public void GetSlide_CrossFadesIntoNextPicture()
    {
        var start = BackgroundSlideshow.GetSlide(18.6, 3, 20);
        var middle = BackgroundSlideshow.GetSlide(19.25, 3, 20);
        var end = BackgroundSlideshow.GetSlide(19.99, 3, 20);

        Assert.Equal((0, 1), (middle.Current, middle.Next));
        Assert.Equal(0.5f, middle.Blend, precision: 3);
        Assert.True(start.Blend < middle.Blend && middle.Blend < end.Blend);
        Assert.True(end.Blend > 0.99f);
    }

    [Fact]
    public void GetSlide_ShortSlidesFadeForHalfTheirLength()
    {
        // 2 s slides: fade 1 s, from 1 s to 2 s.
        Assert.Equal(0f, BackgroundSlideshow.GetSlide(0.9, 4, 2).Blend);
        Assert.Equal(0.5f, BackgroundSlideshow.GetSlide(1.5, 4, 2).Blend, precision: 3);
    }

    [Fact]
    public void RenderFrame_ShowsEachPictureInItsPartOfTheSong()
    {
        var red = WriteSolidPicture(SKColors.Red);
        var blue = WriteSolidPicture(SKColors.Blue);
        try
        {
            using var renderer = new FrameRenderer(64, 64)
            {
                BackgroundImagePaths = new[] { red, blue, Path.Combine(Path.GetTempPath(), "missing-picture.png") },
                BackgroundSlideSeconds = 10
            };

            var early = TopLeftPixel(renderer.RenderFrame(Array.Empty<Core.Models.PianoNote>(), 1));
            var late = TopLeftPixel(renderer.RenderFrame(Array.Empty<Core.Models.PianoNote>(), 15));

            Assert.True(early.Red > early.Blue, $"expected red first, got {early}");
            Assert.True(late.Blue > late.Red, $"expected blue later, got {late}");
        }
        finally
        {
            File.Delete(red);
            File.Delete(blue);
        }
    }

    private static string WriteSolidPicture(SKColor color)
    {
        var path = Path.Combine(Path.GetTempPath(), $"bg-{Guid.NewGuid():N}.png");
        using var bitmap = new SKBitmap(32, 32);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    // Frames are BGRA8888.
    private static SKColor TopLeftPixel(byte[] bgra) => new(bgra[2], bgra[1], bgra[0], bgra[3]);
}
