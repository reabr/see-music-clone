using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class VideoEncodersTests
{
    [Fact]
    public void LibX264_UsesPresetAndCrf()
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.LibX264, 17, "slow");

        Assert.Equal(new[] { "-c:v", "libx264", "-preset", "slow", "-crf", "17" }, args);
    }

    [Fact]
    public void Auto_BuildingArguments_MeansSoftware()
    {
        Assert.Equal(
            VideoEncoders.GetEncoderArguments(VideoEncoders.LibX264, 20, "medium"),
            VideoEncoders.GetEncoderArguments(VideoEncoders.Auto, 20, "medium"));
    }

    [Fact]
    public void Nvenc_MapsThePresetAndUsesConstantQuality()
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.Nvenc, 18, "slow");

        Assert.Equal(new[] { "-c:v", "h264_nvenc", "-preset", "p5", "-rc", "vbr", "-cq", "18", "-b:v", "0" }, args);
    }

    [Theory]
    [InlineData("veryfast", "p1")]
    [InlineData("fast", "p2")]
    [InlineData("medium", "p4")]
    [InlineData("slower", "p6")]
    [InlineData("something-else", "p4")]
    public void Nvenc_PresetMapping(string x264Preset, string expected)
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.Nvenc, 20, x264Preset);

        Assert.Equal(expected, args[args.ToList().IndexOf("-preset") + 1]);
    }

    [Fact]
    public void Qsv_UsesGlobalQuality()
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.Qsv, 18, "medium");

        Assert.Equal(new[] { "-c:v", "h264_qsv", "-preset", "medium", "-global_quality", "18" }, args);
    }

    [Fact]
    public void Amf_UsesConstantQpAndQualityMode()
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.Amf, 23, "medium");

        Assert.Equal(
            new[] { "-c:v", "h264_amf", "-quality", "balanced", "-rc", "cqp", "-qp_i", "23", "-qp_p", "23" },
            args);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(60, "51")]
    [InlineData(-5, "0")]
    public void Crf_IsClampedToTheValidRange(int crf, string expected)
    {
        var args = VideoEncoders.GetEncoderArguments(VideoEncoders.LibX264, crf, "medium");

        Assert.Equal(expected, args[args.ToList().IndexOf("-crf") + 1]);
    }

    [Fact]
    public void BuildFfmpegArguments_UsesTheChosenHardwareEncoder()
    {
        var options = new BatchRenderOptions { Fps = 30, Crf = 18, VideoPreset = "medium", VideoEncoder = VideoEncoders.Nvenc };

        var list = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", null, 0).ToList();

        Assert.Contains("h264_nvenc", list);
        Assert.DoesNotContain("libx264", list);
        Assert.Equal("18", list[list.IndexOf("-cq") + 1]);
    }

    [Fact]
    public void BuildFfmpegArguments_EncoderParameterOverridesTheOption()
    {
        var options = new BatchRenderOptions { Fps = 30, VideoEncoder = VideoEncoders.Nvenc };

        var list = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", null, 0, encoder: VideoEncoders.LibX264).ToList();

        Assert.Contains("libx264", list);
        Assert.DoesNotContain("h264_nvenc", list);
    }

    [Fact]
    public void Select_ExplicitChoice_IsUsedAsIs()
    {
        Assert.Equal(VideoEncoders.Nvenc, VideoEncoders.Select("no-such-ffmpeg.exe", VideoEncoders.Nvenc));
    }

    [Fact]
    public void Select_Auto_WithoutAWorkingFfmpeg_FallsBackToSoftware()
    {
        Assert.Equal(VideoEncoders.LibX264, VideoEncoders.Select("no-such-ffmpeg.exe", VideoEncoders.Auto));
    }
}
