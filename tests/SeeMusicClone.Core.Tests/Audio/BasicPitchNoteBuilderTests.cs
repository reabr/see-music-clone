using SeeMusicClone.Core.Audio.Transcription;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class BasicPitchNoteBuilderTests
{
    private const int PitchCount = BasicPitchModel.PitchCount;
    private const int MiddleC = 60;
    private const int MiddleCIndex = MiddleC - PianoLayoutHelper.LowestNote;

    private static double FrameDuration => BasicPitchModel.FrameDurationSeconds;

    [Fact]
    public void Build_SeparatesRepeatedStrikesOfTheSameKey()
    {
        // The same key held down and struck again: sustain never drops, only a confident onset
        // (real strikes score 0.95+) marks the second strike. It must not be merged away.
        var onsets = NewMap(60, map =>
        {
            map[5, MiddleCIndex] = 0.97f;
            map[30, MiddleCIndex] = 0.97f;
        });

        var frames = NewMap(60, map => Fill(map, MiddleCIndex, 0, 60, 0.8f));

        var notes = BasicPitchNoteBuilder.Build(onsets, frames, new BasicPitchOptions(), FrameDuration);

        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.Equal(MiddleC, note.NoteNumber));
        Assert.Equal(5 * FrameDuration, notes[0].StartTimeSeconds, 1e-9);
        Assert.Equal(30 * FrameDuration, notes[1].StartTimeSeconds, 1e-9);

        // The first note must stop where the second begins rather than swallowing it.
        Assert.Equal(notes[1].StartTimeSeconds, notes[0].EndTimeSeconds, 1e-9);
    }

    [Fact]
    public void Build_MergesWeakOnsetOnHeldKeyIntoOneNote()
    {
        // With the (opt-in) re-trigger merge, a weak onset on a key that is still ringing with flat
        // sustain is treated as the model reacting to another key's attack: the held note stays whole.
        var onsets = NewMap(60, map =>
        {
            map[5, MiddleCIndex] = 0.97f;
            map[30, MiddleCIndex] = 0.6f;
        });

        var frames = NewMap(60, map => Fill(map, MiddleCIndex, 0, 60, 0.8f));

        var notes = BasicPitchNoteBuilder.Build(onsets, frames, new BasicPitchOptions { MergeRetriggers = true }, FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(5 * FrameDuration, note.StartTimeSeconds, 1e-9);
    }

    [Fact]
    public void Build_KeepsNoteAliveThroughShortEnergyDip()
    {
        // A decaying piano note dips below threshold briefly. Ending it there would chop one
        // note into several.
        var onsets = NewMap(60, map => map[2, MiddleCIndex] = 0.9f);
        var frames = NewMap(60, map =>
        {
            Fill(map, MiddleCIndex, 0, 60, 0.8f);
            Fill(map, MiddleCIndex, 20, 25, 0.1f);
        });

        var options = new BasicPitchOptions { InferOnsets = false };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(MiddleC, note.NoteNumber);
        Assert.Equal(60 * FrameDuration, note.EndTimeSeconds, 1e-9);
    }

    [Fact]
    public void Build_EndsNoteWhenEnergyStaysDownPastTheTolerance()
    {
        var onsets = NewMap(60, map => map[2, MiddleCIndex] = 0.9f);
        var frames = NewMap(60, map =>
        {
            Fill(map, MiddleCIndex, 0, 60, 0.8f);
            Fill(map, MiddleCIndex, 20, 40, 0.1f);
        });

        var options = new BasicPitchOptions { InferOnsets = false, EnergyToleranceFrames = 11 };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(20 * FrameDuration, note.EndTimeSeconds, 1e-9);
    }

    [Fact]
    public void Build_DiscardsNotesShorterThanTheMinimumLength()
    {
        var onsets = NewMap(60, map => map[10, MiddleCIndex] = 0.9f);
        var frames = NewMap(60, map => Fill(map, MiddleCIndex, 10, 14, 0.8f));

        var options = new BasicPitchOptions { InferOnsets = false };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        Assert.Empty(notes);
    }

    [Fact]
    public void Build_DoesNotEmitAPhantomNoteFromNeighbourSemitoneBleed()
    {
        // Model activations leak into the semitone above. Left alone, the melodia pass turns that
        // leak into a second note a semitone sharp on top of every real note.
        var onsets = NewMap(60, map => map[5, MiddleCIndex] = 0.9f);
        var frames = NewMap(60, map =>
        {
            Fill(map, MiddleCIndex, 0, 60, 0.9f);
            Fill(map, MiddleCIndex + 1, 0, 60, 0.5f);
        });

        var options = new BasicPitchOptions { InferOnsets = false, UseMelodiaTrick = true };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(MiddleC, note.NoteNumber);
    }

    [Fact]
    public void Build_MapsTheLowestPitchIndexToA0()
    {
        var onsets = NewMap(60, map => map[5, 0] = 0.9f);
        var frames = NewMap(60, map => Fill(map, 0, 0, 60, 0.8f));

        var notes = BasicPitchNoteBuilder.Build(onsets, frames, new BasicPitchOptions(), FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(PianoLayoutHelper.LowestNote, note.NoteNumber);
    }

    [Fact]
    public void Build_HonorsTheConfiguredNoteRange()
    {
        var onsets = NewMap(60, map =>
        {
            map[5, 0] = 0.9f;
            map[5, MiddleCIndex] = 0.9f;
        });

        var frames = NewMap(60, map =>
        {
            Fill(map, 0, 0, 60, 0.8f);
            Fill(map, MiddleCIndex, 0, 60, 0.8f);
        });

        var options = new BasicPitchOptions { InferOnsets = false, MinimumMidiNote = 40 };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        var note = Assert.Single(notes);
        Assert.Equal(MiddleC, note.NoteNumber);
    }

    [Fact]
    public void Build_DerivesVelocityFromSustainEnergy()
    {
        var onsets = NewMap(60, map =>
        {
            map[5, MiddleCIndex] = 0.9f;
            map[5, MiddleCIndex + 4] = 0.9f;
        });

        var frames = NewMap(60, map =>
        {
            Fill(map, MiddleCIndex, 0, 60, 0.9f);
            Fill(map, MiddleCIndex + 4, 0, 60, 0.4f);
        });

        var options = new BasicPitchOptions { InferOnsets = false };
        var notes = BasicPitchNoteBuilder.Build(onsets, frames, options, FrameDuration);

        var loud = Assert.Single(notes, n => n.NoteNumber == MiddleC);
        var quiet = Assert.Single(notes, n => n.NoteNumber == MiddleC + 4);
        Assert.True(loud.Velocity > quiet.Velocity);
        Assert.InRange(loud.Velocity, 1, 127);
        Assert.InRange(quiet.Velocity, 1, 127);
    }

    [Fact]
    public void Build_ReturnsNothingForAnEmptyMap()
    {
        var notes = BasicPitchNoteBuilder.Build(
            new PitchActivationMap(0, PitchCount),
            new PitchActivationMap(0, PitchCount),
            new BasicPitchOptions(),
            FrameDuration);

        Assert.Empty(notes);
    }

    [Fact]
    public void Build_RejectsMismatchedMapShapes()
    {
        Assert.Throws<ArgumentException>(() => BasicPitchNoteBuilder.Build(
            new PitchActivationMap(10, PitchCount),
            new PitchActivationMap(20, PitchCount),
            new BasicPitchOptions(),
            FrameDuration));
    }

    private static PitchActivationMap NewMap(int frameCount, Action<PitchActivationMap> fill)
    {
        var map = new PitchActivationMap(frameCount, PitchCount);
        fill(map);
        return map;
    }

    private static void Fill(PitchActivationMap map, int pitch, int startFrame, int endFrame, float value)
    {
        for (var frame = startFrame; frame < endFrame; frame++)
            map[frame, pitch] = value;
    }
}
