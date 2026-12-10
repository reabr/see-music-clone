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
        Write(song.Notes, filePath, beatsPerMinute, song.SustainPedal);
    }

    public static void Write(
        IReadOnlyList<PianoNote> notes,
        string filePath,
        double beatsPerMinute = DefaultBeatsPerMinute,
        IReadOnlyList<PedalSpan>? sustainPedal = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        Build(notes, beatsPerMinute, sustainPedal).Write(filePath, overwriteFile: true);
    }

    /// <summary>
    /// The notes as an in-memory MIDI file (used for playback and for writing). The sustain pedal
    /// becomes CC 64 down/up messages on every channel a track's notes use.
    /// </summary>
    public static MidiFile Build(
        IReadOnlyList<PianoNote> notes,
        double beatsPerMinute = DefaultBeatsPerMinute,
        IReadOnlyList<PedalSpan>? sustainPedal = null)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(beatsPerMinute);

        var tempoMap = TempoMap.Create(
            new TicksPerQuarterNoteTimeDivision(TicksPerQuarterNote),
            Tempo.FromBeatsPerMinute(beatsPerMinute));

        // One track per hand (right first, like notation software exports) so the hands survive a
        // round trip; MidiLoader reads two such tracks back as right and left hand.
        bool hasHands = notes.Any(n => n.Hand != Hand.Unknown);
        var tracks = hasHands
            ? new[] { notes.Where(n => n.IsRightHand), notes.Where(n => !n.IsRightHand) }
            : new[] { notes.AsEnumerable() };

        var pedal = PedalSpan.Normalize(sustainPedal ?? Array.Empty<PedalSpan>());
        var chunks = tracks
            .Select(trackNotes =>
            {
                var midiNotes = ToMidiNotes(trackNotes, tempoMap);
                var objects = new List<ITimedObject>(midiNotes);
                if (midiNotes.Count > 0)
                    objects.AddRange(ToPedalEvents(pedal, midiNotes.Select(n => n.Channel).Distinct(), tempoMap));
                return objects.ToTrackChunk();
            })
            .Where(chunk => chunk.Events.Count > 0)
            .ToArray();

        var midiFile = new MidiFile(chunks.Length > 0 ? chunks : new[] { new TrackChunk() });
        midiFile.ReplaceTempoMap(tempoMap);
        return midiFile;
    }

    private static List<Note> ToMidiNotes(IEnumerable<PianoNote> notes, TempoMap tempoMap)
    {
        var midiNotes = new List<Note>();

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

        return midiNotes;
    }

    private const int SustainController = 64;

    private static IEnumerable<TimedEvent> ToPedalEvents(
        IReadOnlyList<PedalSpan> pedal, IEnumerable<FourBitNumber> channels, TempoMap tempoMap)
    {
        var channelList = channels.ToList();
        foreach (var span in pedal)
        {
            var down = TimeConverter.ConvertFrom(ToMetric(span.StartTimeSeconds), tempoMap);
            // Normalize joins touching spans, but rounding to ticks could still make a span end on
            // the tick the next one starts; keep every span at least one tick long.
            var up = Math.Max(down + 1, TimeConverter.ConvertFrom(ToMetric(span.EndTimeSeconds), tempoMap));
            foreach (var channel in channelList)
            {
                yield return new TimedEvent(new ControlChangeEvent((SevenBitNumber)SustainController, (SevenBitNumber)127) { Channel = channel }, down);
                yield return new TimedEvent(new ControlChangeEvent((SevenBitNumber)SustainController, (SevenBitNumber)0) { Channel = channel }, up);
            }
        }
    }

    private static MetricTimeSpan ToMetric(double seconds) =>
        new((long)Math.Round(Math.Max(0, seconds) * 1_000_000));
}
