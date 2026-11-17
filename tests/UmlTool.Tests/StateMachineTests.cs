using System.Numerics;
using System.Xml.Linq;
using XmiStateMachineDiagramImporter = EclipseUML2Integration.XmiStateMachineDiagramImporter;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class StateSyntaxTests
{
    [Theory]
    [InlineData("", null, null, null)]
    [InlineData("go", "go", null, null)]
    [InlineData("go [ready] / run", "go", "ready", "run")]
    [InlineData("[ready]", null, "ready", null)]
    [InlineData("/ run", null, null, "run")]
    [InlineData("go / run", "go", null, "run")]
    [InlineData("go [a / b] / x", "go", "a / b", "x")]
    [InlineData("go [a[0] > 1]", "go", "a[0] > 1", null)]
    public void ParseTransition_SplitsLabel(string text, string? trigger, string? guard, string? effect)
    {
        Assert.Equal(TransitionLabelError.None, StateSyntax.TryParseTransition(text, out var label));
        Assert.Equal((trigger, guard, effect), (label.Trigger, label.Guard, label.Effect));
    }

    [Fact]
    public void ParseTransition_UnclosedGuard_IsAnError()
        => Assert.Equal(TransitionLabelError.UnclosedGuard, StateSyntax.TryParseTransition("go [ready", out _));

    [Theory]
    [InlineData("go", "ready", "run", "go [ready] / run")]
    [InlineData(null, "ready", null, "[ready]")]
    [InlineData(null, null, "run", "/ run")]
    [InlineData(null, null, null, "")]
    public void FormatTransition_RoundTripsWithParse(string? trigger, string? guard, string? effect, string expected)
    {
        var text = StateSyntax.FormatTransition(trigger, guard, effect);
        Assert.Equal(expected, text);

        StateSyntax.TryParseTransition(text, out var label);
        Assert.Equal((trigger, guard, effect), (label.Trigger, label.Guard, label.Effect));
    }
}

