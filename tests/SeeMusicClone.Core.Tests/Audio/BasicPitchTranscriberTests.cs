using NAudio.Wave;
using SeeMusicClone.Core.Audio.Transcription;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class BasicPitchTranscriberTests
{
    private const int SampleRate = 44100;
    private const double ChordStartSeconds = 0.3;
    private const double MelodyStartSeconds = 2.2;

    [Fact]
    public void Transcribe_DetectsSimultaneousNotesInAChord()
    {
        var filePath = WriteTestPiece();

        try
        {
            using var transcriber = new BasicPitchTranscriber();
            var song = transcriber.Transcribe(filePath);

            Assert.Equal(SongSourceType.Audio, song.SourceType);

            foreach (var chordNote in new[] { 60, 64, 67 })
            {
                var note = Assert.Single(song.Notes, n => n.NoteNumber == chordNote);
                Assert.InRange(note.StartTimeSeconds, ChordStartSeconds - 0.06, ChordStartSeconds + 0.06);
                Assert.InRange(note.Velocity, 1, 127);
            }

            var melodyNote = Assert.Single(song.Notes, n => n.NoteNumber == 69);
            Assert.InRange(melodyNote.StartTimeSeconds, MelodyStartSeconds - 0.06, MelodyStartSeconds + 0.06);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Transcribe_HonorsCancellation()
    {
        var filePath = WriteTestPiece();

        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            using var transcriber = new BasicPitchTranscriber();

            Assert.Throws<OperationCanceledException>(() =>
                transcriber.Transcribe(filePath, cancellationToken: cancellation.Token));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    /// <summary>
    /// A C major triad followed by a single A4, rendered with decaying harmonics so the model
    /// sees something closer to struck strings than to a plain sine.
    /// </summary>
    private static string WriteTestPiece()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"see-music-basicpitch-{Guid.NewGuid():N}.wav");
        var totalSamples = (int)(SampleRate * 3.6);
        var buffer = new float[totalSamples];

        foreach (var noteNumber in new[] { 60, 64, 67 })
            AddStruckNote(buffer, noteNumber, ChordStartSeconds, 1.6);

        AddStruckNote(buffer, 69, MelodyStartSeconds, 1.2);

        using var writer = new WaveFileWriter(filePath, new WaveFormat(SampleRate, 16, 1));
        foreach (var sample in buffer)
            writer.WriteSample(Math.Clamp(sample, -1.0f, 1.0f));

        return filePath;
    }

    private static void AddStruckNote(float[] buffer, int midiNote, double startSeconds, double durationSeconds)
    {
        var frequency = 440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0);
        var startSample = (int)(startSeconds * SampleRate);
        var sampleCount = Math.Min((int)(durationSeconds * SampleRate), buffer.Length - startSample);

        for (var i = 0; i < sampleCount; i++)
        {
            var time = (double)i / SampleRate;
            var attack = Math.Min(1.0, time / 0.005);
            var decay = Math.Exp(-1.8 * time);

            var value = 0.0;
            for (var harmonic = 1; harmonic <= 6; harmonic++)
                value += Math.Sin(2 * Math.PI * frequency * harmonic * time) / harmonic;

            buffer[startSample + i] += (float)(0.22 * attack * decay * value);
        }
    }
}
