using NAudio.Wave;
using SeeMusicClone.Core.Audio.Transcription;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Audio;

/// <summary>
/// End-to-end accuracy guard: a ballad-style piece (held bass, right-hand arpeggios, some real
/// bass octaves) synthesized with piano-like overtones and inharmonicity, run through the real
/// Basic Pitch model. Raw Basic Pitch (reference settings) scores about 54% precision here because
/// overtones show up as extra notes; the defaults (overtone removal, onset 0.6) must fix that.
/// </summary>
public sealed class TranscriptionAccuracyTests
{
    private const int SampleRate = 44100;
    private const double OnsetToleranceSeconds = 0.06;

    [Fact]
    public void Transcribe_PianoLikePiece_WithCleanup_IsAccurate()
    {
        var (path, expected) = WriteBalladPiece();
        try
        {
            using var transcriber = new BasicPitchTranscriber();
            var (precision, recall) = Score(transcriber.Transcribe(path).Notes, expected);

            Assert.True(precision >= 0.9, $"precision {precision:P0}");
            Assert.True(recall >= 0.85, $"recall {recall:P0}");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Transcribe_PianoLikePiece_CleanupRemovesMostFalseNotes()
    {
        var (path, expected) = WriteBalladPiece();
        try
        {
            using var raw = new BasicPitchTranscriber(new BasicPitchOptions { SuppressOvertones = false, OnsetThreshold = 0.5 });
            using var cleaned = new BasicPitchTranscriber();
            var (rawPrecision, _) = Score(raw.Transcribe(path).Notes, expected);
            var (cleanPrecision, _) = Score(cleaned.Transcribe(path).Notes, expected);

            Assert.True(cleanPrecision - rawPrecision >= 0.2,
                $"clean-up should remove many false notes: raw {rawPrecision:P0}, cleaned {cleanPrecision:P0}");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static (double Precision, double Recall) Score(
        IReadOnlyList<PianoNote> detected,
        IReadOnlyList<(int Note, double Start, double Duration)> expected)
    {
        var matched = new HashSet<int>();
        int truePositives = 0;

        foreach (var note in detected)
        {
            for (int i = 0; i < expected.Count; i++)
            {
                if (matched.Contains(i) || expected[i].Note != note.NoteNumber ||
                    Math.Abs(expected[i].Start - note.StartTimeSeconds) > OnsetToleranceSeconds)
                    continue;

                matched.Add(i);
                truePositives++;
                break;
            }
        }

        double precision = detected.Count == 0 ? 0 : truePositives / (double)detected.Count;
        double recall = truePositives / (double)expected.Count;
        return (precision, recall);
    }

    private static (string Path, List<(int Note, double Start, double Duration)> Expected) WriteBalladPiece()
    {
        var random = new Random(1);
        int[][] chords =
        {
            new[] { 57, 64, 69, 72 },
            new[] { 53, 60, 65, 69 },
            new[] { 48, 55, 64, 67 },
            new[] { 55, 62, 67, 71 }
        };

        var expected = new List<(int Note, double Start, double Duration)>();
        double time = 0.5;
        for (int bar = 0; bar < 8; bar++)
        {
            var chord = chords[bar % 4];
            expected.Add((chord[0] - 12, time, 2.0));
            if (bar % 2 == 1)
                expected.Add((chord[0], time, 2.0)); // real octave in the bass

            for (int i = 0; i < 8; i++)
                expected.Add((chord[1 + i % 3] + (i >= 4 ? 12 : 0), time + i * 0.25, 0.6));

            time += 2.0;
        }

        var samples = new float[(int)((time + 2) * SampleRate)];
        foreach (var (note, start, duration) in expected)
            AddPianoLikeTone(samples, note, start, duration, amplitude: 0.12 * (0.8 + 0.4 * random.NextDouble()));

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"accuracy-{Guid.NewGuid():N}.wav");
        using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 1)))
            writer.WriteSamples(samples, 0, samples.Length);

        return (path, expected);
    }

    private static void AddPianoLikeTone(float[] samples, int note, double start, double duration, double amplitude)
    {
        double fundamental = 440 * Math.Pow(2, (note - 69) / 12.0);
        int startSample = (int)(start * SampleRate);
        int length = (int)((duration + 0.4) * SampleRate);

        for (int harmonic = 1; harmonic <= 8; harmonic++)
        {
            // Stretched partials, as real piano strings have.
            double frequency = fundamental * harmonic * Math.Sqrt(1 + 0.0004 * harmonic * harmonic);
            if (frequency > 10000)
                break;

            double partialAmplitude = amplitude / Math.Pow(harmonic, 1.1);
            double decay = 1.5 + 0.6 * harmonic;

            for (int n = 0; n < length && startSample + n < samples.Length; n++)
            {
                double t = n / (double)SampleRate;
                double envelope = Math.Exp(-decay * t) * Math.Min(1, t / 0.004);
                if (t > duration)
                    envelope *= Math.Exp(-12 * (t - duration)); // key released, damper down

                samples[startSample + n] += (float)(partialAmplitude * envelope * Math.Sin(2 * Math.PI * frequency * t));
            }
        }
    }
}
