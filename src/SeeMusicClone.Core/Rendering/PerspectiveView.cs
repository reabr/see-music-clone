namespace SeeMusicClone.Core.Rendering;

/// <summary>Shape of the falling notes in the live view and in exported videos.</summary>
public enum NoteBodyShape
{
    /// <summary>The classic glossy rounded bar.</summary>
    Bar,

    /// <summary>A faceted crystal: a bright centre, a lighter right facet and a darker left facet.</summary>
    Crystal,

    /// <summary>A 3D block: the bar with a lit top face that gives it depth.</summary>
    Block
}

/// <summary>A point in the perspective view (pixels).</summary>
public readonly record struct PerspectivePoint(double X, double Y);

/// <summary>
/// A note drawn in perspective: a quadrilateral whose top edge is narrower than its bottom edge
/// (both centred on the same lane). <see cref="PointAt"/> maps fractions across the note (0..1
/// left to right, 0..1 top to bottom) onto the quad, so shapes built from fractions keep their
/// layout in both the flat and the perspective view.
/// </summary>
public readonly record struct PerspectiveQuad(PerspectivePoint TopLeft, PerspectivePoint TopRight, PerspectivePoint BottomRight, PerspectivePoint BottomLeft)
{
    /// <summary>The plain rectangle of a flat (non-perspective) note.</summary>
    public static PerspectiveQuad FromRect(double left, double top, double right, double bottom) =>
        new(new PerspectivePoint(left, top), new PerspectivePoint(right, top), new PerspectivePoint(right, bottom), new PerspectivePoint(left, bottom));

    public double TopWidth => TopRight.X - TopLeft.X;

    public double BottomWidth => BottomRight.X - BottomLeft.X;

    private double LeftAt(double fy) => TopLeft.X + (BottomLeft.X - TopLeft.X) * fy;

    private double RightAt(double fy) => TopRight.X + (BottomRight.X - TopRight.X) * fy;

    /// <summary>The point at fractions <paramref name="fx"/> across and <paramref name="fy"/> down the note (clamped to its edges).</summary>
    public PerspectivePoint PointAt(double fx, double fy)
    {
        double f = Math.Clamp(fy, 0, 1);
        double left = LeftAt(f);
        double right = RightAt(f);
        double x = left + (right - left) * Math.Clamp(fx, 0, 1);
        return new PerspectivePoint(x, TopLeft.Y + (BottomLeft.Y - TopLeft.Y) * f);
    }
}

/// <summary>
/// The "3D depth" perspective for the falling notes: the lanes narrow towards a vanishing point
/// above the keyboard. The keyboard edge (y = fallAreaHeight) keeps its full width and the top of
/// the fall area (y = 0) is drawn at <see cref="FarScale"/> of it. Pure maths, so the live view
/// and the exported video place every note the same way.
/// </summary>
public static class PerspectiveView
{
    /// <summary>Width of the lanes at the top of the fall area, relative to the keyboard edge.</summary>
    public const double FarScale = 0.62;

    /// <summary>Horizontal scale at a height: 1 at the keyboard edge, <see cref="FarScale"/> at the top.</summary>
    public static double ScaleAt(double y, double fallAreaHeight, double farScale = FarScale)
    {
        if (fallAreaHeight <= 0)
            return 1;

        double t = Math.Clamp(y / fallAreaHeight, 0, 1);
        return farScale + (1 - farScale) * t;
    }

    /// <summary>Maps a flat x onto the lane at a height: the centre stays put, the sides pull in with the scale.</summary>
    public static double MapX(double x, double centerX, double y, double fallAreaHeight, double farScale = FarScale) =>
        centerX + (x - centerX) * ScaleAt(y, fallAreaHeight, farScale);

    public static PerspectivePoint MapPoint(double x, double y, double centerX, double fallAreaHeight, double farScale = FarScale) =>
        new(MapX(x, centerX, y, fallAreaHeight, farScale), y);

    /// <summary>Maps a flat rectangle onto its perspective quad: the top edge is narrower than the bottom edge.</summary>
    public static PerspectiveQuad MapRect(double left, double top, double right, double bottom, double centerX, double fallAreaHeight, double farScale = FarScale) =>
        new(
            MapPoint(left, top, centerX, fallAreaHeight, farScale),
            MapPoint(right, top, centerX, fallAreaHeight, farScale),
            MapPoint(right, bottom, centerX, fallAreaHeight, farScale),
            MapPoint(left, bottom, centerX, fallAreaHeight, farScale));
}

/// <summary>
/// Geometry of the note shapes as fractions of the note's width and height, shared by the live
/// view and the exported video so both draw the same crystal and 3D block.
/// </summary>
public static class NoteShapeGeometry
{
    /// <summary>Outline of a crystal note: an elongated gem with clipped top and bottom corners.</summary>
    public static readonly (double X, double Y)[] CrystalOutline =
    {
        (0.28, 0), (0.72, 0), (1, 0.16), (1, 0.84), (0.72, 1), (0.28, 1), (0, 0.84), (0, 0.16)
    };

    public static readonly (double X, double Y)[] CrystalLeftFacet = { (0.28, 0), (0.28, 1), (0, 0.84), (0, 0.16) };

    public static readonly (double X, double Y)[] CrystalRightFacet = { (0.72, 0), (1, 0.16), (1, 0.84), (0.72, 1) };

    public static readonly (double X, double Y)[] CrystalCenterFacet = { (0.28, 0), (0.72, 0), (0.72, 1), (0.28, 1) };

    /// <summary>Back edge of a block's top face: inset each side by this share of the note width.</summary>
    public const double BlockTopInset = 0.16;

    /// <summary>How far a block's top face reaches back above the note, as a share of the note width.</summary>
    public const double BlockTopDepth = 0.26;
}
