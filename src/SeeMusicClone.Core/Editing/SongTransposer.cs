using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Editing;

public static class SongTransposer
{
    /// <summary>
    /// Shifts every note by <paramref name="semitones"/> without changing its timing, velocity or
    /// hand. Notes that would fall outside the 88 piano keys are dropped. Zero returns a copy.
    /// </summary>
    public static IReadOnlyList<PianoNote> Transpose(IReadOnlyList<PianoNote> notes, int semitones)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var result = new List<PianoNote>(notes.Count);
        foreach (var note in notes)
        {
            var number = note.NoteNumber + semitones;
            if (number < PianoLayoutHelper.LowestNote || number > PianoLayoutHelper.HighestNote)
                continue;

            result.Add(new PianoNote
            {
                NoteNumber = number,
                StartTimeSeconds = note.StartTimeSeconds,
                DurationSeconds = note.DurationSeconds,
                Velocity = note.Velocity,
                Channel = note.Channel,
                Hand = note.Hand
            });
        }

        return result;
    }

    /// <summary>How many notes <see cref="Transpose"/> would drop for this shift.</summary>
    public static int CountOutOfRange(IReadOnlyList<PianoNote> notes, int semitones) =>
        notes.Count(n =>
            n.NoteNumber + semitones < PianoLayoutHelper.LowestNote ||
            n.NoteNumber + semitones > PianoLayoutHelper.HighestNote);
}
