using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class FrameRendererTests
{
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    public void RenderTitleFrame_ReturnsFullFrameOfPixels(int width, int height)
    {
        var renderer = new FrameRenderer(width, height);

        var pixels = renderer.RenderTitleFrame("Moonlight Sonata");

        Assert.Equal(width * height * 4, pixels.Length);
    }

    [Fact]
    public void RenderTitleFrame_DoesNotThrowOnTitleWiderThanFrame()
    {
        var renderer = new FrameRenderer(640, 360);

        var pixels = renderer.RenderTitleFrame(new string('W', 80));

        Assert.Equal(640 * 360 * 4, pixels.Length);
    }
}
