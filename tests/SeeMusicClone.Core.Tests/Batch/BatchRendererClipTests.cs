using SeeMusicClone.Core.Batch;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class BatchRendererClipTests
{
    private static PianoNote Note(double start, double duration, int pitch = 60, Hand hand = Hand.Right) => new()
    {
        NoteNumber = pitch,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 90,
        Hand = hand
    };

    [Fact]
    public void ClipSong_ShiftsAndCropsNotesAndPedal()
    {
        var song = new MidiSong
        {
            FilePath = "song.mid",
            DurationSeconds = 10,
            SourceType = SongSourceType.Audio,
            SourceVideoPath = "video.mp4",
            Notes = new[]
            {
                Note(0.5, 1.0),          // ends exactly at the clip start: dropped
                Note(2.0, 2.0, 48, Hand.Left), // crosses the clip end
                Note(3.0, 1.0)           // crosses the clip end
            },
            SustainPedal = new[] { new PedalSpan(1.0, 3.0), new PedalSpan(3.5, 4.0) }
        };

        var clip = BatchRenderer.ClipSong(song, startSeconds: 1.5, lengthSeconds: 2.0);

        Assert.Equal(2.0, clip.DurationSeconds);
        Assert.Equal("song.mid", clip.FilePath);
        Assert.Equal(SongSourceType.Audio, clip.SourceType);
        Assert.Equal("video.mp4", clip.SourceVideoPath);

        Assert.Equal(2, clip.Notes.Count);
        Assert.Equal(0.5, clip.Notes[0].StartTimeSeconds, 6);
        Assert.Equal(1.5, clip.Notes[0].DurationSeconds, 6);
        Assert.Equal(48, clip.Notes[0].NoteNumber);
        Assert.Equal(Hand.Left, clip.Notes[0].Hand);
        Assert.Equal(1.5, clip.Notes[1].StartTimeSeconds, 6);
        Assert.Equal(0.5, clip.Notes[1].DurationSeconds, 6);

        var pedal = Assert.Single(clip.SustainPedal);
        Assert.Equal(0.0, pedal.StartTimeSeconds, 6);
        Assert.Equal(1.5, pedal.EndTimeSeconds, 6);
    }

    [Fact]
    public void ClipSong_ZeroLength_ReturnsSameSong()
    {
        var song = new MidiSong { FilePath = "song.mid", DurationSeconds = 10, Notes = new[] { Note(1, 1) } };

        Assert.Same(song, BatchRenderer.ClipSong(song, 2, 0));
    }

    [Fact]
    public void BuildFfmpegArguments_WithClipAndAudio_TrimsRecording()
    {
        var options = new BatchRenderOptions
        {
            Fps = 30,
            ClipStartSeconds = 12.5,
            ClipLengthSeconds = 60
        };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 0, trimAudioToClip: true);

        int audioInput = args.ToList().IndexOf("song.wav");
        Assert.Equal("-i", args[audioInput - 1]);
        Assert.Equal("-ss", args[audioInput - 5]);
        Assert.Equal("12.5", args[audioInput - 4]);
        Assert.Equal("-t", args[audioInput - 3]);
        Assert.Equal("60", args[audioInput - 2]);
    }

    [Fact]
    public void BuildFfmpegArguments_WithClipAndSynthesizedAudio_DoesNotTrimAudio()
    {
        var options = new BatchRenderOptions
        {
            Fps = 30,
            ClipStartSeconds = 12.5,
            ClipLengthSeconds = 60
        };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "synth.wav", titleFrameCount: 0);

        Assert.DoesNotContain("-ss", args);
        Assert.DoesNotContain("-t", args);
    }

    [Fact]
    public void BuildFfmpegArguments_WithClipAndOverlay_TrimsSourceVideo()
    {
        var options = new BatchRenderOptions
        {
            Fps = 30,
            ClipStartSeconds = 30,
            ClipLengthSeconds = 45,
            OverlayVideoPath = "source.mp4"
        };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", audioPath: null, titleFrameCount: 0);

        int overlayInput = args.ToList().IndexOf("source.mp4");
        Assert.Equal("-ss", args[overlayInput - 5]);
        Assert.Equal("30", args[overlayInput - 4]);
        Assert.Equal("-t", args[overlayInput - 3]);
        Assert.Equal("45", args[overlayInput - 2]);
    }

    [Fact]
    public void BuildFfmpegArguments_WithoutClip_DoesNotSeekAudio()
    {
        var options = new BatchRenderOptions { Fps = 30 };

        var args = BatchRenderer.BuildFfmpegArguments(options, "out.mp4", "song.wav", titleFrameCount: 0);

        Assert.DoesNotContain("-ss", args);
        Assert.DoesNotContain("-t", args);
    }
}