public class StateMachineModelTests
{
    private static (UmlModel Model, Diagram Diagram) NewMachine()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "sm", DiagramKind.StateMachine);
        model.Diagrams.Add(diagram);
        StateMachineCommands.CreateMachine(model, diagram, "Machine", "Region").Command.Execute();
        return (model, diagram);
    }

    private static T Place<T>(UmlModel model, Diagram diagram, T vertex, Vector2 position, bool composite = false, Vector2? size = null)
        where T : UmlVertex
    {
        StateMachineCommands.Place(model, diagram, vertex, position, size, composite)!.Execute();
        return vertex;
    }

    private static UmlState State(string name) => new(ElementId.New()) { Name = name };

    private static DiagramNode NodeOf(Diagram diagram, UmlElement element) => diagram.Nodes.Single(n => n.ElementId == element.Id);

    [Fact]
    public void CreateMachine_DiagramIdIsMachineId_AndHasDefaultRegion()
    {
        var (model, diagram) = NewMachine();

        var machine = StateMachines.Of(model, diagram);
        Assert.NotNull(machine);
        Assert.Equal(diagram.Id, machine!.Id);
        Assert.NotNull(StateMachineCommands.DefaultRegion(model, diagram));
    }

    [Fact]
    public void PlaceState_GoesIntoDefaultRegion_AndUndoRemovesIt()
    {
        var (model, diagram) = NewMachine();
        var state = State("A");
        var command = StateMachineCommands.Place(model, diagram, state, new Vector2(10, 10))!;
        var stack = new CommandStack();

        stack.Execute(command);

        Assert.Equal(StateMachineCommands.DefaultRegion(model, diagram)!.Id, state.OwnerId);
        Assert.Null(NodeOf(diagram, state).ParentNodeId);

        stack.Undo();
        Assert.Null(model.Find(state.Id));
        Assert.Empty(diagram.Nodes);
    }

    [Fact]
    public void Place_WithoutMachine_ReturnsNull()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "x", DiagramKind.StateMachine);
        Assert.Null(StateMachineCommands.Place(model, diagram, State("A"), Vector2.Zero));
    }

    [Fact]
    public void PlaceComposite_CreatesRegion_AndChildrenBelongToIt()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), new Vector2(0, 0), composite: true);
        var compositeRegion = StateMachines.RegionsOf(model, composite.Id).Single();

        var inner = Place(model, diagram, State("inner"), new Vector2(40, 80));

        Assert.True(StateMachineGeometry.IsComposite(model, composite));
        Assert.Equal(compositeRegion.Id, inner.OwnerId);
        Assert.Equal(composite.Id, NodeOf(diagram, inner).ParentNodeId);
        Assert.True(NodeOf(diagram, inner).ZOrder > NodeOf(diagram, composite).ZOrder);
    }

    [Fact]
    public void Regions_DivideCompositeIntoBands()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), Vector2.Zero, composite: true);
        StateMachineCommands.AddRegion(model, diagram, composite, "Second").Execute();
        var regions = StateMachines.RegionsOf(model, composite.Id).ToList();
        Assert.Equal(2, regions.Count);

        var node = NodeOf(diagram, composite);
        var upper = Place(model, diagram, State("up"), new Vector2(20, 40));
        var lower = Place(model, diagram, State("down"), new Vector2(20, node.Size.Y - 50));

        Assert.Equal(regions[0].Id, upper.OwnerId);
        Assert.Equal(regions[1].Id, lower.OwnerId);
    }

    [Fact]
    public void AddRegion_TurnsSimpleStateIntoLargeComposite_AndUndoRestoresSize()
    {
        var (model, diagram) = NewMachine();
        var state = Place(model, diagram, State("S"), Vector2.Zero);
        var node = NodeOf(diagram, state);
        var before = node.Size;
        var stack = new CommandStack();

        stack.Execute(StateMachineCommands.AddRegion(model, diagram, state, "R"));
        Assert.True(StateMachineGeometry.IsComposite(model, state));
        Assert.True(node.Size.X >= StateMachineGeometry.CompositeSize.X);

        stack.Undo();
        Assert.False(StateMachineGeometry.IsComposite(model, state));
        Assert.Equal(before, node.Size);
    }

    [Fact]
    public void EntryPoint_SnapsToCompositeBorder_AndIsOwnedByTheState()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), new Vector2(100, 100), composite: true);
        var node = NodeOf(diagram, composite);

        // Kicsit a bal oldal belsejében: a határra simul.
        var entry = new UmlPseudostate(ElementId.New(), PseudostateKind.EntryPoint) { Name = "in" };
        var drop = new Vector2(node.Position.X + 6, node.Position.Y + 90) - StateMachineGeometry.PointSize / 2f;
        Place(model, diagram, entry, drop);

        var point = NodeOf(diagram, entry);
        Assert.Equal(composite.Id, entry.OwnerId);
        Assert.Equal(composite.Id, point.ParentNodeId);
        Assert.Equal(node.Position.X, point.Position.X + point.Size.X / 2f, 3);
    }

    [Fact]
    public void ConnectionPoint_FarFromAnyState_FallsBackToRegion()
    {
        var (model, diagram) = NewMachine();
        var exit = new UmlPseudostate(ElementId.New(), PseudostateKind.ExitPoint) { Name = "out" };
        Place(model, diagram, exit, new Vector2(500, 500));

        Assert.Equal(StateMachineCommands.DefaultRegion(model, diagram)!.Id, exit.OwnerId);
    }

    [Fact]
    public void CheckTransition_EnforcesDirectionRules()
    {
        var (model, diagram) = NewMachine();
        var initial = Place(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.Initial), Vector2.Zero);
        var a = Place(model, diagram, State("A"), new Vector2(100, 0));
        var final = Place(model, diagram, new UmlFinalState(ElementId.New()), new Vector2(300, 0));
        var terminate = Place(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.Terminate), new Vector2(400, 0));
        var choice = Place(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.Choice), new Vector2(500, 0));

        Assert.Equal(TransitionIssue.None, StateMachineCommands.CheckTransition(model, initial.Id, a.Id));
        Assert.Equal(TransitionIssue.None, StateMachineCommands.CheckTransition(model, a.Id, a.Id)); // önátmenet
        Assert.Equal(TransitionIssue.None, StateMachineCommands.CheckTransition(model, a.Id, final.Id));
        Assert.Equal(TransitionIssue.ToInitial, StateMachineCommands.CheckTransition(model, a.Id, initial.Id));
        Assert.Equal(TransitionIssue.FromFinal, StateMachineCommands.CheckTransition(model, final.Id, a.Id));
        Assert.Equal(TransitionIssue.FromFinal, StateMachineCommands.CheckTransition(model, terminate.Id, a.Id));
        Assert.Equal(TransitionIssue.SelfOnPseudostate, StateMachineCommands.CheckTransition(model, choice.Id, choice.Id));
        Assert.Equal(TransitionIssue.NotAVertex, StateMachineCommands.CheckTransition(model, a.Id, ElementId.New()));
    }

    [Fact]
    public void Transition_IsOwnedByNearestCommonRegion()
    {
        var (model, diagram) = NewMachine();
        var outer = Place(model, diagram, State("outer"), new Vector2(0, 0), composite: true);
        var a = Place(model, diagram, State("a"), new Vector2(20, 60));
        var b = Place(model, diagram, State("b"), new Vector2(20, 140));
        var free = Place(model, diagram, State("free"), new Vector2(600, 0));
        var defaultRegion = StateMachineCommands.DefaultRegion(model, diagram)!;
        var innerRegion = StateMachines.RegionsOf(model, outer.Id).Single();

        var inside = new UmlTransition(ElementId.New(), a.Id, b.Id);
        StateMachineCommands.Connect(model, diagram, inside).Execute();
        var crossing = new UmlTransition(ElementId.New(), a.Id, free.Id);
        StateMachineCommands.Connect(model, diagram, crossing).Execute();

        Assert.Equal(innerRegion.Id, inside.OwnerId);
        Assert.Equal(defaultRegion.Id, crossing.OwnerId);
    }

    [Fact]
    public void SetTransitionLabel_IsUndoable_AndRejectsBrokenText()
    {
        var transition = new UmlTransition(ElementId.New(), ElementId.New(), ElementId.New());
        var stack = new CommandStack();

        stack.Execute(StateMachineCommands.SetTransitionLabel(transition, "go [ready] / run")!);
        Assert.Equal(("go", "ready", "run"), (transition.Trigger, transition.Guard, transition.Effect));

        stack.Undo();
        Assert.Equal((null, null, null), (transition.Trigger, transition.Guard, transition.Effect));

        Assert.Null(StateMachineCommands.SetTransitionLabel(transition, "go [ready"));
    }

    [Fact]
    public void ReparentOnMove_MovingStateIntoComposite_ChangesParentAndOwner_AndUndoes()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), new Vector2(200, 0), composite: true);
        var loose = Place(model, diagram, State("loose"), new Vector2(0, 0));
        var looseNode = NodeOf(diagram, loose);
        var compositeNode = NodeOf(diagram, composite);
        var delta = compositeNode.Position + new Vector2(40, 60) - looseNode.Position;
        var stack = new CommandStack();

        var command = StateMachineCommands.ReparentOnMove(model, diagram, new[] { looseNode }, delta);
        Assert.NotNull(command);
        stack.Execute(command!);

        Assert.Equal(composite.Id, looseNode.ParentNodeId);
        Assert.Equal(StateMachines.RegionsOf(model, composite.Id).Single().Id, loose.OwnerId);
        Assert.True(looseNode.ZOrder > compositeNode.ZOrder);

        stack.Undo();
        Assert.Null(looseNode.ParentNodeId);
        Assert.Equal(StateMachineCommands.DefaultRegion(model, diagram)!.Id, loose.OwnerId);
    }

    [Fact]
    public void DroppingStateOnSimpleState_MakesItCompositeAndNestsTheDroppedState()
    {
        var (model, diagram) = NewMachine();
        var target = Place(model, diagram, State("target"), new Vector2(0, 0));
        var dropped = Place(model, diagram, State("dropped"), new Vector2(400, 0));
        var targetNode = NodeOf(diagram, target);
        var droppedNode = NodeOf(diagram, dropped);
        var targetSize = targetNode.Size;
        var delta = targetNode.Position + targetNode.Size / 2f - (droppedNode.Position + droppedNode.Size / 2f);
        var stack = new CommandStack();

        var move = new MoveNodesCommand(new[] { droppedNode }, delta);
        var extra = StateMachineCommands.ReparentOnMove(model, diagram, new[] { droppedNode }, delta)!;
        stack.Execute(new CompositeCommand("m", new ICommand[] { move, extra }));

        Assert.True(StateMachineGeometry.IsComposite(model, target));
        var region = StateMachines.RegionsOf(model, target.Id).Single();
        Assert.Equal(region.Id, dropped.OwnerId);
        Assert.Equal(target.Id, droppedNode.ParentNodeId);
        Assert.True(droppedNode.ZOrder > targetNode.ZOrder);

        // Az elejtett állapot a fejléc alatt, teljesen a megnagyobbodott állapoton belül áll.
        Assert.True(targetNode.Size.X >= StateMachineGeometry.CompositeSize.X && targetNode.Size.Y >= StateMachineGeometry.CompositeSize.Y);
        Assert.True(droppedNode.Position.Y >= targetNode.Position.Y + StateMachineGeometry.HeaderHeight);
        Assert.True(droppedNode.Position.X >= targetNode.Position.X);
        Assert.True(droppedNode.Position.X + droppedNode.Size.X <= targetNode.Position.X + targetNode.Size.X);
        Assert.True(droppedNode.Position.Y + droppedNode.Size.Y <= targetNode.Position.Y + targetNode.Size.Y);

        stack.Undo();
        Assert.False(StateMachineGeometry.IsComposite(model, target));
        Assert.Equal(targetSize, targetNode.Size);
        Assert.Null(droppedNode.ParentNodeId);
        Assert.Equal(new Vector2(400, 0), droppedNode.Position);
    }

    [Fact]
    public void DroppingTwoStatesOnOneSimpleState_CreatesOnlyOneRegion()
    {
        var (model, diagram) = NewMachine();
        var target = Place(model, diagram, State("target"), new Vector2(0, 0));
        var a = Place(model, diagram, State("a"), new Vector2(400, 0));
        var b = Place(model, diagram, State("b"), new Vector2(400, 200));
        var targetNode = NodeOf(diagram, target);
        var nodeA = NodeOf(diagram, a);
        var nodeB = NodeOf(diagram, b);
        var center = targetNode.Position + targetNode.Size / 2f;

        // Mindkettőt ugyanazzal az eltolással mozgatjuk úgy, hogy a középpontjuk a célállapotba essen.
        var delta = center - (nodeA.Position + nodeA.Size / 2f);
        nodeB.Position = nodeA.Position + new Vector2(0, 2); // a két elem közel áll egymáshoz
        var command = StateMachineCommands.ReparentOnMove(model, diagram, new[] { nodeA, nodeB }, delta)!;
        new CompositeCommand("m", new ICommand[] { new MoveNodesCommand(new[] { nodeA, nodeB }, delta), command }).Execute();

        Assert.Single(StateMachines.RegionsOf(model, target.Id));
        Assert.Equal(target.Id, nodeA.ParentNodeId);
        Assert.Equal(target.Id, nodeB.ParentNodeId);
    }

    [Fact]
    public void DroppingOnSubmachineState_DoesNothing()
    {
        var (model, diagram) = NewMachine();
        var sub = Place(model, diagram, new UmlSubmachineState(ElementId.New()) { Name = "sub" }, Vector2.Zero);
        var other = Place(model, diagram, State("other"), new Vector2(400, 0));
        var subNode = NodeOf(diagram, sub);
        var otherNode = NodeOf(diagram, other);
        var delta = subNode.Position + subNode.Size / 2f - (otherNode.Position + otherNode.Size / 2f);

        Assert.Null(StateMachineCommands.ReparentOnMove(model, diagram, new[] { otherNode }, delta));
    }

    [Fact]
    public void DraggingStateOntoAnother_ThroughTheSelectTool_MakesItComposite()
    {
        var app = new AppState();
        app.NewDiagram(DiagramKind.StateMachine);
        var diagram = app.ActiveDiagram!;
        var target = new UmlState(ElementId.New()) { Name = "target" };
        var dropped = new UmlState(ElementId.New()) { Name = "dropped" };
        app.Stack.Execute(StateMachineCommands.Place(app.Model, diagram, target, new Vector2(0, 0))!);
        app.Stack.Execute(StateMachineCommands.Place(app.Model, diagram, dropped, new Vector2(400, 0))!);
        var targetNode = NodeOf(diagram, target);
        var droppedNode = NodeOf(diagram, dropped);

        var tool = app.SelectTool!;
        var grab = droppedNode.Position + droppedNode.Size / 2f;
        var drop = targetNode.Position + targetNode.Size / 2f;
        tool.MouseDown(grab);
        tool.MouseMove((grab + drop) / 2);
        tool.MouseMove(drop);
        tool.MouseUp(drop);

        Assert.True(StateMachineGeometry.IsComposite(app.Model, target));
        Assert.Equal(target.Id, droppedNode.ParentNodeId);

        // Az egész ejtés egyetlen visszavonási lépés.
        app.Stack.Undo();
        Assert.False(StateMachineGeometry.IsComposite(app.Model, target));
        Assert.Null(droppedNode.ParentNodeId);
        Assert.Equal(new Vector2(400, 0), droppedNode.Position);
    }

    [Fact]
    public void ReparentOnMove_WithoutContainerChange_ReturnsNull()
    {
        var (model, diagram) = NewMachine();
        var a = Place(model, diagram, State("A"), Vector2.Zero);
        Assert.Null(StateMachineCommands.ReparentOnMove(model, diagram, new[] { NodeOf(diagram, a) }, new Vector2(50, 50)));
    }

    [Fact]
    public void DeleteComposite_FromModel_TakesRegionsChildrenAndTransitions_AndUndoRestoresAll()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), Vector2.Zero, composite: true);
        var inner = Place(model, diagram, State("inner"), new Vector2(30, 60));
        var other = Place(model, diagram, State("other"), new Vector2(600, 0));
        var transition = new UmlTransition(ElementId.New(), other.Id, inner.Id);
        StateMachineCommands.Connect(model, diagram, transition).Execute();

        var elementsBefore = model.Elements.Count;
        var nodesBefore = diagram.Nodes.Count;
        var stack = new CommandStack();

        stack.Execute(new DeleteFromModelCommand(model, composite.Id));

        Assert.Null(model.Find(composite.Id));
        Assert.Null(model.Find(inner.Id));
        Assert.Null(model.Find(transition.Id));
        Assert.DoesNotContain(model.Elements.OfType<UmlRegion>(), r => r.OwnerId == composite.Id);
        Assert.Equal(new[] { other.Id }, diagram.Nodes.Select(n => n.ElementId));
        Assert.Empty(diagram.Edges);

        stack.Undo();
        Assert.Equal(elementsBefore, model.Elements.Count);
        Assert.Equal(nodesBefore, diagram.Nodes.Count);
        Assert.Single(diagram.Edges);
    }

    [Fact]
    public void RemoveFromDiagram_Composite_AlsoRemovesNestedNodes()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), Vector2.Zero, composite: true);
        Place(model, diagram, State("inner"), new Vector2(30, 60));
        var outside = Place(model, diagram, State("out"), new Vector2(600, 0));

        new RemoveFromDiagramCommand(diagram, new[] { composite.Id }).Execute();

        Assert.Equal(new[] { outside.Id }, diagram.Nodes.Select(n => n.ElementId));
    }

    [Fact]
    public void SelectTool_DraggingComposite_MovesNestedNodes_InOneUndoStep()
    {
        var (model, diagram) = NewMachine();
        var composite = Place(model, diagram, State("S"), new Vector2(0, 0), composite: true);
        var inner = Place(model, diagram, State("inner"), new Vector2(40, 80));
        var compositeNode = NodeOf(diagram, composite);
        var innerNode = NodeOf(diagram, inner);
        var innerStart = innerNode.Position;

        var stack = new CommandStack();
        var selection = new Selection();
        var tool = new SelectTool(diagram, stack, selection, new Viewport())
        {
            AfterMove = (roots, delta) => StateMachineCommands.ReparentOnMove(model, diagram, roots, delta),
        };

        // A fejlécnél fogjuk meg (a belső állapot nem takarja), és jobbra húzzuk.
        var grab = compositeNode.Position + new Vector2(5, 5);
        tool.MouseDown(grab);
        tool.MouseMove(grab + new Vector2(100, 50));
        tool.MouseUp(grab + new Vector2(100, 50));

        var shift = compositeNode.Position;
        Assert.NotEqual(Vector2.Zero, shift);
        Assert.Equal(innerStart + shift, innerNode.Position);
        Assert.Equal(composite.Id, innerNode.ParentNodeId);

        stack.Undo();
        Assert.Equal(Vector2.Zero, compositeNode.Position);
        Assert.Equal(innerStart, innerNode.Position);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void SelectTool_Resize_UsesNotationMinimum_AndRefusesFixedShapes()
    {
        var (model, diagram) = NewMachine();
        var initial = Place(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.Initial), new Vector2(100, 100));
        var node = NodeOf(diagram, initial);
        var notation = new StateNotation();

        var stack = new CommandStack();
        var selection = new Selection();
        selection.SelectNode(initial.Id);
        var tool = new SelectTool(diagram, stack, selection, new Viewport()) { Sizing = n => notation.SizingOf(n, model) };

        // A bal felső sarok fogópontját húzzuk: a kezdő állapotnak nincs fogópontja, ezért inkább a keretes kijelölés indul.
        var corner = node.Position;
        tool.MouseDown(corner);
        tool.MouseMove(corner + new Vector2(-20, -20));
        tool.MouseUp(corner + new Vector2(-20, -20));

        // A kezdő állapot nem átméretezhető: a sarok megfogása mozgatás, a méret változatlan marad.
        Assert.Equal(StateMachineGeometry.InitialSize, node.Size);
    }
}

