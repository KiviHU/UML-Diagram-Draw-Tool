using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;
using CoreClipboard = UmlTool.Core.Commands.Clipboard;

namespace UmlTool.Tests;

// ================================================================== töréspontok

public class WaypointTests
{
    private sealed class Scene
    {
        public UmlModel Model = new();
        // A szabad töréspontok a nem derékszögű diagramokon élnek (az osztálydiagram élei rögzítési pontokkal futnak).
        public Diagram Diagram = new(ElementId.New(), "d", DiagramKind.UseCase);
        public CommandStack Stack = new();
        public Selection Selection = new();
        public Viewport Viewport = new();
        public SelectTool Tool;
        public DiagramEdge Edge;
        public UmlClass A = new(ElementId.New()) { Name = "A" };
        public UmlClass B = new(ElementId.New()) { Name = "B" };

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            foreach (var (c, x) in new[] { (A, 0f), (B, 400f) })
            {
                Model.Add(c);
                Diagram.Nodes.Add(new DiagramNode(c.Id, new Vector2(x, 0), new Vector2(160, 80)));
            }
            var association = new UmlAssociation(ElementId.New(), A.Id, B.Id);
            Model.Add(association);
            Edge = new DiagramEdge(association.Id, A.Id, B.Id);
            Diagram.Edges.Add(Edge);
            Tool = new SelectTool(Diagram, Stack, Selection, Viewport);
        }

        // az A jobb széle (160,40) és a B bal széle (400,40) között: a szakaszfelező (280,40)
        public void SelectEdge() => Selection.SelectEdge(Edge.ElementId);

        public void Drag(Vector2 from, Vector2 to)
        {
            Tool.MouseDown(from);
            Tool.MouseMove((from + to) / 2);
            Tool.MouseMove(to);
            Tool.MouseUp(to);
        }
    }

    [Fact]
    public void Midpoint_IsOnlyAHandle_WhenTheEdgeIsSelected()
    {
        var s = new Scene();
        Assert.Equal(HitKind.Edge, HitTester.Hit(s.Diagram, new Vector2(280, 40), 1f, null, null, null).Kind);

        s.SelectEdge();
        var hit = HitTester.Hit(s.Diagram, new Vector2(280, 40), 1f, null, null, s.Selection.Edges);

        Assert.Equal(HitKind.SegmentMidpoint, hit.Kind);
        Assert.Equal(0, hit.Index);
    }

    [Fact]
    public void DraggingTheMidpoint_InsertsASnappedWaypoint_AsOneUndoStep()
    {
        var s = new Scene();
        s.SelectEdge();

        s.Drag(new Vector2(280, 40), new Vector2(283, 203));

        Assert.Equal(new[] { new Vector2(280, 200) }, s.Edge.Waypoints);
        Assert.True(s.Stack.CanUndo);

        s.Stack.Undo();
        Assert.Empty(s.Edge.Waypoints);
        Assert.False(s.Stack.CanUndo);

        s.Stack.Redo();
        Assert.Single(s.Edge.Waypoints);
    }

    [Fact]
    public void DraggingAnExistingWaypoint_MovesIt()
    {
        var s = new Scene();
        s.Edge.Waypoints.Add(new Vector2(280, 200));
        s.SelectEdge();

        s.Drag(new Vector2(280, 200), new Vector2(320, 240));

        Assert.Equal(new[] { new Vector2(320, 240) }, s.Edge.Waypoints);
        s.Stack.Undo();
        Assert.Equal(new[] { new Vector2(280, 200) }, s.Edge.Waypoints);
    }

    [Fact]
    public void ClickWithoutDragging_OnAHandle_ChangesNothing()
    {
        var s = new Scene();
        s.SelectEdge();

        s.Tool.MouseDown(new Vector2(280, 40));
        s.Tool.MouseUp(new Vector2(280, 40));

        Assert.Empty(s.Edge.Waypoints);
        Assert.False(s.Stack.CanUndo);
    }

    [Fact]
    public void Preview_ShowsTheDrag_WithoutChangingTheModel_AndCancelDropsIt()
    {
        var s = new Scene();
        s.SelectEdge();

        s.Tool.MouseDown(new Vector2(280, 40));
        s.Tool.MouseMove(new Vector2(280, 160));

        Assert.Equal(SelectState.DragWaypoint, s.Tool.State);
        Assert.Equal(new[] { new Vector2(280, 160) }, s.Tool.PreviewWaypoints(s.Edge));
        Assert.Empty(s.Edge.Waypoints);

        s.Tool.Cancel();
        Assert.Null(s.Tool.PreviewWaypoints(s.Edge));
        Assert.False(s.Stack.CanUndo);
    }

    [Fact]
    public void RemoveWaypointAt_RemovesOnlyAWaypoint_AndUndoes()
    {
        var s = new Scene();
        s.Edge.Waypoints.AddRange(new[] { new Vector2(280, 200), new Vector2(320, 240) });
        s.SelectEdge();

        Assert.Null(s.Tool.RemoveWaypointAt(new Vector2(900, 900)));
        var command = s.Tool.RemoveWaypointAt(new Vector2(280, 200));
        Assert.NotNull(command);

        s.Stack.Execute(command!);
        Assert.Equal(new[] { new Vector2(320, 240) }, s.Edge.Waypoints);
        s.Stack.Undo();
        Assert.Equal(2, s.Edge.Waypoints.Count);
    }

    [Fact]
    public void Handles_AreNotOfferedForSeveralSelectedEdges()
    {
        var s = new Scene();
        s.Selection.ToggleEdge(s.Edge.ElementId);
        s.Selection.ToggleEdge(ElementId.New());

        Assert.NotEqual(HitKind.SegmentMidpoint,
            HitTester.Hit(s.Diagram, new Vector2(280, 40), 1f, null, null, s.Selection.Edges).Kind);
    }

    [Fact]
    public void WaypointsRouteTheEdge_AndSurviveSaveAndLoad()
    {
        var s = new Scene();
        s.Edge.Waypoints.Add(new Vector2(280, 200));
        var route = EdgeGeometry.Route(s.Edge, s.Diagram);
        Assert.Equal(3, route.Count);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.Model }, path);
            var loaded = new UmlProjectStore().Load(path).Diagrams.Single();
            Assert.Equal(new[] { new Vector2(280, 200) }, loaded.Edges.Single().Waypoints);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

