using System.Numerics;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Átugró ívek az élek kereszteződésénél.</summary>
public class EdgeJumpTests
{
    private static readonly Color Black = new(0, 0, 0);

    private static readonly IReadOnlyList<Vector2> Horizontal = new[] { new Vector2(0, 100), new Vector2(200, 100) };
    private static readonly IReadOnlyList<Vector2> Vertical = new[] { new Vector2(100, 0), new Vector2(100, 200) };

    private static IDrawSurface SurfaceFor(RecordingSurface inner, int index, params IReadOnlyList<Vector2>[] routes) =>
        EdgeJumpSurface.For(inner, index, routes);

    [Fact]
    public void WhereAHorizontalAndAVerticalEdgeCross_TheHorizontalOneArcsOver()
    {
        var recorded = new RecordingSurface();
        SurfaceFor(recorded, 0, Horizontal, Vertical).Polyline(Horizontal.ToArray(), Black);

        var line = recorded.Polylines.Single();
        Assert.True(line.Length > 4);
        Assert.Equal(new Vector2(0, 100), line[0]);
        Assert.Equal(new Vector2(200, 100), line[^1]);
        // Az ív a vonal fölé (kisebb y) domborodik a kereszteződésnél, a sugara 5.
        Assert.Equal(100f - EdgeJumpSurface.Radius, line.Min(p => p.Y), 2);
        Assert.All(line, p => Assert.True(p.Y <= 100.001f));
        Assert.Contains(line, p => MathF.Abs(p.X - 100f) < 0.5f && p.Y < 96f);
    }

    [Fact]
    public void TheVerticalEdge_IsDrawnUnbroken()
    {
        var recorded = new RecordingSurface();
        SurfaceFor(recorded, 1, Horizontal, Vertical).Polyline(Vertical.ToArray(), Black);

        Assert.Equal(2, recorded.Polylines.Single().Length);
    }

    [Fact]
    public void AnEdgeWithoutCrossings_IsDrawnOnTheOriginalSurface()
    {
        var recorded = new RecordingSurface();
        var far = new[] { new Vector2(0, 300), new Vector2(200, 300) };

        var surface = SurfaceFor(recorded, 0, Horizontal, far);

        Assert.Same(recorded, surface);
    }

    [Fact]
    public void ACrossingRightNextToAnEnd_GetsNoArc_BecauseTheArrowheadIsThere()
    {
        var recorded = new RecordingSurface();
        var shortVertical = new[] { new Vector2(100, 0), new Vector2(100, 110) };

        SurfaceFor(recorded, 0, Horizontal, shortVertical).Polyline(Horizontal.ToArray(), Black);
        var other = new RecordingSurface();
        SurfaceFor(other, 0, new[] { new Vector2(0, 100), new Vector2(110, 100) }, Vertical).Polyline(new[] { new Vector2(0, 100), new Vector2(110, 100) }, Black);

        Assert.Equal(2, recorded.Polylines.Single().Length);
        Assert.Equal(2, other.Polylines.Single().Length);
    }

    [Fact]
    public void ACornerNextToTheCrossing_GetsNoArc()
    {
        var recorded = new RecordingSurface();
        var bent = new[] { new Vector2(0, 100), new Vector2(104, 100), new Vector2(104, 300) };

        SurfaceFor(recorded, 0, bent, Vertical).Polyline(bent, Black);

        Assert.Equal(3, recorded.Polylines.Single().Length);
    }

    [Fact]
    public void ADashedLine_IsCutAtTheArc_AndTheArcIsDrawnOnce()
    {
        var recorded = new RecordingSurface();
        var surface = SurfaceFor(recorded, 0, Horizontal, Vertical);

        for (var x = 0f; x < 200f; x += 11f) surface.Line(new Vector2(x, 100), new Vector2(MathF.Min(x + 7f, 200f), 100), Black);

        Assert.Single(recorded.Polylines);
        // A dobozba eső tartományban (95..105) nem marad egyenes vonal.
        Assert.DoesNotContain(recorded.Lines, l => MathF.Max(l.A.X, l.B.X) > 95.01f && MathF.Min(l.A.X, l.B.X) < 104.99f);
    }

    [Fact]
    public void ArrowheadLines_AreNotTouched()
    {
        var recorded = new RecordingSurface();
        var surface = SurfaceFor(recorded, 0, Horizontal, Vertical);

        surface.Line(new Vector2(200, 100), new Vector2(190, 95), Black);

        Assert.Single(recorded.Lines);
        Assert.Equal((new Vector2(200, 100), new Vector2(190, 95)), recorded.Lines[0]);
    }

    [Fact]
    public void ObliqueCrossings_LetTheLaterEdgeArcOver()
    {
        var first = new[] { new Vector2(0, 0), new Vector2(200, 200) };
        var second = new[] { new Vector2(0, 200), new Vector2(200, 0) };

        var earlier = new RecordingSurface();
        SurfaceFor(earlier, 0, first, second).Polyline(first, Black);
        var later = new RecordingSurface();
        SurfaceFor(later, 1, first, second).Polyline(second, Black);

        Assert.Equal(2, earlier.Polylines.Single().Length);
        Assert.True(later.Polylines.Single().Length > 4);
    }

    [Fact]
    public void ParallelEdges_NeverJump()
    {
        var recorded = new RecordingSurface();
        var parallel = new[] { new Vector2(0, 100), new Vector2(200, 100) };

        var surface = SurfaceFor(recorded, 0, Horizontal, parallel);

        Assert.Same(recorded, surface);
    }
}
