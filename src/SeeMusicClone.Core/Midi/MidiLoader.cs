using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Midi;

/// <summary>
/// Loads a .mid/.midi file and flattens it into a list of absolute-time PianoNotes,
/// filtered to the 88-key piano range.
/// </summary>
public static class MidiLoader
{
    public static MidiSong Load(string filePath)
    {
        var midiFile = MidiFile.Read(filePath);
        var tempoMap = midiFile.GetTempoMap();

        var notes = new List<PianoNote>();
        double maxEnd = 0;
        var trackHands = GetTrackHands(midiFile);
        var trackChunks = midiFile.GetTrackChunks().ToList();

        foreach (var (note, trackIndex) in trackChunks.SelectMany((chunk, i) => chunk.GetNotes().Select(n => (n, i))))
        {
            if (note.Channel == 9)
                continue; // GM percussion channel — note numbers are drum IDs, not pitches

            if (note.NoteNumber < PianoLayoutHelper.LowestNote || note.NoteNumber > PianoLayoutHelper.HighestNote)
                continue; // outside 88-key range, ignore for the visualization

            var startMetric = note.TimeAs<MetricTimeSpan>(tempoMap);
            var endMetric = TimeConverter.ConvertTo<MetricTimeSpan>(note.Time + note.Length, tempoMap);

            var start = startMetric.TotalMicroseconds / 1_000_000.0;
            var end = endMetric.TotalMicroseconds / 1_000_000.0;

            notes.Add(new PianoNote
            {
                NoteNumber = note.NoteNumber,
                StartTimeSeconds = start,
                DurationSeconds = Math.Max(0.01, end - start),
                Velocity = note.Velocity,
                Channel = note.Channel,
                Hand = trackHands.GetValueOrDefault(trackIndex, Hand.Unknown)
            });

            if (end > maxEnd) maxEnd = end;
        }

        notes.Sort((a, b) => a.StartTimeSeconds.CompareTo(b.StartTimeSeconds));

        return new MidiSong
        {
            FilePath = filePath,
            Notes = notes,
            DurationSeconds = maxEnd + 1.0, // small tail so last note fully falls through
            SustainPedal = ReadSustainPedal(midiFile, tempoMap, maxEnd)
        };
    }

    /// <summary>
    /// Sustain pedal (CC 64, value 64 or more = down) as spans, so the pedal survives when the
    /// notes are written out again (one-hand exports, Save MIDI). Percussion channel ignored.
    /// </summary>
    private static IReadOnlyList<PedalSpan> ReadSustainPedal(MidiFile midiFile, TempoMap tempoMap, double songEnd)
    {
        var changes = midiFile.GetTimedEvents()
            .Where(e => e.Event is ControlChangeEvent cc && cc.ControlNumber == 64 && cc.Channel != 9)
            .Select(e => (Seconds: e.TimeAs<MetricTimeSpan>(tempoMap).TotalMicroseconds / 1_000_000.0,
                          Down: ((ControlChangeEvent)e.Event).ControlValue >= 64))
            .OrderBy(c => c.Seconds);

        var spans = new List<PedalSpan>();
        double? downAt = null;
        foreach (var (seconds, down) in changes)
        {
            if (down && downAt == null)
                downAt = seconds;
            else if (!down && downAt != null)
            {
                spans.Add(new PedalSpan(downAt.Value, seconds));
                downAt = null;
            }
        }

        if (downAt != null && songEnd > downAt.Value)
            spans.Add(new PedalSpan(downAt.Value, songEnd));

        return PedalSpan.Normalize(spans);
    }

    /// <summary>
    /// Piano MIDI files exported from notation software usually have one track per hand. When there
    /// are exactly two tracks with piano-range notes and their average pitches are clearly apart, the
    /// higher one is the right hand. Anything else is left to <c>HandAssigner</c>.
    /// </summary>
    private static Dictionary<int, Hand> GetTrackHands(MidiFile midiFile)
    {
        var pitched = midiFile.GetTrackChunks()
            .Select((chunk, index) => (Index: index, Notes: chunk.GetNotes()
                .Where(n => n.Channel != 9 && n.NoteNumber >= PianoLayoutHelper.LowestNote && n.NoteNumber <= PianoLayoutHelper.HighestNote)
                .Select(n => (int)n.NoteNumber).ToList()))
            .Where(t => t.Notes.Count > 0)
            .ToList();

        if (pitched.Count != 2)
            return new Dictionary<int, Hand>();

        double first = pitched[0].Notes.Average(), second = pitched[1].Notes.Average();
        if (Math.Abs(first - second) < 5)
            return new Dictionary<int, Hand>();

        return first > second
            ? new Dictionary<int, Hand> { [pitched[0].Index] = Hand.Right, [pitched[1].Index] = Hand.Left }
            : new Dictionary<int, Hand> { [pitched[0].Index] = Hand.Left, [pitched[1].Index] = Hand.Right };
    }

    public static IEnumerable<string> FindMidiFiles(string folder)
    {
        return Directory.EnumerateFiles(folder, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".mid", StringComparison.OrdinalIgnoreCase)
                     || f.EndsWith(".midi", StringComparison.OrdinalIgnoreCase));
    }
}
