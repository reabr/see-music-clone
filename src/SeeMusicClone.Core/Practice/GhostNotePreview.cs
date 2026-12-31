using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Practice;

/// <summary>
/// The ghost-note preview: which keys light up on a connected MIDI keyboard while a song plays or
/// is practised. A note's key lights <see cref="LookAheadSeconds"/> before the note starts and
/// stays lit until the note ends (or until the player has hit it, when the caller leaves hit notes
/// out). Pure maths, so the rules can be tested without a device and the MIDI output only sends
/// the on/off changes.
/// </summary>
public static class GhostNotePreview
{
    /// <summary>How long before a note starts its key lights up.</summary>
    public const double LookAheadSeconds = 1.5;

    /// <summary>The MIDI notes to light at a moment in time: ascending, without repeats, 0..127 only.</summary>
    public static IReadOnlyList<int> LitNotesAt(IReadOnlyList<PianoNote> notes, double timeSeconds, double lookAheadSeconds = LookAheadSeconds)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var lit = new SortedSet<int>();
        foreach (var note in notes)
        {
            if (note.NoteNumber is < 0 or > 127)
                continue;
            if (timeSeconds >= note.StartTimeSeconds - lookAheadSeconds && timeSeconds < note.EndTimeSeconds)
                lit.Add(note.NoteNumber);
        }

        return lit.ToList();
    }

    /// <summary>
    /// The notes to switch on and the notes to switch off to go from one lit set to the next,
    /// both in ascending order. Duplicates in either list are ignored.
    /// </summary>
    public static (IReadOnlyList<int> TurnOn, IReadOnlyList<int> TurnOff) Changes(IEnumerable<int> previous, IEnumerable<int> current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        var before = previous.ToHashSet();
        var now = current.ToHashSet();
        var turnOn = now.Where(n => !before.Contains(n)).OrderBy(n => n).ToList();
        var turnOff = before.Where(n => !now.Contains(n)).OrderBy(n => n).ToList();
        return (turnOn, turnOff);
    }
}
