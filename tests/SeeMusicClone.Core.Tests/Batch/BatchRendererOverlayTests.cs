using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class BatchRendererOverlayTests
{
    [Fact]
    public void BuildFfmpegArguments_WithAudioAndOverlay_UsesSeparateInputsForEach()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, Fps = 30, OverlayVideoPath = "clip.mp4" };

        var list = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "clip.wav", titleFrameCount: 0).ToList();

        var inputs = list.Select((arg, i) => (arg, i)).Where(x => x.arg == "-i").Select(x => list[x.i + 1]).ToList();
        Assert.Equal(new[] { "-", "clip.wav", "clip.mp4" }, inputs);
        Assert.Contains("[outv]", list);
        Assert.Contains("1:a:0", list);
        Assert.StartsWith("[2:v]", list[list.IndexOf("-filter_complex") + 1]);
        Assert.DoesNotContain("0:v:0", list);
    }

    [Fact]
    public void BuildFfmpegArguments_WithOverlayOnly_ReadsVideoFromFirstExtraInput()
    {
        var options = new BatchRenderOptions { Fps = 30, OverlayVideoPath = "clip.mp4" };

        var list = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", audioPath: null, titleFrameCount: 0).ToList();

        Assert.StartsWith("[1:v]", list[list.IndexOf("-filter_complex") + 1]);
        Assert.Contains("-an", list);
    }

    [Fact]
    public void BuildOverlayFilter_WithTitleCard_DelaysAndHidesVideoUntilNotesStart()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS+3/TB", filter);
        Assert.Contains("enable='gte(t,3)'", filter);
        Assert.Contains("overlay=W-w-27:27", filter);
        Assert.EndsWith("[outv]", filter);
    }

    [Fact]
    public void BuildOverlayFilter_WithoutTitleCard_HasNoEnableClause()
    {
        var filter = BatchRenderer.BuildOverlayFilter(new BatchRenderOptions(), overlayInput: 1, delaySeconds: 0);

        Assert.DoesNotContain("enable", filter);
    }

    [Fact]
    public void BuildOverlayFilter_PositiveOffset_DelaysTheFootageFurther()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, OverlayVideoOffsetSeconds = 2.5 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 1, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS+5.5/TB", filter);
        Assert.Contains("enable='gte(t,5.5)'", filter);
    }

    [Fact]
    public void BuildOverlayFilter_OffsetWithoutTitleCard_ShowsFootageLater()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, OverlayVideoOffsetSeconds = 2 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 1, delaySeconds: 0);

        Assert.Contains("setpts=PTS-STARTPTS+2/TB", filter);
        Assert.Contains("enable='gte(t,2)'", filter);
    }

    [Fact]
    public void BuildOverlayFilter_NegativeOffset_ShowsFootageEarlierAndHidesItBeforeTheStart()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, OverlayVideoOffsetSeconds = -1.5 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 1, delaySeconds: 0);

        Assert.Contains("setpts=PTS-STARTPTS-1.5/TB", filter);
        Assert.DoesNotContain("enable", filter);
    }

    [Fact]
    public void BuildOverlayFilter_NegativeOffsetLargerThanTitleCard_StartsFootageInsideTheVideo()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, OverlayVideoOffsetSeconds = -5 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS-2/TB", filter);
        Assert.DoesNotContain("enable", filter);
    }

    [Fact]
    public void BuildOverlayFilter_OffsetThatExactlyCancelsTheTitleCard_IsThePlainStart()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, OverlayVideoOffsetSeconds = -3 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS+0/TB", filter);
        Assert.DoesNotContain("enable", filter);
    }

    [Fact]
    public void BuildOverlayFilter_FullFrame_CoversDarkensAndPutsFootageBehindTheNotes()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30, OverlayVideoLayout = OverlayVideoLayout.FullFrame
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 0);

        Assert.Contains("[2:v]scale=1920x1080:force_original_aspect_ratio=increase,crop=1920:1080,fps=30,", filter);
        Assert.Contains("colorchannelmixer=rr=0.68:gg=0.68:bb=0.68,setpts=PTS-STARTPTS[foot]", filter);
        Assert.Contains("color=c=0x121019:s=1920x1080:r=30[fill]", filter);
        Assert.Contains("[fill][foot]overlay=0:0:format=rgb[footOnFill]", filter);
        Assert.Contains("[footOnFill]format=yuv420p,setparams=range=tv[bg]", filter);
        Assert.Contains("[0:v]setparams=alpha_mode=premultiplied[notes]", filter);
        Assert.EndsWith("[bg][notes]overlay=0:0:format=rgb:alpha=premultiplied:shortest=1[outv]", filter);
        Assert.DoesNotContain("enable", filter);
        Assert.DoesNotContain("W-w-", filter); // no corner picture-in-picture
    }

    [Fact]
    public void BuildOverlayFilter_FullFrame_PositiveShiftStartsFootageAfterTitleAndOffset()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.FullFrame, OverlayVideoOffsetSeconds = 1.5
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS+4.5/TB[foot]", filter);
        Assert.Contains("[fill][foot]overlay=0:0:format=rgb:enable='gte(t,4.5)'[footOnFill]", filter);
    }

    [Fact]
    public void BuildOverlayFilter_FullFrame_NegativeShiftSkipsTheHeadOfTheFootage()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.FullFrame, OverlayVideoOffsetSeconds = -1.5
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 0);

        Assert.Contains("trim=start=1.5,setpts=PTS-STARTPTS[foot]", filter);
        Assert.DoesNotContain("enable", filter);
        Assert.DoesNotContain("-1.5/TB", filter); // negative timestamps would add an extra frame to the export
    }

    [Fact]
    public void BuildOverlayFilter_FullFrame_NegativeOffsetSmallerThanTitleCardStaysDelayed()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.FullFrame, OverlayVideoOffsetSeconds = -1
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("setpts=PTS-STARTPTS+2/TB[foot]", filter);
        Assert.Contains("enable='gte(t,2)'", filter);
        Assert.DoesNotContain("trim=start", filter);
    }

    [Fact]
    public void BuildOverlayFilter_DefaultLayoutStaysPictureInPicture()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080 };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 1, delaySeconds: 0);

        Assert.Contains("overlay=W-w-27:27", filter);
        Assert.DoesNotContain("colorchannelmixer", filter);
    }

    [Fact]
    public void BuildOverlayFilter_KeyboardAlignedWithIdentityFit_MatchesFullFrame()
    {
        var fullFrame = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30, OverlayVideoLayout = OverlayVideoLayout.FullFrame
        };
        var keyboardAligned = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30, OverlayVideoLayout = OverlayVideoLayout.KeyboardAligned
        };

        Assert.Equal(
            BatchRenderer.BuildOverlayFilter(fullFrame, overlayInput: 2, delaySeconds: 0),
            BatchRenderer.BuildOverlayFilter(keyboardAligned, overlayInput: 2, delaySeconds: 0));
    }

    [Fact]
    public void BuildOverlayFilter_KeyboardAlignedFit_RotatesScalesAndMovesTheFootage()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.KeyboardAligned,
            OverlayVideoFit = new OverlayVideoFit(OffsetXPercent: 10, OffsetYPercent: -5, Scale: 1.5, RotationDegrees: 10)
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 0);

        // 10 degrees = 0.174533 rad. The footage is covered to the frame, turned about its centre
        // (transparent corners out), zoomed, then moved 10% of the width (192 px) and -5% of the height (-54 px).
        Assert.Contains(
            "colorchannelmixer=rr=0.68:gg=0.68:bb=0.68,format=rgba," +
            "rotate=0.174533:ow=rotw(0.174533):oh=roth(0.174533):fillcolor=none," +
            "scale=iw*1.5:ih*1.5,setpts=PTS-STARTPTS[foot]",
            filter);
        Assert.Contains("[fill][foot]overlay=x=(main_w-overlay_w)/2+192:y=(main_h-overlay_h)/2-54:format=rgb[footOnFill]", filter);
        Assert.EndsWith("[bg][notes]overlay=0:0:format=rgb:alpha=premultiplied:shortest=1[outv]", filter);
    }

    [Fact]
    public void BuildOverlayFilter_KeyboardAlignedOffsetOnly_KeepsTheFootagePixelFormatAndMovesIt()
    {
        var options = new BatchRenderOptions
        {
            Width = 1080, Height = 1920, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.KeyboardAligned,
            OverlayVideoFit = new OverlayVideoFit(OffsetXPercent: -12.5, OffsetYPercent: 0, Scale: 1, RotationDegrees: 0)
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 1, delaySeconds: 0);

        Assert.Contains("colorchannelmixer=rr=0.68:gg=0.68:bb=0.68,setpts=PTS-STARTPTS[foot]", filter);
        Assert.DoesNotContain("format=rgba", filter);
        Assert.DoesNotContain("rotate", filter);
        Assert.DoesNotContain("scale=iw*", filter);
        Assert.Contains("[fill][foot]overlay=x=(main_w-overlay_w)/2-135:y=(main_h-overlay_h)/2+0:format=rgb[footOnFill]", filter);
    }

    [Fact]
    public void BuildOverlayFilter_KeyboardAlignedScaleOnly_ZoomsWithoutTurning()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.KeyboardAligned,
            OverlayVideoFit = new OverlayVideoFit(0, 0, Scale: 0.5, RotationDegrees: 0)
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 0);

        Assert.Contains("colorchannelmixer=rr=0.68:gg=0.68:bb=0.68,format=rgba,scale=iw*0.5:ih*0.5,setpts=PTS-STARTPTS[foot]", filter);
        Assert.DoesNotContain("rotate", filter);
        Assert.Contains("[fill][foot]overlay=x=(main_w-overlay_w)/2+0:y=(main_h-overlay_h)/2+0:format=rgb[footOnFill]", filter);
    }

    [Fact]
    public void BuildOverlayFilter_KeyboardAligned_KeepsTheFootageSyncShift()
    {
        var options = new BatchRenderOptions
        {
            Width = 1920, Height = 1080, Fps = 30,
            OverlayVideoLayout = OverlayVideoLayout.KeyboardAligned, OverlayVideoOffsetSeconds = 1.5,
            OverlayVideoFit = new OverlayVideoFit(5, 2, 1.2, 0)
        };

        var filter = BatchRenderer.BuildOverlayFilter(options, overlayInput: 2, delaySeconds: 3);

        Assert.Contains("scale=iw*1.2:ih*1.2,setpts=PTS-STARTPTS+4.5/TB[foot]", filter);
        Assert.Contains(":format=rgb:enable='gte(t,4.5)'[footOnFill]", filter);
    }

    [Theory]
    [InlineData(0, 0, 1, 0, true)]
    [InlineData(1, 0, 1, 0, false)]
    [InlineData(0, -0.5, 1, 0, false)]
    [InlineData(0, 0, 1.01, 0, false)]
    [InlineData(0, 0, 1, 0.5, false)]
    public void OverlayVideoFit_IsIdentity_OnlyWhenNothingMovesOrZooms(
        double offsetX, double offsetY, double scale, double rotationDegrees, bool expected)
    {
        Assert.Equal(expected, new OverlayVideoFit(offsetX, offsetY, scale, rotationDegrees).IsIdentity);
    }

    [Theory]
    [InlineData(1920, 1080, 614)]
    [InlineData(3840, 2160, 1228)]
    [InlineData(1080, 1920, 540)]
    public void GetOverlayLayout_UsesEvenWidthSizedForOrientation(int width, int height, int expectedPipWidth)
    {
        var (pipWidth, margin, border) = BatchRenderer.GetOverlayLayout(width, height);

        Assert.Equal(expectedPipWidth, pipWidth);
        Assert.Equal(0, pipWidth % 2);
        Assert.True(margin >= 8);
        Assert.True(border >= 2);
    }

    [Theory]
    [InlineData(10, 0.5, 10)]
    [InlineData(30, 0.75, 10)]
    [InlineData(5, 1.0, 0)]
    public void EstimateSecondsRemaining_ExtrapolatesLinearly(double elapsed, double fraction, double expected)
    {
        Assert.Equal(expected, BatchRenderer.EstimateSecondsRemaining(elapsed, fraction)!.Value, precision: 6);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(10, 0.001)]
    public void EstimateSecondsRemaining_TooEarly_ReturnsNull(double elapsed, double fraction)
    {
        Assert.Null(BatchRenderer.EstimateSecondsRemaining(elapsed, fraction));
    }
}
