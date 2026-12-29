using System.Text;
using SeeMusicClone.Core.Batch;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Tests.Playback;

namespace SeeMusicClone.Core.Tests.Batch;

public sealed class AudioExporterTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "SeeMusicCloneTests", Guid.NewGuid().ToString("N"));

    public AudioExporterTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static MidiSong OneNoteSong(string midiPath) => new()
    {
        FilePath = midiPath,
        SourceType = SongSourceType.Midi,
        DurationSeconds = 0.4,
        Notes =
        [
            new PianoNote { NoteNumber = 60, StartTimeSeconds = 0, DurationSeconds = 0.4, Velocity = 100, Hand = Hand.Right }
        ]
    };

    [Fact]
    public void BuildAudioArguments_Mp3_EncodesAt320kAnd48kHz()
    {
        var args = AudioExporter.BuildAudioArguments("in.wav", "out.mp3", mp3: true).ToList();

        Assert.Contains("-vn", args);
        Assert.Equal("libmp3lame", args[args.IndexOf("-c:a") + 1]);
        Assert.Equal("320k", args[args.IndexOf("-b:a") + 1]);
        Assert.Equal("48000", args[args.IndexOf("-ar") + 1]);
        Assert.Equal("out.mp3", args[^1]);
        Assert.DoesNotContain("-ss", args);
        Assert.DoesNotContain("-t", args);
    }

    [Fact]
    public void BuildAudioArguments_Wav_WritesPcm()
    {
        var args = AudioExporter.BuildAudioArguments("in.wav", "out.wav", mp3: false).ToList();

        Assert.Equal("pcm_s16le", args[args.IndexOf("-c:a") + 1]);
        Assert.DoesNotContain("-b:a", args);
        Assert.Equal("out.wav", args[^1]);
    }

    [Fact]
    public void BuildAudioArguments_Clip_TrimsTheRecordingBeforeDecoding()
    {
        var args = AudioExporter.BuildAudioArguments("recording.mp3", "out.mp3", mp3: true, 12.5, 30).ToList();

        int input = args.IndexOf("-i");
        Assert.Equal(12.5, double.Parse(args[args.IndexOf("-ss") + 1], System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(args.IndexOf("-ss") < input);
        Assert.True(args.IndexOf("-t") > input);
        Assert.Equal("30", args[args.IndexOf("-t") + 1]);
        Assert.Equal("recording.mp3", args[input + 1]);
    }

    [Fact]
    public async Task ExportAsync_Wav_SynthesizesThePianoFromTheNotes()
    {
        var soundFont = TestSoundFont.WriteTo(Path.Combine(_folder, "test.sf2"));
        var midiPath = Path.Combine(_folder, "song.mid");
        var song = OneNoteSong(midiPath);
        MidiWriter.Write(song, midiPath);

        var outputPath = Path.Combine(_folder, "out.wav");
        var options = new BatchRenderOptions { SoundFontPath = soundFont };

        await new AudioExporter().ExportAsync(song, outputPath, options);

        var bytes = File.ReadAllBytes(outputPath);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 44 + 48000, $"Expected about a second of 48 kHz audio, got {bytes.Length} bytes");
    }

    [Fact]
    public async Task ExportAsync_OneHandExportsOnlyThatHandsNotes()
    {
        var soundFont = TestSoundFont.WriteTo(Path.Combine(_folder, "test.sf2"));
        var midiPath = Path.Combine(_folder, "song.mid");
        var song = OneNoteSong(midiPath);
        MidiWriter.Write(song, midiPath);

        var options = new BatchRenderOptions { SoundFontPath = soundFont, Hands = ExportHands.LeftOnly };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AudioExporter().ExportAsync(song, Path.Combine(_folder, "out.wav"), options));
        Assert.Contains("left-hand", error.Message);
    }

    [Fact]
    public async Task ExportAsync_WithoutRecordingOrSoundFont_Throws()
    {
        var song = OneNoteSong(Path.Combine(_folder, "song.mid"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AudioExporter().ExportAsync(song, Path.Combine(_folder, "out.wav"), new BatchRenderOptions()));
        Assert.Contains("SoundFont", error.Message);
    }
}
