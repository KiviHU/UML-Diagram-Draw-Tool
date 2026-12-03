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

    // ---- kézzel mozgatható sarkok ----

    private static (Scene Scene, DiagramEdge Edge) ZRoute()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 200);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        s.Selection.SelectEdge(edge.ElementId);
        return (s, edge);
    }

    [Fact]
    public void DraggingTheMiddleSegmentHandle_MovesTheSegment_AndUndoRestoresTheAutomaticRoute()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(4, route.Count);
        var handle = (route[1] + route[2]) / 2f;

        s.Drag(handle, handle + new Vector2(80, 0));

        Assert.Equal(2, edge.Corners.Count);
        var moved = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(route[1].X + 80f, moved[1].X, 2);
        Assert.Equal(moved[1].X, moved[2].X, 2);
        Assert.True(IsOrthogonal(moved));
        Assert.Equal(route[0], moved[0]);
        Assert.Equal(route[^1], moved[^1]);

        s.Stack.Undo();
        Assert.Empty(edge.Corners);
        Assert.Equal(route[1].X, EdgeGeometry.Route(edge, s.Diagram)[1].X, 2);
    }

    [Fact]
    public void DraggingACorner_SlidesItAlongTheEndSegment_AndTheLineBreaksThere()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);

        // Az első sarok a forrásból induló vízszintes szakasz végén áll: csak az x-e szabad, az y-t a rögzítési pont adja.
        s.Drag(route[1], route[1] + new Vector2(80, 60));

        var moved = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(route[1].X + 80f, moved[1].X, 2);
        Assert.Equal(route[0].Y, moved[1].Y, 2);
        Assert.True(IsOrthogonal(moved));
    }

    [Fact]
    public void DraggingACorner_BetweenTwoFreeSegments_MovesBothCoordinates()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        // Előbb kitérőt képzünk a végén, hogy legyen két szabad szakaszt összekötő sarok.
        var first = (route[0] + route[1]) / 2f;
        s.Drag(first, first + new Vector2(0, -48));
        var withJog = EdgeGeometry.Route(edge, s.Diagram);
        Assert.True(withJog.Count >= 6);

        var k = EdgeBends.MovableCorners(withJog).First(i => i >= 2 && i < withJog.Count - 2);
        var before = withJog[k];
        var target = before + new Vector2(24, 40);
        s.Drag(before, target);

        // A sarok a rácshoz igazodik.
        var snapped = Viewport.SnapToGrid(target);
        var after = EdgeGeometry.Route(edge, s.Diagram);
        Assert.True(IsOrthogonal(after));
        Assert.Contains(after, p => MathF.Abs(p.X - snapped.X) < 0.01f && MathF.Abs(p.Y - snapped.Y) < 0.01f);
    }

    [Fact]
    public void DraggingAStraightLine_BendsItWithAJogAtBothEnds()
    {
        var s = new Scene();
        var a = s.Add("A", 0, 0);
        var b = s.Add("B", 400, 0);
        var edge = s.Connect(CanvasToolKind.Association, a, b);
        s.Selection.SelectEdge(edge.ElementId);
        var straight = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(2, straight.Count);
        var middle = (straight[0] + straight[1]) / 2f;

        s.Drag(middle, middle + new Vector2(0, 80));

        var bent = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(6, bent.Count);
        Assert.True(IsOrthogonal(bent));
        Assert.Equal(straight[0].X, bent[0].X, 2);
        Assert.Equal(straight[^1].X, bent[^1].X, 2);
        Assert.Equal(Viewport.SnapToGrid(middle + new Vector2(0, 80)).Y, bent[2].Y, 2);
    }

    [Fact]
    public void DraggingTheEndSegmentSideways_KeepsTheEndOnTheBox_AndAddsAJog()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = (route[0] + route[1]) / 2f;

        s.Drag(handle, handle + new Vector2(0, -64));

        var moved = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(route[0], moved[0]);
        Assert.Equal(route[^1], moved[^1]);
        Assert.True(moved.Count > route.Count);
        Assert.True(IsOrthogonal(moved));
    }

    [Fact]
    public void ACornerCannotBeDraggedSoThatTheEndTurnsBackIntoTheBox()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);

        // A forrás (A) jobb oldaláról induló szakasz csak előre, a doboztól elfelé mehet.
        s.Drag(route[1], new Vector2(100, route[1].Y));

        var moved = EdgeGeometry.Route(edge, s.Diagram);
        Assert.True(moved[1].X >= route[0].X + EdgeBends.MinStub - 0.01f || edge.Corners.Count == 0);
        Assert.True(IsOrthogonal(moved));
    }

    [Fact]
    public void DoubleClickOnAHandle_ResetsTheAutomaticRoute()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = (route[1] + route[2]) / 2f;
        s.Drag(handle, handle + new Vector2(80, 0));
        Assert.NotEmpty(edge.Corners);
        var moved = EdgeGeometry.Route(edge, s.Diagram);

        var reset = s.Select.ResetCornersAt((moved[1] + moved[2]) / 2f);
        Assert.NotNull(reset);
        s.Stack.Execute(reset!);

        Assert.Empty(edge.Corners);
        Assert.Equal(route[1].X, EdgeGeometry.Route(edge, s.Diagram)[1].X, 2);
    }

    [Fact]
    public void MovingBothBoxes_CarriesTheCornersAlong()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = (route[1] + route[2]) / 2f;
        s.Drag(handle, handle + new Vector2(80, 0));
        var before = EdgeGeometry.Route(edge, s.Diagram);
        var corners = edge.Corners.ToList();

        s.Selection.SelectNodes(s.Diagram.Nodes.Select(n => n.ElementId), additive: false);
        s.Drag(new Vector2(80, 50), new Vector2(80 + 64, 50 + 32));

        Assert.Equal(corners.Select(c => c + new Vector2(64, 32)), edge.Corners);
        var after = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(before.Select(p => p + new Vector2(64, 32)), after);
    }

    [Fact]
    public void MovingOnlyOneBox_KeepsTheCornersInPlace_AndTheEndFollowsTheBox()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = (route[1] + route[2]) / 2f;
        s.Drag(handle, handle + new Vector2(80, 0));
        var corners = edge.Corners.ToList();

        s.Selection.SelectNode(s.Diagram.Nodes[0].ElementId);
        s.Drag(new Vector2(80, 50), new Vector2(80, 50 + 32));

        Assert.Equal(corners, edge.Corners);
        var moved = EdgeGeometry.Route(edge, s.Diagram);
        Assert.Equal(route[0].Y + 32f, moved[0].Y, 2);
        Assert.True(IsOrthogonal(moved));
    }

    [Fact]
    public void ACornerRoute_ThatNoLongerFitsTheEnds_FallsBackToTheAutomaticRoute()
    {
        var (s, edge) = ZRoute();
        // Három sarok a páros szakaszszámhoz nem illik a szemben álló vízszintes végekhez.
        edge.Corners.AddRange(new[] { new Vector2(200, 50), new Vector2(200, 150), new Vector2(300, 150) });

        var route = EdgeGeometry.Route(edge, s.Diagram);

        Assert.True(IsOrthogonal(route));
        Assert.Equal(4, route.Count);
    }

    [Fact]
    public void Follow_BuildsTheRouteFromTheCorners_AndTheEndsFollowTheBoxes()
    {
        var corners = new[] { new Vector2(200, 50), new Vector2(200, 250) };

        var route = EdgeBends.Follow(new Vector2(160, 70), NodeSide.Right, new Vector2(400, 250), NodeSide.Left, corners)!;

        Assert.Equal(new[] { new Vector2(160, 70), new Vector2(200, 70), new Vector2(200, 250), new Vector2(400, 250) }, route);
    }

    [Fact]
    public void Follow_RefusesRoutesThatWouldLeaveTheBoxBackwards()
    {
        var corners = new[] { new Vector2(100, 50), new Vector2(100, 250) };

        Assert.Null(EdgeBends.Follow(new Vector2(160, 50), NodeSide.Right, new Vector2(400, 250), NodeSide.Left, corners));
    }

    [Fact]
    public void TheCorners_AreSavedAndLoaded()
    {
        var (s, edge) = ZRoute();
        var route = EdgeGeometry.Route(edge, s.Diagram);
        var handle = (route[1] + route[2]) / 2f;
        s.Drag(handle, handle + new Vector2(80, 0));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".uml.json");
        try
        {
            var store = new UmlProjectStore();
            store.Save(new UmlProject { Model = s.Model }, path);
            var loaded = store.Load(path).Model.Diagrams.Single().Edges.Single();

            Assert.Equal(edge.Corners, loaded.Corners);
        }
        finally
        {
            File.Delete(path);
        }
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
        var diagram = new Diagram(ElementId.New(), "s", DiagramKind.UseCase);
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
