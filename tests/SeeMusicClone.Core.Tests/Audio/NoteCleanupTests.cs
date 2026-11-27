using SeeMusicClone.Core.Audio.Transcription;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class NoteCleanupTests
{
    private const double FrameSeconds = 0.01;

    private static PianoNote Note(int number, double start, double duration, int velocity) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = velocity
    };

    [Theory]
    [InlineData(12)]
    [InlineData(19)]
    [InlineData(24)]
    [InlineData(31)]
    public void SuppressOvertones_RemovesQuietNoteAtHarmonicIntervalAboveLouderNote(int interval)
    {
        var bass = Note(45, 0.0, 2.0, 90);
        var ghost = Note(45 + interval, 0.5, 0.5, 50);

        var kept = NoteCleanup.SuppressOvertones(new[] { bass, ghost }, 0.75);

        Assert.Equal(new[] { bass }, kept);
    }

    [Fact]
    public void SuppressOvertones_KeepsRealOctavePlayedAsLoud()
    {
        var low = Note(45, 0.0, 1.0, 90);
        var high = Note(57, 0.0, 1.0, 85);

        var kept = NoteCleanup.SuppressOvertones(new[] { low, high }, 0.75);

        Assert.Equal(2, kept.Count);
    }

    [Fact]
    public void SuppressOvertones_KeepsNonHarmonicIntervalsAndNotesAfterTheLowNoteEnds()
    {
        var bass = Note(48, 0.0, 1.0, 100);
        var third = Note(52, 0.2, 0.5, 40);       // a major third is not a harmonic interval here
        var laterOctave = Note(60, 1.2, 0.5, 40); // bass has already stopped

        var kept = NoteCleanup.SuppressOvertones(new[] { bass, third, laterOctave }, 0.75);

        Assert.Equal(3, kept.Count);
    }

    [Fact]
    public void MergeRetriggers_JoinsSplitHeldNoteWithoutEnergyDip()
    {
        var frames = Activation(pitch: 39, frameCount: 200, value: _ => 0.8f);
        var first = Note(60, 0.0, 0.5, 80);
        var second = Note(60, 0.5, 0.7, 70);

        var merged = NoteCleanup.MergeRetriggers(new[] { first, second }, Weak(200), frames, FrameSeconds, 0.22, 0.93);

        var note = Assert.Single(merged);
        Assert.Equal(0.0, note.StartTimeSeconds, precision: 6);
        Assert.Equal(1.2, note.DurationSeconds, precision: 6);
        Assert.Equal(80, note.Velocity);
    }

    [Fact]
    public void MergeRetriggers_KeepsRealRestrikeWhereEnergyRisesAgain()
    {
        // Energy decays to 0.3 just before frame 50, then jumps back to 0.9: the key was struck again.
        var frames = Activation(pitch: 39, frameCount: 200, value: f => f < 50 ? 0.3f : 0.9f);
        var first = Note(60, 0.0, 0.5, 80);
        var second = Note(60, 0.5, 0.7, 90);

        var merged = NoteCleanup.MergeRetriggers(new[] { first, second }, Weak(200), frames, FrameSeconds, 0.22, 0.93);

        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void MergeRetriggers_KeepsSameKeyNotesSeparatedByAGap()
    {
        var frames = Activation(pitch: 39, frameCount: 300, value: _ => 0.8f);
        var first = Note(60, 0.0, 0.5, 80);
        var later = Note(60, 1.5, 0.5, 80);

        var merged = NoteCleanup.MergeRetriggers(new[] { first, later }, Weak(300), frames, FrameSeconds, 0.22, 0.93);

        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void MergeRetriggers_KeepsConfidentOnsetEvenWithFlatEnergy()
    {
        var frames = Activation(pitch: 39, frameCount: 200, value: _ => 0.8f);
        var onsets = Activation(pitch: 39, frameCount: 200, value: f => f == 50 ? 0.97f : 0f);
        var first = Note(60, 0.0, 0.5, 80);
        var second = Note(60, 0.5, 0.7, 80);

        var merged = NoteCleanup.MergeRetriggers(new[] { first, second }, onsets, frames, FrameSeconds, 0.22, 0.93);

        Assert.Equal(2, merged.Count);
    }

    // Onset head barely reacting, as it does on a ringing key when a different key is struck.
    private static PitchActivationMap Weak(int frameCount) => Activation(pitch: 39, frameCount, value: _ => 0.6f);

    private static PitchActivationMap Activation(int pitch, int frameCount, Func<int, float> value)
    {
        var map = new PitchActivationMap(frameCount, 88);
        for (int f = 0; f < frameCount; f++)
            map[f, pitch] = value(f);
        return map;
    }
}
