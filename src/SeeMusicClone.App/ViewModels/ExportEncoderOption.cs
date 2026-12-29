namespace SeeMusicClone.App.ViewModels;

/// <summary>Video encoder picker entry on the Export tab; Value is a <c>VideoEncoders</c> name.</summary>
public sealed record ExportEncoderOption(string DisplayName, string Value)
{
    public override string ToString() => DisplayName;
}
