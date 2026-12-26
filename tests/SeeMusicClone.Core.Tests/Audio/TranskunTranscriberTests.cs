using SeeMusicClone.Core.Audio.Transcription;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class TranskunTranscriberTests
{
    private const int SampleRate = TranskunModel.SampleRate;

    [Fact]
    public void ModelFiles_AreCopiedNextToTheLibrary()
    {
        Assert.True(File.Exists(Path.Combine(TranskunModel.DefaultModelFolder, TranskunModel.BackboneFileName)));
        Assert.True(File.Exists(Path.Combine(TranskunModel.DefaultModelFolder, TranskunModel.HeadsFileName)));
    }

    [Fact]
    public void Model_CpuOnly_DoesNotUseDirectMl()
    {
        using var model = new TranskunModel(useDirectMl: false);

        Assert.False(model.IsUsingDirectMl);
    }

    [Fact]
    public void ToSustainPedal_KeepsOnlySustainTrackAsJoinedSpans()
    {
        var events = new[]
        {
            new TranskunEvent { Pitch = -64, Start = 0.0, End = 1.0 },
            new TranskunEvent { Pitch = -64, Start = 0.8, End = 2.0 },
            new TranskunEvent { Pitch = -67, Start = 3.0, End = 4.0 }, // soft pedal
            new TranskunEvent { Pitch = 60, Start = 0.1, End = 0.3 }
        };

        var pedal = Assert.Single(TranskunTranscriber.ToSustainPedal(events));

        Assert.Equal(0.0, pedal.StartTimeSeconds);
        Assert.Equal(2.0, pedal.EndTimeSeconds);
    }

    [Fact]
    public void SegmentGeometry_MatchesTranskunMakeFrame()
    {
        Assert.Equal(691, TranskunModel.SegmentFrames);
        Assert.Equal(90, TranskunModel.TrackCount);
        Assert.Equal(21, TranskunModel.TrackPitches[2]);
        Assert.Equal(108, TranskunModel.TrackPitches[^1]);
    }

    [Fact]
    public void MissingModelFolder_ThrowsFileNotFound()
    {
        using var engine = new TranskunTranscriber(@"Z:\missing\models");

        Assert.Throws<FileNotFoundException>(() => engine.TranscribeSamples(new float[SampleRate]));
    }

    [Fact]
    public void Transcribe_PianoLikeTones_FindsTheNotesAtTheRightTimes()
    {
        // C4, E4, G4 one after another, then a C major chord; decaying harmonic tones.
        var plan = new (int Note, double Start, double Length)[]
        {
            (60, 0.5, 0.8), (64, 1.5, 0.8), (67, 2.5, 0.8),
            (60, 3.5, 1.2), (64, 3.5, 1.2), (67, 3.5, 1.2)
        };
        var samples = Synthesize(plan, seconds: 5.5);

        using var engine = new TranskunTranscriber();
        var notes = engine.TranscribeSamples(samples);

        foreach (var (note, start, _) in plan)
            Assert.Contains(notes, n => n.NoteNumber == note && Math.Abs(n.StartTimeSeconds - start) < 0.08);
        Assert.All(notes, n => Assert.InRange(n.Velocity, 1, 127));
    }

    [Fact]
    public void Transcribe_Silence_ReturnsNoNotes()
    {
        using var engine = new TranskunTranscriber();

        Assert.Empty(engine.TranscribeSamples(new float[3 * SampleRate]));
    }

    private static float[] Synthesize((int Note, double Start, double Length)[] plan, double seconds)
    {
        var samples = new float[(int)(seconds * SampleRate)];
        foreach (var (note, start, length) in plan)
        {
            double f = 440 * Math.Pow(2, (note - 69) / 12.0);
            int s0 = (int)(start * SampleRate);
            int count = (int)(length * SampleRate);
            for (int i = 0; i < count && s0 + i < samples.Length; i++)
            {
                double t = (double)i / SampleRate;
                double env = Math.Exp(-3 * t) * Math.Min(1, t * 400) * Math.Min(1, (count - i) / 400.0);
                double v = 0;
                for (int h = 1; h <= 6; h++)
                    v += Math.Sin(2 * Math.PI * f * h * t) / (h * h);
                samples[s0 + i] += (float)(0.15 * env * v);
            }
        }

        return samples;
    }
}
