using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.Core.Tests.Batch;

public class LoudnessNormalizationTests
{
    private const string ExpectedFilter = "loudnorm=I=-14:TP=-1.5:LRA=11";

    [Fact]
    public void VideoExport_WithNormalizeAndTitleCard_DelaysThenNormalizes()
    {
        var options = new BatchRenderOptions { Fps = 30, NormalizeLoudness = true };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 90).ToList();

        Assert.Equal($"adelay=3000:all=1,{ExpectedFilter}", args[args.IndexOf("-af") + 1]);
    }

    [Fact]
    public void VideoExport_WithNormalizeAndNoTitleCard_OnlyNormalizes()
    {
        var options = new BatchRenderOptions { Fps = 30, NormalizeLoudness = true };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 0).ToList();

        Assert.Equal(ExpectedFilter, args[args.IndexOf("-af") + 1]);
    }

    [Fact]
    public void VideoExport_WithoutNormalize_LeavesAudioUntouched()
    {
        var options = new BatchRenderOptions { Fps = 30, NormalizeLoudness = false };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 0);

        Assert.DoesNotContain("-af", args);
        Assert.DoesNotContain(ExpectedFilter, args);
    }

    [Fact]
    public void VideoExport_WithoutAudio_AddsNoAudioFilter()
    {
        var options = new BatchRenderOptions { Fps = 30, NormalizeLoudness = true };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", audioPath: null, titleFrameCount: 0);

        Assert.DoesNotContain("-af", args);
        Assert.Contains("-an", args);
    }

    [Fact]
    public void AudioExport_WithNormalize_AddsLoudnorm()
    {
        var args = AudioExporter.BuildAudioArguments("in.wav", "out.mp3", mp3: true, normalizeLoudness: true).ToList();

        Assert.Equal(ExpectedFilter, args[args.IndexOf("-af") + 1]);
    }

    [Fact]
    public void AudioExport_WithoutNormalize_AddsNoAudioFilter()
    {
        var args = AudioExporter.BuildAudioArguments("in.wav", "out.mp3", mp3: true).ToList();

        Assert.DoesNotContain("-af", args);
    }
}
