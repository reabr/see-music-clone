using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class FrameRendererTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RenderFrame_WithNoteLabelsToggle_ReturnsFullFrameOfPixels(bool showNoteLabels)
    {
        var renderer = new FrameRenderer(1920, 1080) { ShowNoteLabels = showNoteLabels };
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.5 }
        };

        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.1);

        Assert.Equal(1920 * 1080 * 4, pixels.Length);
    }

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
