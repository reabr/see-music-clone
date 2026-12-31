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

    [Fact]
    public void RenderFrame_EachParticleStyle_DrawsItsOwnParticles()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.3, Hand = Hand.Right },
            new PianoNote { NoteNumber = 48, StartTimeSeconds = 0.0, DurationSeconds = 0.3, Hand = Hand.Left }
        };

        var frames = new Dictionary<string, byte[]>();
        foreach (var style in new[] { ParticleStyle.Sparks, ParticleStyle.Streaks, ParticleStyle.Rays, ParticleStyle.Embers })
        {
            using var renderer = new FrameRenderer(640, 360) { ShowEffects = true, Particles = style };
            var pixels = renderer.RenderFrame(notes, timeSeconds: 0.07);
            Assert.Equal(640 * 360 * 4, pixels.Length);
            frames[style.ToString()] = pixels;
        }

        // 0.07 s after the hit every style is visible, and no two styles paint the same particles.
        var names = frames.Keys.ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            for (int j = i + 1; j < names.Length; j++)
            {
                Assert.False(frames[names[i]].AsSpan().SequenceEqual(frames[names[j]]),
                    $"{names[i]} and {names[j]} should draw different particles");
            }
        }
    }

    [Fact]
    public void RenderFrame_ParticleAmount_DenseDrawsMoreThanLight()
    {
        var notes = new[] { new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.3, Hand = Hand.Right } };

        using var light = new FrameRenderer(640, 360) { ShowEffects = true, ParticleAmount = ParticleDensity.Light };
        using var dense = new FrameRenderer(640, 360) { ShowEffects = true, ParticleAmount = ParticleDensity.Dense };
        // Count pixels that differ from the same frame with effects off: more particles, more changed pixels.
        using var none = new FrameRenderer(640, 360) { ShowEffects = false };

        var plain = none.RenderFrame(notes, timeSeconds: 0.07);
        var lightFrame = light.RenderFrame(notes, timeSeconds: 0.07);
        var denseFrame = dense.RenderFrame(notes, timeSeconds: 0.07);

        Assert.True(DifferingPixels(plain, lightFrame) > 0, "light particles should be drawn");
        Assert.True(DifferingPixels(plain, denseFrame) >= DifferingPixels(plain, lightFrame),
            "dense particles should cover at least as many pixels as light");
        Assert.False(lightFrame.AsSpan().SequenceEqual(denseFrame), "light and dense should not look the same");
    }

    [Fact]
    public void RenderFrame_WithLedStrip_LightsTheStripAboveTheKeys()
    {
        var notes = new[] { new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right } };

        using var plain = new FrameRenderer(640, 360) { ShowEffects = false };
        using var strip = new FrameRenderer(640, 360) { ShowEffects = false, ShowLedStrip = true };

        var without = plain.RenderFrame(notes, timeSeconds: 0.4);
        var with = strip.RenderFrame(notes, timeSeconds: 0.4);

        Assert.Equal(without.Length, with.Length);
        Assert.True(DifferingPixels(without, with) > 50, "the LED strip should repaint the area above the keyboard");
    }

    private static int DifferingPixels(byte[] a, byte[] b)
    {
        int count = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2])
                count++;
        }
        return count;
    }

    [Fact]
    public void RenderFrame_CrystalAndBlockNotes_DifferFromTheClassicBar()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.6, Hand = Hand.Right },
            new PianoNote { NoteNumber = 48, StartTimeSeconds = 0.2, DurationSeconds = 0.6, Hand = Hand.Left }
        };

        var frames = new Dictionary<NoteBodyShape, byte[]>();
        foreach (var shape in new[] { NoteBodyShape.Bar, NoteBodyShape.Crystal, NoteBodyShape.Block })
        {
            using var renderer = new FrameRenderer(640, 360) { ShowEffects = false, NoteShape = shape };
            var pixels = renderer.RenderFrame(notes, timeSeconds: 0.5);
            Assert.Equal(640 * 360 * 4, pixels.Length);
            frames[shape] = pixels;
        }

        Assert.False(frames[NoteBodyShape.Bar].AsSpan().SequenceEqual(frames[NoteBodyShape.Crystal]), "crystal should differ from the bar");
        Assert.False(frames[NoteBodyShape.Bar].AsSpan().SequenceEqual(frames[NoteBodyShape.Block]), "block should differ from the bar");
        Assert.False(frames[NoteBodyShape.Crystal].AsSpan().SequenceEqual(frames[NoteBodyShape.Block]), "crystal should differ from the block");
    }

    [Theory]
    [InlineData(NoteBodyShape.Bar, true)]
    [InlineData(NoteBodyShape.Crystal, true)]
    [InlineData(NoteBodyShape.Block, true)]
    [InlineData(NoteBodyShape.Crystal, false)]
    [InlineData(NoteBodyShape.Block, false)]
    public void RenderFrame_ShapeWithPerspective_ReturnsFullFrameOfPixels(NoteBodyShape shape, bool withEffects)
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 72, StartTimeSeconds = 0.0, DurationSeconds = 0.8, Hand = Hand.Right },
            new PianoNote { NoteNumber = 52, StartTimeSeconds = 0.1, DurationSeconds = 0.8, Hand = Hand.Left }
        };
        using var renderer = new FrameRenderer(640, 360) { ShowEffects = withEffects, NoteShape = shape, Perspective = true };

        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.6);

        Assert.Equal(640 * 360 * 4, pixels.Length);
    }

    [Fact]
    public void RenderFrame_Perspective_NarrowsTheNoteTowardsTheTopOfTheFrame()
    {
        // A note still far above the keyboard: its top half sits on a narrower lane in perspective.
        var notes = new[] { new PianoNote { NoteNumber = 76, StartTimeSeconds = 1.0, DurationSeconds = 0.6, Hand = Hand.Right } };

        using var flat = new FrameRenderer(640, 360) { ShowEffects = false };
        using var deep = new FrameRenderer(640, 360) { ShowEffects = false, Perspective = true };

        var flatFrame = flat.RenderFrame(notes, timeSeconds: 0.2);
        var deepFrame = deep.RenderFrame(notes, timeSeconds: 0.2);

        Assert.False(flatFrame.AsSpan().SequenceEqual(deepFrame));
        // Near the top of the note the perspective copy is narrower than the flat one.
        int flatTopRow = CountNoteColourPixels(flatFrame, 640, row: 105);
        int deepTopRow = CountNoteColourPixels(deepFrame, 640, row: 105);
        Assert.True(deepTopRow > 0, "the note should still be visible near its top");
        Assert.True(deepTopRow < flatTopRow, $"perspective top row {deepTopRow} should be narrower than flat {flatTopRow}");
        // At the keyboard edge the lane keeps its full width.
        Assert.Equal(1.0, PerspectiveView.ScaleAt(360 - 360 * 0.18, 360 - 360 * 0.18), 9);
    }

    [Fact]
    public void RenderFrame_WithVirtualHands_DrawsHandsAboveTheKeyboard()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right },
            new PianoNote { NoteNumber = 64, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right },
            new PianoNote { NoteNumber = 48, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Left }
        };

        using var plain = new FrameRenderer(640, 360) { ShowEffects = false };
        using var hands = new FrameRenderer(640, 360) { ShowEffects = false, ShowHands = true };

        var without = plain.RenderFrame(notes, timeSeconds: 0.4);
        var with = hands.RenderFrame(notes, timeSeconds: 0.4);

        Assert.Equal(without.Length, with.Length);

        // The keyboard starts at y = height - keyboardHeight: the hands sit just above that line.
        double keyboardHeight = Math.Min(360 * 0.18, Math.Max(360 * 0.1, 640 / 52.0 * 6.5));
        int keyboardTop = (int)Math.Round(360 - keyboardHeight);
        int changed = 0;
        int minY = int.MaxValue, maxY = int.MinValue;
        for (int y = 0; y < 360; y++)
        {
            for (int x = 0; x < 640; x++)
            {
                int i = (y * 640 + x) * 4;
                if (without[i] != with[i] || without[i + 1] != with[i + 1] || without[i + 2] != with[i + 2])
                {
                    changed++;
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        Assert.True(changed > 300, $"the hands should paint above the keyboard (changed pixels: {changed})");
        Assert.InRange(minY, keyboardTop - 120, keyboardTop);
        // The fingertip glow spills a few pixels onto the top of the pressed key.
        Assert.InRange(maxY, keyboardTop - 2, keyboardTop + 24);
    }

    [Fact]
    public void RenderFrame_WithVirtualHands_IsDeterministicAcrossFrames()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 0.6, Hand = Hand.Right },
            new PianoNote { NoteNumber = 62, StartTimeSeconds = 0.6, DurationSeconds = 0.6, Hand = Hand.Right }
        };
        using var renderer = new FrameRenderer(640, 360) { ShowEffects = false, ShowHands = true };

        var first = renderer.RenderFrame(notes, timeSeconds: 0.3);
        var second = renderer.RenderFrame(notes, timeSeconds: 0.3);
        var later = renderer.RenderFrame(notes, timeSeconds: 0.7);

        Assert.True(first.AsSpan().SequenceEqual(second), "the same frame should always render the same");
        Assert.False(first.AsSpan().SequenceEqual(later), "the hands should move with time");
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    public void RenderFrame_WithVirtualHands_ReturnsFullFrameOfPixels(int width, int height)
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 72, StartTimeSeconds = 0.0, DurationSeconds = 0.8, Hand = Hand.Right },
            new PianoNote { NoteNumber = 52, StartTimeSeconds = 0.0, DurationSeconds = 0.8, Hand = Hand.Left }
        };
        using var renderer = new FrameRenderer(width, height) { ShowHands = true };

        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.5);

        Assert.Equal(width * height * 4, pixels.Length);
    }

    [Fact]
    public void RenderFrame_WithTransparentBackground_LeavesTheEmptyBackgroundTransparent()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right }
        };
        using var renderer = new FrameRenderer(640, 360)
        {
            ShowEffects = false,
            ShowNoteLabels = false,
            TransparentBackground = true
        };

        // 0.4 s into a 1 s note at 140 px/s: the note's body covers the middle of the frame.
        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.4);

        Assert.Equal(0, AlphaAt(pixels, 640, 2, 2)); // top-left corner: nothing drawn there
        Assert.True(CountOpaquePixels(pixels, 640, 250) > 0, "the note's body should stay opaque");
        Assert.Equal(255, AlphaAt(pixels, 640, 30, 352)); // a white key at the bottom is opaque
    }

    [Fact]
    public void RenderFrame_DefaultBackground_IsOpaque()
    {
        using var renderer = new FrameRenderer(640, 360);

        var pixels = renderer.RenderFrame(Array.Empty<PianoNote>(), timeSeconds: 0);

        Assert.Equal(255, AlphaAt(pixels, 640, 2, 2));
    }

    [Fact]
    public void RenderTitleFrame_WithTransparentBackground_StaysOpaque()
    {
        using var renderer = new FrameRenderer(640, 360) { TransparentBackground = true };

        var pixels = renderer.RenderTitleFrame("Moonlight Sonata");

        Assert.Equal(255, AlphaAt(pixels, 640, 2, 2));
    }

    [Fact]
    public void RenderFrame_WithoutKeyboard_LeavesTheKeyboardAreaEmptyForTheFootage()
    {
        var notes = new[]
        {
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0.0, DurationSeconds = 1.0, Hand = Hand.Right }
        };
        using var renderer = new FrameRenderer(640, 360)
        {
            ShowEffects = false,
            ShowNoteLabels = false,
            ShowHands = true,
            ShowLedStrip = true,
            ShowKeyboard = false,
            TransparentBackground = true
        };

        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.4);

        Assert.True(CountOpaquePixels(pixels, 640, 250) > 0, "the falling note should stay opaque");
        Assert.Equal(0, AlphaAt(pixels, 640, 30, 352)); // no key at the bottom left
        Assert.Equal(0, AlphaAt(pixels, 640, 320, 352)); // nor in the middle (no keyboard, hands or LED strip)
        Assert.Equal(0, AlphaAt(pixels, 640, 2, 2)); // the background still stays transparent
    }

    [Fact]
    public void RenderFrame_NotesAreNarrowerThanTheirKeys_WithAGapBetweenNeighbours()
    {
        // E4 and F4 are neighbouring white keys played together: each note sits centred on its
        // key and a little narrower, so the two notes leave a gap between them.
        var notes = new[]
        {
            new PianoNote { NoteNumber = 64, StartTimeSeconds = 1.0, DurationSeconds = 0.5, Hand = Hand.Right },
            new PianoNote { NoteNumber = 65, StartTimeSeconds = 1.0, DurationSeconds = 0.5, Hand = Hand.Right }
        };
        using var renderer = new FrameRenderer(640, 360) { ShowEffects = false, ShowNoteLabels = false };

        // 0.8 s before the notes reach the keys their bodies cross row 150.
        var pixels = renderer.RenderFrame(notes, timeSeconds: 0.2);

        var runs = NoteColourRuns(pixels, 640, row: 150);
        double whiteKeyWidth = 640 / 52.0;
        double expectedWidth = whiteKeyWidth * NoteRenderStyle.NoteWidthOfKey - 2;

        Assert.Equal(2, runs.Count);
        foreach (var (start, length) in runs)
            Assert.InRange(length, expectedWidth - 2.5, expectedWidth + 1);
        int gap = runs[1].Start - (runs[0].Start + runs[0].Length);
        Assert.True(gap >= 3, $"neighbouring notes should leave a gap, got {gap} px for the runs {runs[0]} and {runs[1]}");
    }

    private static int AlphaAt(byte[] frame, int width, int x, int y) => frame[(y * width + x) * 4 + 3];

    private static int CountOpaquePixels(byte[] frame, int width, int row)
    {
        int count = 0;
        for (int x = 0; x < width; x++)
            if (AlphaAt(frame, width, x, row) == 255)
                count++;
        return count;
    }

    // Runs (start, length) of right-hand-coloured pixels along a row of a BGRA frame.
    private static List<(int Start, int Length)> NoteColourRuns(byte[] frame, int width, int row)
    {
        var runs = new List<(int Start, int Length)>();
        int start = -1;
        for (int x = 0; x < width; x++)
        {
            int i = (row * width + x) * 4;
            bool note = frame[i] == 101 && frame[i + 1] == 138 && frame[i + 2] == 255 && frame[i + 3] == 255;
            if (note && start < 0) start = x;
            if (!note && start >= 0)
            {
                runs.Add((start, x - start));
                start = -1;
            }
        }
        if (start >= 0) runs.Add((start, width - start));
        return runs;
    }

    // Counts pixels of the right-hand colour (255,138,101) in a row of a BGRA frame.
    private static int CountNoteColourPixels(byte[] frame, int width, int row)
    {
        int count = 0;
        for (int x = 0; x < width; x++)
        {
            int i = (row * width + x) * 4;
            if (frame[i] == 101 && frame[i + 1] == 138 && frame[i + 2] == 255 && frame[i + 3] == 255)
                count++;
        }
        return count;
    }
}
