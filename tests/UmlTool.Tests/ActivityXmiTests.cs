using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using Xunit;

namespace UmlTool.Tests;

public class ActivityXmiTests
{
    /// <summary>Egy partíciós, minden fontos csomópontfajtát tartalmazó aktivitás.</summary>
    private static (UmlModel Model, Diagram Diagram, Dictionary<string, UmlActivityNode> Nodes) Scene()
    {
        var model = new UmlModel { Name = "Rendelés" };
        var diagram = new Diagram(ElementId.New(), "Rendelés", DiagramKind.Activity);
        model.Diagrams.Add(diagram);
        var activity = new UmlActivity(diagram.Id) { Name = "Rendelés" };
        model.Add(activity);

        var (laneCommand, lane) = ActivityCommands.CreatePartition(model, diagram, activity, "Vevő", Vector2.Zero, new Vector2(300, 600));
        laneCommand.Execute();

        var nodes = new Dictionary<string, UmlActivityNode>();
        void Add(string key, ActivityNodeKind kind, Vector2 at, string? name = null, string? text = null)
        {
            var (command, node) = ActivityCommands.CreateNode(model, diagram, activity, kind, at, name, text);
            command.Execute();
            nodes[key] = node;
        }

        Add("initial", ActivityNodeKind.Initial, new Vector2(50, 40));
        Add("action", ActivityNodeKind.Action, new Vector2(50, 100), "Rendelés felvétele");
        Add("decision", ActivityNodeKind.Decision, new Vector2(50, 200));
        Add("call", ActivityNodeKind.CallActivity, new Vector2(400, 200), "Fizetés");
        Add("object", ActivityNodeKind.Object, new Vector2(400, 300), "számla", "String");
        Add("accept", ActivityNodeKind.AcceptEvent, new Vector2(400, 400), null, "megrendelés");
        Add("time", ActivityNodeKind.AcceptTimeEvent, new Vector2(400, 460), null, "5 perc");
        Add("send", ActivityNodeKind.SendSignal, new Vector2(400, 520), null, "értesítés");
        Add("fork", ActivityNodeKind.Fork, new Vector2(400, 580));
        Add("join", ActivityNodeKind.Join, new Vector2(400, 640));
        Add("final", ActivityNodeKind.ActivityFinal, new Vector2(400, 700));

        void Flow(string from, string to, string? guard = null) =>
            ActivityCommands.Connect(model, diagram, nodes[from].Id, nodes[to].Id, guard).Execute();
        Flow("initial", "action");
        Flow("action", "decision");
        Flow("decision", "call", "fizet");
        Flow("call", "object");
        Flow("object", "accept");
        Flow("accept", "final");
        model.Elements.OfType<UmlActivityEdge>().First(e => e.Guard == "fizet").Weight = "2";

        Assert.Equal(lane.Id, nodes["action"].PartitionId);
        return (model, diagram, nodes);
    }

    private static string Temp() => Path.Combine(Path.GetTempPath(), "umltool_" + Guid.NewGuid().ToString("N") + ".xmi");

