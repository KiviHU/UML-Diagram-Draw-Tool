using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;
using CoreClipboard = UmlTool.Core.Commands.Clipboard;

namespace UmlTool.Tests;

public class ActivityPolishTests
{
    private static (UmlModel Model, Diagram Diagram, UmlActivity Activity) Scene(string name = "a")
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), name, DiagramKind.Activity);
        model.Diagrams.Add(diagram);
        var activity = new UmlActivity(diagram.Id) { Name = name };
        model.Add(activity);
        return (model, diagram, activity);
    }

    private static UmlActivityNode Add(UmlModel model, Diagram diagram, UmlActivity activity, ActivityNodeKind kind, Vector2 at,
        string? name = null, string? text = null)
    {
        var (command, node) = ActivityCommands.CreateNode(model, diagram, activity, kind, at, name, text);
        command.Execute();
        return node;
    }

    // ---- másolás és beillesztés ----

    [Fact]
    public void Copy_ActivityNodesAndFlowsBetweenThem_PasteAsNewElements()
    {
        var (model, diagram, activity) = Scene();
        var a = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(0, 0), "A");
        var b = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(0, 120), "B");
        var outside = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(300, 0), "Kívül");
        ActivityCommands.Connect(model, diagram, a.Id, b.Id, "igen").Execute();
        ActivityCommands.Connect(model, diagram, b.Id, outside.Id).Execute();

        var snapshot = CoreClipboard.Copy(model, diagram, new[] { a.Id, b.Id });

        Assert.NotNull(snapshot);
        Assert.Equal(DiagramKind.Activity, snapshot!.Kind);
        Assert.Equal(2, snapshot.NodeCount);
        Assert.Equal(1, snapshot.RelationshipCount); // a Kívül-be vezető folyam kimarad

        var result = CoreClipboard.Paste(model, diagram, snapshot, new Vector2(40, 40));
        result.Command.Execute();

        Assert.Equal(2, result.NewNodeIds.Count);
        Assert.Equal(5, diagram.Nodes.Count);
        var pastedNodes = result.NewNodeIds.Select(id => (UmlActivityNode)model.Find(id)!).ToList();
        Assert.All(pastedNodes, n => Assert.Equal(activity.Id, n.OwnerId));
        Assert.Equal(new[] { "A", "B" }, pastedNodes.Select(n => n.Name).OrderBy(n => n));

        var pastedEdge = model.Elements.OfType<UmlActivityEdge>().Single(e => result.NewNodeIds.Contains(e.Source) && e.Guard == "igen");
        Assert.True(result.NewNodeIds.Contains(pastedEdge.Target));
        Assert.Equal(activity.Id, pastedEdge.OwnerId);
        Assert.Equal(3, diagram.Edges.Count);

        result.Command.Undo();
        Assert.Equal(3, diagram.Nodes.Count);
        Assert.Equal(2, diagram.Edges.Count);
    }

    [Fact]
    public void Paste_KeepsNamesAndTextsOfControlAndEventNodes()
    {
        var (model, diagram, activity) = Scene();
        var initial = Add(model, diagram, activity, ActivityNodeKind.Initial, Vector2.Zero);
        var accept = Add(model, diagram, activity, ActivityNodeKind.AcceptEvent, new Vector2(0, 100), null, "megrendelés");

        var snapshot = CoreClipboard.Copy(model, diagram, new[] { initial.Id, accept.Id })!;
        var result = CoreClipboard.Paste(model, diagram, snapshot, new Vector2(24, 24), name => (name ?? "") + "_copy");
        result.Command.Execute();

        var pasted = result.NewNodeIds.Select(id => (UmlActivityNode)model.Find(id)!).ToList();
        Assert.All(pasted.Where(n => n.Kind == ActivityNodeKind.Initial), n => Assert.Null(n.Name));
        Assert.Equal("megrendelés", pasted.Single(n => n.Kind == ActivityNodeKind.AcceptEvent).Text);
    }

    [Fact]
    public void Paste_LaneAndItsMembersStayTogether_LooseCopiesJoinTheLaneUnderThem()
    {
        var (model, diagram, activity) = Scene();
        var (laneCommand, lane) = ActivityCommands.CreatePartition(model, diagram, activity, "Vevő", Vector2.Zero, new Vector2(200, 300));
        laneCommand.Execute();
        var member = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(20, 60), "A");
        Assert.Equal(lane.Id, member.PartitionId);

        // A sávval együtt másolt csomópont a másolt sávba kerül.
        var both = CoreClipboard.Copy(model, diagram, new[] { lane.Id, member.Id })!;
        var pasted = CoreClipboard.Paste(model, diagram, both, new Vector2(400, 0));
        pasted.Command.Execute();

        var copiedLane = pasted.NewNodeIds.Select(id => model.Find(id)).OfType<UmlPartition>().Single();
        var copiedMember = pasted.NewNodeIds.Select(id => model.Find(id)).OfType<UmlActivityNode>().Single();
        Assert.NotEqual(lane.Id, copiedLane.Id);
        Assert.Equal(copiedLane.Id, copiedMember.PartitionId);
        Assert.Equal(ActivityCommands.PartitionZOrder, diagram.Nodes.Single(n => n.ElementId == copiedLane.Id).ZOrder);

        // Egy önmagában másolt csomópont a beillesztés helye alatti sávba kerül.
        var alone = CoreClipboard.Copy(model, diagram, new[] { member.Id })!;
        var next = CoreClipboard.Paste(model, diagram, alone, new Vector2(8, 120));
        next.Command.Execute();
        Assert.Equal(lane.Id, ((UmlActivityNode)model.Find(next.NewNodeIds[0])!).PartitionId);
    }

    [Fact]
    public void Paste_IntoAnotherActivity_UsesThatActivityAsOwner()
    {
        var (model, diagram, activity) = Scene("egy");
        var node = Add(model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "A");
        var other = new Diagram(ElementId.New(), "ketto", DiagramKind.Activity);
        model.Diagrams.Add(other);
        var otherActivity = new UmlActivity(other.Id) { Name = "ketto" };
        model.Add(otherActivity);

        var snapshot = CoreClipboard.Copy(model, diagram, new[] { node.Id })!;
        var result = CoreClipboard.Paste(model, other, snapshot, Vector2.Zero);
        result.Command.Execute();

        Assert.Equal(otherActivity.Id, ((UmlActivityNode)model.Find(result.NewNodeIds[0])!).OwnerId);
        Assert.Single(other.Nodes);
    }

    [Fact]
    public void AppState_CanPaste_RequiresTheSameDiagramKind()
    {
        var state = new UmlTool.App.AppState();
        state.NewDiagram(DiagramKind.Activity);
        var diagram = state.ActiveDiagram!;
        var activity = Activities.Of(state.Model, diagram)!;
        var node = Add(state.Model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "A");
        state.Selection.SelectNode(node.Id);

        Assert.True(state.CopySelection());
        Assert.True(state.CanPaste);

        state.NewDiagram(DiagramKind.StateMachine);
        Assert.False(state.CanPaste);

        state.NewDiagram(DiagramKind.Class);
        Assert.False(state.CanPaste);

        state.NewDiagram(DiagramKind.Activity);
        Assert.True(state.CanPaste);
        Assert.True(state.Paste());
        Assert.Single(state.ActiveDiagram!.Nodes);
    }

    // ---- találati terület ----

    [Fact]
    public void HitsNode_PartitionOnlyOnHeaderAndBorder_OtherNodesEverywhere()
    {
        var (model, diagram, activity) = Scene();
        var (laneCommand, partition) = ActivityCommands.CreatePartition(model, diagram, activity, "Sáv", Vector2.Zero, new Vector2(200, 300));
        laneCommand.Execute();
        var lane = diagram.Nodes.Single(n => n.ElementId == partition.Id);
        var action = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(40, 100), "A");
        var actionNode = diagram.Nodes.Single(n => n.ElementId == action.Id);
        var notation = new ActivityNotation();

        Assert.True(notation.HitsNode(lane, model, new Vector2(100, 10)));   // fejléc
        Assert.True(notation.HitsNode(lane, model, new Vector2(3, 150)));    // bal szegély
        Assert.False(notation.HitsNode(lane, model, new Vector2(100, 200))); // belső terület
        Assert.False(notation.HitsNode(lane, model, new Vector2(500, 10)));  // a sávon kívül
        Assert.True(notation.HitsNode(actionNode, model, new Vector2(60, 120)));
    }

    [Fact]
    public void HitTester_LaneInteriorLetsTheClickFallThroughToNothing()
    {
        var (model, diagram, activity) = Scene();
        var (laneCommand, partition) = ActivityCommands.CreatePartition(model, diagram, activity, "Sáv", Vector2.Zero, new Vector2(200, 300));
        laneCommand.Execute();
        var notation = new ActivityNotation();
        bool Area(DiagramNode node, Vector2 point) => notation.HitsNode(node, model, point);

        Assert.Equal(HitKind.None, HitTester.Hit(diagram, new Vector2(100, 200), 1f, hitArea: Area).Kind);
        Assert.Equal(HitKind.Node, HitTester.Hit(diagram, new Vector2(100, 10), 1f, hitArea: Area).Kind);
        // Hit-terület nélkül (osztálydiagram) a teljes téglalap találat.
        Assert.Equal(HitKind.Node, HitTester.Hit(diagram, new Vector2(100, 200), 1f).Kind);
        Assert.NotNull(partition);
    }

    // ---- az élek vége az alakzaton ----

    [Fact]
    public void ShapeExit_DiamondAndCircleEndsLieOnTheShape_BoxesAreUnchanged()
    {
        var (model, diagram, activity) = Scene();
        var decision = Add(model, diagram, activity, ActivityNodeKind.Decision, new Vector2(0, 0));
        var initial = Add(model, diagram, activity, ActivityNodeKind.Initial, new Vector2(100, 0));
        var action = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(200, 0), "A");
        DiagramNode N(UmlActivityNode n) => diagram.Nodes.Single(x => x.ElementId == n.Id);

        // Rombusz (34x34, középpont 17,17): lefelé indulva az alsó csúcs, 45 fokban az oldal felezője.
        var down = ActivityNotation.ShapeExit(N(decision), model, new Vector2(17, 200))!.Value;
        Assert.Equal(17f, down.X, 2);
        Assert.Equal(34f, down.Y, 2);
        var diagonal = ActivityNotation.ShapeExit(N(decision), model, new Vector2(117, 117))!.Value;
        Assert.Equal(25.5f, diagonal.X, 2);
        Assert.Equal(25.5f, diagonal.Y, 2);

        // Kör: a középponttól a sugárnyira.
        var circle = ActivityNotation.ShapeExit(N(initial), model, new Vector2(300, 108))!.Value;
        Assert.Equal(8f, Vector2.Distance(circle, new Vector2(108, 8)), 3);

        Assert.Null(ActivityNotation.ShapeExit(N(action), model, new Vector2(500, 500)));
    }

    [Fact]
    public void DrawEdge_FromDecision_StartsOnTheDiamondNotTheBoundingBox()
    {
        var (model, diagram, activity) = Scene();
        var decision = Add(model, diagram, activity, ActivityNodeKind.Decision, new Vector2(100, 0));
        var action = Add(model, diagram, activity, ActivityNodeKind.Action, new Vector2(300, 100), "A");
        ActivityCommands.Connect(model, diagram, decision.Id, action.Id).Execute();
        var surface = new RecordingSurface();

        new ActivityNotation().DrawEdge(diagram.Edges[0], diagram, model, surface, selected: false);

        // A doboz-kilépés a jobb alsó sarok közelében lenne; a rombusz határán az |dx|/17+|dy|/17 = 1 egyenlet teljesül.
        var start = surface.Polylines[0][0];
        var center = new Vector2(117, 17);
        Assert.Equal(1f, MathF.Abs(start.X - center.X) / 17f + MathF.Abs(start.Y - center.Y) / 17f, 2);
    }
}
