using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Megszakítható régió és megszakító él az aktivitásdiagramon.</summary>
public class InterruptibleRegionTests
{
    private sealed class Scene
    {
        public readonly UmlModel Model = new();
        public readonly Diagram Diagram = new(ElementId.New(), "a", DiagramKind.Activity);
        public readonly UmlActivity Activity;
        public readonly CommandStack Stack = new();
        public readonly Selection Selection = new();
        public readonly EdgeTool Edges;

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            Activity = new UmlActivity(Diagram.Id) { Name = "a" };
            Model.Add(Activity);
            Edges = new EdgeTool(Diagram, Model, Stack, Selection, new Viewport());
        }

        public UmlActivityNode Node(ActivityNodeKind kind, float x, float y, string? name = "n")
        {
            var (command, node) = ActivityCommands.CreateNode(Model, Diagram, Activity, kind, new Vector2(x, y), name, null);
            Stack.Execute(command);
            return node;
        }

        public UmlInterruptibleRegion Region(float x, float y, float w, float h, string name = "")
        {
            var (command, region) = ActivityCommands.CreateRegion(Model, Diagram, Activity, name, new Vector2(x, y), new Vector2(w, h));
            Stack.Execute(command);
            return region;
        }

        public DiagramNode NodeOf(UmlElement element) => Diagram.Nodes.First(n => n.ElementId == element.Id);
    }

    // ---- létrehozás ----

    [Fact]
    public void CreateRegion_AddsTheElementAndTheFrame_BehindTheNodes_AsOneUndoStep()
    {
        var s = new Scene();

        var region = s.Region(0, 0, 300, 200, "Megszakítható");

        Assert.Equal(s.Activity.Id, region.OwnerId);
        var frame = s.NodeOf(region);
        Assert.Equal(ActivityCommands.RegionZOrder, frame.ZOrder);
        Assert.True(ActivityCommands.RegionZOrder > ActivityCommands.PartitionZOrder);   // a sáv fölött
        Assert.True(ActivityCommands.RegionZOrder < 0);                                  // a csomópontok alatt

        s.Stack.Undo();
        Assert.Null(s.Model.Find(region.Id));
        Assert.Empty(s.Diagram.Nodes);
    }

    [Fact]
    public void RegionAt_PicksTheSmallestEnclosingRegion()
    {
        var s = new Scene();
        var outer = s.Region(0, 0, 600, 400);
        var inner = s.Region(100, 100, 200, 150);

        Assert.Equal(inner.Id, ActivityCommands.RegionAt(s.Model, s.Diagram, new Vector2(150, 150))!.ElementId);
        Assert.Equal(outer.Id, ActivityCommands.RegionAt(s.Model, s.Diagram, new Vector2(500, 300))!.ElementId);
        Assert.Null(ActivityCommands.RegionAt(s.Model, s.Diagram, new Vector2(900, 900)));
    }

    [Fact]
    public void Tools_AreRegisteredAsPlacementAndRelationshipTools()
    {
        Assert.True(CanvasToolKind.AddInterruptibleRegion.IsPlacement());
        Assert.True(CanvasToolKind.AddInterruptibleRegion.IsActivityElement());
        Assert.True(CanvasToolKind.InterruptingFlow.IsRelationship());
    }

    // ---- szabályok ----

    [Fact]
    public void Interrupting_FromANodeInTheRegionToANodeOutside_IsAllowed()
    {
        var s = new Scene();
        s.Region(0, 0, 300, 200);
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);

        Assert.Equal(ActivityEdgeIssue.None, ActivityCommands.CheckInterruptingEdge(s.Model, s.Diagram, inside.Id, outside.Id));
    }

    [Fact]
    public void Interrupting_FromTheRegionItself_IsAllowed()
    {
        var s = new Scene();
        var region = s.Region(0, 0, 300, 200);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);

        Assert.Equal(ActivityEdgeIssue.None, ActivityCommands.CheckInterruptingEdge(s.Model, s.Diagram, region.Id, outside.Id));
    }

    [Fact]
    public void Interrupting_RequiresARegionAroundTheSource_AndATargetOutsideIt()
    {
        var s = new Scene();
        var region = s.Region(0, 0, 300, 200);
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var alsoInside = s.Node(ActivityNodeKind.Action, 150, 120);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);
        var initial = s.Node(ActivityNodeKind.Initial, 520, 150, null);
        var final = s.Node(ActivityNodeKind.ActivityFinal, 20, 150, null);
        var model = s.Model;
        var diagram = s.Diagram;

        Assert.Equal(ActivityEdgeIssue.NotInRegion, ActivityCommands.CheckInterruptingEdge(model, diagram, outside.Id, inside.Id));
        Assert.Equal(ActivityEdgeIssue.TargetInsideRegion, ActivityCommands.CheckInterruptingEdge(model, diagram, inside.Id, alsoInside.Id));
        Assert.Equal(ActivityEdgeIssue.TargetInsideRegion, ActivityCommands.CheckInterruptingEdge(model, diagram, region.Id, alsoInside.Id));
        Assert.Equal(ActivityEdgeIssue.ToInitial, ActivityCommands.CheckInterruptingEdge(model, diagram, inside.Id, initial.Id));
        Assert.Equal(ActivityEdgeIssue.FromFinal, ActivityCommands.CheckInterruptingEdge(model, diagram, final.Id, outside.Id));
        Assert.Equal(ActivityEdgeIssue.NotANode, ActivityCommands.CheckInterruptingEdge(model, diagram, inside.Id, region.Id));
    }

    [Fact]
    public void ConnectInterrupting_MarksTheEdge_AndRefusesAnInvalidOne()
    {
        var s = new Scene();
        s.Region(0, 0, 300, 200);
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);

        s.Stack.Execute(ActivityCommands.ConnectInterrupting(s.Model, s.Diagram, inside.Id, outside.Id, "[megszakítás]"));

        var edge = s.Model.Elements.OfType<UmlActivityEdge>().Single();
        Assert.True(edge.IsInterrupting);
        Assert.Equal("[megszakítás]", edge.Guard);
        Assert.Equal(s.Activity.Id, edge.OwnerId);
        Assert.Throws<InvalidOperationException>(() => ActivityCommands.ConnectInterrupting(s.Model, s.Diagram, outside.Id, inside.Id));

        s.Stack.Undo();
        Assert.Empty(s.Model.Elements.OfType<UmlActivityEdge>());
    }

    [Fact]
    public void SetInterrupting_TogglesTheMark_AndIsUndoable()
    {
        var s = new Scene();
        var a = s.Node(ActivityNodeKind.Action, 0, 0);
        var b = s.Node(ActivityNodeKind.Action, 300, 0);
        s.Stack.Execute(ActivityCommands.Connect(s.Model, s.Diagram, a.Id, b.Id));
        var edge = s.Model.Elements.OfType<UmlActivityEdge>().Single();

        s.Stack.Execute(ActivityCommands.SetInterrupting(edge, true));
        Assert.True(edge.IsInterrupting);
        s.Stack.Undo();
        Assert.False(edge.IsInterrupting);
    }

    // ---- az eszköz ----

    [Fact]
    public void InterruptingTool_DrawsTheEdge_OrRecordsWhyItCouldNot()
    {
        var s = new Scene();
        s.Region(0, 0, 300, 200);
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);
        var insideNode = s.NodeOf(inside);
        var outsideNode = s.NodeOf(outside);
        s.Edges.Kind = CanvasToolKind.InterruptingFlow;

        // Kívülről befelé: nincs régió a forrás körül.
        s.Edges.MouseDown(outsideNode.Position + new Vector2(5, 5));
        Assert.False(s.Edges.MouseUp(insideNode.Position + new Vector2(5, 5)));
        Assert.Equal(ActivityEdgeIssue.NotInRegion, s.Edges.LastActivityIssue);

        // Belülről kifelé: létrejön.
        s.Edges.MouseDown(insideNode.Position + new Vector2(5, 5));
        Assert.True(s.Edges.MouseUp(outsideNode.Position + new Vector2(5, 5)));
        Assert.True(s.Model.Elements.OfType<UmlActivityEdge>().Single().IsInterrupting);
    }

    // ---- mentés ----

    [Fact]
    public void RegionAndInterruptingEdge_SurviveSaveAndLoad()
    {
        var s = new Scene();
        var region = s.Region(0, 0, 300, 200, "Régió");
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);
        s.Stack.Execute(ActivityCommands.ConnectInterrupting(s.Model, s.Diagram, inside.Id, outside.Id));

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.Model }, path);
            var loaded = new UmlProjectStore().Load(path);

            Assert.Equal("Régió", ((UmlInterruptibleRegion)loaded.Model.Find(region.Id)!).Name);
            Assert.True(loaded.Model.Elements.OfType<UmlActivityEdge>().Single().IsInterrupting);
            Assert.Equal(ActivityCommands.RegionZOrder, loaded.Diagrams.Single().Nodes.First(n => n.ElementId == region.Id).ZOrder);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- rajz ----

    [Fact]
    public void Region_IsHitOnlyAtItsBorder_SoTheNodesInsideStayReachable()
    {
        var s = new Scene();
        var region = s.Region(0, 0, 300, 200);
        var notation = new ActivityNotation();
        var frame = s.NodeOf(region);

        Assert.True(notation.HitsNode(frame, s.Model, new Vector2(3, 100)));       // a szegélyen
        Assert.False(notation.HitsNode(frame, s.Model, new Vector2(150, 100)));    // a belsejében
        Assert.False(notation.HitsNode(frame, s.Model, new Vector2(400, 100)));    // kívül
    }

    [Fact]
    public void Region_IsDrawnAsADashedFrame_WithItsName_AndKeepsItsSize()
    {
        var s = new Scene();
        var region = s.Region(10, 10, 300, 200, "Megszakítható");
        var notation = new ActivityNotation();
        var frame = s.NodeOf(region);
        var surface = new RecordingSurface();

        notation.DrawNode(frame, s.Model, surface, selected: false);

        Assert.True(surface.Lines.Count > 20);                  // sok rövid szakasz: szaggatott keret
        Assert.True(surface.HasText("Megszakítható"));
        Assert.Equal(frame.Size, notation.Measure(frame, s.Model, surface));
        Assert.True(notation.SizingOf(frame, s.Model).Resizable);
    }

    [Fact]
    public void InterruptingEdge_GetsALightningBolt_ANormalOneDoesNot()
    {
        var s = new Scene();
        s.Region(0, 0, 300, 200);
        var inside = s.Node(ActivityNodeKind.Action, 50, 50);
        var outside = s.Node(ActivityNodeKind.Action, 500, 50);
        var other = s.Node(ActivityNodeKind.Action, 500, 300);
        s.Stack.Execute(ActivityCommands.ConnectInterrupting(s.Model, s.Diagram, inside.Id, outside.Id));
        s.Stack.Execute(ActivityCommands.Connect(s.Model, s.Diagram, outside.Id, other.Id));
        var notation = new ActivityNotation();

        var interrupting = new RecordingSurface();
        notation.DrawEdge(s.Diagram.Edges[0], s.Diagram, s.Model, interrupting, selected: false);
        var normal = new RecordingSurface();
        notation.DrawEdge(s.Diagram.Edges[1], s.Diagram, s.Model, normal, selected: false);

        Assert.Equal(normal.Polylines.Count + 1, interrupting.Polylines.Count);   // a villám egy plusz töröttvonal
    }

    // ---- elrendezés ----

    [Fact]
    public void Layout_RegionFollowsItsMembers_AndTheOtherNodesAreUnaffected()
    {
        var s = new Scene();
        var region = s.Region(0, 0, 400, 250);
        var a = s.Node(ActivityNodeKind.Action, 50, 50, "A");
        var b = s.Node(ActivityNodeKind.Action, 50, 150, "B");
        var c = s.Node(ActivityNodeKind.Action, 700, 600, "C");
        s.Stack.Execute(ActivityCommands.Connect(s.Model, s.Diagram, a.Id, b.Id));
        s.Stack.Execute(ActivityCommands.Connect(s.Model, s.Diagram, b.Id, c.Id));

        var result = DiagramLayouts.For(DiagramKind.Activity).Compute(s.Diagram, s.Model);

        var position = result.Positions[region.Id];
        var size = result.Sizes![region.Id];
        foreach (var member in new[] { a, b })
        {
            var node = s.NodeOf(member);
            var memberPosition = result.Positions[member.Id];
            Assert.True(memberPosition.X >= position.X && memberPosition.Y >= position.Y);
            Assert.True(memberPosition.X + node.Size.X <= position.X + size.X);
            Assert.True(memberPosition.Y + node.Size.Y <= position.Y + size.Y);
        }
        var outsider = result.Positions[c.Id];
        Assert.False(outsider.X >= position.X && outsider.X <= position.X + size.X
                     && outsider.Y >= position.Y && outsider.Y <= position.Y + size.Y);
    }

    [Fact]
    public void Layout_IgnoresAnEdgeThatStartsAtTheRegion_AndAnEmptyRegionStaysPut()
    {
        var s = new Scene();
        var region = s.Region(900, 900, 200, 100);
        var outside = s.Node(ActivityNodeKind.Action, 100, 100);
        s.Stack.Execute(ActivityCommands.ConnectInterrupting(s.Model, s.Diagram, region.Id, outside.Id));

        var result = DiagramLayouts.For(DiagramKind.Activity).Compute(s.Diagram, s.Model);

        Assert.False(result.Positions.ContainsKey(region.Id));   // nincs tagja: a helyén marad
        Assert.True(result.Positions.ContainsKey(outside.Id));
    }
}