// ================================================================== vágólap

public class ClipboardTests
{
    private static (UmlModel Model, Diagram Diagram, UmlClass A, UmlClass B, UmlClass C) Scene()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        UmlClass Add(string name, float x)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            model.Add(c);
            diagram.Nodes.Add(new DiagramNode(c.Id, new Vector2(x, 0), new Vector2(160, 80)));
            return c;
        }
        var a = Add("A", 0);
        var b = Add("B", 300);
        var c = Add("C", 600);

        ClassDiagramCommands.AddProperty(a, "- id: int [1] = 0")!.Execute();
        ClassDiagramCommands.AddOperation(a, "+ run(x: int): bool")!.Execute();
        a.IsAbstract = true;

        void Connect(UmlRelationship r, params Vector2[] waypoints)
        {
            model.Add(r);
            var ends = r.Ends.ToList();
            var edge = new DiagramEdge(r.Id, ends[0], ends[1]);
            edge.Waypoints.AddRange(waypoints);
            diagram.Edges.Add(edge);
        }
        Connect(new UmlAssociation(ElementId.New(), a.Id, b.Id) { Role1 = "owner", Multiplicity2 = "0..*", Navigable2 = false },
            new Vector2(200, 100));
        Connect(new UmlGeneralization(ElementId.New(), b.Id, c.Id));
        return (model, diagram, a, b, c);
    }

    [Fact]
    public void Copy_TakesTheSelectionAndTheRelationshipsBetweenCopiedElements()
    {
        var (model, diagram, a, b, _) = Scene();

        var snapshot = CoreClipboard.Copy(model, diagram, new[] { a.Id, b.Id });

        Assert.NotNull(snapshot);
        Assert.Equal(2, snapshot!.NodeCount);
        Assert.Equal(1, snapshot.RelationshipCount); // csak az A–B asszociáció, a B–C általánosítás nem
    }

    [Fact]
    public void Copy_OfASingleElement_HasNoRelationships()
    {
        var (model, diagram, a, _, _) = Scene();
        Assert.Equal(0, CoreClipboard.Copy(model, diagram, new[] { a.Id })!.RelationshipCount);
    }

    [Fact]
    public void Copy_OfUnsupportedElements_IsNull()
    {
        var (model, diagram, _, _, _) = Scene();
        Assert.Null(CoreClipboard.Copy(model, diagram, Array.Empty<ElementId>()));
        Assert.Null(CoreClipboard.Copy(model, diagram, new[] { ElementId.New() }));
    }

    [Fact]
    public void Paste_CreatesIndependentCopies_WithNewIdsMembersAndConnections()
    {
        var (model, diagram, a, b, _) = Scene();
        var snapshot = CoreClipboard.Copy(model, diagram, new[] { a.Id, b.Id })!;
        var stack = new CommandStack();

        var result = CoreClipboard.Paste(model, diagram, snapshot, new Vector2(24, 24), name => name + "_copy");
        stack.Execute(result.Command);

        Assert.Equal(2, result.NewNodeIds.Count);
        Assert.DoesNotContain(a.Id, result.NewNodeIds);

        var copyA = (UmlClass)model.Elements.Single(e => e.Name == "A_copy");
        Assert.True(copyA.IsAbstract);
        Assert.Single(copyA.Properties);
        Assert.NotEqual(a.Properties[0].Id, copyA.Properties[0].Id);
        Assert.Equal(copyA.Id, copyA.Properties[0].OwnerId);
        Assert.Equal("run", copyA.Operations[0].Name);
        Assert.Equal("x", copyA.Operations[0].Parameters[0].Name);

        // az eredeti változatlan, a másolat más példány
        Assert.Equal("A", a.Name);
        Assert.NotSame(a.Properties[0], copyA.Properties[0]);

        // a másolt kapcsolat a másolatokat köti össze, és megőrzi a részleteit
        var association = model.Elements.OfType<UmlAssociation>().Single(x => x.End1 == copyA.Id);
        Assert.Equal(model.Elements.Single(e => e.Name == "B_copy").Id, association.End2);
        Assert.Equal("owner", association.Role1);
        Assert.False(association.Navigable2);

        var node = diagram.Nodes.Single(n => n.ElementId == copyA.Id);
        Assert.Equal(new Vector2(24, 24), node.Position);
        var edge = diagram.Edges.Single(e => e.ElementId == association.Id);
        Assert.Equal(new[] { new Vector2(224, 128) }, edge.Waypoints);
    }

    [Fact]
    public void Paste_IsOneUndoStep_AndCanBeRepeated()
    {
        var (model, diagram, a, b, _) = Scene();
        var snapshot = CoreClipboard.Copy(model, diagram, new[] { a.Id, b.Id })!;
        var elementsBefore = model.Elements.Count;
        var stack = new CommandStack();

        stack.Execute(CoreClipboard.Paste(model, diagram, snapshot, new Vector2(24, 24)).Command);
        stack.Execute(CoreClipboard.Paste(model, diagram, snapshot, new Vector2(48, 48)).Command);
        Assert.Equal(elementsBefore + 6, model.Elements.Count); // kétszer: 2 osztály + 1 kapcsolat

        stack.Undo();
        Assert.Equal(elementsBefore + 3, model.Elements.Count);
        stack.Undo();
        Assert.Equal(elementsBefore, model.Elements.Count);
        Assert.Equal(3, diagram.Nodes.Count);
    }

    [Fact]
    public void Snapshot_IsNotAffectedByLaterChangesToTheSource()
    {
        var (model, diagram, a, _, _) = Scene();
        var snapshot = CoreClipboard.Copy(model, diagram, new[] { a.Id })!;

        a.Name = "Renamed";
        a.Properties.Clear();

        var result = CoreClipboard.Paste(model, diagram, snapshot, Vector2.Zero, name => name + "2");
        result.Command.Execute();

        var copy = (UmlClass)model.Elements.Single(e => e.Name == "A2");
        Assert.Single(copy.Properties);
    }

    [Fact]
    public void Paste_OfEnumerationAndInterfaceAndPackage_Works()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        var e = new UmlEnumeration(ElementId.New()) { Name = "E" };
        e.Literals.AddRange(new[] { "X", "Y" });
        var i = new UmlInterface(ElementId.New()) { Name = "I" };
        var p = new UmlPackage(ElementId.New()) { Name = "P" };
        foreach (var element in new UmlElement[] { e, i, p })
        {
            model.Add(element);
            diagram.Nodes.Add(new DiagramNode(element.Id, Vector2.Zero, new Vector2(100, 60)));
        }

        var snapshot = CoreClipboard.Copy(model, diagram, new[] { e.Id, i.Id, p.Id })!;
        CoreClipboard.Paste(model, diagram, snapshot, new Vector2(8, 8), n => n + "_copy").Command.Execute();

        Assert.Equal(new[] { "X", "Y" }, ((UmlEnumeration)model.Elements.Single(x => x.Name == "E_copy")).Literals);
        Assert.IsType<UmlInterface>(model.Elements.Single(x => x.Name == "I_copy"));
        Assert.IsType<UmlPackage>(model.Elements.Single(x => x.Name == "P_copy"));
    }
}

