using ControlChangeEvent = Melanchall.DryWetMidi.Core.ControlChangeEvent;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Midi;

public sealed class MidiWriterTests
{
    // One tick at 120 BPM / 480 ticks per quarter note is ~1.04 ms, so a couple of ticks of
    // rounding is the most a round trip can lose.
    private const double TimeToleranceSeconds = 0.003;

    [Fact]
    public void Write_RoundTripsNotesThroughMidiLoader()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"see-music-writer-{Guid.NewGuid():N}.mid");

        var original = new MidiSong
        {
            FilePath = "transcription.wav",
            SourceType = SongSourceType.Audio,
            DurationSeconds = 3.0,
            Notes = new[]
            {
                // A chord, to prove overlapping notes survive the write.
                NewNote(60, 0.25, 1.5, 80),
                NewNote(64, 0.25, 1.5, 72),
                NewNote(67, 0.25, 1.5, 64),
                NewNote(21, 2.00, 0.5, 110),
                NewNote(108, 2.00, 0.5, 40)
            }
        };

        try
        {
            MidiWriter.Write(original, filePath);
            var reloaded = MidiLoader.Load(filePath);

            Assert.Equal(original.Notes.Count, reloaded.Notes.Count);

            foreach (var expected in original.Notes)
            {
                var actual = Assert.Single(reloaded.Notes, n => n.NoteNumber == expected.NoteNumber);
                Assert.Equal(expected.StartTimeSeconds, actual.StartTimeSeconds, TimeToleranceSeconds);
                Assert.Equal(expected.DurationSeconds, actual.DurationSeconds, TimeToleranceSeconds);
                Assert.Equal(expected.Velocity, actual.Velocity);
            }
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Write_ReplacesZeroVelocityWhichWouldSilenceTheNote()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"see-music-writer-{Guid.NewGuid():N}.mid");

        try
        {
            MidiWriter.Write(new[] { NewNote(60, 0.0, 1.0, 0) }, filePath);
            var reloaded = MidiLoader.Load(filePath);

            var note = Assert.Single(reloaded.Notes);
            Assert.Equal(1, note.Velocity);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Write_SkipsNotesOutsideTheMidiRange()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"see-music-writer-{Guid.NewGuid():N}.mid");

        try
        {
            MidiWriter.Write(new[] { NewNote(60, 0.0, 1.0, 90), NewNote(200, 0.0, 1.0, 90) }, filePath);
            var reloaded = MidiLoader.Load(filePath);

            Assert.Single(reloaded.Notes);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Write_RoundTripsSustainPedalThroughMidiLoader()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"see-music-writer-{Guid.NewGuid():N}.mid");
        var song = new MidiSong
        {
            Notes = new[] { NewNote(60, 0.0, 0.2, 90), NewNote(64, 1.0, 0.2, 90) },
            SustainPedal = new[] { new PedalSpan(0.05, 0.9), new PedalSpan(1.0, 2.5) }
        };

        try
        {
            MidiWriter.Write(song, filePath);
            var reloaded = MidiLoader.Load(filePath);

            Assert.Equal(2, reloaded.SustainPedal.Count);
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(song.SustainPedal[i].StartTimeSeconds, reloaded.SustainPedal[i].StartTimeSeconds, TimeToleranceSeconds);
                Assert.Equal(song.SustainPedal[i].EndTimeSeconds, reloaded.SustainPedal[i].EndTimeSeconds, TimeToleranceSeconds);
            }
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void Build_WithoutPedal_WritesNoControlChanges()
    {
        var midi = MidiWriter.Build(new[] { NewNote(60, 0.0, 1.0, 90) });

        Assert.DoesNotContain(midi.Chunks.OfType<Melanchall.DryWetMidi.Core.TrackChunk>().SelectMany(c => c.Events),
            e => e is ControlChangeEvent);
    }

    [Fact]
    public void PedalSpan_Normalize_JoinsOverlapsAndDropsEmptySpans()
    {
        var spans = PedalSpan.Normalize(new[]
        {
            new PedalSpan(2.0, 3.0),
            new PedalSpan(0.0, 1.0),
            new PedalSpan(0.5, 1.5),
            new PedalSpan(4.0, 4.0)
        });

        Assert.Equal(new[] { new PedalSpan(0.0, 1.5), new PedalSpan(2.0, 3.0) }, spans);
    }

    private static PianoNote NewNote(int noteNumber, double start, double duration, int velocity) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = velocity,
        Channel = 0
    };
}
