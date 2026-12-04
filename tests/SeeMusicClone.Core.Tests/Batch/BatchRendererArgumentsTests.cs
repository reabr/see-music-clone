using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class BatchRendererArgumentsTests
{
    [Fact]
    public void BuildFfmpegArguments_WithoutAudio_WritesSilentVideo()
    {
        var options = new BatchRenderOptions { Width = 1920, Height = 1080, Fps = 30 };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", audioPath: null, titleFrameCount: 0);

        Assert.Contains("-an", args);
        Assert.DoesNotContain("-c:a", args);
        Assert.Equal("out.mp4", args[^1]);
    }

    [Fact]
    public void BuildFfmpegArguments_WithAudio_MapsSoundtrackAndDelaysItPastTitleCard()
    {
        var options = new BatchRenderOptions { Fps = 30 };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", @"C:\music\song.wav", titleFrameCount: 90);

        var list = args.ToList();
        int secondInput = list.IndexOf("-i", list.IndexOf("-i") + 1);
        Assert.Equal(@"C:\music\song.wav", list[secondInput + 1]);
        Assert.DoesNotContain("-an", args);
        Assert.Contains("1:a:0", args);
        Assert.Contains("adelay=3000:all=1", args);
        Assert.Contains("-shortest", args);
    }

    [Fact]
    public void BuildFfmpegArguments_WithAudioAndNoTitleCard_DoesNotDelayAudio()
    {
        var options = new BatchRenderOptions { Fps = 60 };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 0);

        Assert.DoesNotContain("-af", args);
        Assert.Contains("aac", args);
        Assert.Equal("320k", args[args.ToList().IndexOf("-b:a") + 1]);
        Assert.Equal("48000", args[args.ToList().IndexOf("-ar") + 1]);
    }

    [Fact]
    public void BuildFfmpegArguments_PassesFrameRateQualityAndPreset()
    {
        var options = new BatchRenderOptions { Fps = 60, Crf = 16, VideoPreset = "slow" };

        var list = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", null, 0).ToList();

        Assert.Equal("60", list[list.IndexOf("-framerate") + 1]);
        Assert.Equal("16", list[list.IndexOf("-crf") + 1]);
        Assert.Equal("slow", list[list.IndexOf("-preset") + 1]);
    }

    [Theory]
    [InlineData(1920, 1080, 140, 140)]
    [InlineData(1080, 1920, 135, 240)]
    [InlineData(3840, 2160, 140, 280)]
    [InlineData(1280, 720, 150, 100)]
    public void GetScaledNoteSpeed_KeepsSameMusicOnScreenAtEveryResolution(
        int width, int height, double speed, double expected)
    {
        var options = new BatchRenderOptions { Width = width, Height = height, NoteSpeedPixelsPerSecond = speed };

        Assert.Equal(expected, BatchRenderer.GetScaledNoteSpeed(options), precision: 6);
    }
}
