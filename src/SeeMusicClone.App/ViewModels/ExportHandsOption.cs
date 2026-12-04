using SeeMusicClone.Core.Batch;

namespace SeeMusicClone.App.ViewModels;

/// <summary>
/// An entry in the export hands picker: one video with both hands, one hand only, or one
/// video for each (both, right, left).
/// </summary>
public sealed record ExportHandsOption(string DisplayName, IReadOnlyList<ExportHands> Videos)
{
    public override string ToString() => DisplayName;

    /// <summary>File name ending and title ending for a video of these hands.</summary>
    public static string GetSuffix(ExportHands hands) => hands switch
    {
        ExportHands.RightOnly => " - Right hand",
        ExportHands.LeftOnly => " - Left hand",
        _ => string.Empty
    };
}
