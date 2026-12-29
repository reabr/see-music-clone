using SeeMusicClone.Core.Models;

namespace SeeMusicClone.App.ViewModels;

/// <summary>Entry in the note labels picker: what is written on the white keys.</summary>
public sealed record NoteLabelOption(string DisplayName, NoteLabelStyle Style)
{
    public override string ToString() => DisplayName;
}
