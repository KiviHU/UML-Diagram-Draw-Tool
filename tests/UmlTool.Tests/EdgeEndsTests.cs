using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Az élek végei: a párhuzamos élek ne takarják egymást, és minden kapcsolat vége jól látható legyen.</summary>
public class EdgeEndsTests
{
    private static (UmlModel Model, Diagram Diagram, UmlClass A, UmlClass B) Scene(Vector2 aAt, Vector2 bAt)
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        UmlClass Add(string name, Vector2 at)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            model.Add(c);
            diagram.Nodes.Add(new DiagramNode(c.Id, at, new Vector2(160, 100)));
            return c;
        }
        return (model, diagram, Add("A", aAt), Add("B", bAt));
    }

    private static DiagramEdge Connect(UmlModel model, Diagram diagram, CanvasToolKind kind, UmlClass from, UmlClass to)
    {
        ClassDiagramCommands.Connect(model, diagram, CanvasTools.CreateRelationship(kind, from.Id, to.Id)).Execute();
        return diagram.Edges[^1];
    }

    [Fact]
    public void SingleEdge_RunsBetweenTheCenters()
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        var edge = Connect(model, diagram, CanvasToolKind.Generalization, a, b);

        var route = EdgeGeometry.Route(edge, diagram);

        Assert.Equal(50f, route[0].Y, 3);
        Assert.Equal(50f, route[^1].Y, 3);
    }

    [Fact]
    public void EdgesBetweenTheSamePair_RunSideBySide()
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        var first = Connect(model, diagram, CanvasToolKind.Generalization, a, b);
        var second = Connect(model, diagram, CanvasToolKind.Composition, a, b);

        var r1 = EdgeGeometry.Route(first, diagram);
        var r2 = EdgeGeometry.Route(second, diagram);

        Assert.True(MathF.Abs(r1[0].Y - r2[0].Y) >= EdgeGeometry.ParallelSpacing - 0.5f);
        Assert.True(MathF.Abs(r1[^1].Y - r2[^1].Y) >= EdgeGeometry.ParallelSpacing - 0.5f);
        // Mindkét él a dobozok határán indul és érkezik.
        Assert.Equal(160f, r1[0].X, 3);
        Assert.Equal(400f, r1[^1].X, 3);
    }

    [Fact]
    public void ReverseEdge_StaysOnItsOwnSide()
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        var forward = Connect(model, diagram, CanvasToolKind.Dependency, a, b);
        var backward = Connect(model, diagram, CanvasToolKind.Dependency, b, a);

        var rf = EdgeGeometry.Route(forward, diagram);
        var rb = EdgeGeometry.Route(backward, diagram);

        // A két irányú él nem eshet egybe: a vonalaik legalább az élköz távolságra futnak egymástól.
        Assert.True(MathF.Abs(rf[0].Y - rb[^1].Y) >= EdgeGeometry.ParallelSpacing - 0.5f);
    }

    [Fact]
    public void ParallelEdges_StayInsideTheBoxes_EvenWhenManyAreDrawn()
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        for (var i = 0; i < 6; i++) Connect(model, diagram, CanvasToolKind.Association, a, b);

        foreach (var edge in diagram.Edges)
        {
            var route = EdgeGeometry.Route(edge, diagram);
            Assert.InRange(route[0].Y, 0f, 100f);
            Assert.InRange(route[^1].Y, 0f, 100f);
        }
    }

    [Theory]
    [InlineData(CanvasToolKind.Association)]
    [InlineData(CanvasToolKind.Aggregation)]
    [InlineData(CanvasToolKind.Composition)]
    public void NewAssociation_IsNavigableTowardsTheTarget(CanvasToolKind kind)
    {
        var relationship = (UmlAssociation)CanvasTools.CreateRelationship(kind, ElementId.New(), ElementId.New());

        Assert.False(relationship.Navigable1);
        Assert.True(relationship.Navigable2);
    }

    [Theory]
    [InlineData(CanvasToolKind.Association)]
    [InlineData(CanvasToolKind.Aggregation)]
    [InlineData(CanvasToolKind.Composition)]
    public void NewAssociation_DrawsAnArrowAtTheTarget(CanvasToolKind kind)
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        var edge = Connect(model, diagram, kind, a, b);
        var surface = new RecordingSurface();

        new ClassNotation().DrawEdge(edge, diagram, model, surface, selected: false);

        // A nyílhegy két szára a célvégen (x = 400) ér össze.
        Assert.Equal(2, surface.Lines.Count(l => MathF.Abs(l.A.X - 400f) < 0.01f));
    }

    [Fact]
    public void Composition_LineStartsAtTheFarCornerOfTheDiamond()
    {
        var (model, diagram, a, b) = Scene(new Vector2(0, 0), new Vector2(400, 0));
        var edge = Connect(model, diagram, CanvasToolKind.Composition, a, b);
        var surface = new RecordingSurface();

        new ClassNotation().DrawEdge(edge, diagram, model, surface, selected: false);

        var line = surface.Polylines.Single();
        Assert.Equal(50f, line[0].Y, 3);   // a vonal a középvonalon indul, nem a rombusz oldalsó csúcsából
        Assert.True(line[0].X > 160f);      // és a rombusz mögött kezdődik
    }
}