public class SubmachineEmbeddingTests
{
    private static (UmlModel Model, Diagram Diagram, UmlStateMachine Machine) NewMachine(UmlModel model, string name)
    {
        var diagram = new Diagram(ElementId.New(), name, DiagramKind.StateMachine);
        model.Diagrams.Add(diagram);
        var created = StateMachineCommands.CreateMachine(model, diagram, name, "R");
        created.Command.Execute();
        return (model, diagram, created.Machine);
    }

    [Fact]
    public void PlaceSubmachine_AddsReferencingStateNamedAfterTheMachine_AndUndoes()
    {
        var model = new UmlModel();
        var (_, hostDiagram, host) = NewMachine(model, "Host");
        var (_, _, inner) = NewMachine(model, "Inner");
        var stack = new CommandStack();

        var result = StateMachineCommands.PlaceSubmachine(model, hostDiagram, inner, new Vector2(40, 40))!.Value;
        stack.Execute(result.Command);

        Assert.Equal("Inner", result.State.Name);
        Assert.Equal(inner.Id, result.State.SubmachineId);
        Assert.Equal(host.Id, StateMachines.OwningMachine(model, result.State)!.Id);
        Assert.Single(hostDiagram.Nodes);

        stack.Undo();
        Assert.Empty(hostDiagram.Nodes);
        Assert.Null(model.Find(result.State.Id));
    }

