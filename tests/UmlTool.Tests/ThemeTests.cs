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
