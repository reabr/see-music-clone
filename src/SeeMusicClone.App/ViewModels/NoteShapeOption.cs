using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.App.ViewModels;

/// <summary>Entry in the note shape picker: how each falling note is drawn.</summary>
public sealed record NoteShapeOption(string DisplayName, NoteBodyShape Shape)
{
    public override string ToString() => DisplayName;
}
