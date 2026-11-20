using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Az aktivitás- és az állapotgép-diagram élei is derékszögűek, rögzítési pontokkal; a kör és rombusz alakú elemeknél csak az oldalfelezők.</summary>
public class ActivityStateRoutingTests
{
    private static bool IsOrthogonal(IReadOnlyList<Vector2> route)
    {
        for (var i = 0; i + 1 < route.Count; i++)
            if (MathF.Abs(route[i].X - route[i + 1].X) > 0.01f && MathF.Abs(route[i].Y - route[i + 1].Y) > 0.01f) return false;
        return true;
    }

    private static (UmlModel Model, Diagram Diagram, UmlActivity Activity) ActivityScene()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "a", DiagramKind.Activity);
        model.Diagrams.Add(diagram);
        var activity = new UmlActivity(diagram.Id) { Name = "a" };
        model.Add(activity);
        return (model, diagram, activity);
    }

    private static UmlActivityNode Node(UmlModel model, Diagram diagram, UmlActivity activity, ActivityNodeKind kind, float x, float y)
    {
        var (command, node) = ActivityCommands.CreateNode(model, diagram, activity, kind, new Vector2(x, y), "n", null);
        command.Execute();
        return node;
    }

    [Fact]
    public void ActivityEdges_AreOrthogonal_AndWaypointsAreNotEditable()
    {
        var (model, diagram, activity) = ActivityScene();
        var action = Node(model, diagram, activity, ActivityNodeKind.Action, 0, 0);
        var decision = Node(model, diagram, activity, ActivityNodeKind.Decision, 300, 200);
        ActivityCommands.Connect(model, diagram, action.Id, decision.Id).Execute();

        Assert.True(EdgeGeometry.IsOrthogonal(diagram));
        Assert.True(IsOrthogonal(EdgeGeometry.Route(diagram.Edges.Single(), diagram)));
        Assert.False(new ActivityNotation().AllowsWaypoints);
        Assert.False(new StateNotation().AllowsWaypoints);
    }

    [Fact]
    public void Circles_AndDiamonds_OfferOnlyTheSideMidpoints()
    {
        var (model, diagram, activity) = ActivityScene();
        var notation = new ActivityNotation();
        var nodes = new Dictionary<ActivityNodeKind, DiagramNode>();
        foreach (var kind in new[]
                 {
                     ActivityNodeKind.Initial, ActivityNodeKind.ActivityFinal, ActivityNodeKind.FlowFinal,
                     ActivityNodeKind.Decision, ActivityNodeKind.Merge, ActivityNodeKind.Action,
                     ActivityNodeKind.Fork, ActivityNodeKind.Join, ActivityNodeKind.Object,
                 })
        {
            var created = Node(model, diagram, activity, kind, 0, 0);
            nodes[kind] = diagram.Nodes.First(n => n.ElementId == created.Id);
        }

        foreach (var kind in new[] { ActivityNodeKind.Initial, ActivityNodeKind.ActivityFinal, ActivityNodeKind.FlowFinal, ActivityNodeKind.Decision, ActivityNodeKind.Merge })
            Assert.Equal(PortStyle.CenterOnly, notation.PortStyleOf(nodes[kind], model));
        foreach (var kind in new[] { ActivityNodeKind.Action, ActivityNodeKind.Fork, ActivityNodeKind.Join, ActivityNodeKind.Object })
            Assert.Equal(PortStyle.Full, notation.PortStyleOf(nodes[kind], model));

        Assert.Equal(4, EdgeRouter.Ports(centerOnly: true).Count());
        Assert.All(EdgeRouter.Ports(centerOnly: true), p => Assert.Equal(0.5f, p.T));
        Assert.Equal(4 * (EdgeRouter.PortSteps - 1), EdgeRouter.Ports().Count());
    }

    [Fact]
    public void CenterOnlyNode_AlwaysConnectsAtTheMidpoint_EvenWhenSeveralEdgesShareASide()
    {
        var (model, diagram, activity) = ActivityScene();
        diagram.PortStyleOf = node => new ActivityNotation().PortStyleOf(node, model);
        var decision = Node(model, diagram, activity, ActivityNodeKind.Decision, 300, 0);
        var left = Node(model, diagram, activity, ActivityNodeKind.Action, 0, 200);
        var right = Node(model, diagram, activity, ActivityNodeKind.Action, 600, 200);
        ActivityCommands.Connect(model, diagram, decision.Id, left.Id).Execute();
        ActivityCommands.Connect(model, diagram, decision.Id, right.Id).Execute();

        var node = diagram.Nodes.First(n => n.ElementId == decision.Id);
        var center = EdgeGeometry.Center(node);
        foreach (var edge in diagram.Edges)
        {
            var start = EdgeGeometry.Route(edge, diagram)[0];
            // Az él a rombusz négy csúcsának egyikéből indul.
            Assert.True(MathF.Abs(start.X - center.X) < 0.01f || MathF.Abs(start.Y - center.Y) < 0.01f);
        }
    }

    [Fact]
    public void PortStyle_FollowsTheNotation_WhenThePainterDraws()
    {
        var (model, diagram, activity) = ActivityScene();
        var initial = Node(model, diagram, activity, ActivityNodeKind.Initial, 0, 0);
        var node = diagram.Nodes.First(n => n.ElementId == initial.Id);

        DiagramPainter.Paint(diagram, model, new ActivityNotation(), new RecordingSurface());

        Assert.True(diagram.IsCenterOnly(node));
    }

    [Fact]
    public void NearlyAlignedEnds_DrawAStraightLine_InsteadOfATinyStep()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        var a = new UmlClass(ElementId.New());
        var b = new UmlClass(ElementId.New());
        model.Add(a);
        model.Add(b);
        diagram.Nodes.Add(new DiagramNode(a.Id, new Vector2(0, 0), new Vector2(160, 100)));
        diagram.Nodes.Add(new DiagramNode(b.Id, new Vector2(400, 5), new Vector2(160, 100)));   // 5 px eltérés
        diagram.Edges.Add(new DiagramEdge(ElementId.New(), a.Id, b.Id));

        var route = EdgeGeometry.Route(diagram.Edges.Single(), diagram);

        Assert.Equal(2, route.Count);
        Assert.Equal(route[0].Y, route[1].Y, 3);

        diagram.Nodes[1].Position = new Vector2(400, 60);                                        // 60 px eltérés: marad a Z
        Assert.Equal(4, EdgeGeometry.Route(diagram.Edges.Single(), diagram).Count);
    }

    [Fact]
    public void StateMachine_SelfTransition_KeepsItsLoop_AndOtherEdgesAreOrthogonal()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "s", DiagramKind.StateMachine);
        var a = new UmlState(ElementId.New()) { Name = "A" };
        var b = new UmlState(ElementId.New()) { Name = "B" };
        model.Add(a);
        model.Add(b);
        diagram.Nodes.Add(new DiagramNode(a.Id, new Vector2(0, 0), new Vector2(120, 60)));
        diagram.Nodes.Add(new DiagramNode(b.Id, new Vector2(300, 150), new Vector2(120, 60)));
        var loop = new DiagramEdge(ElementId.New(), a.Id, a.Id);
        var normal = new DiagramEdge(ElementId.New(), a.Id, b.Id);
        diagram.Edges.Add(loop);
        diagram.Edges.Add(normal);

        Assert.Equal(EdgeGeometry.SelfLoop(diagram.Nodes[0]), EdgeGeometry.Route(loop, diagram));
        Assert.True(IsOrthogonal(EdgeGeometry.Route(normal, diagram)));
    }

    [Fact]
    public void StatePseudostates_AndFinalState_AreCenterOnly_ButStatesAndBarsAreNot()
    {
        var model = new UmlModel();
        var notation = new StateNotation();
        DiagramNode Add(UmlElement element)
        {
            model.Add(element);
            return new DiagramNode(element.Id, Vector2.Zero, new Vector2(40, 40));
        }

        Assert.Equal(PortStyle.CenterOnly, notation.PortStyleOf(Add(new UmlPseudostate(ElementId.New(), PseudostateKind.Initial)), model));
        Assert.Equal(PortStyle.CenterOnly, notation.PortStyleOf(Add(new UmlPseudostate(ElementId.New(), PseudostateKind.Choice)), model));
        Assert.Equal(PortStyle.CenterOnly, notation.PortStyleOf(Add(new UmlFinalState(ElementId.New())), model));
        Assert.Equal(PortStyle.Full, notation.PortStyleOf(Add(new UmlPseudostate(ElementId.New(), PseudostateKind.Fork)), model));
        Assert.Equal(PortStyle.Full, notation.PortStyleOf(Add(new UmlState(ElementId.New())), model));
    }

    [Fact]
    public void UseCaseAndSequenceDiagrams_KeepTheirRoutes()
    {
        Assert.False(EdgeGeometry.IsOrthogonal(new Diagram(ElementId.New(), "u", DiagramKind.UseCase)));
        Assert.False(EdgeGeometry.IsOrthogonal(new Diagram(ElementId.New(), "s", DiagramKind.Sequence)));
    }
}
