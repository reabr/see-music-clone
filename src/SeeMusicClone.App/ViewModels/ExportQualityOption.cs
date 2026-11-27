namespace SeeMusicClone.App.ViewModels;

/// <summary>An entry in the export quality picker: x264 CRF plus encoder preset.</summary>
public sealed record ExportQualityOption(string DisplayName, int Crf, string Preset)
{
    public override string ToString() => DisplayName;
}
