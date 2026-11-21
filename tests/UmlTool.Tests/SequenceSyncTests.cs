using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>
/// A szinkron hívás a Modelióhoz hasonlóan a visszatérési nyilat is létrehozza, az üzenetek másik sorba húzhatók (a válasz
/// lejjebb húzásával a sáv hosszabb lesz), a hívás törlése a válaszát is viszi, a kijelölés pedig kiemeli az érintett sávot és oszlopot.
/// </summary>
public class SequenceSyncTests
{
    private static (AppState State, Diagram Diagram, UmlInteraction Interaction, UmlLifeline A, UmlLifeline B) NewSequence()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Sequence);
        var diagram = state.ActiveDiagram!;
        var interaction = Sequences.Of(state.Model, diagram)!;
        UmlLifeline Add(float x)
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(state.Model, diagram, interaction,
                new Vector2(x, SequenceGeometry.LifelineTop), "l" + x, null);
            state.Stack.Execute(command);
            return lifeline;
        }
        return (state, diagram, interaction, Add(0), Add(300));
    }

    private static List<UmlMessage> Messages(AppState state, UmlInteraction interaction) =>
        Sequences.Messages(state.Model, interaction.Id);

    private static void Draw(AppState state, CanvasToolKind tool, UmlLifeline from, UmlLifeline to, float releaseY)
    {
        var view = SequenceView.Of(state.ActiveDiagram!, state.Model);
        var edges = state.EdgeTool!;
        edges.Kind = tool;
        edges.MouseDown(new Vector2(view.LifelineX(from.Id), SequenceGeometry.LifelineTop + 10));
        edges.MouseMove(new Vector2(view.LifelineX(to.Id), releaseY));
        edges.MouseUp(new Vector2(view.LifelineX(to.Id), releaseY));
    }

    // ---- a szinkron hívás válasza ----

    [Fact]
    public void SyncCall_BringsItsReply_AndOneUndoRemovesBoth()
    {
        var (state, diagram, interaction, a, b) = NewSequence();

        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));

        var messages = Messages(state, interaction);
        Assert.Equal(new[] { MessageKind.Sync, MessageKind.Reply }, messages.Select(m => m.Kind).ToArray());
        Assert.Equal((a.Id, b.Id), (messages[0].Source, messages[0].Target));
        Assert.Equal((b.Id, a.Id), (messages[1].Source, messages[1].Target));       // a hívó felé
        Assert.Null(messages[1].Name);
        Assert.True(state.Selection.IsEdgeSelected(messages[0].Id));                // a hívás van kijelölve

        var bar = Sequences.Activations(state.Model, interaction.Id).Single();
        Assert.Equal(b.Id, bar.Lifeline);                                           // a fogadó életvonalán
        Assert.Equal(messages[1].Id, bar.EndMessage);                               // a válasz zárja

        state.Stack.Undo();
        Assert.Empty(Messages(state, interaction));
        Assert.Equal(2, diagram.Nodes.Count);
    }

    [Fact]
    public void SyncCallInTheMiddle_PutsItsReplyRightAfterTheCall()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));

        // Az aszinkron elé szúrunk.
        Draw(state, CanvasToolKind.MessageSync, b, a, SequenceView.Of(diagram, state.Model).RowCenter(0));

        Assert.Equal(new[] { MessageKind.Sync, MessageKind.Reply, MessageKind.Async },
            Messages(state, interaction).Select(m => m.Kind).ToArray());
    }

    [Fact]
    public void OtherMessageKinds_AreNotPairedWithAReply()
    {
        var (state, diagram, interaction, a, b) = NewSequence();

        Draw(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        Draw(state, CanvasToolKind.MessageCreate, a, b, SequenceView.Of(diagram, state.Model).RowCenter(1));

        Assert.DoesNotContain(Messages(state, interaction), m => m.Kind == MessageKind.Reply);
    }

    [Fact]
    public void SyncCallToItself_GetsASelfReply()
    {
        var (state, diagram, interaction, a, _) = NewSequence();

        Draw(state, CanvasToolKind.MessageSync, a, a, SequenceView.Of(diagram, state.Model).RowCenter(0));

        var messages = Messages(state, interaction);
        Assert.Equal(2, messages.Count);
        Assert.All(messages, m => Assert.Equal((a.Id, a.Id), (m.Source, m.Target)));
        Assert.Single(Sequences.Activations(state.Model, interaction.Id), x => x.EndMessage == messages[1].Id);
    }

    [Fact]
    public void ReplyOf_FindsTheClosingMessage_OnlyForASyncCall()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        Draw(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(2));
        var messages = Messages(state, interaction);

        Assert.Equal(messages[1].Id, SequenceCommands.ReplyOf(state.Model, interaction.Id, messages[0].Id));
        Assert.Null(SequenceCommands.ReplyOf(state.Model, interaction.Id, messages[1].Id));   // a válasznak nincs válasza
        Assert.Null(SequenceCommands.ReplyOf(state.Model, interaction.Id, messages[2].Id));   // az aszinkronnak sincs
    }

    // ---- törlés ----

    [Fact]
    public void DeletingTheCall_DeletesItsReplyToo_FromTheModelAndFromTheDiagram()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var call = Messages(state, interaction)[0];
        state.Selection.SelectEdge(call.Id);

        state.Stack.Execute(state.SelectTool!.DeleteSelected(state.Model, fromModel: false)!);
        Assert.Empty(diagram.Edges);                       // mindkét él lekerült a diagramról
        state.Stack.Undo();
        Assert.Equal(2, diagram.Edges.Count);

        state.Selection.SelectEdge(call.Id);
        state.Stack.Execute(state.SelectTool!.DeleteSelected(state.Model, fromModel: true)!);
        Assert.Empty(Messages(state, interaction));        // a modellből is mindkettő
    }

    [Fact]
    public void DeletingTheReply_KeepsTheCall()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        state.Selection.SelectEdge(Messages(state, interaction)[1].Id);

        state.Stack.Execute(state.SelectTool!.DeleteSelected(state.Model, fromModel: true)!);

        Assert.Equal(MessageKind.Sync, Messages(state, interaction).Single().Kind);
    }

    // ---- áthelyezés ----

    [Fact]
    public void MoveMessageAfter_RefusesToPutAReplyBeforeItsCall_OrACallAfterItsReply()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        Draw(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(2));
        var (call, reply, tail) = (Messages(state, interaction)[0], Messages(state, interaction)[1], Messages(state, interaction)[2]);

        Assert.Null(SequenceCommands.MoveMessageAfter(state.Model, interaction.Id, reply, null, interaction.Id));       // a hívás elé
        Assert.Null(SequenceCommands.MoveMessageAfter(state.Model, interaction.Id, call, tail.Id, interaction.Id));      // a válasz mögé
        Assert.Null(SequenceCommands.MoveMessageAfter(state.Model, interaction.Id, call, call.Id, interaction.Id));      // önmaga után
        Assert.NotNull(SequenceCommands.MoveMessageAfter(state.Model, interaction.Id, reply, tail.Id, interaction.Id));  // lejjebb: rendben
    }

    [Fact]
    public void DraggingTheReplyDown_MakesTheBarLonger_AsOneUndoStep()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        Draw(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(2));   // a válasz után
        var reply = Messages(state, interaction)[1];
        var view = SequenceView.Of(diagram, state.Model);
        var barBefore = view.ActivationBars().Single();
        var press = view.MessageRoute(reply)!;
        var from = (press[0] + press[^1]) / 2f;
        state.Selection.Clear();

        // A választ az utolsó sor alá húzzuk: a művelet tovább tart.
        var select = state.SelectTool!;
        select.MouseDown(from);
        select.MouseMove(from + new Vector2(0, 40));
        Assert.Equal(SelectState.DragEdgeRow, select.State);
        select.MouseMove(new Vector2(from.X, view.RowCenter(view.Timeline.Count) + 5));
        Assert.NotNull(select.EdgeDragY);
        select.MouseUp(new Vector2(from.X, view.RowCenter(view.Timeline.Count) + 5));

        Assert.Equal(new[] { MessageKind.Sync, MessageKind.Async, MessageKind.Reply },
            Messages(state, interaction).Select(m => m.Kind).ToArray());
        var barAfter = SequenceView.Of(diagram, state.Model).ActivationBars().Single();
        Assert.True(barAfter.Bottom > barBefore.Bottom);

        state.Stack.Undo();
        Assert.Equal(new[] { MessageKind.Sync, MessageKind.Reply, MessageKind.Async },
            Messages(state, interaction).Select(m => m.Kind).ToArray());
    }

    [Fact]
    public void DraggingAMessageAboveItsCall_ChangesNothing()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var view = SequenceView.Of(diagram, state.Model);
        var route = view.MessageRoute(Messages(state, interaction)[1])!;
        var from = (route[0] + route[^1]) / 2f;
        state.Selection.Clear();
        var before = Messages(state, interaction).Select(m => m.Order).ToArray();

        state.SelectTool!.MouseDown(from);
        state.SelectTool.MouseMove(from + new Vector2(0, -30));
        state.SelectTool.MouseUp(new Vector2(from.X, view.RowCenter(0) - 5));

        Assert.Equal(before, Messages(state, interaction).Select(m => m.Order).ToArray());
    }

    [Fact]
    public void OtherDiagramKinds_CannotDragTheirEdges()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Class);

        Assert.Null(state.SelectTool!.MoveEdgeTo);
        Assert.Null(state.SelectTool.RelatedEdges);
    }

    // ---- kijelölés ----

    [Fact]
    public void SelectedLifeline_HighlightsItsColumn_FromTheHeaderToTheBottom()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var notation = new SequenceNotation();
        var node = diagram.Nodes.First(n => n.ElementId == b.Id);
        var view = SequenceView.Of(diagram, state.Model);

        var plain = new RecordingSurface();
        notation.DrawBackdrop(diagram, state.Model, plain);
        notation.DrawNode(node, state.Model, plain, selected: false);
        var selected = new RecordingSurface();
        notation.DrawBackdrop(diagram, state.Model, selected);
        notation.DrawNode(node, state.Model, selected, selected: true);

        var column = selected.Rects.Where(r => MathF.Abs((r.Max.X - r.Min.X) - 2 * SequenceNotation.SelectedColumnHalf) < 0.01f).ToList();
        Assert.Single(column);
        Assert.Equal(view.LifelineX(b.Id), (column[0].Min.X + column[0].Max.X) / 2f, 2);
        Assert.Equal(view.HeaderRect(node).Min.Y, column[0].Min.Y, 2);
        Assert.Empty(plain.Rects.Where(r => MathF.Abs((r.Max.X - r.Min.X) - 2 * SequenceNotation.SelectedColumnHalf) < 0.01f));
    }

    [Fact]
    public void SelectedMessage_HighlightsTheBarItOpensOrCloses()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        Draw(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var messages = Messages(state, interaction);
        var notation = new SequenceNotation();
        var bar = SequenceView.Of(diagram, state.Model).ActivationBars().Single();

        foreach (var message in new[] { messages[0], messages[1] })
        {
            var edge = diagram.Edges.First(e => e.ElementId == message.Id);
            var surface = new RecordingSurface();
            notation.DrawBackdrop(diagram, state.Model, surface);
            notation.DrawEdge(edge, diagram, state.Model, surface, selected: true);
            Assert.Contains(surface.Rects, r => MathF.Abs(r.Min.Y - bar.Top) < 0.01f && MathF.Abs(r.Max.Y - bar.Bottom) < 0.01f);
        }

        var quiet = new RecordingSurface();
        notation.DrawBackdrop(diagram, state.Model, quiet);
        notation.DrawEdge(diagram.Edges[0], diagram, state.Model, quiet, selected: false);
        Assert.Empty(quiet.Rects);
    }
}
