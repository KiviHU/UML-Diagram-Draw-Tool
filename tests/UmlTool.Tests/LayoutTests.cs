using System.Diagnostics;
using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using UmlTool.Rendering;
using Xunit;
using XmiClassDiagramImporter = EclipseUML2Integration.XmiClassDiagramImporter;

namespace UmlTool.Tests;

public class LayoutTests
{
    private sealed class Scene
    {
        public UmlModel Model = new();
        public Diagram Diagram = new(ElementId.New(), "d", DiagramKind.Class);
        public Dictionary<string, UmlClass> Classes = new();

        public UmlClass Add(string name, float width = 160, float height = 80)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            Model.Add(c);
            Diagram.Nodes.Add(new DiagramNode(c.Id, Vector2.Zero, new Vector2(width, height)));
            Classes[name] = c;
            return c;
        }

        public DiagramNode Node(string name) => Diagram.Nodes.First(n => n.ElementId == Classes[name].Id);

        /// <summary>Általánosítás: a gyerek a forrás, a szülő a cél (mint a rajzoló eszköznél).</summary>
        public DiagramEdge Inherit(string child, string parent) => Connect(new UmlGeneralization(ElementId.New(), Classes[child].Id, Classes[parent].Id));

        public DiagramEdge Associate(string a, string b) => Connect(new UmlAssociation(ElementId.New(), Classes[a].Id, Classes[b].Id));

        private DiagramEdge Connect(UmlRelationship relationship)
        {
            Model.Add(relationship);
            var ends = relationship.Ends.ToList();
            var edge = new DiagramEdge(relationship.Id, ends[0], ends[1]);
            Diagram.Edges.Add(edge);
            return edge;
        }

        public LayoutResult Run(LayoutDirection direction = LayoutDirection.TopDown) =>
            new LayeredLayout(new LayoutOptions { Direction = direction }).Compute(Diagram, Model);