    [Fact]
    public void PlaceSubmachine_DroppedOnComposite_LandsInsideIt()
    {
        var model = new UmlModel();
        var (_, diagram, _) = NewMachine(model, "Host");
        var (_, _, inner) = NewMachine(model, "Inner");
        var composite = new UmlState(ElementId.New()) { Name = "C" };
        StateMachineCommands.Place(model, diagram, composite, Vector2.Zero, composite: true)!.Execute();

        var result = StateMachineCommands.PlaceSubmachine(model, diagram, inner, new Vector2(30, 70))!.Value;
        result.Command.Execute();

        Assert.Equal(composite.Id, diagram.Nodes.Single(n => n.ElementId == result.State.Id).ParentNodeId);
    }

    [Fact]
    public void CanEmbed_RefusesSelfAndCycles()
    {
        var model = new UmlModel();
        var (_, aDiagram, a) = NewMachine(model, "A");
        var (_, bDiagram, b) = NewMachine(model, "B");
        var (_, _, c) = NewMachine(model, "C");

        Assert.False(StateMachines.CanEmbed(model, a.Id, a.Id));
        Assert.True(StateMachines.CanEmbed(model, a.Id, b.Id));

        StateMachineCommands.PlaceSubmachine(model, aDiagram, b, Vector2.Zero)!.Value.Command.Execute(); // A tartalmazza B-t
        Assert.False(StateMachines.CanEmbed(model, b.Id, a.Id));  // B-be nem kerülhet A (kör)
        Assert.Null(StateMachineCommands.PlaceSubmachine(model, bDiagram, a, Vector2.Zero));

        StateMachineCommands.PlaceSubmachine(model, bDiagram, c, Vector2.Zero)!.Value.Command.Execute(); // B tartalmazza C-t
        Assert.False(StateMachines.CanEmbed(model, c.Id, a.Id));  // közvetett kör: A > B > C > A
        Assert.True(StateMachines.CanEmbed(model, a.Id, c.Id));   // ez nem kör
    }

    [Fact]
    public void PlaceSubmachine_OnClassDiagram_IsRefused()
    {
        var model = new UmlModel();
        var classDiagram = new Diagram(ElementId.New(), "cls", DiagramKind.Class);
        model.Diagrams.Add(classDiagram);
        var (_, _, inner) = NewMachine(model, "Inner");

        Assert.Null(StateMachineCommands.PlaceSubmachine(model, classDiagram, inner, Vector2.Zero));
    }

    [Fact]
    public void SubmachineState_ShowsItsOwnNameOnly_UntilRenamed()
    {
        var model = new UmlModel();
        var (_, diagram, _) = NewMachine(model, "Host");
        var (_, _, inner) = NewMachine(model, "Inner");
        var result = StateMachineCommands.PlaceSubmachine(model, diagram, inner, Vector2.Zero)!.Value;
        result.Command.Execute();
        var node = diagram.Nodes.Single();
        var notation = new StateNotation();

        var plain = new RecordingSurface();
        notation.DrawNode(node, model, plain, false);
        Assert.True(plain.HasText("Inner"));

        result.State.Name = "Alias";
        var renamed = new RecordingSurface();
        notation.DrawNode(node, model, renamed, false);
        Assert.True(renamed.HasText("Alias : Inner"));
    }
}

public class StateNotationTests
{
    private static readonly StateNotation Notation = new();

