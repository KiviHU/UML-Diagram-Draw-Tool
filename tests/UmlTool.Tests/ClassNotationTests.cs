using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Rajzfelület, amely a hívásokat rögzíti: a jelölésrajzolók grafika nélkül tesztelhetők vele.</summary>
internal sealed class RecordingSurface : IDrawSurface
{
    public List<(Vector2 A, Vector2 B)> Lines = new();
    public List<Vector2[]> Polylines = new();
    public List<(Vector2 Min, Vector2 Max, Color Fill)> Rects = new();
    public List<(Vector2[] Points, Color Stroke, Color Fill)> Polygons = new();
    public List<(Vector2 Position, string Text)> Texts = new();
    public int Clips;
    public int Unclipped;

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f) => Lines.Add((a, b));
    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false) => Polylines.Add(points.ToArray());
    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f) => Rects.Add((min, max, fill));
    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f) => Rects.Add((min, max, fill));
    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f) { }
    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f) => Polygons.Add((points.ToArray(), stroke, fill));
    public void Text(Vector2 position, string text, Color color, float size = 13f) => Texts.Add((position, text));
    public Vector2 MeasureText(string text, float size = 13f) => new(text.Length * size * 0.55f, size * 1.2f);
    public void PushClip(Vector2 min, Vector2 max) => Clips++;
    public void PopClip() { Clips--; if (Clips < 0) Unclipped++; }

    public bool HasText(string text) => Texts.Any(t => t.Text == text);
}

public class ClassNotationTests
{
    private readonly ClassNotation _notation = new();

    private static (UmlModel Model, Diagram Diagram) Scene() =>
        (new UmlModel(), new Diagram(ElementId.New(), "d", DiagramKind.Class));

    private static DiagramNode Place(UmlModel model, Diagram diagram, UmlElement element, Vector2 position)
    {
        model.Add(element);
        var node = new DiagramNode(element.Id, position, new Vector2(160, 100));
        diagram.Nodes.Add(node);
        return node;
    }

    private static UmlClass Class(string name, params string[] members)
    {
        var c = new UmlClass(ElementId.New()) { Name = name };
        foreach (var member in members)
        {
            var cmd = ClassDiagramCommands.AddProperty(c, member);
            cmd!.Execute();
        }
        return c;
    }

    [Fact]
    public void Measure_GrowsWithContent()
    {
        var (model, diagram) = Scene();
        var small = Place(model, diagram, Class("A"), Vector2.Zero);
        var wide = Place(model, diagram, Class("B", "+ aVeryLongAttributeNameThatNeedsRoom: SomeLongTypeName"), Vector2.Zero);
        var tall = Place(model, diagram, Class("C", "+ a: int", "+ b: int", "+ c: int", "+ d: int"), Vector2.Zero);
        var surface = new RecordingSurface();

        var smallSize = _notation.Measure(small, model, surface);
        Assert.True(_notation.Measure(wide, model, surface).X > smallSize.X);
        Assert.True(_notation.Measure(tall, model, surface).Y > smallSize.Y);
        Assert.True(smallSize.X >= NotationStyle.MinWidth);
    }

    [Fact]
    public void Interface_ShowsStereotypeAndIsTallerThanClass()
    {
        var (model, diagram) = Scene();
        var cls = Place(model, diagram, new UmlClass(ElementId.New()) { Name = "X" }, Vector2.Zero);
        var iface = Place(model, diagram, new UmlInterface(ElementId.New()) { Name = "IX" }, Vector2.Zero);
        var surface = new RecordingSurface();

        Assert.True(_notation.Measure(iface, model, surface).Y > _notation.Measure(cls, model, surface).Y);

        _notation.DrawNode(iface, model, surface, selected: false);
        Assert.True(surface.HasText("«interface»"));
        Assert.True(surface.HasText("IX"));
    }

    [Fact]
    public void DrawNode_ShowsMembersInitialValueAndAbstractMarker_ClipBalanced()
    {
        var (model, diagram) = Scene();
        var c = Class("Account", "- balance: int [1] = 0");
        c.IsAbstract = true;
        ClassDiagramCommands.AddOperation(c, "+ deposit(amount: int): void")!.Execute();
        var node = Place(model, diagram, c, Vector2.Zero);
        var surface = new RecordingSurface();

        _notation.DrawNode(node, model, surface, selected: false);

        Assert.True(surface.HasText("Account {abstract}"));
        Assert.True(surface.HasText("- balance: int [1] = 0")); // a kezdőérték látszik
        Assert.True(surface.HasText("+ deposit(amount: int): void"));
        Assert.Equal(0, surface.Clips);
        Assert.Equal(0, surface.Unclipped);
    }

