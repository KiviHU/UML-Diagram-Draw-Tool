using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class DiagramTabTests
{
    [Fact]
    public void NewProject_HasOneOpenTab()
    {
        var state = new AppState();

        Assert.Single(state.OpenDiagrams);
        Assert.Same(state.ActiveDiagram, state.OpenDiagrams[0]);
    }

    [Fact]
    public void NewDiagram_OpensANewTabAndActivatesIt()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;

        state.NewDiagram(DiagramKind.Activity);

        Assert.Equal(2, state.OpenDiagrams.Count);
        Assert.Same(first, state.OpenDiagrams[0]);
        Assert.Equal(DiagramKind.Activity, state.ActiveDiagram!.Kind);
        Assert.Same(state.ActiveDiagram, state.OpenDiagrams[1]);
    }

    [Fact]
    public void Activate_AnOpenDiagram_DoesNotDuplicateTheTab()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.Class);

        state.ActivateDiagram(first);
        state.ActivateDiagram(state.OpenDiagrams[1]);
        state.ActivateDiagram(first);

        Assert.Equal(2, state.OpenDiagrams.Count);
        Assert.Same(first, state.ActiveDiagram);
    }

    [Fact]
    public void SwitchingTabs_KeepsViewportSelectionToolAndSelectToolPerTab()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        var firstViewport = state.Viewport;
        var firstSelect = state.SelectTool;
        state.ActiveTool = CanvasToolKind.AddClass;
        state.Selection.SelectNode(ElementId.New());
        firstViewport.Pan(new Vector2(40, 10));

        state.NewDiagram(DiagramKind.Class);
        var second = state.ActiveDiagram!;

        // A másik fül tiszta lappal indul.
        Assert.NotSame(firstViewport, state.Viewport);
        Assert.NotSame(firstSelect, state.SelectTool);
        Assert.True(state.Selection.IsEmpty);
        Assert.Equal(CanvasToolKind.Select, state.ActiveTool);
        state.ActiveTool = CanvasToolKind.AddInterface;

        state.ActivateDiagram(first);
        Assert.Same(firstViewport, state.Viewport);
        Assert.Same(firstSelect, state.SelectTool);
        Assert.False(state.Selection.IsEmpty);
        Assert.Equal(CanvasToolKind.AddClass, state.ActiveTool);

        state.ActivateDiagram(second);
        Assert.Equal(CanvasToolKind.AddInterface, state.ActiveTool);
    }

    [Fact]
    public void CloseDiagram_Active_ActivatesTheNeighbour_AndKeepsTheDiagramInTheModel()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.Class);
        var second = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.StateMachine);
        var third = state.ActiveDiagram!;

        state.ActivateDiagram(second);
        state.CloseDiagram(second);

        Assert.Equal(new[] { first, third }, state.OpenDiagrams);
        Assert.Same(third, state.ActiveDiagram); // a helyére csúszó jobb oldali szomszéd
        Assert.Contains(second, state.Model.Diagrams);

        state.CloseDiagram(third);
        Assert.Same(first, state.ActiveDiagram);
    }

    [Fact]
    public void CloseDiagram_Inactive_LeavesTheActiveTabAlone()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.Class);
        var second = state.ActiveDiagram!;
        var viewport = state.Viewport;

        state.CloseDiagram(first);

        Assert.Same(second, state.ActiveDiagram);
        Assert.Same(viewport, state.Viewport);
        Assert.Single(state.OpenDiagrams);
    }

    [Fact]
    public void CloseDiagram_TheLastTab_LeavesNoActiveDiagram_AndReopens()
    {
        var state = new AppState();
        var only = state.ActiveDiagram!;

        state.CloseDiagram(only);

        Assert.Null(state.ActiveDiagram);
        Assert.Empty(state.OpenDiagrams);
        Assert.Null(state.SelectTool);
        Assert.Null(state.EdgeTool);

        state.ActivateDiagram(only);
        Assert.Same(only, state.ActiveDiagram);
        Assert.Single(state.OpenDiagrams);
        Assert.NotNull(state.SelectTool);
    }

    [Fact]
    public void Undo_OfANewDiagram_ClosesItsTabAndFallsBackToAnOpenOne()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.Activity);

        state.Stack.Undo();

        Assert.Equal(new[] { first }, state.OpenDiagrams);
        Assert.Same(first, state.ActiveDiagram);
        Assert.Single(state.Model.Diagrams);
    }

    [Fact]
    public void Undo_OfADiagramInABackgroundTab_JustDropsThatTab()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        state.NewDiagram(DiagramKind.Activity);
        var second = state.ActiveDiagram!;
        state.ActivateDiagram(first);

        state.Stack.Undo();

        Assert.Equal(new[] { first }, state.OpenDiagrams);
        Assert.Same(first, state.ActiveDiagram);
        Assert.DoesNotContain(second, state.Model.Diagrams);
    }

    [Fact]
    public void NewProject_ResetsTheTabs()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Class);
        state.NewDiagram(DiagramKind.Activity);
        Assert.Equal(3, state.OpenDiagrams.Count);

        state.NewProject();

        Assert.Single(state.OpenDiagrams);
        Assert.Same(state.ActiveDiagram, state.OpenDiagrams[0]);
    }

    [Fact]
    public void NewTabWithContent_RequestsAFit_AnExistingOneDoesNot()
    {
        var state = new AppState();
        var first = state.ActiveDiagram!;
        first.Nodes.Add(new DiagramNode(ElementId.New(), Vector2.Zero, new Vector2(100, 60)));
        state.NewDiagram(DiagramKind.Class);
        state.FitViewRequested = false;

        state.ActivateDiagram(first); // a fül már nyitva van: a nézete megmarad
        Assert.False(state.FitViewRequested);

        state.CloseDiagram(first);
        state.ActivateDiagram(first); // újranyitva a tartalomhoz illeszkedik
        Assert.True(state.FitViewRequested);
    }
}
