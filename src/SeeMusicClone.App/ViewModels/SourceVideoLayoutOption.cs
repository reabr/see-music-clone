using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.App.ViewModels;

/// <summary>Entry in the footage layout picker: where the source video sits in exports.</summary>
public sealed record SourceVideoLayoutOption(string DisplayName, OverlayVideoLayout Layout)
{
    public override string ToString() => DisplayName;
}
