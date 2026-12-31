namespace SeeMusicClone.Core.Batch;

/// <summary>
/// Manual fit of the source video in <see cref="OverlayVideoLayout.KeyboardAligned"/> exports:
/// the footage is rotated about its centre, scaled, then moved by a percentage of the frame's
/// width and height. The user lines the footage's keyboard up with where the notes land.
/// </summary>
/// <param name="OffsetXPercent">Horizontal move, percent of the frame width: positive moves the footage right.</param>
/// <param name="OffsetYPercent">Vertical move, percent of the frame height: positive moves the footage down.</param>
/// <param name="Scale">Zoom: 1 shows the footage covering the whole frame, 2 doubles it, 0.5 halves it.</param>
/// <param name="RotationDegrees">Rotation about the frame centre: positive turns the footage clockwise.</param>
public readonly record struct OverlayVideoFit(
    double OffsetXPercent,
    double OffsetYPercent,
    double Scale,
    double RotationDegrees)
{
    /// <summary>The footage as it is: covering the frame, no move, zoom or turn.</summary>
    public static OverlayVideoFit Identity => new(0, 0, 1, 0);

    public bool IsIdentity =>
        Math.Abs(OffsetXPercent) < 1e-9 &&
        Math.Abs(OffsetYPercent) < 1e-9 &&
        Math.Abs(Scale - 1) < 1e-9 &&
        Math.Abs(RotationDegrees) < 1e-9;
}
