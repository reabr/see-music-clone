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

    [Fact]
    public void RenderFrame_WithFingerNumbers_DrawsTheDigitOnTheNote()
    {
        var note = new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right };
        var notes = new[] { note };

        using var plainRenderer = new FrameRenderer(640, 360) { ShowEffects = false };
        using var fingerRenderer = new FrameRenderer(640, 360) { ShowEffects = false };
        fingerRenderer.FingerNumbers = FingerAssigner.Assign(notes);

        // 0.4 s into a 1 s note at 140 px/s: the note is on screen with room for the digit near its bottom.
        var plain = plainRenderer.RenderFrame(notes, timeSeconds: 0.4);
        var withFinger = fingerRenderer.RenderFrame(notes, timeSeconds: 0.4);

        Assert.Equal(plain.Length, withFinger.Length);
        Assert.False(plain.AsSpan().SequenceEqual(withFinger), "finger number should change the pixels inside the note");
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