// ================================================================== validáció

public class ValidationTests
{
    private static UmlClass Add(UmlModel model, string? name, ElementId? owner = null)
    {
        var c = new UmlClass(ElementId.New()) { Name = name, OwnerId = owner };
        model.Add(c);
        return c;
    }

    private static List<ValidationCode> Codes(UmlModel model) => ModelValidator.Validate(model).Select(i => i.Code).ToList();

    [Fact]
    public void CleanModel_HasNoIssues()
    {
        var model = new UmlModel();
        var a = Add(model, "A");
        var b = Add(model, "B");
        model.Add(new UmlGeneralization(ElementId.New(), b.Id, a.Id));

        Assert.Empty(ModelValidator.Validate(model));
    }

    [Fact]
    public void Lab02Sample_IsClean()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "lab02_3.xmi");
        var model = UmlTool.Interop.Xmi.XmiToCoreMapper.Map(new EclipseUML2Integration.XmiClassDiagramImporter().Import(path)).Model;

        Assert.Empty(ModelValidator.Validate(model));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyName_IsReported(string? name)
    {
        var model = new UmlModel();
        var c = Add(model, name);

        var issue = Assert.Single(ModelValidator.Validate(model));

        Assert.Equal(ValidationCode.EmptyName, issue.Code);
        Assert.Equal(c.Id, issue.ElementId);
    }

    [Fact]
    public void DuplicateName_OnlyWithinTheSameOwner()
    {
        var model = new UmlModel();
        var package1 = new UmlPackage(ElementId.New()) { Name = "p1" };
        var package2 = new UmlPackage(ElementId.New()) { Name = "p2" };
        model.Add(package1);
        model.Add(package2);
        Add(model, "A", package1.Id);
        var duplicate = Add(model, "A", package1.Id);
        Add(model, "A", package2.Id); // másik csomag: rendben

        var issue = Assert.Single(ModelValidator.Validate(model));

        Assert.Equal(ValidationCode.DuplicateName, issue.Code);
        Assert.Equal(duplicate.Id, issue.ElementId);
        Assert.Equal("A", issue.Detail);
    }

    [Fact]
    public void Members_DuplicateAttributeAndSameSignatureOperation_AreReported_OverloadsAreNot()
    {
        var model = new UmlModel();
        var c = Add(model, "C");
        foreach (var text in new[] { "- a: int", "- a: String" }) ClassDiagramCommands.AddProperty(c, text)!.Execute();
        foreach (var text in new[] { "+ f(x: int)", "+ f(x: String)", "+ f(y: int)" }) ClassDiagramCommands.AddOperation(c, text)!.Execute();

        var issues = ModelValidator.Validate(model);

        Assert.Equal(2, issues.Count(i => i.Code == ValidationCode.DuplicateMember));
        Assert.Contains(issues, i => i.Detail == "a");
        Assert.Contains(issues, i => i.Detail == "f(int)");
    }

    [Fact]
    public void EmptyMemberNames_AndEmptyEnumeration_AreReported()
    {
        var model = new UmlModel();
        var c = Add(model, "C");
        c.Properties.Add(new UmlProperty(ElementId.New()) { Name = "" });
        c.Operations.Add(new UmlOperation(ElementId.New()) { Name = null });
        model.Add(new UmlEnumeration(ElementId.New()) { Name = "E" });

        var codes = Codes(model);

        Assert.Equal(2, codes.Count(c => c == ValidationCode.EmptyMemberName));
        Assert.Contains(ValidationCode.EmptyEnumeration, codes);
    }

    [Fact]
    public void DanglingRelationship_SelfGeneralization_AndCycles()
    {
        var model = new UmlModel();
        var a = Add(model, "A");
        var b = Add(model, "B");
        var c = Add(model, "C");
        model.Add(new UmlDependency(ElementId.New(), a.Id, ElementId.New())); // lógó vég
        model.Add(new UmlGeneralization(ElementId.New(), c.Id, c.Id));        // önmagából
        model.Add(new UmlGeneralization(ElementId.New(), a.Id, b.Id));
        model.Add(new UmlGeneralization(ElementId.New(), b.Id, a.Id));        // kör A-B

        var codes = Codes(model);

        Assert.Contains(ValidationCode.DanglingRelationship, codes);
        Assert.Contains(ValidationCode.SelfGeneralization, codes);
        Assert.Equal(2, codes.Count(x => x == ValidationCode.InheritanceCycle)); // A és B
    }

    [Fact]
    public void ThreeStepCycle_IsReportedForEveryMember_AndNeverHangs()
    {
        var model = new UmlModel();
        var classes = new[] { "A", "B", "C" }.Select(n => Add(model, n)).ToList();
        for (var i = 0; i < 3; i++)
            model.Add(new UmlGeneralization(ElementId.New(), classes[i].Id, classes[(i + 1) % 3].Id));

        Assert.Equal(3, Codes(model).Count(c => c == ValidationCode.InheritanceCycle));
    }

    [Fact]
    public void Diagram_DanglingNodeEdgeAndUnknownEdgeElement()
    {
        var model = new UmlModel();
        var a = Add(model, "A");
        var b = Add(model, "B");
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        diagram.Nodes.Add(new DiagramNode(a.Id, Vector2.Zero, new Vector2(10, 10)));
        diagram.Nodes.Add(new DiagramNode(ElementId.New(), Vector2.Zero, new Vector2(10, 10))); // elem nélkül
        var dependency = new UmlDependency(ElementId.New(), a.Id, b.Id);
        model.Add(dependency);
        diagram.Edges.Add(new DiagramEdge(dependency.Id, a.Id, b.Id));            // a B csomópont nincs a diagramon
        diagram.Edges.Add(new DiagramEdge(ElementId.New(), a.Id, a.Id));          // az elem nincs a modellben

        var codes = Codes(model);

        Assert.Contains(ValidationCode.DanglingNode, codes);
        Assert.Contains(ValidationCode.DanglingEdge, codes);
        Assert.Contains(ValidationCode.UnknownEdgeElement, codes);
    }

    [Fact]
    public void Validation_NeverModifiesTheModel()
    {
        var model = new UmlModel();
        Add(model, null);
        var before = model.Elements.Count;

        ModelValidator.Validate(model);
        ModelValidator.Validate(model);

        Assert.Equal(before, model.Elements.Count);
    }
}

