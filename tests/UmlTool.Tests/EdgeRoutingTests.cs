using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Az osztálydiagram élei derékszögűek, rögzítési pontokkal; a pontok és a törés kézzel módosítható.</summary>
public class EdgeRoutingTests
{
    private sealed class Scene
    {
        public readonly UmlModel Model = new();
        public readonly Diagram Diagram = new(ElementId.New(), "d", DiagramKind.Class);
        public readonly CommandStack Stack = new();
        public readonly Selection Selection = new();
        public readonly Viewport Viewport = new();
        public readonly SelectTool Select;
        public readonly EdgeTool Edges;

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            Select = new SelectTool(Diagram, Stack, Selection, Viewport) { AllowWaypoints = false };
            Edges = new EdgeTool(Diagram, Model, Stack, Selection, Viewport);
        }

        public UmlClass Add(string name, float x, float y)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            Model.Add(c);
            Diagram.Nodes.Add(new DiagramNode(c.Id, new Vector2(x, y), new Vector2(160, 100)));
            return c;
        }

        public DiagramEdge Connect(CanvasToolKind kind, UmlClass a, UmlClass b)
        {
            Stack.Execute(ClassDiagramCommands.Connect(Model, Diagram, CanvasTools.CreateRelationship(kind, a.Id, b.Id)));
            return Diagram.Edges[^1];
        }

        public DiagramNode NodeOf(UmlClass c) => Diagram.Nodes.First(n => n.ElementId == c.Id);

        public void Drag(Vector2 from, Vector2 to)
        {
            Select.MouseDown(from);
            Select.MouseMove((from + to) / 2);
            Select.MouseMove(to);
            Select.MouseUp(to);
        }
    }

    private static bool IsOrthogonal(IReadOnlyList<Vector2> route)
    {
        for (var i = 0; i + 1 < route.Count; i++)
            if (MathF.Abs(route[i].X - route[i + 1].X) > 0.01f && MathF.Abs(route[i].Y - route[i + 1].Y) > 0.01f) return false;
        return true;
    }

    // ---- automatikus útvonal ----

    [Fact]
    public void Route_IsMadeOfHorizontalAndVerticalSegments_ForEveryRelativePosition()
    {
        var s = new Scene();
        var center = s.Add("C", 400, 400);
        var around = new[]
        {
            s.Add("E", 800, 400), s.Add("W", 0, 400), s.Add("N", 400, 0), s.Add("S", 400, 800),
            s.Add("NE", 800, 0), s.Add("SW", 0, 800), s.Add("NW", 0, 0), s.Add("SE", 800, 800),
        };
        foreach (var other in around) s.Connect(CanvasToolKind.Association, center, other);

        foreach (var edge in s.Diagram.Edges)
            Assert.True(IsOrthogonal(EdgeGeometry.Route(edge, s.Diagram)), "Nem derékszögű útvonal.");
    }

    [Fact]
    public void Route_LeavesPerpendicularlyFromTheBoxBorder()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);

        var route = EdgeGeometry.Route(edge, s.Diagram);

        Assert.Equal(160f, route[0].X, 3);          // az A jobb szélén indul
        Assert.Equal(400f, route[^1].X, 3);         // a B bal szélén érkezik
        Assert.Equal(50f, route[0].Y, 3);           // egymással szemben, az oldal közepén: egyenes vonal
        Assert.Equal(2, route.Count);
    }

    [Fact]
    public void EdgesOnTheSameSide_AreSpreadEvenly_AndDoNotShareAPoint()
    {
        var s = new Scene();
        var hub = s.Add("Hub", 0, 0);
        var one = s.Add("One", 400, -200);
        var two = s.Add("Two", 400, 0);
        var three = s.Add("Three", 400, 200);
        foreach (var other in new[] { one, two, three }) s.Connect(CanvasToolKind.Association, hub, other);

        var starts = s.Diagram.Edges.Select(e => EdgeGeometry.Route(e, s.Diagram)[0].Y).OrderBy(y => y).ToList();

        Assert.Equal(3, starts.Distinct().Count());
        Assert.Equal(25f, starts[0], 3);   // 100 magas oldal, négy egyenlő köz
        Assert.Equal(50f, starts[1], 3);
        Assert.Equal(75f, starts[2], 3);
    }

    [Fact]
    public void EdgesBetweenTheSamePair_StayParallelAndSeparate()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 80);
        s.Connect(CanvasToolKind.Generalization, a, b);
        s.Connect(CanvasToolKind.Composition, a, b);
        s.Connect(CanvasToolKind.Association, b, a);

        var routes = s.Diagram.Edges.Select(e => EdgeGeometry.Route(e, s.Diagram)).ToList();

        Assert.All(routes, r => Assert.True(IsOrthogonal(r)));
        Assert.Equal(3, routes.Select(r => (r[0].Y, r[1].X)).Distinct().Count());
    }

    [Fact]
    public void ManualWaypoints_AreIgnored_ByTheOrthogonalRoute()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        var before = EdgeGeometry.Route(edge, s.Diagram);

        edge.Waypoints.Add(new Vector2(250, 300));

        Assert.Equal(before, EdgeGeometry.Route(edge, s.Diagram));
    }

    [Fact]
    public void Route_FollowsAMovedBox_AfterTheCacheWasFilled()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        _ = EdgeGeometry.Route(edge, s.Diagram);

        s.NodeOf(b).Position = new Vector2(400, 300);

        var route = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(300f + 50f, route[^1].Y, 3);
        Assert.True(IsOrthogonal(route));
    }

    // ---- kézi rögzítés ----

    [Fact]
    public void ManualAnchor_PinsTheEnd_ToTheChosenSideAndPosition()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        edge.TargetAnchor = new EdgeAnchor(NodeSide.Top, 0.5f);

        var route = EdgeGeometry.Route(edge, s.Diagram);

        Assert.Equal(new Vector2(480, 0), route[^1]);          // a B felső oldalának közepe
        Assert.True(IsOrthogonal(route));
        Assert.Equal(480f, route[^2].X, 3);                    // függőlegesen érkezik
    }

    [Fact]
    public void NearestPort_SnapsOnlyWithinTheDistance()
    {
        var s = new Scene();
        var a = s.NodeOf(s.Add("A", 0, 0));

        var near = EdgeRouter.NearestPort(a, new Vector2(80, -3), 10f);
        var far = EdgeRouter.NearestPort(a, new Vector2(80, -60), 10f);

        Assert.Equal(new EdgeAnchor(NodeSide.Top, 0.5f), near);
        Assert.Null(far);
    }

    [Fact]
    public void DrawingFromAPort_StoresTheAnchors_AndUndoRemovesTheEdge()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        s.Edges.Kind = CanvasToolKind.Association;

        s.Edges.MouseDown(new Vector2(80, 1));      // az A felső oldalának közepe
        s.Edges.MouseMove(new Vector2(480, 99));    // a B alsó oldalának közepe
        Assert.True(s.Edges.MouseUp(new Vector2(480, 99)));

        var edge = s.Diagram.Edges.Single();
        Assert.Equal(new EdgeAnchor(NodeSide.Top, 0.5f), edge.SourceAnchor);
        Assert.Equal(new EdgeAnchor(NodeSide.Bottom, 0.5f), edge.TargetAnchor);

        s.Stack.Undo();
        Assert.Empty(s.Diagram.Edges);
    }

    [Fact]
    public void DrawingOnTheBoxBody_KeepsTheAutomaticAnchors()
    {
        var s = new Scene();
        s.Add("A", 0, 0);
        s.Add("B", 400, 0);
        s.Edges.Kind = CanvasToolKind.Association;

        s.Edges.MouseDown(new Vector2(80, 50));
        s.Edges.MouseMove(new Vector2(480, 50));
        s.Edges.MouseUp(new Vector2(480, 50));

        var edge = s.Diagram.Edges.Single();
        Assert.Null(edge.SourceAnchor);
        Assert.Null(edge.TargetAnchor);
    }

    // ---- szerkesztés a kijelölt élen ----

    [Fact]
    public void SelectedEdge_EndHandle_CanBeDraggedToAnotherPort_AsOneUndoStep()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        s.Selection.SelectEdge(edge.ElementId);

        // A cél vége a B bal oldalának közepén van; áthúzzuk a B alsó oldalának közepére.
        s.Drag(new Vector2(400, 50), new Vector2(480, 101));

        Assert.Equal(new EdgeAnchor(NodeSide.Bottom, 0.5f), edge.TargetAnchor);
        Assert.Null(edge.SourceAnchor);
        s.Stack.Undo();
        Assert.Null(edge.TargetAnchor);
        s.Stack.Redo();
        Assert.Equal(new EdgeAnchor(NodeSide.Bottom, 0.5f), edge.TargetAnchor);
    }

    [Fact]
    public void SelectedEdge_EndDrag_ShowsAPreview_WithoutChangingTheModel_UntilRelease()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        s.Selection.SelectEdge(edge.ElementId);

        s.Select.MouseDown(new Vector2(400, 50));
        s.Select.MouseMove(new Vector2(480, 101));

        Assert.Equal(SelectState.DragEdgeEnd, s.Select.State);
        Assert.Null(edge.TargetAnchor);
        Assert.Equal(new EdgeAnchor(NodeSide.Bottom, 0.5f), s.Select.PreviewRoute(edge)!.Value.Target);

        s.Select.Cancel();
        Assert.Null(edge.TargetAnchor);
        Assert.Null(s.Select.PreviewRoute(edge));
    }

    [Fact]
    public void SelectedEdge_BendHandle_MovesTheMiddleSegment()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 200);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        s.Selection.SelectEdge(edge.ElementId);
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = EdgeRouter.BendHandle(route)!.Value;
        Assert.True(handle.AlongX);

        s.Drag(handle.Handle, handle.Handle + new Vector2(60, 0));

        Assert.NotNull(edge.Bend);
        Assert.Equal(160f + (400f - 160f) * edge.Bend!.Value, EdgeGeometry.Route(edge, s.Diagram)[1].X, 2);
        Assert.True(edge.Bend > 0.5f);
        s.Stack.Undo();
        Assert.Null(edge.Bend);
    }

    [Fact]
    public void BendHandle_ExistsOnlyOnAZShapedRoute()
    {
        var straight = new List<Vector2> { new(0, 0), new(100, 0) };
        var corner = new List<Vector2> { new(0, 0), new(100, 0), new(100, 100) };
        var z = new List<Vector2> { new(0, 0), new(50, 0), new(50, 100), new(100, 100) };
        var c = new List<Vector2> { new(0, 0), new(150, 0), new(150, 100), new(100, 100) };

        Assert.Null(EdgeRouter.BendHandle(straight));
        Assert.Null(EdgeRouter.BendHandle(corner));
        Assert.NotNull(EdgeRouter.BendHandle(z));
        Assert.Null(EdgeRouter.BendHandle(c));
    }

    [Fact]
    public void NodeHandles_StillWin_WhenANodeIsSelected()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        s.Add("B", 400, 0);
        s.Selection.SelectNode(a.Id);

        var hit = HitTester.Hit(s.Diagram, new Vector2(160, 100), 1f, s.Selection.Nodes, _ => true, null);

        Assert.Equal(HitKind.Handle, hit.Kind);
    }

    // ---- mentés ----

    [Fact]
    public void AnchorsAndBend_SurviveSaveAndLoad()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        edge.SourceAnchor = new EdgeAnchor(NodeSide.Bottom, 1f / 3f);
        edge.TargetAnchor = new EdgeAnchor(NodeSide.Left, 0.5f);
        edge.Bend = 0.25f;
        var automatic = s.Connect(CanvasToolKind.Dependency, b, a);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.Model }, path);
            var loaded = new UmlProjectStore().Load(path).Diagrams.Single();

            var first = loaded.Edges.First(e => e.ElementId == edge.ElementId);
            Assert.Equal(edge.SourceAnchor, first.SourceAnchor);
            Assert.Equal(edge.TargetAnchor, first.TargetAnchor);
            Assert.Equal(0.25f, first.Bend);
            var second = loaded.Edges.First(e => e.ElementId == automatic.ElementId);
            Assert.Null(second.SourceAnchor);
            Assert.Null(second.TargetAnchor);
            Assert.Null(second.Bend);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OtherDiagramKinds_KeepStraightRoutes()
    {
        var diagram = new Diagram(ElementId.New(), "s", DiagramKind.StateMachine);
        var model = new UmlModel();
        var a = new UmlClass(ElementId.New());
        var b = new UmlClass(ElementId.New());
        model.Add(a);
        model.Add(b);
        diagram.Nodes.Add(new DiagramNode(a.Id, new Vector2(0, 0), new Vector2(100, 60)));
        diagram.Nodes.Add(new DiagramNode(b.Id, new Vector2(300, 200), new Vector2(100, 60)));
        var edge = new DiagramEdge(ElementId.New(), a.Id, b.Id);
        diagram.Edges.Add(edge);

        var route = EdgeGeometry.Route(edge, diagram);

        Assert.Equal(2, route.Count);
        Assert.False(IsOrthogonal(route)); // átlós, mint eddig
    }
}