    private static (UmlModel Model, Diagram Diagram) Scene()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "sm", DiagramKind.StateMachine);
        model.Diagrams.Add(diagram);
        StateMachineCommands.CreateMachine(model, diagram, "M", "R").Command.Execute();
        return (model, diagram);
    }

    private static DiagramNode Put(UmlModel model, Diagram diagram, UmlVertex vertex, Vector2 position)
    {
        StateMachineCommands.Place(model, diagram, vertex, position)!.Execute();
        return diagram.Nodes.Single(n => n.ElementId == vertex.Id);
    }

    [Fact]
    public void State_DrawsNameAndBehaviorRows_WithBalancedClips()
    {
        var (model, diagram) = Scene();
        var state = new UmlState(ElementId.New()) { Name = "Idle", Entry = "start()", DoActivity = "wait", Exit = "stop()" };
        var node = Put(model, diagram, state, Vector2.Zero);
        node.Size = Notation.Measure(node, model, new RecordingSurface());
        var surface = new RecordingSurface();

        Notation.DrawNode(node, model, surface, selected: false);

        Assert.True(surface.HasText("Idle"));
        Assert.True(surface.HasText("entry / start()"));
        Assert.True(surface.HasText("do / wait"));
        Assert.True(surface.HasText("exit / stop()"));
        Assert.Equal(0, surface.Clips);
        Assert.Equal(0, surface.Unclipped);
    }

    [Fact]
    public void Measure_GrowsWithBehaviorRows()
    {
        var (model, diagram) = Scene();
        var plain = new UmlState(ElementId.New()) { Name = "A" };
        var busy = new UmlState(ElementId.New()) { Name = "B", Entry = "a", DoActivity = "b", Exit = "c" };
        var plainNode = Put(model, diagram, plain, Vector2.Zero);
        var busyNode = Put(model, diagram, busy, new Vector2(300, 0));
        var surface = new RecordingSurface();

        Assert.True(Notation.Measure(busyNode, model, surface).Y > Notation.Measure(plainNode, model, surface).Y);
    }

    [Fact]
    public void Measure_Pseudostates_UseTheirDefaultSizes()
    {
        var (model, diagram) = Scene();
        var initial = new UmlPseudostate(ElementId.New(), PseudostateKind.Initial);
        var node = Put(model, diagram, initial, Vector2.Zero);

        Assert.Equal(StateMachineGeometry.InitialSize, Notation.Measure(node, model, new RecordingSurface()));
        Assert.False(Notation.SizingOf(node, model).Resizable);
        Assert.True(Notation.SizingOf(node, model).Min.X <= StateMachineGeometry.InitialSize.X);
    }

    [Theory]
    [InlineData(PseudostateKind.Fork, true)]
    [InlineData(PseudostateKind.Join, true)]
    [InlineData(PseudostateKind.Choice, false)]
    [InlineData(PseudostateKind.ShallowHistory, false)]
    public void OnlyBarsAreResizable(PseudostateKind kind, bool resizable)
    {
        var (model, diagram) = Scene();
        var node = Put(model, diagram, new UmlPseudostate(ElementId.New(), kind), Vector2.Zero);
        Assert.Equal(resizable, Notation.SizingOf(node, model).Resizable);
    }

    [Fact]
    public void EveryPseudostateKind_DrawsWithoutError()
    {
        var (model, diagram) = Scene();
        var x = 0f;
        foreach (var kind in Enum.GetValues<PseudostateKind>())
        {
            var node = Put(model, diagram, new UmlPseudostate(ElementId.New(), kind) { Name = kind.ToString() }, new Vector2(x, 0));
            x += 50;
            var surface = new RecordingSurface();
            Notation.DrawNode(node, model, surface, selected: true);
            Assert.Equal(0, surface.Clips);
        }
        var final = Put(model, diagram, new UmlFinalState(ElementId.New()), new Vector2(x, 0));
        Notation.DrawNode(final, model, new RecordingSurface(), selected: false);
    }

    [Fact]
    public void History_ShowsLetter()
    {
        var (model, diagram) = Scene();
        var shallow = Put(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.ShallowHistory), Vector2.Zero);
        var deep = Put(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.DeepHistory), new Vector2(100, 0));
        var a = new RecordingSurface();
        var b = new RecordingSurface();

        Notation.DrawNode(shallow, model, a, false);
        Notation.DrawNode(deep, model, b, false);

        Assert.True(a.HasText("H"));
        Assert.True(b.HasText("H*"));
    }

    [Fact]
    public void Transition_DrawsLabelAndArrow()
    {
        var (model, diagram) = Scene();
        var a = new UmlState(ElementId.New()) { Name = "A" };
        var b = new UmlState(ElementId.New()) { Name = "B" };
        Put(model, diagram, a, Vector2.Zero);
        Put(model, diagram, b, new Vector2(300, 0));
        var transition = new UmlTransition(ElementId.New(), a.Id, b.Id) { Trigger = "go", Guard = "ok", Effect = "run" };
        StateMachineCommands.Connect(model, diagram, transition).Execute();
        var surface = new RecordingSurface();

        Notation.DrawEdge(diagram.Edges.Single(), diagram, model, surface, selected: false);

        Assert.True(surface.HasText("go [ok] / run"));
        Assert.Single(surface.Polylines);
        Assert.Equal(2, surface.Lines.Count); // a nyílhegy két szára
    }

    [Fact]
    public void SelfTransition_RoutesAroundTheState_AndIsHitTestable()
    {
        var (model, diagram) = Scene();
        var a = new UmlState(ElementId.New()) { Name = "A" };
        var node = Put(model, diagram, a, new Vector2(100, 100));
        var loop = new UmlTransition(ElementId.New(), a.Id, a.Id) { Trigger = "tick" };
        StateMachineCommands.Connect(model, diagram, loop).Execute();

        var route = EdgeGeometry.Route(diagram.Edges.Single(), diagram);
        Assert.Equal(5, route.Count);
        Assert.All(route.Take(2), p => Assert.True(p.Y <= node.Position.Y));
        Assert.NotEqual(route[0], route[^1]);

        var top = route[1] + new Vector2(0, 0);
        var hit = HitTester.Hit(diagram, new Vector2((route[1].X + route[2].X) / 2, top.Y), 1f);
        Assert.Equal(HitKind.Edge, hit.Kind);
    }

    [Fact]
    public void Composite_WithTwoRegions_DrawsDashedSeparator()
    {
        var (model, diagram) = Scene();
        var state = new UmlState(ElementId.New()) { Name = "S" };
        var node = Put(model, diagram, state, Vector2.Zero);
        node.Size = StateMachineGeometry.CompositeSize;
        StateMachineCommands.AddRegion(model, diagram, state, "R1").Execute();
        StateMachineCommands.AddRegion(model, diagram, state, "R2").Execute();
        var surface = new RecordingSurface();

        Notation.DrawNode(node, model, surface, false);

        // A fejléc osztóvonala mellett a két régió közötti szaggatott vonal sok rövid szakasz.
        Assert.True(surface.Lines.Count > 3);
    }
}

