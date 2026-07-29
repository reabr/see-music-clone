using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Midi;

/// <summary>
/// Writes absolute-time <see cref="PianoNote"/>s back out as a standard .mid file.
/// This is the counterpart to <see cref="MidiLoader"/> and is what turns a transcription
/// into a file other software can open.
/// </summary>
public static class MidiWriter
{
    private const int TicksPerQuarterNote = 480;

    /// <summary>
    /// Notes are stored at absolute times in seconds, so the tempo is only a grid for the
    /// resulting file. 120 BPM keeps the tick maths exact without claiming a tempo we did not measure.
    /// </summary>
    public const double DefaultBeatsPerMinute = 120.0;

    public static void Write(MidiSong song, string filePath, double beatsPerMinute = DefaultBeatsPerMinute)
    {
        ArgumentNullException.ThrowIfNull(song);
        Write(song.Notes, filePath, beatsPerMinute);
    }

    public static void Write(
        IReadOnlyList<PianoNote> notes,
        string filePath,
        double beatsPerMinute = DefaultBeatsPerMinute)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(beatsPerMinute);

        var tempoMap = TempoMap.Create(
            new TicksPerQuarterNoteTimeDivision(TicksPerQuarterNote),
            Tempo.FromBeatsPerMinute(beatsPerMinute));

        var midiNotes = new List<Note>(notes.Count);

        foreach (var note in notes)
        {
            if (note.NoteNumber is < 0 or > 127)
                continue;

            var startTicks = TimeConverter.ConvertFrom(ToMetric(note.StartTimeSeconds), tempoMap);
            var lengthTicks = LengthConverter.ConvertFrom(
                ToMetric(note.DurationSeconds), startTicks, tempoMap);

            midiNotes.Add(new Note((SevenBitNumber)note.NoteNumber, Math.Max(1, lengthTicks), startTicks)
            {
                // Velocity 0 is a note-off in the MIDI wire format, so a note must never carry it.
                Velocity = (SevenBitNumber)Math.Clamp(note.Velocity, 1, 127),
                Channel = (FourBitNumber)Math.Clamp(note.Channel, 0, 15)
            });
        }

        var midiFile = new MidiFile(midiNotes.ToTrackChunk());
        midiFile.ReplaceTempoMap(tempoMap);
        midiFile.Write(filePath, overwriteFile: true);
    }

    private static MetricTimeSpan ToMetric(double seconds) =>
        new((long)Math.Round(Math.Max(0, seconds) * 1_000_000));
}