    [Fact]
    public void StaticMember_IsUnderlined()
    {
        var (model, diagram) = Scene();
        var node = Place(model, diagram, Class("A", "static - count: int"), Vector2.Zero);
        var withStatic = new RecordingSurface();
        _notation.DrawNode(node, model, withStatic, false);

        var (model2, diagram2) = Scene();
        var node2 = Place(model2, diagram2, Class("A", "- count: int"), Vector2.Zero);
        var without = new RecordingSurface();
        _notation.DrawNode(node2, model2, without, false);

        Assert.Equal(without.Lines.Count + 1, withStatic.Lines.Count);
    }

    [Fact]
    public void Enumeration_ShowsLiterals()
    {
        var (model, diagram) = Scene();
        var e = new UmlEnumeration(ElementId.New()) { Name = "Status" };
        e.Literals.AddRange(new[] { "ACTIVE", "INACTIVE" });
        var node = Place(model, diagram, e, Vector2.Zero);
        var surface = new RecordingSurface();

        _notation.DrawNode(node, model, surface, false);

        Assert.True(surface.HasText("«enumeration»"));
        Assert.True(surface.HasText("ACTIVE"));
        Assert.True(surface.HasText("INACTIVE"));
    }

    private (UmlModel, Diagram, UmlClass, UmlClass) TwoClasses()
    {
        var (model, diagram) = Scene();
        var a = new UmlClass(ElementId.New()) { Name = "A" };
        var b = new UmlClass(ElementId.New()) { Name = "B" };
        Place(model, diagram, a, new Vector2(0, 0));
        Place(model, diagram, b, new Vector2(400, 0));
        return (model, diagram, a, b);
    }

    private static DiagramEdge Connect(UmlModel model, Diagram diagram, UmlRelationship relationship)
    {
        model.Add(relationship);
        var ends = relationship.Ends.ToList();
        var edge = new DiagramEdge(relationship.Id, ends[0], ends[1]);
        diagram.Edges.Add(edge);
        return edge;
    }

    [Fact]
    public void Generalization_HasHollowTriangleAtGeneralEnd()
    {
        var (model, diagram, a, b) = TwoClasses();
        var edge = Connect(model, diagram, new UmlGeneralization(ElementId.New(), a.Id, b.Id));
        var surface = new RecordingSurface();

        _notation.DrawEdge(edge, diagram, model, surface, false);

        var triangle = Assert.Single(surface.Polygons);
        Assert.Equal(3, triangle.Points.Length);
        Assert.Equal(NotationStyle.Surface, triangle.Fill);
        Assert.Equal(new Vector2(400, 50), triangle.Points[0]); // a csúcs B bal szélén (az általános osztálynál)
    }

    [Fact]
    public void Dependency_IsDashedWithOpenArrow_NoFilledPolygon()
    {
        var (model, diagram, a, b) = TwoClasses();
        var edge = Connect(model, diagram, new UmlDependency(ElementId.New(), a.Id, b.Id));
        var surface = new RecordingSurface();

        _notation.DrawEdge(edge, diagram, model, surface, false);

        Assert.Empty(surface.Polygons);
        Assert.True(surface.Lines.Count > 4); // szaggatott szakaszok + a nyíl két szára
    }

    [Theory]
    [InlineData(AggregationKind.Shared, false)]
    [InlineData(AggregationKind.Composite, true)]
    public void Aggregation_DiamondFillDistinguishesKind(AggregationKind kind, bool filled)
    {
        var (model, diagram, a, b) = TwoClasses();
        var edge = Connect(model, diagram, new UmlAssociation(ElementId.New(), a.Id, b.Id) { Aggregation = kind });
        var surface = new RecordingSurface();

        _notation.DrawEdge(edge, diagram, model, surface, false);

        var diamond = Assert.Single(surface.Polygons);
        Assert.Equal(4, diamond.Points.Length);
        Assert.Equal(filled, diamond.Fill == diamond.Stroke);
        Assert.Equal(new Vector2(160, 50), diamond.Points[0]); // a rombusz az End1 (A) oldalán áll
    }