// ================================================================== aktivitásmodell

public class ActivityModelTests
{
    private sealed class Scene
    {
        public UmlModel Model = new();
        public Diagram Diagram = new(ElementId.New(), "Aktivitás", DiagramKind.Activity);
        public UmlActivity Activity;
        public CommandStack Stack = new();

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            Stack.Execute(ActivityCommands.CreateActivity(Model, Diagram, "Aktivitás")!);
            Activity = (UmlActivity)Model.Find(Diagram.Id)!;
        }

        public UmlActivityNode Node(ActivityNodeKind kind, string? name = null, string? text = null)
        {
            var before = Model.Elements.OfType<UmlActivityNode>().Select(n => n.Id).ToHashSet();
            Stack.Execute(ActivityCommands.AddNode(Model, Diagram, Activity, kind, new Vector2(0, Diagram.Nodes.Count * 80), name, text));
            return Model.Elements.OfType<UmlActivityNode>().Single(n => !before.Contains(n.Id));
        }

        public UmlActivityEdge Edge(UmlActivityNode from, UmlActivityNode to, string? guard = null)
        {
            var before = Model.Elements.OfType<UmlActivityEdge>().Select(e => e.Id).ToHashSet();
            Stack.Execute(ActivityCommands.Connect(Model, Diagram, from.Id, to.Id, guard));
            return Model.Elements.OfType<UmlActivityEdge>().Single(e => !before.Contains(e.Id));
        }