        public (Vector2 Min, Vector2 Max) Rect(string name, LayoutResult result)
        {
            var node = Node(name);
            var p = result.Positions[node.ElementId];
            return (p, p + node.Size);
        }
    }

    private static bool Overlap((Vector2 Min, Vector2 Max) a, (Vector2 Min, Vector2 Max) b) =>
        a.Min.X < b.Max.X && b.Min.X < a.Max.X && a.Min.Y < b.Max.Y && b.Min.Y < a.Max.Y;

    private static void AssertNoOverlap(Diagram diagram, LayoutResult result)
    {
        var rects = diagram.Nodes.Select(n => (Min: result.Positions[n.ElementId], Max: result.Positions[n.ElementId] + n.Size)).ToList();
        for (var i = 0; i < rects.Count; i++)
            for (var j = i + 1; j < rects.Count; j++)
                Assert.False(Overlap(rects[i], rects[j]), $"A(z) {i}. és {j}. doboz fedi egymást");
    }

    [Fact]
    public void EmptyDiagram_GivesEmptyResult()
    {
        var s = new Scene();
        var result = s.Run();
        Assert.Empty(result.Positions);
        Assert.Empty(result.Waypoints);
    }

    [Fact]
    public void SingleNode_IsPlacedOnGrid()
    {
        var s = new Scene();
        s.Add("A");
        var p = s.Run().Positions.Single().Value;
        Assert.Equal(0f, p.X % 8);
        Assert.Equal(0f, p.Y % 8);
    }

    [Fact]
    public void Generalization_ParentIsAboveChild_TopDown()
    {
        var s = new Scene();
        foreach (var name in new[] { "Child", "Parent", "Root" }) s.Add(name);
        s.Inherit("Child", "Parent");
        s.Inherit("Parent", "Root");

        var result = s.Run(LayoutDirection.TopDown);

        Assert.True(s.Rect("Root", result).Max.Y <= s.Rect("Parent", result).Min.Y);
        Assert.True(s.Rect("Parent", result).Max.Y <= s.Rect("Child", result).Min.Y);
        Assert.Equal(LayoutDirection.TopDown, result.Direction);
    }

    [Fact]
    public void Generalization_ParentIsLeftOfChild_LeftRight()
    {
        var s = new Scene();
        s.Add("Child");
        s.Add("Parent");
        s.Inherit("Child", "Parent");

        var result = s.Run(LayoutDirection.LeftRight);

        Assert.True(s.Rect("Parent", result).Max.X <= s.Rect("Child", result).Min.X);
    }

    [Fact]
    public void Siblings_ShareARank()
    {
        var s = new Scene();
        foreach (var name in new[] { "P", "A", "B", "C" }) s.Add(name);
        foreach (var child in new[] { "A", "B", "C" }) s.Inherit(child, "P");

        var result = s.Run();

        var ys = new[] { "A", "B", "C" }.Select(n => s.Rect(n, result).Min.Y).Distinct().ToList();
        Assert.Single(ys);
        AssertNoOverlap(s.Diagram, result);
    }

    [Fact]
    public void Layout_IsDeterministic()
    {
        var s = RandomScene(40, 60, seed: 7);
        var first = s.Run(LayoutDirection.Auto);
        var second = s.Run(LayoutDirection.Auto);

        Assert.Equal(first.Direction, second.Direction);
        Assert.Equal(first.Positions.OrderBy(p => p.Key.Value), second.Positions.OrderBy(p => p.Key.Value));
        foreach (var (id, points) in first.Waypoints) Assert.Equal(points, second.Waypoints[id]);
    }

    [Theory]
    [InlineData(LayoutDirection.TopDown)]
    [InlineData(LayoutDirection.LeftRight)]
    [InlineData(LayoutDirection.Auto)]
    public void RandomGraph_NoOverlap_AllNodesPlaced(LayoutDirection direction)
    {
        var s = RandomScene(35, 50, seed: 3);
        var result = s.Run(direction);

        Assert.Equal(s.Diagram.Nodes.Count, result.Positions.Count);
        AssertNoOverlap(s.Diagram, result);
        Assert.All(result.Positions.Values, p => Assert.True(p.X >= 0 && p.Y >= 0));
    }

    [Fact]
    public void DisconnectedComponents_DoNotOverlap()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C", "D", "E", "F" }) s.Add(name);
        s.Inherit("B", "A");
        s.Inherit("D", "C");
        // E és F magányos

        var result = s.Run(LayoutDirection.Auto);

        Assert.Equal(6, result.Positions.Count);
        AssertNoOverlap(s.Diagram, result);
    }

    [Fact]
    public void Cycle_Terminates_AndPlacesEverything()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C" }) s.Add(name);
        s.Associate("A", "B");
        s.Associate("B", "C");
        s.Associate("C", "A");

        var result = s.Run();

        Assert.Equal(3, result.Positions.Count);
        AssertNoOverlap(s.Diagram, result);
    }

    [Fact]
    public void SelfLoop_AndMissingNode_AreIgnored()
    {
        var s = new Scene();
        s.Add("A");
        s.Associate("A", "A");
        s.Diagram.Edges.Add(new DiagramEdge(ElementId.New(), s.Classes["A"].Id, ElementId.New()));

        var result = s.Run();

        Assert.Single(result.Positions);
    }

    [Fact]
    public void LongEdge_GetsWaypointsOutsideAllBoxes_AdjacentEdgesStayStraight()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C", "D" }) s.Add(name);
        var ab = s.Associate("A", "B");
        s.Associate("B", "C");
        s.Associate("C", "D");
        var ad = s.Associate("A", "D"); // három rangot ível át

        var result = s.Run();

        Assert.Empty(result.Waypoints[ab.ElementId]);
        var points = result.Waypoints[ad.ElementId];
        Assert.Equal(2, points.Count);

        foreach (var point in points)
            foreach (var name in new[] { "A", "B", "C", "D" })
            {
                var r = s.Rect(name, result);
                Assert.False(point.X > r.Min.X && point.X < r.Max.X && point.Y > r.Min.Y && point.Y < r.Max.Y,
                    $"A töréspont a(z) {name} dobozban van");
            }

        // a töréspontok a forrástól (A, felül) a cél (D, alul) felé követik egymást
        Assert.True(points[0].Y < points[1].Y);
    }

    [Fact]
    public void LongEdge_WaypointOrderFollowsEdgeDirection()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C", "D" }) s.Add(name);
        s.Associate("A", "B");
        s.Associate("B", "C");
        s.Associate("C", "D");
        // fordított irányú hosszú él: a forrás D (alul), a cél A (felül)
        var da = s.Associate("D", "A");

        var points = s.Run().Waypoints[da.ElementId];

        Assert.Equal(2, points.Count);
        Assert.True(points[0].Y > points[1].Y); // D felől A felé haladva a Y csökken
    }

    [Fact]
    public void CrossingReduction_UntanglesAPermutedBipartiteGraph()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C", "x", "y", "z" }) s.Add(name);
        // a szülők és gyerekek párosítása fordított, a kezdeti sorrend 3 keresztezést adna
        s.Inherit("z", "A");
        s.Inherit("y", "B");
        s.Inherit("x", "C");

        var result = s.Run(LayoutDirection.TopDown);

        // Nulla keresztezés: a szülők balról jobbra sorrendjében a hozzájuk tartozó gyerekek is balról jobbra követik egymást.
        var childOf = new Dictionary<string, string> { ["A"] = "z", ["B"] = "y", ["C"] = "x" };
        var parents = new[] { "A", "B", "C" }.OrderBy(n => s.Rect(n, result).Min.X).ToList();
        var children = new[] { "z", "y", "x" }.OrderBy(n => s.Rect(n, result).Min.X).ToList();
        Assert.Equal(parents.Select(p => childOf[p]), children);
    }

    [Fact]
    public void Positions_AreOnTheGrid()
    {
        var s = RandomScene(25, 35, seed: 11);
        var result = s.Run(LayoutDirection.Auto);

        Assert.All(result.Positions.Values, p =>
        {
            Assert.Equal(0f, p.X % 8);
            Assert.Equal(0f, p.Y % 8);
        });
        Assert.All(result.Waypoints.Values.SelectMany(w => w), p => Assert.Equal(0f, p.X % 8));
    }

    [Fact]
    public void Auto_ReturnsTheSameAsTheChosenForcedDirection()
    {
        var s = RandomScene(20, 25, seed: 5);
        var auto = s.Run(LayoutDirection.Auto);
        var forced = s.Run(auto.Direction);

        Assert.Equal(forced.Positions.OrderBy(p => p.Key.Value), auto.Positions.OrderBy(p => p.Key.Value));
    }

    [Fact]
    public void TwoHundredNodes_FinishQuickly()
    {
        var s = RandomScene(200, 300, seed: 1);
        var watch = Stopwatch.StartNew();

        var result = s.Run(LayoutDirection.Auto);

        watch.Stop();
        Assert.True(watch.ElapsedMilliseconds < 5000, $"{watch.ElapsedMilliseconds} ms");
        Assert.Equal(200, result.Positions.Count);
        AssertNoOverlap(s.Diagram, result);
    }

    // ---- parancs ----

    [Fact]
    public void ApplyLayoutCommand_ExecutesAndUndoesPositionsAndWaypoints()
    {
        var s = new Scene();
        foreach (var name in new[] { "A", "B", "C", "D" }) s.Add(name);
        s.Associate("A", "B");
        s.Associate("B", "C");
        s.Associate("C", "D");
        var ad = s.Associate("A", "D");
        s.Node("A").Position = new Vector2(500, 500);
        var before = s.Diagram.Nodes.Select(n => n.Position).ToList();
        var stack = new CommandStack();

        var result = s.Run();
        stack.Execute(new ApplyLayoutCommand(s.Diagram, result.Positions, result.Waypoints));

        Assert.Equal(result.Positions[s.Node("A").ElementId], s.Node("A").Position);
        Assert.Equal(2, ad.Waypoints.Count);

        stack.Undo();
        Assert.Equal(before, s.Diagram.Nodes.Select(n => n.Position).ToList());
        Assert.Empty(ad.Waypoints);

        stack.Redo();
        Assert.Equal(2, ad.Waypoints.Count);
    }

    [Fact]
    public void ApplyTo_WritesTheSameAsTheCommand()
    {
        var s = new Scene();
        s.Add("A");
        s.Add("B");
        s.Inherit("B", "A");

        var result = s.Run();
        result.ApplyTo(s.Diagram);

        Assert.Equal(result.Positions[s.Node("B").ElementId], s.Node("B").Position);
    }

    // ---- a lab02 minta ----

    [Fact]
    public void Lab02_IsLaidOutWithoutOverlapAndWithoutEdgesThroughBoxes()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "lab02_3.xmi");
        var imported = XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(path));
        NodeFitter.FitSizes(imported.Diagram, imported.Model, new ClassNotation(), new RecordingSurface());

        var result = new LayeredLayout().Compute(imported.Diagram, imported.Model);
        result.ApplyTo(imported.Diagram);

        AssertNoOverlap(imported.Diagram, result);

        // egyetlen él sem megy át egy olyan dobozon, amelyhez nem csatlakozik
        foreach (var edge in imported.Diagram.Edges)
        {
            var route = EdgeGeometry.Route(edge, imported.Diagram);
            foreach (var node in imported.Diagram.Nodes)
            {
                if (node.ElementId == edge.SourceNodeId || node.ElementId == edge.TargetNodeId) continue;
                for (var i = 0; i + 1 < route.Count; i++)
                    Assert.False(SegmentHitsRect(route[i], route[i + 1], node.Position, node.Position + node.Size),
                        $"Az {edge.ElementId} él átmegy a(z) {imported.Model.Find(node.ElementId)!.Name} dobozon");
            }
        }
    }

    private static bool SegmentHitsRect(Vector2 a, Vector2 b, Vector2 min, Vector2 max)
    {
        // Liang–Barsky: a szakasz és a téglalap metszése (a határérintés nem számít)
        var d = b - a;
        float t0 = 0, t1 = 1;
        bool Clip(float p, float q)
        {
            if (Math.Abs(p) < 1e-6f) return q > 0;
            var r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
        const float eps = 0.5f;
        return Clip(-d.X, a.X - (min.X + eps)) && Clip(d.X, (max.X - eps) - a.X)
            && Clip(-d.Y, a.Y - (min.Y + eps)) && Clip(d.Y, (max.Y - eps) - a.Y) && t0 < t1;
    }

    // ---- segéd ----

    private static Scene RandomScene(int nodes, int edges, int seed)
    {
        var random = new Random(seed);
        var s = new Scene();
        for (var i = 0; i < nodes; i++) s.Add("N" + i, 120 + random.Next(80), 60 + random.Next(80));

        for (var i = 0; i < edges; i++)
        {
            var a = random.Next(nodes);
            var b = random.Next(nodes);
            if (a == b) continue;
            if (random.Next(3) == 0) s.Inherit("N" + a, "N" + b);
            else s.Associate("N" + a, "N" + b);
        }
        return s;
    }
}
