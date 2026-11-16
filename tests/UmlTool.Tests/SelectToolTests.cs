using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class SelectToolTests
{
    private sealed class Scene
    {
        public UmlModel Model = new();
        public Diagram Diagram = new(ElementId.New(), "d", DiagramKind.Class);
        public CommandStack Stack = new();
        public Selection Selection = new();
        public Viewport Viewport = new();
        public SelectTool Tool;
        public UmlClass A = new(ElementId.New()) { Name = "A" };
        public UmlClass B = new(ElementId.New()) { Name = "B" };

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            Place(A, new Vector2(0, 0));
            Place(B, new Vector2(300, 0));
            Tool = new SelectTool(Diagram, Stack, Selection, Viewport);
        }

        private void Place(UmlClass c, Vector2 position)
        {
            Model.Add(c);
            Diagram.Nodes.Add(new DiagramNode(c.Id, position, new Vector2(160, 80)));
        }

        public DiagramNode NodeA => Diagram.Nodes[0];
        public DiagramNode NodeB => Diagram.Nodes[1];

        public void Drag(Vector2 from, Vector2 to, bool additive = false)
        {
            Tool.MouseDown(from, additive);
            Tool.MouseMove((from + to) / 2);
            Tool.MouseMove(to);
            Tool.MouseUp(to);
        }
    }

    [Fact]
    public void Click_SelectsNode_ClickEmpty_Clears()
    {
        var s = new Scene();
        s.Drag(new Vector2(80, 40), new Vector2(80, 40));
        Assert.True(s.Selection.IsNodeSelected(s.A.Id));

        s.Drag(new Vector2(600, 600), new Vector2(600, 600));
        Assert.True(s.Selection.IsEmpty);
    }

    [Fact]
    public void DragNode_IsOneUndoStep_AndSnapsToGrid()
    {
        var s = new Scene();
        s.Drag(new Vector2(80, 40), new Vector2(83, 62)); // delta (3, 22) -> rácsra: (0, 24)

        Assert.Equal(new Vector2(0, 24), s.NodeA.Position);
        Assert.Equal(new Vector2(300, 0), s.NodeB.Position);

        s.Stack.Undo();
        Assert.Equal(Vector2.Zero, s.NodeA.Position);
        Assert.False(s.Stack.CanUndo);
    }

    [Fact]
    public void DragPreview_DoesNotChangeModelUntilMouseUp()
    {
        var s = new Scene();
        s.Tool.MouseDown(new Vector2(80, 40));
        s.Tool.MouseMove(new Vector2(184, 40));

        Assert.Equal(SelectState.DragNodes, s.Tool.State);
        Assert.Equal(Vector2.Zero, s.NodeA.Position);
        Assert.Equal(new Vector2(104, 0), s.Tool.PreviewOf(s.NodeA).Position);
        Assert.False(s.Stack.CanUndo);

        s.Tool.Cancel();
        Assert.Equal(Vector2.Zero, s.NodeA.Position);
        Assert.False(s.Stack.CanUndo);
    }

    [Fact]
    public void DragSelectedGroup_MovesAllTogether()
    {
        var s = new Scene();
        s.Selection.SelectNodes(new[] { s.A.Id, s.B.Id }, false);

        s.Drag(new Vector2(80, 40), new Vector2(80, 104));

        Assert.Equal(new Vector2(0, 64), s.NodeA.Position);
        Assert.Equal(new Vector2(300, 64), s.NodeB.Position);
        Assert.Equal(2, s.Selection.Nodes.Count); // a húzás nem szűkíti a kijelölést
    }

    [Fact]
    public void ClickOnSelectedGroupMember_NarrowsSelection()
    {
        var s = new Scene();
        s.Selection.SelectNodes(new[] { s.A.Id, s.B.Id }, false);

        s.Drag(new Vector2(80, 40), new Vector2(80, 40));

        Assert.Equal(new[] { s.A.Id }, s.Selection.Nodes);
    }

    [Fact]
    public void ShiftClick_TogglesSelection()
    {
        var s = new Scene();
        s.Drag(new Vector2(80, 40), new Vector2(80, 40));
        s.Drag(new Vector2(380, 40), new Vector2(380, 40), additive: true);
        Assert.Equal(2, s.Selection.Nodes.Count);

        s.Drag(new Vector2(380, 40), new Vector2(380, 40), additive: true);
        Assert.Equal(new[] { s.A.Id }, s.Selection.Nodes);
    }

    [Fact]
    public void RubberBand_SelectsIntersectingNodes()
    {
        var s = new Scene();
        s.Drag(new Vector2(250, -20), new Vector2(320, 30)); // csak B-t metszi

        Assert.Equal(new[] { s.B.Id }, s.Selection.Nodes);
        Assert.Equal(SelectState.Idle, s.Tool.State);
        Assert.Null(s.Tool.RubberBand);
    }

    [Fact]
    public void ResizeByHandle_KeepsOppositeCornerAndUndoes()
    {
        var s = new Scene();
        s.Selection.SelectNode(s.A.Id);

        s.Drag(new Vector2(160, 80), new Vector2(200, 120)); // jobb alsó fogópont

        Assert.Equal(Vector2.Zero, s.NodeA.Position);
        Assert.Equal(new Vector2(200, 120), s.NodeA.Size);

        s.Stack.Undo();
        Assert.Equal(new Vector2(160, 80), s.NodeA.Size);
    }

    [Fact]
    public void ResizeRect_RespectsMinimumAndFixedSide()
    {
        var (position, size) = SelectTool.ResizeRect(
            new Vector2(100, 100), new Vector2(160, 80), ResizeHandle.TopLeft, new Vector2(500, 500));

        Assert.Equal(SelectTool.MinNodeSize, size);
        Assert.Equal(new Vector2(260, 180) - SelectTool.MinNodeSize, position); // a jobb alsó sarok marad
    }

    [Fact]
    public void HitTest_HandleBeatsNode_EdgeBeatsNode_TopNodeWins()
    {
        var s = new Scene();
        var edge = new UmlDependency(ElementId.New(), s.A.Id, s.B.Id);
        s.Model.Add(edge);
        s.Diagram.Edges.Add(new DiagramEdge(edge.Id, s.A.Id, s.B.Id));

        // Él: A jobb széle (160,40) és B bal széle (300,40) között.
        var onEdge = HitTester.Hit(s.Diagram, new Vector2(230, 42), 1f);
        Assert.Equal(HitKind.Edge, onEdge.Kind);
        Assert.Equal(edge.Id, onEdge.Id);

        Assert.Equal(HitKind.None, HitTester.Hit(s.Diagram, new Vector2(230, 60), 1f).Kind);

        var onHandle = HitTester.Hit(s.Diagram, new Vector2(161, 81), 1f, new[] { s.A.Id });
        Assert.Equal(HitKind.Handle, onHandle.Kind);
        Assert.Equal(ResizeHandle.BottomRight, onHandle.Handle);

        // Átfedő dobozoknál a magasabb Z-sorrendű nyer.
        s.Diagram.Edges.Clear();
        s.NodeA.ZOrder = 1;
        s.NodeB.Position = new Vector2(50, 20);
        Assert.Equal(s.A.Id, HitTester.Hit(s.Diagram, new Vector2(100, 50), 1f).Id);
    }

    [Fact]
    public void EdgeTolerance_IsInScreenPixels()
    {
        var s = new Scene();
        var edge = new UmlDependency(ElementId.New(), s.A.Id, s.B.Id);
        s.Model.Add(edge);
        s.Diagram.Edges.Add(new DiagramEdge(edge.Id, s.A.Id, s.B.Id));

        // 12 világegység távolság: 1 px/egységnél mellé, 0,25 px/egységnél (3 px) találat.
        var point = new Vector2(230, 52);
        Assert.Equal(HitKind.None, HitTester.Hit(s.Diagram, point, 1f).Kind);
        Assert.Equal(HitKind.Edge, HitTester.Hit(s.Diagram, point, 4f).Kind);
    }

    [Fact]
    public void EdgeGeometry_StartsAtBoxBorder()
    {
        var s = new Scene();
        var edge = new DiagramEdge(ElementId.New(), s.A.Id, s.B.Id);
        var route = EdgeGeometry.Route(edge, s.Diagram);

        Assert.Equal(2, route.Count);
        Assert.Equal(new Vector2(160, 40), route[0]);
        Assert.Equal(new Vector2(300, 40), route[1]);
    }

    [Fact]
    public void DeleteFromDiagram_VsModel()
    {
        var s = new Scene();
        var edge = new UmlDependency(ElementId.New(), s.A.Id, s.B.Id);
        s.Model.Add(edge);
        s.Diagram.Edges.Add(new DiagramEdge(edge.Id, s.A.Id, s.B.Id));

        // Csak a diagramról.
        s.Selection.SelectNode(s.A.Id);
        s.Stack.Execute(s.Tool.DeleteSelected(s.Model, fromModel: false)!);
        Assert.NotNull(s.Model.Find(s.A.Id));
        Assert.Single(s.Diagram.Nodes);
        s.Stack.Undo();

        // A modellből: él és csomópont is kijelölve, a sorrend nem okozhat hibát.
        s.Selection.SelectNodes(new[] { s.A.Id }, false);
        s.Selection.ToggleEdge(edge.Id);
        s.Stack.Execute(s.Tool.DeleteSelected(s.Model, fromModel: true)!);
        Assert.Null(s.Model.Find(s.A.Id));
        Assert.Null(s.Model.Find(edge.Id));
        Assert.Empty(s.Diagram.Edges);

        s.Stack.Undo();
        Assert.NotNull(s.Model.Find(s.A.Id));
        Assert.NotNull(s.Model.Find(edge.Id));
        Assert.Equal(2, s.Diagram.Nodes.Count);
        Assert.Single(s.Diagram.Edges);
    }

    [Fact]
    public void Prune_DropsDeletedElementsFromSelection()
    {
        var s = new Scene();
        s.Selection.SelectNodes(new[] { s.A.Id, s.B.Id }, false);
        s.Diagram.Nodes.RemoveAt(0);

        s.Selection.Prune(s.Diagram);

        Assert.Equal(new[] { s.B.Id }, s.Selection.Nodes);
    }
}
