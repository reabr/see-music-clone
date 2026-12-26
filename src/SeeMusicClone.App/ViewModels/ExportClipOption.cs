namespace SeeMusicClone.App.ViewModels;

/// <summary>An entry in the export clip picker: the whole song, or the best section of a set length.</summary>
public sealed record ExportClipOption(string DisplayName, double? TargetSeconds)
{
    public override string ToString() => DisplayName;
}