public class StateMachineInteropTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static XmiMappingResult ImportSample() =>
        XmiStateMachineMapper.Map(new XmiStateMachineDiagramImporter().Import(Sample("allapotgepbase.xmi")));

    private static List<string> Describe(UmlModel model)
    {
        var lines = new List<string> { $"model|{model.Id}|{model.Name}" };
        foreach (var element in model.Elements.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            var head = $"{element.GetType().Name}|{element.Id}|{element.Name}|{element.OwnerId}";
            lines.Add(element switch
            {
                UmlSubmachineState sub => $"{head}|{sub.Entry}|{sub.DoActivity}|{sub.Exit}|{sub.SubmachineId}",
                UmlState s => $"{head}|{s.Entry}|{s.DoActivity}|{s.Exit}",
                UmlPseudostate p => $"{head}|{p.Kind}",
                UmlTransition t => $"{head}|{t.Source}|{t.Target}|{t.Trigger}|{t.Guard}|{t.Effect}",
                _ => head,
            });
        }
        return lines;
    }

    private static UmlModel RoundTripXmi(UmlModel model)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiCoreExporter.Save(model, path);
            return XmiStateMachineMapper.Map(new XmiStateMachineDiagramImporter().Import(path)).Model;
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Import_Sample_MapsEveryVertexAndTransition()
    {
        var root = XDocument.Load(Sample("allapotgepbase.xmi")).Root!;
        var vertices = root.Descendants("subvertex").Count() + root.Descendants("connectionPoint").Count();
        var transitions = root.Descendants("transition").Count();
        var regions = root.Descendants("region").Count();

        var result = ImportSample();

        Assert.Empty(result.Skipped);
        Assert.Equal(vertices, result.Model.Elements.OfType<UmlVertex>().Count());
        Assert.Equal(transitions, result.Model.Elements.OfType<UmlTransition>().Count());
        Assert.Equal(regions, result.Model.Elements.OfType<UmlRegion>().Count());
        Assert.Equal(transitions, result.Diagram.Edges.Count);
        Assert.Equal(vertices, result.Diagram.Nodes.Count);
        Assert.Equal("gyartosor", result.Model.Name);
        Assert.Equal(DiagramKind.StateMachine, result.Diagram.Kind);
        Assert.NotNull(StateMachines.Of(result.Model, result.Diagram));
    }

    [Fact]
    public void Import_Sample_PreservesStructure()
    {
        var result = ImportSample();
        var model = result.Model;

        var warning = model.Elements.OfType<UmlState>().Single(s => s.Name == "vészjelző");
        Assert.Equal("kritikus helyzetbe kerül a vonat", warning.Entry);
        Assert.Equal("hangosbemondó", warning.DoActivity);
        Assert.True(StateMachineGeometry.IsComposite(model, warning));

        var final = model.Elements.OfType<UmlFinalState>().Single();
        Assert.Null(result.Diagram.Nodes.Single(n => n.ElementId == final.Id).ParentNodeId);

        // A belső állapotok az összetett állapot csomópontjában állnak, a kilépési pont a határán.
        var lubrication = model.Elements.OfType<UmlState>().Single(s => s.Name == "olajozas");
        var maintenance = model.Elements.OfType<UmlState>().Single(s => s.Name == "karbantartas");
        Assert.Equal(maintenance.Id, result.Diagram.Nodes.Single(n => n.ElementId == lubrication.Id).ParentNodeId);
        var exitPoint = model.Elements.OfType<UmlPseudostate>().First(p => p.Kind == PseudostateKind.ExitPoint && p.OwnerId == maintenance.Id);
        Assert.Equal(maintenance.Id, result.Diagram.Nodes.Single(n => n.ElementId == exitPoint.Id).ParentNodeId);

        Assert.Contains(model.Elements.OfType<UmlPseudostate>(), p => p.Kind == PseudostateKind.ShallowHistory);
        Assert.Contains(model.Elements.OfType<UmlPseudostate>(), p => p.Kind == PseudostateKind.Terminate);
        Assert.Contains(model.Elements.OfType<UmlTransition>(), t => t.Guard == "keves olaj");

        // Minden gyerek a szülője után van a Z-sorrendben.
        foreach (var node in result.Diagram.Nodes.Where(n => n.ParentNodeId is not null))
            Assert.True(node.ZOrder > result.Diagram.Nodes.Single(p => p.ElementId == node.ParentNodeId).ZOrder);
    }

    [Fact]
    public void ExportThenImport_Sample_IsLossless()
    {
        var original = ImportSample().Model;

        var again = RoundTripXmi(original);

        Assert.Equal(Describe(original), Describe(again));
    }

    [Fact]
    public void Export_WritesTriggerGuardEffectAndBehaviors_AndTheyComeBack()
    {
        var model = new UmlModel { Name = "m" };
        var diagram = new Diagram(ElementId.New(), "sm", DiagramKind.StateMachine);
        model.Diagrams.Add(diagram);
        StateMachineCommands.CreateMachine(model, diagram, "Machine", "Region").Command.Execute();

        var initial = new UmlPseudostate(ElementId.New(), PseudostateKind.Initial);
        var idle = new UmlState(ElementId.New()) { Name = "Idle", Entry = "init", DoActivity = "poll", Exit = "cleanup" };
        var busy = new UmlSubmachineState(ElementId.New()) { Name = "Busy", SubmachineId = diagram.Id };
        foreach (var v in new UmlVertex[] { initial, idle, busy })
            StateMachineCommands.Place(model, diagram, v, new Vector2(100 * diagram.Nodes.Count, 0))!.Execute();
        var start = new UmlTransition(ElementId.New(), initial.Id, idle.Id);
        var work = new UmlTransition(ElementId.New(), idle.Id, busy.Id) { Trigger = "go", Guard = "ready", Effect = "run" };
        StateMachineCommands.Connect(model, diagram, start).Execute();
        StateMachineCommands.Connect(model, diagram, work).Execute();

        var xml = XDocument.Parse(XmiCoreExporter.ToXml(model));
        var transition = xml.Descendants("transition").Single(t => (string?)t.Attribute("name") != "x" && t.Elements("trigger").Any());
        Assert.Equal("go", (string?)transition.Element("trigger")!.Attribute("name"));
        Assert.Equal("ready", (string?)transition.Element("ownedRule")!.Attribute("name"));
        Assert.Equal("run", transition.Element("effect")!.Element("body")!.Value);
        Assert.Equal("init", xml.Descendants("entry").Single().Element("body")!.Value);
        Assert.Equal(diagram.Id.Value, (string?)xml.Descendants("subvertex").Single(v => (string?)v.Attribute("name") == "Busy").Attribute("submachine"));
        // A kezdő állapotnak nincs kind attribútuma (mint a Modelio exportban).
        Assert.Null(xml.Descendants("subvertex").Single(v => (string?)v.Attribute("name") is null).Attribute("kind"));

        var again = RoundTripXmi(model);
        Assert.Equal(Describe(model).Where(l => !l.StartsWith("model|")), Describe(again).Where(l => !l.StartsWith("model|")));
    }

    [Fact]
    public void Export_PlacesTransitionInNearestCommonRegion()
    {
        var result = ImportSample();
        var xml = XDocument.Parse(XmiCoreExporter.ToXml(result.Model));

        // A kilépési pontból induló átmenet (karbantartás → üzemteszt) a gyökérrégióban él, a belső átmenetek a belső régióban.
        var topRegion = xml.Descendants("packagedElement").Single().Element("region")!;
        Assert.Equal(5, topRegion.Elements("transition").Count());
        Assert.All(topRegion.Elements("subvertex").Where(v => v.Elements("region").Any()),
            composite => Assert.All(composite.Elements("region"), r => Assert.NotEmpty(r.Elements("transition"))));
    }

    [Fact]
    public void Project_SaveAndLoad_RoundTripsStateMachine()
    {
        var original = ImportSample().Model;
        var machineId = original.Elements.OfType<UmlStateMachine>().Single().Id;
        var sub = new UmlSubmachineState(ElementId.New()) { Name = "ref", SubmachineId = machineId };
        StateMachineCommands.Place(original, original.Diagrams[0], sub, new Vector2(900, 900))!.Execute();

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            var store = new UmlProjectStore();
            store.Save(new UmlProject { Model = original }, path);
            var loaded = store.Load(path).Model;

            Assert.Equal(Describe(original), Describe(loaded));
            var a = original.Diagrams[0];
            var b = loaded.Diagrams[0];
            Assert.Equal(a.Nodes.Select(n => (n.ElementId, n.ParentNodeId, n.ZOrder)), b.Nodes.Select(n => (n.ElementId, n.ParentNodeId, n.ZOrder)));
            Assert.Equal(a.Edges.Select(e => e.ElementId), b.Edges.Select(e => e.ElementId));
            Assert.NotNull(StateMachines.Of(loaded, b));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FileKind_DetectsStateMachineAndClassFiles()
    {
        Assert.Equal(XmiDiagramKind.StateMachine, XmiFileKind.Detect(Sample("allapotgepbase.xmi")));
        Assert.Equal(XmiDiagramKind.Class, XmiFileKind.Detect(Sample("lab02_3.xmi")));
    }
}

