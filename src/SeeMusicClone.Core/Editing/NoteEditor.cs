using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Editing;

/// <summary>
/// Pure edits on a note list for the note editor. Edited lists come back sorted by start time
/// (then pitch) and keep the untouched notes as they were, so their hand colour survives.
/// </summary>
public static class NoteEditor
{
    public const double DefaultNoteDurationSeconds = 0.25;
    public const double MinimumDurationSeconds = 0.05;

    /// <summary>A new note at a position; right hand above middle C, left hand below.</summary>
    public static PianoNote CreateNote(int noteNumber, double startSeconds, double durationSeconds)
    {
        var clampedNumber = Math.Clamp(noteNumber, PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote);
        return new PianoNote
        {
            NoteNumber = clampedNumber,
            StartTimeSeconds = Math.Max(0, startSeconds),
            DurationSeconds = Math.Max(MinimumDurationSeconds, durationSeconds),
            Velocity = 80,
            Hand = clampedNumber >= PianoLayoutHelper.MiddleC ? Hand.Right : Hand.Left
        };
    }

    /// <summary>The same note at a new pitch and start time, keeping its length, velocity and hand.</summary>
    public static PianoNote MoveNote(PianoNote note, int noteNumber, double startSeconds) => new()
    {
        NoteNumber = Math.Clamp(noteNumber, PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote),
        StartTimeSeconds = Math.Max(0, startSeconds),
        DurationSeconds = note.DurationSeconds,
        Velocity = note.Velocity,
        Channel = note.Channel,
        Hand = note.Hand
    };

    public static IReadOnlyList<PianoNote> Add(IReadOnlyList<PianoNote> notes, PianoNote note) =>
        Sort(notes.Append(note));

    public static IReadOnlyList<PianoNote> Remove(IReadOnlyList<PianoNote> notes, PianoNote note) =>
        notes.Where(n => !ReferenceEquals(n, note)).ToList();

    /// <summary>Puts <paramref name="replacement"/> in place of <paramref name="note"/>.</summary>
    public static IReadOnlyList<PianoNote> Replace(IReadOnlyList<PianoNote> notes, PianoNote note, PianoNote replacement) =>
        Sort(notes.Select(n => ReferenceEquals(n, note) ? replacement : n));

    /// <summary>
    /// Snaps every note's start to the nearest grid line and its length to at least one grid step.
    /// </summary>
    public static IReadOnlyList<PianoNote> Quantize(IReadOnlyList<PianoNote> notes, double gridSeconds)
    {
        if (gridSeconds <= 0)
            return notes.ToList();

        return Sort(notes.Select(note =>
        {
            var start = Math.Max(0, Math.Round(note.StartTimeSeconds / gridSeconds) * gridSeconds);
            var duration = Math.Max(gridSeconds, Math.Round(note.DurationSeconds / gridSeconds) * gridSeconds);
            return new PianoNote
            {
                NoteNumber = note.NoteNumber,
                StartTimeSeconds = start,
                DurationSeconds = duration,
                Velocity = note.Velocity,
                Channel = note.Channel,
                Hand = note.Hand
            };
        }));
    }

    /// <summary>Nearest grid line for a time, clamped to zero, e.g. for a newly added note.</summary>
    public static double SnapToGrid(double seconds, double gridSeconds)
    {
        if (gridSeconds <= 0)
            return Math.Max(0, seconds);

        return Math.Max(0, Math.Round(seconds / gridSeconds) * gridSeconds);
    }

    private static IReadOnlyList<PianoNote> Sort(IEnumerable<PianoNote> notes) =>
        notes.OrderBy(n => n.StartTimeSeconds).ThenBy(n => n.NoteNumber).ToList();
}
