using SeeMusicClone.Core.Models;

namespace SeeMusicClone.App.Controls;

public sealed class NotesEditedEventArgs : EventArgs
{
    public NotesEditedEventArgs(IReadOnlyList<PianoNote> notes, string action)
    {
        Notes = notes;
        Action = action;
    }

    /// <summary>The full edited note list, ready to replace the song's notes.</summary>
    public IReadOnlyList<PianoNote> Notes { get; }

    /// <summary>Short label for the edit, e.g. "Move note", used for undo and the status bar.</summary>
    public string Action { get; }
}