    [Fact]
    public void Association_ShowsRolesAndMultiplicities()
    {
        var (model, diagram, a, b) = TwoClasses();
        var association = new UmlAssociation(ElementId.New(), a.Id, b.Id)
        {
            Role1 = "owner", Role2 = "items", Multiplicity1 = "1", Multiplicity2 = "0..*", Name = "has",
        };
        var edge = Connect(model, diagram, association);
        var surface = new RecordingSurface();

        _notation.DrawEdge(edge, diagram, model, surface, false);

        foreach (var text in new[] { "owner", "items", "1", "0..*", "has" })
            Assert.True(surface.HasText(text), text);
        Assert.Empty(surface.Polygons);
    }

    [Fact]
    public void EdgeWithMissingNode_DrawsNothing()
    {
        var (model, diagram, a, b) = TwoClasses();
        var edge = Connect(model, diagram, new UmlDependency(ElementId.New(), a.Id, b.Id));
        diagram.Nodes.RemoveAt(1);
        var surface = new RecordingSurface();

        _notation.DrawEdge(edge, diagram, model, surface, false);

        Assert.Empty(surface.Lines);
        Assert.Empty(surface.Polylines);
    }
}

public class EdgeToolAndLayoutTests
{
    private sealed class Scene
    {
        public UmlModel Model = new();
        public Diagram Diagram = new(ElementId.New(), "d", DiagramKind.Class);
        public CommandStack Stack = new();
        public Selection Selection = new();
        public Viewport Viewport = new();
        public EdgeTool Tool;
        public UmlClass A = new(ElementId.New()) { Name = "A" };
        public UmlClass B = new(ElementId.New()) { Name = "B" };

        public Scene()
        {
            foreach (var (c, x) in new[] { (A, 0f), (B, 300f) })
            {
                Model.Add(c);
                Diagram.Nodes.Add(new DiagramNode(c.Id, new Vector2(x, 0), new Vector2(160, 80)));
            }
            Model.Diagrams.Add(Diagram);
            Tool = new EdgeTool(Diagram, Model, Stack, Selection, Viewport);
        }

        public bool Drag(Vector2 from, Vector2 to)
        {
            Tool.MouseDown(from);
            Tool.MouseMove(to);
            return Tool.MouseUp(to);
        }
    }

    [Fact]
    public void Generalization_DragFromChildToParent_CreatesRelationshipAndUndoes()
    {
        var s = new Scene { };
        s.Tool.Kind = CanvasToolKind.Generalization;

        Assert.True(s.Drag(new Vector2(80, 40), new Vector2(380, 40)));

        var g = Assert.Single(s.Model.Elements.OfType<UmlGeneralization>());
        Assert.Equal(s.A.Id, g.Specific);
        Assert.Equal(s.B.Id, g.General);
        Assert.Single(s.Diagram.Edges);
        Assert.True(s.Selection.IsEdgeSelected(g.Id));

        s.Stack.Undo();
        Assert.Empty(s.Model.Elements.OfType<UmlGeneralization>());
        Assert.Empty(s.Diagram.Edges);
    }

    [Fact]
    public void DragToEmptySpace_CreatesNothing()
    {
        var s = new Scene();
        s.Tool.Kind = CanvasToolKind.Association;

        Assert.False(s.Drag(new Vector2(80, 40), new Vector2(700, 500)));
        Assert.Empty(s.Diagram.Edges);
        Assert.False(s.Stack.CanUndo);
    }

    [Fact]
    public void PreviewLine_ExistsOnlyWhileDragging()
    {
        var s = new Scene();
        s.Tool.Kind = CanvasToolKind.Dependency;
        Assert.Null(s.Tool.PreviewLine);

        s.Tool.MouseDown(new Vector2(80, 40));
        s.Tool.MouseMove(new Vector2(380, 40));
        Assert.NotNull(s.Tool.PreviewLine);
        Assert.Equal(s.B.Id, s.Tool.Target);

        s.Tool.Cancel();
        Assert.Null(s.Tool.PreviewLine);
    }

