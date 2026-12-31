using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class PerspectiveViewTests
{
    [Fact]
    public void ScaleAt_IsOneAtTheKeyboardAndFarScaleAtTheTop()
    {
        const double height = 800;

        Assert.Equal(1.0, PerspectiveView.ScaleAt(height, height), 9);
        Assert.Equal(PerspectiveView.FarScale, PerspectiveView.ScaleAt(0, height), 9);
    }

    [Fact]
    public void ScaleAt_GrowsEvenlyFromTopToKeyboard()
    {
        const double height = 800;
        double middle = PerspectiveView.ScaleAt(height / 2, height);

        Assert.Equal((PerspectiveView.FarScale + 1.0) / 2, middle, 9);
        Assert.True(PerspectiveView.ScaleAt(600, height) > PerspectiveView.ScaleAt(200, height));
    }

    [Theory]
    [InlineData(-50)]
    [InlineData(900)]
    public void ScaleAt_ClampsToTheVisibleRange(double y)
    {
        Assert.InRange(PerspectiveView.ScaleAt(y, 800), PerspectiveView.FarScale, 1.0);
    }

    [Fact]
    public void ScaleAt_ZeroHeightArea_DoesNotDivideByZero()
    {
        Assert.Equal(1.0, PerspectiveView.ScaleAt(10, 0));
    }

    [Fact]
    public void MapX_LeavesTheCentreAloneAndPullsTheSidesInwardAtTheTop()
    {
        const double centerX = 640, height = 800;

        Assert.Equal(centerX, PerspectiveView.MapX(centerX, centerX, 0, height), 9);
        // A key to the right of centre is drawn closer to the centre at the top than at the keyboard.
        double top = PerspectiveView.MapX(800, centerX, 0, height);
        double bottom = PerspectiveView.MapX(800, centerX, height, height);
        Assert.Equal(800, bottom, 9);
        Assert.InRange(top, centerX, 800);
        Assert.Equal(centerX + (800 - centerX) * PerspectiveView.FarScale, top, 9);
    }

    [Fact]
    public void MapRect_MakesATrapezoidNarrowerAtTheTopWithBothEdgesCentred()
    {
        const double centerX = 640, height = 800;
        var quad = PerspectiveView.MapRect(600, 100, 680, 400, centerX, height);

        Assert.Equal(80 * PerspectiveView.ScaleAt(400, height), quad.BottomWidth, 9);
        Assert.Equal(80 * PerspectiveView.ScaleAt(100, height), quad.TopWidth, 9);
        Assert.True(quad.TopWidth < quad.BottomWidth);

        // Same centre line top and bottom.
        double topCenter = (quad.TopLeft.X + quad.TopRight.X) / 2;
        double bottomCenter = (quad.BottomLeft.X + quad.BottomRight.X) / 2;
        Assert.Equal(topCenter, bottomCenter, 9);
        Assert.Equal(100, quad.TopLeft.Y, 9);
        Assert.Equal(400, quad.BottomLeft.Y, 9);
    }

    [Fact]
    public void MapRect_AtTheKeyboardEdge_KeepsTheFullWidth()
    {
        var quad = PerspectiveView.MapRect(100, 700, 180, 800, 640, 800);

        Assert.Equal(100, quad.BottomLeft.X, 9);
        Assert.Equal(180, quad.BottomRight.X, 9);
    }

    [Fact]
    public void FromRect_IsTheFlatRectangle()
    {
        var quad = PerspectiveQuad.FromRect(10, 20, 30, 60);

        Assert.Equal(10, quad.TopLeft.X);
        Assert.Equal(20, quad.TopLeft.Y);
        Assert.Equal(30, quad.TopRight.X);
        Assert.Equal(60, quad.BottomRight.Y);
        Assert.Equal(quad.TopWidth, quad.BottomWidth);
    }

    [Fact]
    public void PointAt_MapsFractionsToTheQuad()
    {
        var quad = PerspectiveQuad.FromRect(100, 50, 140, 250);

        Assert.Equal(new PerspectivePoint(100, 50), quad.PointAt(0, 0));
        Assert.Equal(new PerspectivePoint(140, 50), quad.PointAt(1, 0));
        Assert.Equal(new PerspectivePoint(140, 250), quad.PointAt(1, 1));
        Assert.Equal(new PerspectivePoint(100, 250), quad.PointAt(0, 1));
        Assert.Equal(new PerspectivePoint(120, 150), quad.PointAt(0.5, 0.5));
    }

    [Fact]
    public void PointAt_OnAPerspectiveQuad_FollowsTheNarrowTopEdge()
    {
        var quad = PerspectiveView.MapRect(600, 0, 680, 800, 640, 800);

        var top = quad.PointAt(1, 0);
        var bottom = quad.PointAt(1, 1);

        Assert.Equal(quad.TopRight, top);
        Assert.Equal(quad.BottomRight, bottom);
        Assert.Equal(640, quad.PointAt(0.5, 0.5).X, 9); // the centre lane stays straight
        Assert.True(top.X < bottom.X);
    }

    [Fact]
    public void PointAt_ClampsFractionsOutsideTheNote()
    {
        var quad = PerspectiveQuad.FromRect(0, 0, 10, 10);

        Assert.Equal(quad.TopLeft, quad.PointAt(-2, -2));
        Assert.Equal(quad.BottomRight, quad.PointAt(5, 5));
    }

    [Fact]
    public void CrystalFractions_StayInsideTheNoteAndCoverItSymmetrically()
    {
        foreach (var (x, y) in NoteShapeGeometry.CrystalOutline
                     .Concat(NoteShapeGeometry.CrystalLeftFacet)
                     .Concat(NoteShapeGeometry.CrystalRightFacet)
                     .Concat(NoteShapeGeometry.CrystalCenterFacet))
        {
            Assert.InRange(x, 0.0, 1.0);
            Assert.InRange(y, 0.0, 1.0);
        }

        // Left and right facets mirror each other around the centre line.
        Assert.Equal(
            NoteShapeGeometry.CrystalLeftFacet.OrderBy(p => p.Y).ThenBy(p => p.X),
            NoteShapeGeometry.CrystalRightFacet.Select(p => (X: 1 - p.X, Y: p.Y)).OrderBy(p => p.Y).ThenBy(p => p.X));
        Assert.Equal(4, NoteShapeGeometry.CrystalCenterFacet.Length);
    }
}
