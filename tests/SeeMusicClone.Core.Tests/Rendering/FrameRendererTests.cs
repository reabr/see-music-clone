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

    [Fact]
    public void PanelRect_Landscape_IsTopLeftAndUnderHalfTheWidth()
    {
        var rect = SheetMusicOverlay.PanelRect(1920, 1080);

        Assert.Equal(21.6f, rect.Left, 1);
        Assert.Equal(21.6f, rect.Top, 1);
        Assert.Equal(1920 * 0.46f, rect.Width, 1);
        Assert.True(rect.Right < 1920 / 2f);
        Assert.True(rect.Bottom < 1080 / 2f);
    }

    [Fact]
    public void PanelRect_Portrait_TakesNearlyTheFullWidth()
    {
        var rect = SheetMusicOverlay.PanelRect(1080, 1920);

        Assert.True(rect.Width > 1080 * 0.9f);
        Assert.True(rect.Height < 1920 * 0.35f);
    }

    [Fact]
    public void RenderFrame_WithSheetMusicOverlay_RepaintsTheTopLeftPanel()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.25, Hand = Hand.Right },
            new PianoNote { NoteNumber = 64, StartTimeSeconds = 0.25, DurationSeconds = 0.25, Hand = Hand.Right },
            new PianoNote { NoteNumber = 48, StartTimeSeconds = 0.0, DurationSeconds = 0.5, Hand = Hand.Left }
        };

        using var plainRenderer = new FrameRenderer(640, 360) { ShowEffects = false };
        using var sheetRenderer = new FrameRenderer(640, 360) { ShowEffects = false, ShowSheetMusic = true };

        var plain = plainRenderer.RenderFrame(notes, timeSeconds: 0.4);
        var withSheet = sheetRenderer.RenderFrame(notes, timeSeconds: 0.4);

        Assert.Equal(plain.Length, withSheet.Length);
        var panel = SheetMusicOverlay.PanelRect(640, 360);
        int changedInside = 0;
        for (int y = (int)panel.Top + 2; y < (int)panel.Bottom - 2; y++)
        {
            for (int x = (int)panel.Left + 2; x < (int)panel.Right - 2; x++)
            {
                int i = (y * 640 + x) * 4;
                if (plain[i] != withSheet[i] || plain[i + 1] != withSheet[i + 1] || plain[i + 2] != withSheet[i + 2])
                    changedInside++;
            }
        }

        Assert.True(changedInside > 1000, $"the sheet panel should repaint the top-left corner (changed pixels: {changedInside})");
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    public void RenderFrame_WithSheetMusicOverlay_ReturnsFullFrameOfPixels(int width, int height)
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 66, StartTimeSeconds = 0.0, DurationSeconds = 0.25, Hand = Hand.Right },
            new PianoNote { NoteNumber = 69, StartTimeSeconds = 0.25, DurationSeconds = 0.25, Hand = Hand.Right }
        };
        using var renderer = new FrameRenderer(width, height) { ShowSheetMusic = true };

        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.3);

        Assert.Equal(width * height * 4, pixels.Length);
    }
}