    private static XmiMappingResult RoundTrip(UmlModel model)
    {
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(model, path);
            Assert.Equal(XmiDiagramKind.Activity, XmiFileKind.Detect(path));
            return XmiActivityMapper.Map(new Dto.XmiActivityDiagramImporter().Import(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Export_WritesActivityNodesEdgesAndGroups()
    {
        var (model, _, nodes) = Scene();
        var xml = XmiCoreExporter.ToXml(model);

        foreach (var type in new[]
                 {
                     "uml:Activity", "uml:InitialNode", "uml:OpaqueAction", "uml:DecisionNode", "uml:CallBehaviorAction",
                     "uml:CentralBufferNode", "uml:AcceptEventAction", "uml:SendSignalAction", "uml:ForkNode", "uml:JoinNode",
                     "uml:ActivityFinalNode", "uml:ControlFlow", "uml:ObjectFlow", "uml:ActivityPartition", "uml:TimeEvent",
                 })
            Assert.Contains("\"" + type + "\"", xml);

        // A csomópontok incoming/outgoing listája az élekből áll elő, a sávtagság a group és az inPartition.
        var actionElement = System.Xml.Linq.XDocument.Parse(xml).Descendants("node")
            .Single(n => (string?)n.Attribute("name") == "Rendelés felvétele");
        Assert.NotNull(actionElement.Attribute("incoming"));
        Assert.NotNull(actionElement.Attribute("outgoing"));
        Assert.NotNull(actionElement.Attribute("inPartition"));
        Assert.NotNull(nodes["action"].PartitionId);
    }

    [Fact]
    public void RoundTrip_KeepsKindsTextsIdsGuardsAndPartitions()
    {
        var (model, _, nodes) = Scene();
        var result = RoundTrip(model);

        Assert.Empty(result.Skipped);
        Assert.Equal(DiagramKind.Activity, result.Diagram.Kind);
        Assert.NotNull(Activities.Of(result.Model, result.Diagram));

        UmlActivityNode Back(string key) => (UmlActivityNode)result.Model.Find(nodes[key].Id)!;

        foreach (var (key, original) in nodes.Where(n => n.Key is not ("fork" or "join")))
        {
            var back = Back(key);
            Assert.Equal(original.Kind, back.Kind);
            Assert.Equal(original.Name, back.Name);
            Assert.Equal(original.Text, back.Text);
        }
        Assert.Equal(ActivityNodeKind.Fork, Back("fork").Kind);
        Assert.Equal(ActivityNodeKind.Join, Back("join").Kind);

        Assert.Equal(nodes["action"].PartitionId, Back("action").PartitionId);
        Assert.Null(Back("call").PartitionId);

        var guarded = result.Model.Elements.OfType<UmlActivityEdge>().Single(e => e.Guard == "fizet");
        Assert.Equal("2", guarded.Weight);
        Assert.False(guarded.IsObjectFlow);
        Assert.Equal(2, result.Model.Elements.OfType<UmlActivityEdge>().Count(e => e.IsObjectFlow));
        Assert.Equal(model.Elements.OfType<UmlActivityEdge>().Count(), result.Diagram.Edges.Count);
    }

    [Fact]
    public void RoundTrip_PartitionBecomesALaneNodeBehindTheOthers()
    {
        var (model, _, _) = Scene();
        var result = RoundTrip(model);

        var partition = result.Model.Elements.OfType<UmlPartition>().Single();
        Assert.Equal("Vevő", partition.Name);
        var lane = result.Diagram.Nodes.Single(n => n.ElementId == partition.Id);
        Assert.True(result.Diagram.Nodes.Where(n => n != lane).All(n => n.ZOrder > lane.ZOrder));
    }

    [Fact]
    public void Mapper_SkipsUnsupportedNodesAndDanglingEdges()
    {
        var dto = new Dto.UmlActivityDiagram { Id = "act", Name = "x" };
        dto.Nodes.Add(new EclipseUML2Integration.UmlActivityNode { Id = "n1", Metaclass = "InitialNode" });
        dto.Nodes.Add(new EclipseUML2Integration.UmlActivityNode { Id = "n2", Metaclass = "ExpansionRegion" });
        dto.Edges.Add(new EclipseUML2Integration.UmlActivityEdge { Id = "e1", Metaclass = "ControlFlow", SourceId = "n1", TargetId = "n2" });

        var result = XmiActivityMapper.Map(dto);

        Assert.Contains("ExpansionRegion", result.Skipped);
        Assert.Contains("ControlFlow", result.Skipped);
        Assert.Single(result.Model.Elements.OfType<UmlActivityNode>());
        Assert.Empty(result.Diagram.Edges);
    }

    [Fact]
    public void Layout_PutsNodesIntoTheirLanesWithoutOverlap()
    {
        var (model, diagram, nodes) = Scene();
        var result = RoundTrip(model);
        DiagramLayouts.For(DiagramKind.Activity).Compute(result.Diagram, result.Model).ApplyTo(result.Diagram);

        var laneNode = result.Diagram.Nodes.Single(n => result.Model.Find(n.ElementId) is UmlPartition);
        var inLane = result.Diagram.Nodes.Where(n => n != laneNode
            && (result.Model.Find(n.ElementId) as UmlActivityNode)?.PartitionId == laneNode.ElementId).ToList();
        Assert.NotEmpty(inLane);
        foreach (var node in inLane)
        {
            Assert.InRange(node.Position.X, laneNode.Position.X, laneNode.Position.X + laneNode.Size.X);
            Assert.InRange(node.Position.X + node.Size.X, laneNode.Position.X, laneNode.Position.X + laneNode.Size.X);
            Assert.InRange(node.Position.Y, laneNode.Position.Y, laneNode.Position.Y + laneNode.Size.Y);
        }

        // Egy oszlopon belül semmi sem fedi a másikat.
        foreach (var column in result.Diagram.Nodes.Where(n => n != laneNode).GroupBy(n => (int)(n.Position.X + n.Size.X / 2f) / 1))
        {
            var ordered = column.OrderBy(n => n.Position.Y).ToList();
            for (var i = 1; i < ordered.Count; i++)
                Assert.True(ordered[i].Position.Y >= ordered[i - 1].Position.Y + ordered[i - 1].Size.Y - 0.01f);
        }
        Assert.NotNull(diagram);
        Assert.NotEmpty(nodes);
    }

    [Fact]
    public void Layout_WithoutPartitionsFollowsTheFlowTopDown()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "a", DiagramKind.Activity);
        model.Diagrams.Add(diagram);
        var activity = new UmlActivity(diagram.Id);
        model.Add(activity);
        var a = ActivityCommands.CreateNode(model, diagram, activity, ActivityNodeKind.Initial, Vector2.Zero);
        a.Command.Execute();
        var b = ActivityCommands.CreateNode(model, diagram, activity, ActivityNodeKind.Action, Vector2.Zero, "B");
        b.Command.Execute();
        ActivityCommands.Connect(model, diagram, a.Node.Id, b.Node.Id).Execute();

        DiagramLayouts.For(DiagramKind.Activity).Compute(diagram, model).ApplyTo(diagram);

        var first = diagram.Nodes.Single(n => n.ElementId == a.Node.Id);
        var second = diagram.Nodes.Single(n => n.ElementId == b.Node.Id);
        Assert.True(second.Position.Y > first.Position.Y);
    }
}
