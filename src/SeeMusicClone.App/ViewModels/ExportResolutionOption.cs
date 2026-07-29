namespace SeeMusicClone.App.ViewModels;

/// <summary>An entry in the export resolution/aspect-ratio picker.</summary>
public sealed record ExportResolutionOption(string DisplayName, int Width, int Height)
{
    public override string ToString() => DisplayName;
}
