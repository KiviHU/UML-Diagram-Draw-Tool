using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A fragmens-eszköz: a húzott magasságtartomány üzenetei kerülnek a keretbe.</summary>
public class SequenceFragmentToolTests
{
    private static (AppState State, Diagram Diagram, UmlInteraction Interaction, List<UmlMessage> Messages) ThreeMessages()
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
        var a = Add(0);
        var b = Add(300);
        var edges = state.EdgeTool!;
        for (var i = 0; i < 3; i++)
        {
            var view = SequenceView.Of(diagram, state.Model);
            var end = new Vector2(view.LifelineX(b.Id), view.BodyBottom - 5f);
            edges.Kind = CanvasToolKind.MessageAsync;
            edges.MouseDown(new Vector2(view.LifelineX(a.Id), SequenceGeometry.LifelineTop + 10));
            edges.MouseMove(end);
            edges.MouseUp(end);
        }
        return (state, diagram, interaction, Sequences.Messages(state.Model, interaction.Id));
    }

    private static float YOf(AppState state, Diagram diagram, UmlMessage message)
    {
        var view = SequenceView.Of(diagram, state.Model);
        return view.RowCenter(view.Timeline.RowOf(message.Id));
    }

    private static UmlCombinedFragment Wrap(AppState state, Diagram diagram, float from, float to, InteractionOperator op)
    {
        var messages = SequenceView.Of(diagram, state.Model).MessagesBetween(from, to);
        var wrap = SequenceCommands.WrapMessages(state.Model, messages, op)!.Value;
        state.Stack.Execute(wrap.Command);
        return wrap.Fragment;
    }

    [Fact]
    public void Dragging_WrapsOnlyTheCoveredMessages_AndAClickWrapsOne()
    {
        var (state, diagram, _, m) = ThreeMessages();

        var loop = Wrap(state, diagram, YOf(state, diagram, m[1]), YOf(state, diagram, m[2]), InteractionOperator.Loop);
        Assert.Equal(new[] { m[1].Id, m[2].Id }, Sequences.MessagesWithin(state.Model, loop).Select(x => x.Id));

        var y = YOf(state, diagram, m[0]) + 5f;
        var opt = Wrap(state, diagram, y, y, InteractionOperator.Opt);
        Assert.Equal(new[] { m[0].Id }, Sequences.MessagesWithin(state.Model, opt).Select(x => x.Id));
    }

    [Fact]
    public void Dragging_AcrossAnExistingFrame_NestsTheWholeFrame()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var inner = Wrap(state, diagram, YOf(state, diagram, m[1]), YOf(state, diagram, m[2]), InteractionOperator.Loop);

        var outer = Wrap(state, diagram, YOf(state, diagram, m[0]), YOf(state, diagram, m[1]), InteractionOperator.Alt);

        Assert.Equal(interaction.Id, outer.OwnerId);
        Assert.Equal(3, Sequences.MessagesWithin(state.Model, outer).Count());
        Assert.Equal(Sequences.Operands(state.Model, outer.Id).Single().Id, inner.OwnerId);
    }

    [Fact]
    public void Dragging_OverEmptySpace_WrapsNothing()
    {
        var (state, diagram, _, _) = ThreeMessages();
        var below = SequenceView.Of(diagram, state.Model).BodyBottom + 200f;

        var messages = SequenceView.Of(diagram, state.Model).MessagesBetween(below, below + 50f);

        Assert.Empty(messages);
        Assert.Null(SequenceCommands.WrapMessages(state.Model, messages, InteractionOperator.Alt));
    }
}
