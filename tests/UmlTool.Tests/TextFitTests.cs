using System.Numerics;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class TextFitTests
{
    private static RasterDrawSurfaceStub Surface() => new();

    [Fact]
    public void LongLabels_WrapByWords_AndOverlongWordsByLetters()
    {
        var lines = TextFit.Wrap(Surface(), "Foglalasi adatok felvetele", 10f, 100f);
        Assert.Equal(new[] { "Foglalasi adatok", "felvetele" }, lines);

        var broken = TextFit.Wrap(Surface(), new string('a', 30), 10f, 50f);
        Assert.True(broken.Count > 1);
        Assert.Equal(30, broken.Sum(l => l.Length));
    }

    /// <summary>Csak a méréshez: egy betű a méret fele széles.</summary>
    private sealed class RasterDrawSurfaceStub : IDrawSurface
    {
        public Vector2 MeasureText(string text, float size = 13f) => new(text.Length * size * 0.5f, size);
        public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f) { }
        public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false) { }
        public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f) { }
        public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f) { }
        public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f) { }
        public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f) { }
        public void Text(Vector2 position, string text, Color color, float size = 13f) { }
        public void PushClip(Vector2 min, Vector2 max) { }
        public void PopClip() { }
    }
}
