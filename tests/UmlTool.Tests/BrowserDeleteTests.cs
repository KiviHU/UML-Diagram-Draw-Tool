using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Törlés a modellböngészőből: a diagramról már levett elemek is törölhetők, a diagramok gyökerei nem.</summary>
public class BrowserDeleteTests
{
    private static (AppState State, Diagram Diagram, UmlClass A) Scene()
    {
        var state = new AppState();
        state.NewProject();
        var diagram = state.ActiveDiagram!;
        UmlClass Add(string name, float x)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            state.Stack.Execute(ClassDiagramCommands.CreateClass(state.Model, diagram, c, new Vector2(x, 0)));
            return c;
        }
        var a = Add("A", 0);
        var b = Add("B", 300);
        state.Stack.Execute(ClassDiagramCommands.Connect(state.Model, diagram,
            CanvasTools.CreateRelationship(CanvasToolKind.Association, a.Id, b.Id)));
        return (state, diagram, a);
    }

    [Fact]
    public void AnElementRemovedOnlyFromTheDiagram_CanStillBeDeletedFromTheModel()
    {
        var (state, diagram, a) = Scene();
        state.Selection.SelectNode(a.Id);
        state.Stack.Execute(state.SelectTool!.DeleteSelected(state.Model, fromModel: false)!);
        Assert.NotNull(state.Model.Find(a.Id));                        // a listában maradt: ez volt a panasz

        Assert.True(state.DeleteFromModel(a.Id));

        Assert.Null(state.Model.Find(a.Id));
        Assert.Empty(state.Model.Elements.OfType<UmlAssociation>());   // a kapcsolata is
        Assert.DoesNotContain(diagram.Nodes, n => n.ElementId == a.Id);
    }

    [Fact]
    public void DeleteFromModel_ClearsTheSelection_AndIsOneUndoStep()
    {
        var (state, diagram, a) = Scene();
        state.Selection.SelectNode(a.Id);
        state.FocusedElement = a.Id;

        state.DeleteFromModel(a.Id);

        Assert.True(state.Selection.IsEmpty);
        Assert.Null(state.CurrentElement());
        state.Stack.Undo();
        Assert.NotNull(state.Model.Find(a.Id));
        Assert.Equal(2, diagram.Nodes.Count);
        Assert.Single(diagram.Edges);
    }

    [Theory]
    [InlineData(DiagramKind.Activity)]
    [InlineData(DiagramKind.Sequence)]
    [InlineData(DiagramKind.StateMachine)]
    public void DiagramRoots_CannotBeDeleted(DiagramKind kind)
    {
        var state = new AppState();
        state.NewDiagram(kind);
        var root = state.Model.Find(state.ActiveDiagram!.Id);
        Assert.NotNull(root);

        Assert.False(state.CanDeleteFromModel(root!));
        Assert.False(state.DeleteFromModel(root!.Id));
        Assert.NotNull(state.Model.Find(root.Id));
    }

    [Fact]
    public void DeletingASyncCallFromTheBrowser_TakesItsReplyToo()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Sequence);
        var diagram = state.ActiveDiagram!;
        var interaction = Sequences.Of(state.Model, diagram)!;
        UmlLifeline Line(float x)
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(state.Model, diagram, interaction, new Vector2(x, 0), "l" + x);
            state.Stack.Execute(command);
            return lifeline;
        }
        var from = Line(0);
        var to = Line(300);
        var (call, callMessage, _) = SequenceCommands.AddSyncCall(state.Model, diagram, interaction, from.Id, to.Id, "m", 1);
        state.Stack.Execute(call);

        Assert.True(state.DeleteFromModel(callMessage.Id));

        Assert.Empty(Sequences.Messages(state.Model, interaction.Id));
    }
}
