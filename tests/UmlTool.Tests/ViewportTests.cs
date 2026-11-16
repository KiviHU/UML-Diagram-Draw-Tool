using System.Numerics;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class ViewportTests
{
    [Fact]
    public void WorldScreenRoundTrip()
    {
        var viewport = new Viewport { Offset = new Vector2(40, -20), DpiScale = 1.5f };
        viewport.ZoomAt(new Vector2(100, 100), 1.25f);

        var world = new Vector2(123.5f, 77f);
        var back = viewport.ScreenToWorld(viewport.WorldToScreen(world));

        Assert.True(Vector2.Distance(world, back) < 0.001f);
    }

    [Fact]
    public void ZoomAt_KeepsPointUnderCursor()
    {
        var viewport = new Viewport();
        var cursor = new Vector2(300, 200);
        var before = viewport.ScreenToWorld(cursor);

        viewport.ZoomAt(cursor, 2f);

        Assert.True(Vector2.Distance(before, viewport.ScreenToWorld(cursor)) < 0.001f);
    }

    [Fact]
    public void Zoom_IsClamped()
    {
        var viewport = new Viewport();
        viewport.ZoomAt(Vector2.Zero, 1000f);
        Assert.Equal(Viewport.MaxZoom, viewport.Zoom);

        viewport.ZoomAt(Vector2.Zero, 0.00001f);
        Assert.Equal(Viewport.MinZoom, viewport.Zoom);
    }

    [Fact]
    public void SnapToGrid_RoundsToEight()
    {
        Assert.Equal(new Vector2(16, 24), Viewport.SnapToGrid(new Vector2(19, 21)));
    }
}