public class StateMachineLayoutTests
{
    private static XmiMappingResult ImportAndLayout(out List<(DiagramNode Node, Vector2 OriginalSize)> before)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "allapotgepbase.xmi");
        var result = XmiStateMachineMapper.Map(new XmiStateMachineDiagramImporter().Import(path));
        NodeFitter.FitSizes(result.Diagram, result.Model, new StateNotation(), new RecordingSurface());
        before = result.Diagram.Nodes.Select(n => (n, n.Size)).ToList();
        new StateMachineLayout().Compute(result.Diagram, result.Model).ApplyTo(result.Diagram);
        return result;
    }

    private static bool Inside(DiagramNode inner, DiagramNode outer) =>
        inner.Position.X >= outer.Position.X - 0.01f && inner.Position.Y >= outer.Position.Y - 0.01f
        && inner.Position.X + inner.Size.X <= outer.Position.X + outer.Size.X + 0.01f
        && inner.Position.Y + inner.Size.Y <= outer.Position.Y + outer.Size.Y + 0.01f;

    private static bool Overlap(DiagramNode a, DiagramNode b) =>
        a.Position.X < b.Position.X + b.Size.X && b.Position.X < a.Position.X + a.Size.X
        && a.Position.Y < b.Position.Y + b.Size.Y && b.Position.Y < a.Position.Y + a.Size.Y;

    [Fact]
    public void Layout_ChildrenFitInsideTheirComposite()
    {
        var result = ImportAndLayout(out _);
        var diagram = result.Diagram;
        var model = result.Model;

        foreach (var child in diagram.Nodes.Where(n => n.ParentNodeId is not null))
        {
            var parent = diagram.Nodes.Single(n => n.ElementId == child.ParentNodeId);
            if (model.Find(child.ElementId) is UmlPseudostate { IsConnectionPoint: true }) continue;
            Assert.True(Inside(child, parent), $"{model.Find(child.ElementId)?.Name} kilóg a(z) {model.Find(parent.ElementId)?.Name} állapotból");
        }
    }

    [Fact]
    public void Layout_SiblingsDoNotOverlap()
    {
        var result = ImportAndLayout(out _);
        var diagram = result.Diagram;
        var model = result.Model;
        var nodes = diagram.Nodes.Where(n => model.Find(n.ElementId) is not UmlPseudostate { IsConnectionPoint: true }).ToList();

        foreach (var group in nodes.GroupBy(n => n.ParentNodeId))
        {
            var list = group.ToList();
            for (var i = 0; i < list.Count; i++)
                for (var j = i + 1; j < list.Count; j++)
                    Assert.False(Overlap(list[i], list[j]),
                        $"{model.Find(list[i].ElementId)?.Name} és {model.Find(list[j].ElementId)?.Name} fedi egymást");
        }
    }

    [Fact]
    public void Layout_GrowsCompositesToTheirContent_AndPlacesConnectionPointsOnTheBorder()
    {
        var result = ImportAndLayout(out var before);
        var diagram = result.Diagram;
        var model = result.Model;

        var maintenance = diagram.Nodes.Single(n => model.Find(n.ElementId)?.Name == "karbantartas");
        var originalSize = before.Single(b => b.Node == maintenance).OriginalSize;
        Assert.True(maintenance.Size.X > originalSize.X || maintenance.Size.Y > originalSize.Y);

        foreach (var point in diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlPseudostate { IsConnectionPoint: true }))
        {
            var parent = diagram.Nodes.Single(n => n.ElementId == point.ParentNodeId);
            var center = point.Position + point.Size / 2f;
            var onLeft = MathF.Abs(center.X - parent.Position.X) < 0.01f;
            var onRight = MathF.Abs(center.X - (parent.Position.X + parent.Size.X)) < 0.01f;
            Assert.True(onLeft || onRight);
            Assert.InRange(center.Y, parent.Position.Y, parent.Position.Y + parent.Size.Y);
            var kind = ((UmlPseudostate)model.Find(point.ElementId)!).Kind;
            Assert.Equal(kind == PseudostateKind.EntryPoint, onLeft);
        }
    }

    [Fact]
    public void Layout_OrthogonalRegions_StackInEqualBands()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "sm", DiagramKind.StateMachine);
        model.Diagrams.Add(diagram);
        StateMachineCommands.CreateMachine(model, diagram, "M", "R").Command.Execute();

        var composite = new UmlState(ElementId.New()) { Name = "P" };
        StateMachineCommands.Place(model, diagram, composite, Vector2.Zero, composite: true)!.Execute();
        StateMachineCommands.AddRegion(model, diagram, composite, "R2").Execute();
        var regions = StateMachines.RegionsOf(model, composite.Id).ToList();
        var node = diagram.Nodes.Single(n => n.ElementId == composite.Id);

        var upper = new UmlState(ElementId.New()) { Name = "u", OwnerId = regions[0].Id };
        var lower = new UmlState(ElementId.New()) { Name = "l", OwnerId = regions[1].Id };
        foreach (var s in new[] { upper, lower })
        {
            model.Add(s);
            diagram.Nodes.Add(new DiagramNode(s.Id, Vector2.Zero, new Vector2(100, 50)) { ParentNodeId = composite.Id, ZOrder = 5 });
        }

        new StateMachineLayout().Compute(diagram, model).ApplyTo(diagram);

        var up = diagram.Nodes.Single(n => n.ElementId == upper.Id);
        var down = diagram.Nodes.Single(n => n.ElementId == lower.Id);
        node = diagram.Nodes.Single(n => n.ElementId == composite.Id);
        Assert.True(down.Position.Y > up.Position.Y + up.Size.Y);
        Assert.True(Inside(up, node) && Inside(down, node));

        // Mindegyik a saját sávjában áll: a RegionAt ugyanazt a régiót adja vissza, mint a tulajdonos.
        Assert.Equal(regions[0].Id, StateMachineGeometry.RegionAt(model, node, up.Position + up.Size / 2f)!.Id);
        Assert.Equal(regions[1].Id, StateMachineGeometry.RegionAt(model, node, down.Position + down.Size / 2f)!.Id);
    }

    [Fact]
    public void ApplyLayoutCommand_WithSizes_UndoesSizesToo()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "allapotgepbase.xmi");
        var result = XmiStateMachineMapper.Map(new XmiStateMachineDiagramImporter().Import(path));
        NodeFitter.FitSizes(result.Diagram, result.Model, new StateNotation(), new RecordingSurface());
        var sizes = result.Diagram.Nodes.ToDictionary(n => n.ElementId, n => n.Size);
        var positions = result.Diagram.Nodes.ToDictionary(n => n.ElementId, n => n.Position);

        var layout = new StateMachineLayout().Compute(result.Diagram, result.Model);
        var stack = new CommandStack();
        stack.Execute(new ApplyLayoutCommand(result.Diagram, layout.Positions, layout.Waypoints, "layout", layout.Sizes));
        Assert.NotEqual(sizes, result.Diagram.Nodes.ToDictionary(n => n.ElementId, n => n.Size));

        stack.Undo();
        Assert.Equal(sizes, result.Diagram.Nodes.ToDictionary(n => n.ElementId, n => n.Size));
        Assert.Equal(positions, result.Diagram.Nodes.ToDictionary(n => n.ElementId, n => n.Position));
    }
}

