using Melanchall.DryWetMidi.Interaction;
using SeeMusicClone.Core.Batch;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Batch;

/// <summary>"Piano sound": transcribed songs can be heard and exported as synthesized piano.</summary>
public sealed class BatchRendererPianoSoundTests : IDisposable
{
    private readonly string _soundFont = Path.Combine(Path.GetTempPath(), $"fake-{Guid.NewGuid():N}.sf2");

    public BatchRendererPianoSoundTests() => File.WriteAllText(_soundFont, string.Empty);

    public void Dispose() => File.Delete(_soundFont);

    private static MidiSong TranscribedSong(int noteCount) => new()
    {
        FilePath = @"C:\music\song.mp3",
        SourceType = SongSourceType.Audio,
        DurationSeconds = 3,
        Notes = Enumerable.Range(0, noteCount)
            .Select(i => new PianoNote { NoteNumber = 60 + i, StartTimeSeconds = i * 0.5, DurationSeconds = 0.4, Velocity = 80 })
            .ToArray()
    };

    [Fact]
    public void TranscribedSong_WithSoundFontAndNoRecording_IsSynthesized()
    {
        var options = new BatchRenderOptions { SoundFontPath = _soundFont };

        Assert.True(BatchRenderer.ShouldSynthesizeAudio(TranscribedSong(3), options));
    }

    [Fact]
    public void TranscribedSong_WithoutSoundFont_IsNotSynthesized()
    {
        Assert.False(BatchRenderer.ShouldSynthesizeAudio(TranscribedSong(3), new BatchRenderOptions()));
    }

    [Fact]
    public void SongWithoutNotes_IsNotSynthesized()
    {
        var options = new BatchRenderOptions { SoundFontPath = _soundFont };

        Assert.False(BatchRenderer.ShouldSynthesizeAudio(TranscribedSong(0), options));
    }

    [Fact]
    public void MissingSoundFontFile_IsNotSynthesized()
    {
        var options = new BatchRenderOptions { SoundFontPath = @"Z:\missing\piano.sf2" };

        Assert.False(BatchRenderer.ShouldSynthesizeAudio(TranscribedSong(3), options));
    }

    [Fact]
    public void MidiWriterBuild_KeepsNoteTimesForPlayback()
    {
        var song = TranscribedSong(3);

        var midi = MidiWriter.Build(song.Notes);
        var tempoMap = midi.GetTempoMap();
        var starts = midi.GetNotes()
            .Select(n => n.TimeAs<MetricTimeSpan>(tempoMap).TotalMicroseconds / 1e6)
            .OrderBy(t => t)
            .ToArray();

        Assert.Equal(new[] { 0.0, 0.5, 1.0 }, starts, new ToleranceComparer(0.003));
    }

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;
        public int GetHashCode(double obj) => 0;
    }
}
