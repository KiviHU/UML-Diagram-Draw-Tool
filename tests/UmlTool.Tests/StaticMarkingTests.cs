using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A statikus tagot aláhúzás jelöli (a "static" szó nem jelenik meg), a védettet "#".</summary>
public class StaticMarkingTests
{
    private static (UmlModel Model, Diagram Diagram, UmlClass Class) Scene(params string[] attributes)
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        var c = new UmlClass(ElementId.New()) { Name = "A" };
        model.Add(c);
        diagram.Nodes.Add(new DiagramNode(c.Id, Vector2.Zero, new Vector2(240, 140)));
        foreach (var text in attributes) ClassDiagramCommands.AddProperty(c, text)!.Execute();
        return (model, diagram, c);
    }

    [Fact]
    public void TheDiagram_UnderlinesAStaticMember_AndDropsTheWord()
    {
        var (model, diagram, c) = Scene("static - szamlalo: int", "- nev: String");
        ClassDiagramCommands.AddOperation(c, "static # peldany(): A")!.Execute();
        var surface = new RecordingSurface();

        new ClassNotation().DrawNode(diagram.Nodes[0], model, surface, selected: false);

        Assert.True(surface.HasText("- szamlalo: int"));
        Assert.True(surface.HasText("# peldany(): A"));
        Assert.DoesNotContain(surface.Texts, t => t.Text.Contains("static"));
        // Egy-egy aláhúzás a két statikus tag alatt, közvetlenül a szövegük alatt.
        foreach (var shown in new[] { "- szamlalo: int", "# peldany(): A" })
        {
            var text = surface.Texts.Single(t => t.Text == shown).Position;
            Assert.Contains(surface.Lines, l => l.A.Y == l.B.Y && MathF.Abs(l.A.X - text.X) < 0.01f
                                                && l.A.Y > text.Y && l.A.Y < text.Y + NotationStyle.RowHeight);
        }
        // A nem statikus tag alatt nincs vonal.
        var plain = surface.Texts.Single(t => t.Text == "- nev: String").Position;
        Assert.DoesNotContain(surface.Lines, l => l.A.Y == l.B.Y && MathF.Abs(l.A.X - plain.X) < 0.01f
                                                  && l.A.Y > plain.Y && l.A.Y < plain.Y + NotationStyle.RowHeight);
    }

    [Fact]
    public void AProtectedMember_IsShownWithAHash()
    {
        var (model, diagram, _) = Scene("# titok: int");
        var surface = new RecordingSurface();

        new ClassNotation().DrawNode(diagram.Nodes[0], model, surface, selected: false);

        Assert.True(surface.HasText("# titok: int"));
    }

    [Fact]
    public void TheTypedForm_StillRoundTripsWithTheStaticWord()
    {
        var (_, _, c) = Scene("static # szamlalo: int");
        var property = c.Properties.Single();

        Assert.Equal("static # szamlalo: int", UmlSyntax.Format(property));
        Assert.Equal("# szamlalo: int", UmlSyntax.Display(property));
        Assert.True(UmlSyntax.ParseProperty(UmlSyntax.Format(property)).Value!.IsStatic);
    }
}