public class StateMachineAppStateTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    [Fact]
    public void NewDiagram_StateMachine_CreatesMachineAndActivatesIt_UndoReturnsToPrevious()
    {
        var state = new AppState();
        var classDiagram = state.ActiveDiagram!;

        state.NewDiagram(DiagramKind.StateMachine);

        var diagram = state.ActiveDiagram!;
        Assert.Equal(DiagramKind.StateMachine, diagram.Kind);
        Assert.NotNull(StateMachines.Of(state.Model, diagram));
        Assert.Equal(2, state.Model.Diagrams.Count);
        Assert.NotNull(state.SelectTool?.AfterMove);

        state.Stack.Undo();
        Assert.Same(classDiagram, state.ActiveDiagram);
        Assert.Single(state.Model.Diagrams);
        Assert.Empty(state.Model.Elements);
    }

    [Fact]
    public void ImportXmi_StateMachineFile_OpensStateMachineDiagram()
    {
        var state = new AppState();

        state.ImportXmi(Sample("allapotgepbase.xmi"));

        Assert.Null(state.LastError);
        Assert.Equal(DiagramKind.StateMachine, state.ActiveDiagram!.Kind);
        Assert.True(state.NeedsFit);
        Assert.NotEmpty(state.ActiveDiagram.Nodes);
    }

    [Fact]
    public void AutoLayout_StateMachine_IsUndoable_IncludingSizes()
    {
        var state = new AppState();
        state.ImportXmi(Sample("allapotgepbase.xmi"));
        var diagram = state.ActiveDiagram!;
        var before = diagram.Nodes.ToDictionary(n => n.ElementId, n => (n.Position, n.Size));

        state.AutoLayout();
        Assert.NotEqual(before, diagram.Nodes.ToDictionary(n => n.ElementId, n => (n.Position, n.Size)));

        state.Stack.Undo();
        Assert.Equal(before, diagram.Nodes.ToDictionary(n => n.ElementId, n => (n.Position, n.Size)));
    }

    [Fact]
    public void SaveAndOpen_KeepsStateMachineDiagram()
    {
        var state = new AppState();
        state.ImportXmi(Sample("allapotgepbase.xmi"));
        state.AutoLayout();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            state.Save(path);
            var other = new AppState();
            other.Open(path);

            Assert.Null(other.LastError);
            Assert.Equal(DiagramKind.StateMachine, other.ActiveDiagram!.Kind);
            Assert.Equal(state.ActiveDiagram!.Nodes.Count, other.ActiveDiagram.Nodes.Count);
            Assert.NotNull(StateMachines.Of(other.Model, other.ActiveDiagram));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TransitionTool_CreatesTransitionBetweenStates_AndRejectsIntoInitial()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.StateMachine);
        var diagram = state.ActiveDiagram!;
        var model = state.Model;

        var initial = new UmlPseudostate(ElementId.New(), PseudostateKind.Initial);
        var a = new UmlState(ElementId.New()) { Name = "A" };
        state.Stack.Execute(StateMachineCommands.Place(model, diagram, initial, new Vector2(0, 0))!);
        state.Stack.Execute(StateMachineCommands.Place(model, diagram, a, new Vector2(200, 0))!);
        var initialNode = diagram.Nodes.Single(n => n.ElementId == initial.Id);
        var aNode = diagram.Nodes.Single(n => n.ElementId == a.Id);

        var edges = state.EdgeTool!;
        edges.Kind = CanvasToolKind.Transition;

        edges.MouseDown(initialNode.Position + initialNode.Size / 2f);
        Assert.True(edges.MouseUp(aNode.Position + aNode.Size / 2f));
        Assert.Single(model.Elements.OfType<UmlTransition>());

        edges.MouseDown(aNode.Position + aNode.Size / 2f);
        Assert.False(edges.MouseUp(initialNode.Position + initialNode.Size / 2f));
        Assert.Equal(TransitionIssue.ToInitial, edges.LastIssue);
        Assert.Single(model.Elements.OfType<UmlTransition>());

        // Önátmenet megengedett az állapoton.
        edges.MouseDown(aNode.Position + aNode.Size / 2f);
        Assert.True(edges.MouseUp(aNode.Position + aNode.Size / 2f));
        Assert.Equal(2, model.Elements.OfType<UmlTransition>().Count());
    }
}