        public List<ValidationCode> Codes() => ModelValidator.Validate(Model).Select(i => i.Code).ToList();
    }

    [Fact]
    public void CreateActivity_UsesTheDiagramId_AndDoesNotOverwrite()
    {
        var s = new Scene();
        Assert.Same(s.Activity, Activities.Of(s.Model, s.Diagram));
        Assert.Null(ActivityCommands.CreateActivity(s.Model, s.Diagram, "újra"));

        var classDiagram = new Diagram(ElementId.New(), "c", DiagramKind.Class);
        Assert.Null(ActivityCommands.CreateActivity(s.Model, classDiagram, "x"));
        Assert.Null(Activities.Of(s.Model, classDiagram));
    }

    [Theory]
    [InlineData(ActivityNodeKind.Initial)]
    [InlineData(ActivityNodeKind.ActivityFinal)]
    [InlineData(ActivityNodeKind.FlowFinal)]
    [InlineData(ActivityNodeKind.Decision)]
    [InlineData(ActivityNodeKind.Fork)]
    [InlineData(ActivityNodeKind.Object)]
    [InlineData(ActivityNodeKind.AcceptTimeEvent)]
    public void AddNode_IsOneUndoStep_WithAKindSpecificSize(ActivityNodeKind kind)
    {
        var s = new Scene();
        var node = s.Node(kind);

        var diagramNode = s.Diagram.Nodes.Single();
        Assert.Equal(ActivityGeometry.DefaultSize(kind), diagramNode.Size);
        Assert.Equal(s.Activity.Id, node.OwnerId);
        Assert.Same(s.Activity, Activities.OwningActivity(s.Model, node));

        s.Stack.Undo();
        Assert.Empty(s.Diagram.Nodes);
        Assert.Null(s.Model.Find(node.Id));
    }

    [Fact]
    public void Connect_RulesAndObjectFlow()
    {
        var s = new Scene();
        var start = s.Node(ActivityNodeKind.Initial);
        var action = s.Node(ActivityNodeKind.Action, "A");
        var end = s.Node(ActivityNodeKind.ActivityFinal);
        var data = s.Node(ActivityNodeKind.Object, text: "Jegy");
        var decision = s.Node(ActivityNodeKind.Decision);

        Assert.Equal(ActivityEdgeIssue.ToInitial, ActivityCommands.CheckEdge(s.Model, action.Id, start.Id));
        Assert.Equal(ActivityEdgeIssue.FromFinal, ActivityCommands.CheckEdge(s.Model, end.Id, action.Id));
        Assert.Equal(ActivityEdgeIssue.SelfOnControl, ActivityCommands.CheckEdge(s.Model, decision.Id, decision.Id));
        Assert.Equal(ActivityEdgeIssue.None, ActivityCommands.CheckEdge(s.Model, action.Id, action.Id)); // az akció hurokélet kaphat
        Assert.Equal(ActivityEdgeIssue.NotANode, ActivityCommands.CheckEdge(s.Model, action.Id, ElementId.New()));
        Assert.Throws<InvalidOperationException>(() => ActivityCommands.Connect(s.Model, s.Diagram, action.Id, start.Id));

        var control = s.Edge(start, action);
        var objectFlow = s.Edge(action, data);
        Assert.False(control.IsObjectFlow);
        Assert.True(objectFlow.IsObjectFlow);
        Assert.Equal(s.Activity.Id, control.OwnerId);
        Assert.Equal(2, s.Diagram.Edges.Count);
    }

    [Fact]
    public void GuardWeightTextCalledActivityAndPartition_AreUndoable()
    {
        var s = new Scene();
        var a = s.Node(ActivityNodeKind.Action, "A");
        var b = s.Node(ActivityNodeKind.CallActivity, "B");
        var edge = s.Edge(a, b);
        var other = new UmlActivity(ElementId.New()) { Name = "Másik" };
        s.Model.Add(other);

        s.Stack.Execute(ActivityCommands.SetGuard(edge, "  [ok]  "));
        s.Stack.Execute(ActivityCommands.SetWeight(edge, "2"));
        s.Stack.Execute(ActivityCommands.SetText(a, "5 perc"));
        s.Stack.Execute(ActivityCommands.SetCalledActivity(b, other.Id));
        Assert.Equal("[ok]", edge.Guard);
        Assert.Equal("2", edge.Weight);
        Assert.Equal("5 perc", a.Text);
        Assert.Equal(other.Id, b.CalledActivityId);

        s.Stack.Execute(ActivityCommands.SetGuard(edge, "   ")); // üres = nincs
        Assert.Null(edge.Guard);

        for (var i = 0; i < 5; i++) s.Stack.Undo();
        Assert.Null(edge.Guard);
        Assert.Null(edge.Weight);
        Assert.Null(a.Text);
        Assert.Null(b.CalledActivityId);
    }

    [Fact]
    public void Partitions_AddAndDelete_FreeTheirMembers_AndUndoRestoresThem()
    {
        var s = new Scene();
        var node = s.Node(ActivityNodeKind.Action, "A");
        s.Stack.Execute(ActivityCommands.AddPartition(s.Model, s.Activity, "Pilóta"));
        var partition = Activities.PartitionsOf(s.Model, s.Activity.Id).Single();
        s.Stack.Execute(ActivityCommands.SetPartition(node, partition.Id));
        Assert.Equal(partition.Id, node.PartitionId);

        s.Stack.Execute(ActivityCommands.DeletePartition(s.Model, partition));
        Assert.Null(node.PartitionId);
        Assert.Null(s.Model.Find(partition.Id));
        Assert.NotNull(s.Model.Find(node.Id)); // a csomópont nem törlődik

        s.Stack.Undo();
        Assert.Equal(partition.Id, node.PartitionId);
        Assert.NotNull(s.Model.Find(partition.Id));
    }

    [Fact]
    public void DeletingANode_RemovesItsEdges_AndUndoRestoresThem()
    {
        var s = new Scene();
        var a = s.Node(ActivityNodeKind.Action, "A");
        var b = s.Node(ActivityNodeKind.Action, "B");
        var edge = s.Edge(a, b);

        s.Stack.Execute(new DeleteFromModelCommand(s.Model, a.Id));
        Assert.Null(s.Model.Find(edge.Id));
        Assert.Empty(s.Diagram.Edges);

        s.Stack.Undo();
        Assert.NotNull(s.Model.Find(edge.Id));
        Assert.Single(s.Diagram.Edges);
        Assert.Equal(2, Activities.Incoming(s.Model, b.Id).Count() + Activities.Outgoing(s.Model, a.Id).Count());
    }

    // ---- validáció ----

    private static Scene WellFormed(out UmlActivityNode decision)
    {
        var s = new Scene();
        var start = s.Node(ActivityNodeKind.Initial);
        var action = s.Node(ActivityNodeKind.Action, "Jegyet választ");
        decision = s.Node(ActivityNodeKind.Decision);
        var ok = s.Node(ActivityNodeKind.Action, "Fizet");
        var cancel = s.Node(ActivityNodeKind.FlowFinal);
        var end = s.Node(ActivityNodeKind.ActivityFinal);
        s.Edge(start, action);
        s.Edge(action, decision);
        s.Edge(decision, ok, "[sikeres]");
        s.Edge(decision, cancel, "[sikertelen]");
        s.Edge(ok, end);
        return s;
    }

    [Fact]
    public void WellFormedActivity_HasNoIssues()
    {
        var s = WellFormed(out _);
        Assert.Empty(s.Codes());
    }

    [Fact]
    public void Validation_DecisionWithoutGuard_AndTooFewBranches()
    {
        var s = WellFormed(out var decision);
        foreach (var edge in Activities.Outgoing(s.Model, decision.Id)) edge.Guard = null;
        Assert.Contains(ValidationCode.DecisionEdgeWithoutGuard, s.Codes());

        var lonely = new Scene();
        var start = lonely.Node(ActivityNodeKind.Initial);
        var d = lonely.Node(ActivityNodeKind.Decision);
        lonely.Edge(start, d);
        Assert.Contains(ValidationCode.DecisionTooFewOutgoing, lonely.Codes());
    }

    [Fact]
    public void Validation_NoInitial_Unreachable_DeadEnd()
    {
        var s = new Scene();
        var a = s.Node(ActivityNodeKind.Action, "A");
        var b = s.Node(ActivityNodeKind.Action, "B");
        s.Edge(a, b);
        Assert.Contains(ValidationCode.NoInitialNode, s.Codes());
        Assert.Contains(ValidationCode.DeadEndNode, s.Codes()); // a B-ből nem indul él

        var withStart = new Scene();
        var start = withStart.Node(ActivityNodeKind.Initial);
        var x = withStart.Node(ActivityNodeKind.Action, "X");
        var island = withStart.Node(ActivityNodeKind.Action, "Sziget");
        withStart.Edge(start, x);
        var codes = withStart.Codes();
        Assert.Contains(ValidationCode.UnreachableNode, codes);
        var unreachable = ModelValidator.Validate(withStart.Model).Single(i => i.Code == ValidationCode.UnreachableNode);
        Assert.Equal(island.Id, unreachable.ElementId);
    }

    [Fact]
    public void Validation_InitialWithIncoming_FinalWithOutgoing_ForkJoinMerge()
    {
        var s = new Scene();
        var start = s.Node(ActivityNodeKind.Initial);
        var fork = s.Node(ActivityNodeKind.Fork);
        var join = s.Node(ActivityNodeKind.Join);
        var merge = s.Node(ActivityNodeKind.Merge);
        var end = s.Node(ActivityNodeKind.ActivityFinal);
        var action = s.Node(ActivityNodeKind.Action, "A");
        s.Edge(start, fork);
        s.Edge(fork, join);
        s.Edge(join, merge);
        s.Edge(merge, end);
        // közvetlenül a modellbe tett, szabálytalan élek (a Connect ezeket nem engedi)
        s.Model.Add(new UmlActivityEdge(ElementId.New(), action.Id, start.Id) { OwnerId = s.Activity.Id });
        s.Model.Add(new UmlActivityEdge(ElementId.New(), end.Id, action.Id) { OwnerId = s.Activity.Id });

        var codes = s.Codes();

        Assert.Contains(ValidationCode.InitialHasIncoming, codes);
        Assert.Contains(ValidationCode.FinalHasOutgoing, codes);
        Assert.Contains(ValidationCode.ForkTooFewOutgoing, codes);
        Assert.Contains(ValidationCode.JoinTooFewIncoming, codes);
        Assert.Contains(ValidationCode.MergeTooFewIncoming, codes);
    }

    [Fact]
    public void Validation_DanglingPartitionAndCall()
    {
        var s = WellFormed(out _);
        var node = s.Model.Elements.OfType<UmlActivityNode>().First(n => n.Kind == ActivityNodeKind.Action);
        node.PartitionId = ElementId.New();
        node.CalledActivityId = ElementId.New();

        var codes = s.Codes();

        Assert.Contains(ValidationCode.DanglingPartition, codes);
        Assert.Contains(ValidationCode.DanglingCall, codes);
    }

    [Fact]
    public void Validation_PartitionOfAnotherActivity_IsDangling()
    {
        var s = WellFormed(out _);
        var foreign = new UmlPartition(ElementId.New()) { Name = "Idegen", OwnerId = ElementId.New() };
        s.Model.Add(foreign);
        s.Model.Elements.OfType<UmlActivityNode>().First(n => n.Kind == ActivityNodeKind.Action).PartitionId = foreign.Id;

        Assert.Contains(ValidationCode.DanglingPartition, s.Codes());
    }

    // ---- mentés ----

    [Fact]
    public void ActivityModel_SurvivesSaveAndLoad()
    {
        var s = WellFormed(out var decision);
        s.Stack.Execute(ActivityCommands.AddPartition(s.Model, s.Activity, "Utas"));
        var partition = Activities.PartitionsOf(s.Model, s.Activity.Id).Single();
        var data = s.Node(ActivityNodeKind.Object, text: "Jegy");
        var call = s.Node(ActivityNodeKind.CallActivity, "Fizetés");
        var timer = s.Node(ActivityNodeKind.AcceptTimeEvent, text: "5 perc");
        var other = new UmlActivity(ElementId.New()) { Name = "Fizetés részletei" };
        s.Model.Add(other);
        call.CalledActivityId = other.Id;
        call.PartitionId = partition.Id;
        var flow = s.Edge(timer, data);
        flow.Weight = "2";

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.Model }, path);
            var loaded = new UmlProjectStore().Load(path).Model;

            var loadedCall = (UmlActivityNode)loaded.Find(call.Id)!;
            Assert.Equal(ActivityNodeKind.CallActivity, loadedCall.Kind);
            Assert.Equal(other.Id, loadedCall.CalledActivityId);
            Assert.Equal(partition.Id, loadedCall.PartitionId);
            Assert.Equal("5 perc", ((UmlActivityNode)loaded.Find(timer.Id)!).Text);
            Assert.Equal("Jegy", ((UmlActivityNode)loaded.Find(data.Id)!).Text);

            var loadedFlow = (UmlActivityEdge)loaded.Find(flow.Id)!;
            Assert.True(loadedFlow.IsObjectFlow);
            Assert.Equal("2", loadedFlow.Weight);

            var loadedGuard = loaded.Elements.OfType<UmlActivityEdge>().First(e => e.Guard == "[sikeres]");
            Assert.Equal(decision.Id, loadedGuard.Source);
            Assert.Equal(s.Model.Elements.Count, loaded.Elements.Count);
            Assert.Equal(ModelValidator.Validate(s.Model).Count, ModelValidator.Validate(loaded).Count);
            Assert.Equal(DiagramKind.Activity, loaded.Diagrams.Single().Kind);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
