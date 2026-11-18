using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class ActivityNotationTests
{
    private readonly ActivityNotation _notation = new();

    private static (UmlModel Model, Diagram Diagram, UmlActivity Activity) Scene()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "a", DiagramKind.Activity);
        model.Diagrams.Add(diagram);
        var activity = new UmlActivity(diagram.Id) { Name = "a" };
        model.Add(activity);
        return (model, diagram, activity);
    }

    private static DiagramNode Add(UmlModel model, Diagram diagram, UmlActivity activity, ActivityNodeKind kind, Vector2 position,
        string? name = null, string? text = null)
    {
        var (command, node) = ActivityCommands.CreateNode(model, diagram, activity, kind, position, name, text);
        command.Execute();
        return diagram.Nodes.First(n => n.ElementId == node.Id);
    }

    [Fact]
    public void Notations_AreChosenByKind()
    {
        Assert.Equal(DiagramKind.Activity, _notation.Kind);
    }

    [Fact]
    public void Measure_ActionGrowsWithLabel_ControlNodesKeepTheirSize()
    {
        var (model, diagram, activity) = Scene();
        var shortAction = Add(model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "A");
        var longAction = Add(model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "Egy nagyon hosszú tevékenység neve");
        var decision = Add(model, diagram, activity, ActivityNodeKind.Decision, Vector2.Zero, "ez a név nem számít");
        var surface = new RecordingSurface();

        Assert.True(_notation.Measure(longAction, model, surface).X > _notation.Measure(shortAction, model, surface).X);
        Assert.Equal(ActivityGeometry.DecisionSize, _notation.Measure(decision, model, surface));
        Assert.True(_notation.Measure(shortAction, model, surface).X >= ActivityGeometry.ActionSize.X);
    }

    [Fact]
    public void SizingOf_SmallControlNodesAreFixed_BarsAndLanesResize()
    {
        var (model, diagram, activity) = Scene();
        var initial = Add(model, diagram, activity, ActivityNodeKind.Initial, Vector2.Zero);
        var fork = Add(model, diagram, activity, ActivityNodeKind.Fork, Vector2.Zero);
        var action = Add(model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "A");
        var (laneCommand, partition) = ActivityCommands.CreatePartition(model, diagram, activity, "Sáv", Vector2.Zero);
        laneCommand.Execute();
        var lane = diagram.Nodes.First(n => n.ElementId == partition.Id);

        Assert.False(_notation.SizingOf(initial, model).Resizable);
        Assert.True(_notation.SizingOf(fork, model).Resizable);
        Assert.True(_notation.SizingOf(action, model).Resizable);
        Assert.True(_notation.SizingOf(lane, model).Resizable);
    }

    [Theory]
    [InlineData(ActivityNodeKind.Action, "Fizetés")]
    [InlineData(ActivityNodeKind.CallActivity, "Rendelés")]
    [InlineData(ActivityNodeKind.Object, "Számla")]
    public void DrawNode_NamedKinds_ShowTheirName(ActivityNodeKind kind, string name)
    {
        var (model, diagram, activity) = Scene();
        var node = Add(model, diagram, activity, kind, new Vector2(10, 10), name);
        var surface = new RecordingSurface();

        _notation.DrawNode(node, model, surface, selected: false);

        Assert.True(surface.HasText(name));
        Assert.Equal(0, surface.Clips);
    }

    [Theory]
    [InlineData(ActivityNodeKind.AcceptEvent)]
    [InlineData(ActivityNodeKind.SendSignal)]
    [InlineData(ActivityNodeKind.AcceptTimeEvent)]
    public void DrawNode_EventKinds_ShowTheirText(ActivityNodeKind kind)
    {
        var (model, diagram, activity) = Scene();
        var node = Add(model, diagram, activity, kind, Vector2.Zero, null, "jelzés");
        var surface = new RecordingSurface();

        _notation.DrawNode(node, model, surface, selected: false);

        Assert.True(surface.HasText("jelzés"));
    }

    [Fact]
    public void DrawNode_EventShapesArePentagons_DecisionIsDiamond()
    {
        var (model, diagram, activity) = Scene();
        var accept = Add(model, diagram, activity, ActivityNodeKind.AcceptEvent, Vector2.Zero, null, "e");
        var send = Add(model, diagram, activity, ActivityNodeKind.SendSignal, Vector2.Zero, null, "s");
        var decision = Add(model, diagram, activity, ActivityNodeKind.Decision, Vector2.Zero);
        var surface = new RecordingSurface();

        _notation.DrawNode(accept, model, surface, false);
        _notation.DrawNode(send, model, surface, false);
        _notation.DrawNode(decision, model, surface, false);

        Assert.Equal(new[] { 5, 5, 4 }, surface.Polygons.Select(p => p.Points.Length).ToArray());
    }

    [Fact]
    public void LabelOf_ObjectCombinesNameAndType()
    {
        var (model, diagram, activity) = Scene();
        Add(model, diagram, activity, ActivityNodeKind.Object, Vector2.Zero, "szamla", "Számla");
        var onlyType = Add(model, diagram, activity, ActivityNodeKind.Object, Vector2.Zero, null, "Számla");

        var both = model.Elements.OfType<UmlActivityNode>().First(n => n.Name == "szamla");
        Assert.Equal("szamla : Számla", ActivityNotation.LabelOf(both, model));
        Assert.Equal(":Számla", ActivityNotation.LabelOf((UmlActivityNode)model.Find(onlyType.ElementId)!, model));
    }

    [Fact]
    public void LabelOf_CallActivityFallsBackToCalledActivityName()
    {
        var (model, diagram, activity) = Scene();
        var other = new UmlActivity(ElementId.New()) { Name = "Szállítás" };
        model.Add(other);
        var node = Add(model, diagram, activity, ActivityNodeKind.CallActivity, Vector2.Zero);
        var element = (UmlActivityNode)model.Find(node.ElementId)!;
        element.CalledActivityId = other.Id;

        Assert.Equal("Szállítás", ActivityNotation.LabelOf(element, model));
        element.Name = "Saját";
        Assert.Equal("Saját", ActivityNotation.LabelOf(element, model));
    }

    [Fact]
    public void EdgeLabel_ShowsGuardAndWeight()
    {
        var edge = new UmlActivityEdge(ElementId.New(), ElementId.New(), ElementId.New());
        Assert.Equal("", ActivityNotation.EdgeLabel(edge));

        edge.Guard = " igen ";
        Assert.Equal("[igen]", ActivityNotation.EdgeLabel(edge));

        edge.Weight = "2";
        Assert.Equal("[igen] {weight = 2}", ActivityNotation.EdgeLabel(edge));
    }

    [Fact]
    public void DrawEdge_DrawsLineArrowAndGuard()
    {
        var (model, diagram, activity) = Scene();
        var a = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(0, 0), "A");
        var b = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(0, 200), "B");
        ActivityCommands.Connect(model, diagram, a.ElementId, b.ElementId, "igen").Execute();
        var surface = new RecordingSurface();

        _notation.DrawEdge(diagram.Edges[0], diagram, model, surface, selected: false);

        Assert.Single(surface.Polylines);
        Assert.Equal(2, surface.Lines.Count); // a nyílhegy két szára
        Assert.True(surface.HasText("[igen]"));
    }

    [Fact]
    public void CreateNode_PutsTheNodeInThePartitionUnderIt()
    {
        var (model, diagram, activity) = Scene();
        var (laneCommand, partition) = ActivityCommands.CreatePartition(model, diagram, activity, "Vevő", new Vector2(0, 0), new Vector2(200, 300));
        laneCommand.Execute();

        var inside = ActivityCommands.CreateNode(model, diagram, activity, ActivityNodeKind.Action, new Vector2(20, 60), "A");
        inside.Command.Execute();
        var outside = ActivityCommands.CreateNode(model, diagram, activity, ActivityNodeKind.Action, new Vector2(400, 60), "B");
        outside.Command.Execute();

        Assert.Equal(partition.Id, inside.Node.PartitionId);
        Assert.Null(outside.Node.PartitionId);
        Assert.Equal(ActivityCommands.PartitionZOrder, diagram.Nodes.First(n => n.ElementId == partition.Id).ZOrder);
    }

    [Fact]
    public void PartitionAt_PrefersTheSmallestOverlappingLane()
    {
        var (model, diagram, activity) = Scene();
        ActivityCommands.CreatePartition(model, diagram, activity, "Nagy", Vector2.Zero, new Vector2(400, 400)).Command.Execute();
        var (innerCommand, inner) = ActivityCommands.CreatePartition(model, diagram, activity, "Kicsi", new Vector2(50, 50), new Vector2(100, 100));
        innerCommand.Execute();

        Assert.Equal(inner.Id, ActivityCommands.PartitionAt(model, diagram, new Vector2(80, 80)));
        Assert.Null(ActivityCommands.PartitionAt(model, diagram, new Vector2(900, 900)));
    }

    [Fact]
    public void ReassignPartitions_FollowsTheMoveAndUndoes()
    {
        var (model, diagram, activity) = Scene();
        var (leftCommand, left) = ActivityCommands.CreatePartition(model, diagram, activity, "Bal", new Vector2(0, 0), new Vector2(200, 300));
        leftCommand.Execute();
        var (rightCommand, right) = ActivityCommands.CreatePartition(model, diagram, activity, "Jobb", new Vector2(220, 0), new Vector2(200, 300));
        rightCommand.Execute();
        var created = ActivityCommands.CreateNode(model, diagram, activity, ActivityNodeKind.Action, new Vector2(20, 60), "A");
        created.Command.Execute();
        var node = diagram.Nodes.First(n => n.ElementId == created.Node.Id);
        Assert.Equal(left.Id, created.Node.PartitionId);

        // Ha a mozgatás nem változtat a sávon, nincs parancs.
        Assert.Null(ActivityCommands.ReassignPartitions(model, diagram, new[] { node }, new Vector2(5, 0)));

        // A mozgatás a jobb sávba viszi (a parancsot az eszköz a MoveNodesCommand-dal együtt futtatja).
        var delta = new Vector2(230, 0);
        var reassign = ActivityCommands.ReassignPartitions(model, diagram, new[] { node }, delta);
        Assert.NotNull(reassign);
        new MoveNodesCommand(new[] { node }, delta).Execute();
        reassign!.Execute();
        Assert.Equal(right.Id, created.Node.PartitionId);

        reassign.Undo();
        Assert.Equal(left.Id, created.Node.PartitionId);
    }

    [Fact]
    public void ControlFlowTool_ConnectsNodes_AndRejectsInvalidEdges()
    {
        var (model, diagram, activity) = Scene();
        var initial = Add(model, diagram, activity, ActivityNodeKind.Initial, new Vector2(100, 0));
        var action = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(60, 100), "A");
        var final = Add(model, diagram, activity, ActivityNodeKind.ActivityFinal, new Vector2(100, 250));

        var stack = new CommandStack();
        var tool = new EdgeTool(diagram, model, stack, new Selection(), new Viewport { DpiScale = 1f }) { Kind = CanvasToolKind.ControlFlow };

        Drag(tool, initial, action);
        Assert.Single(diagram.Edges);
        Assert.Equal(ActivityEdgeIssue.None, tool.LastActivityIssue);

        // Végsőből nem indulhat él, kezdőbe nem futhat.
        Drag(tool, final, action);
        Assert.Equal(ActivityEdgeIssue.FromFinal, tool.LastActivityIssue);
        Drag(tool, action, initial);
        Assert.Equal(ActivityEdgeIssue.ToInitial, tool.LastActivityIssue);
        Assert.Single(diagram.Edges);

        stack.Undo();
        Assert.Empty(diagram.Edges);
    }

    private static void Drag(EdgeTool tool, DiagramNode from, DiagramNode to)
    {
        tool.MouseDown(from.Position + from.Size / 2f);
        tool.MouseMove(to.Position + to.Size / 2f);
        tool.MouseUp(to.Position + to.Size / 2f);
    }

    [Fact]
    public void AppState_NewActivityDiagram_CreatesTheActivityAndWiresTheTools()
    {
        var state = new UmlTool.App.AppState();
        state.NewDiagram(DiagramKind.Activity);

        var diagram = state.ActiveDiagram!;
        Assert.Equal(DiagramKind.Activity, diagram.Kind);
        Assert.NotNull(UmlTool.Core.Model.Activities.Of(state.Model, diagram));
        Assert.NotNull(state.SelectTool!.AfterMove);

        state.Stack.Undo();
        Assert.Null(state.Model.Find(diagram.Id));
    }

    [Fact]
    public void ActivityToolKinds_AreClassified()
    {
        Assert.True(CanvasToolKind.AddAction.IsPlacement());
        Assert.True(CanvasToolKind.AddPartition.IsPlacement());
        Assert.False(CanvasToolKind.AddAction.IsStateElement());
        Assert.False(CanvasToolKind.AddState.IsActivityElement());
        Assert.True(CanvasToolKind.ControlFlow.IsRelationship());
        Assert.False(CanvasToolKind.ControlFlow.IsPlacement());
        Assert.Null(CanvasToolKind.AddPartition.ActivityKindOf());
        Assert.Equal(ActivityNodeKind.Join, CanvasToolKind.AddActivityJoin.ActivityKindOf());
    }
}
