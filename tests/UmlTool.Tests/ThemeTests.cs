using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class ThemeTests
{
    [Fact]
    public void ById_ReturnsTheme_AndFallsBackToLight()
    {
        Assert.Same(Themes.Dark, Themes.ById("dark"));
        Assert.Same(Themes.Dark, Themes.ById("DARK"));
        Assert.Same(Themes.Light, Themes.ById("light"));
        Assert.Same(Themes.Light, Themes.ById(null));
        Assert.Same(Themes.Light, Themes.ById("nincs-ilyen"));
    }

    [Fact]
    public void ThemeIds_AreUnique()
    {
        Assert.Equal(Themes.All.Count, Themes.All.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void Use_ScopesTheme_ToCurrentBlock()
    {
        var before = NotationStyle.Current;
        using (NotationStyle.Use(Themes.Dark))
        {
            Assert.Equal(Themes.Dark.Background, NotationStyle.Background);
            Assert.Equal(Themes.Dark.Surface, NotationStyle.Surface);
        }
        Assert.Same(before, NotationStyle.Current);
    }

    [Fact]
    public void Use_DoesNotLeakToOtherThreads()
    {
        Theme? seenOnOtherThread = null;
        using (NotationStyle.Use(Themes.Dark))
        {
            var thread = new Thread(() => seenOnOtherThread = NotationStyle.Current);
            thread.Start();
            thread.Join();
        }
        Assert.NotSame(Themes.Dark, seenOnOtherThread);
    }

    [Fact]
    public void Dark_Canvas_IsDarkerThanLight_AndTextIsLighter()
    {
        static int Luma(Color c) => c.R + c.G + c.B;
        Assert.True(Luma(Themes.Dark.Background) < Luma(Themes.Light.Background));
        Assert.True(Luma(Themes.Dark.Text) > Luma(Themes.Light.Text));
        Assert.True(Themes.Dark.IsDark);
        Assert.False(Themes.Light.IsDark);
    }

    [Fact]
    public void Export_DefaultsToLightWhiteBackground_AndCanUseDarkTheme()
    {
        var (model, diagram) = Sample();
        var notation = new ClassNotation();

        var light = DiagramExporter.ToSvg(diagram, model, notation, null);
        Assert.Contains("fill=\"#ffffff\"", light, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#1e1f24", light, StringComparison.OrdinalIgnoreCase);

        var dark = DiagramExporter.ToSvg(diagram, model, notation, null, Themes.Dark);
        Assert.Contains("#1e1f24", dark, StringComparison.OrdinalIgnoreCase); // a sötét téma háttere
    }

    [Fact]
    public void Export_IgnoresGlobalTheme_ByDefault()
    {
        var (model, diagram) = Sample();
        var notation = new ClassNotation();
        var expected = DiagramExporter.ToSvg(diagram, model, notation, null);

        var previous = NotationStyle.Current;
        try
        {
            NotationStyle.Current = Themes.Dark;
            Assert.Equal(expected, DiagramExporter.ToSvg(diagram, model, notation, null));
        }
        finally
        {
            NotationStyle.Current = previous;
        }
    }

    [Fact]
    public void AllThemes_AreFindableById()
    {
        foreach (var theme in Themes.All) Assert.Same(theme, Themes.ById(theme.Id));
        Assert.Same(Themes.Paper, Themes.ById("paper"));
        Assert.Same(Themes.Neon, Themes.ById("neon"));
        Assert.True(Themes.Neon.Glow);
        Assert.False(Themes.Light.Glow);
        Assert.False(Themes.Paper.Glow);
    }

    [Fact]
    public void Paint_WithGlowTheme_DrawsHaloUnderEveryOutline()
    {
        var (model, diagram) = Sample();
        var notation = new ClassNotation();

        var plain = new CountingSurface();
        using (NotationStyle.Use(Themes.Light)) DiagramPainter.Paint(diagram, model, notation, plain);
        var glowing = new CountingSurface();
        using (NotationStyle.Use(Themes.Neon)) DiagramPainter.Paint(diagram, model, notation, glowing);

        Assert.True(glowing.Strokes > plain.Strokes);
        Assert.Equal(plain.Texts, glowing.Texts); // a szöveget nem sokszorozza
    }

    [Fact]
    public void GlowSurface_HaloIsWiderAndMoreTransparent()
    {
        var rec = new CountingSurface();
        new GlowDrawSurface(rec).Line(Vector2.Zero, new Vector2(10, 0), new Color(255, 0, 0), 2f);

        Assert.Equal(2, rec.LineCalls.Count);
        Assert.True(rec.LineCalls[0].Thickness > rec.LineCalls[1].Thickness);
        Assert.True(rec.LineCalls[0].Color.A < rec.LineCalls[1].Color.A);
    }

    private sealed class CountingSurface : IDrawSurface
    {
        public int Strokes;
        public int Texts;
        public List<(Color Color, float Thickness)> LineCalls { get; } = new();

        public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f) { Strokes++; LineCalls.Add((color, thickness)); }
        public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false) => Strokes++;
        public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f) => Strokes++;
        public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f) => Strokes++;
        public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f) => Strokes++;
        public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f) => Strokes++;
        public void Text(Vector2 position, string text, Color color, float size = 13f) => Texts++;
        public Vector2 MeasureText(string text, float size = 13f) => new(text.Length * 6f, size);
        public void PushClip(Vector2 min, Vector2 max) { }
        public void PopClip() { }
    }

    private static (UmlModel Model, Diagram Diagram) Sample()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "T", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        var dog = new UmlClass(ElementId.New()) { Name = "Kutya" };
        var cat = new UmlClass(ElementId.New()) { Name = "Macska" };
        ClassDiagramCommands.CreateClass(model, diagram, dog, new Vector2(0, 0)).Execute();
        ClassDiagramCommands.CreateClass(model, diagram, cat, new Vector2(300, 100)).Execute();
        ClassDiagramCommands.Connect(model, diagram, new UmlAssociation(ElementId.New(), dog.Id, cat.Id)).Execute();
        return (model, diagram);
    }
}