    [Fact]
    public void SelfRelation_OnlyForAssociation()
    {
        var s = new Scene();
        s.Tool.Kind = CanvasToolKind.Generalization;
        Assert.False(s.Drag(new Vector2(80, 40), new Vector2(90, 50)));

        s.Tool.Kind = CanvasToolKind.Association;
        Assert.True(s.Drag(new Vector2(80, 40), new Vector2(90, 50)));
    }

    [Theory]
    [InlineData(CanvasToolKind.Aggregation, AggregationKind.Shared)]
    [InlineData(CanvasToolKind.Composition, AggregationKind.Composite)]
    public void AggregationTools_PutDiamondAtSource(CanvasToolKind kind, AggregationKind expected)
    {
        var s = new Scene();
        s.Tool.Kind = kind;
        s.Drag(new Vector2(80, 40), new Vector2(380, 40));

        var a = Assert.Single(s.Model.Elements.OfType<UmlAssociation>());
        Assert.Equal(expected, a.Aggregation);
        Assert.Equal(s.A.Id, a.End1);
    }

    [Fact]
    public void CreateElement_ByToolKind()
    {
        Assert.IsType<UmlClass>(CanvasTools.CreateElement(CanvasToolKind.AddClass, "X"));
        Assert.IsType<UmlInterface>(CanvasTools.CreateElement(CanvasToolKind.AddInterface, "X"));
        Assert.IsType<UmlEnumeration>(CanvasTools.CreateElement(CanvasToolKind.AddEnumeration, "X"));
        Assert.IsType<UmlPackage>(CanvasTools.CreateElement(CanvasToolKind.AddPackage, "X"));
        Assert.Throws<ArgumentOutOfRangeException>(() => CanvasTools.CreateElement(CanvasToolKind.Select, "X"));
    }

    [Fact]
    public void NodeFitter_SizesToContent_AndArrangesWithoutOverlap()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        for (var i = 0; i < 9; i++)
        {
            var c = new UmlClass(ElementId.New()) { Name = "Class" + i };
            ClassDiagramCommands.AddProperty(c, "+ " + new string('x', 5 + i * 3) + ": int")!.Execute();
            model.Add(c);
            diagram.Nodes.Add(new DiagramNode(c.Id, Vector2.Zero, new Vector2(10, 10)));
        }

        NodeFitter.FitAndArrange(diagram, model, new ClassNotation(), new RecordingSurface());

        Assert.All(diagram.Nodes, n => Assert.True(n.Size.X >= NotationStyle.MinWidth && n.Size.Y >= SelectTool.MinNodeSize.Y));
        for (var i = 0; i < diagram.Nodes.Count; i++)
            for (var j = i + 1; j < diagram.Nodes.Count; j++)
            {
                var a = diagram.Nodes[i];
                var b = diagram.Nodes[j];
                var overlap = a.Position.X < b.Position.X + b.Size.X && b.Position.X < a.Position.X + a.Size.X
                           && a.Position.Y < b.Position.Y + b.Size.Y && b.Position.Y < a.Position.Y + a.Size.Y;
                Assert.False(overlap, $"{i} és {j} fedi egymást");
            }
    }

    [Fact]
    public void Viewport_Fit_PutsContentInsideAndCentered()
    {
        var viewport = new Viewport();
        var screen = new Vector2(800, 600);

        viewport.Fit(new Vector2(100, 100), new Vector2(900, 400), screen);

        var topLeft = viewport.WorldToScreen(new Vector2(100, 100));
        var bottomRight = viewport.WorldToScreen(new Vector2(900, 400));
        Assert.True(topLeft.X >= 0 && topLeft.Y >= 0);
        Assert.True(bottomRight.X <= screen.X && bottomRight.Y <= screen.Y);
        Assert.True(Math.Abs((topLeft.X + bottomRight.X) / 2 - screen.X / 2) < 1f);
        Assert.True(Math.Abs((topLeft.Y + bottomRight.Y) / 2 - screen.Y / 2) < 1f);
    }

    [Fact]
    public void Viewport_Fit_IgnoresEmptyOrTinyArea()
    {
        var viewport = new Viewport();
        viewport.Fit(Vector2.Zero, Vector2.Zero, new Vector2(800, 600));
        Assert.Equal(1f, viewport.Zoom);
    }
}
