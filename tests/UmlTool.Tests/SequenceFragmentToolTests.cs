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
    public void AnEmptyFrame_CanBePlacedFirst_AndAMessageDrawnIntoIt()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Sequence);
        var diagram = state.ActiveDiagram!;
        var interaction = Sequences.Of(state.Model, diagram)!;
        var lifelines = new[] { 0f, 300f }.Select(x =>
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(state.Model, diagram, interaction,
                new Vector2(x, SequenceGeometry.LifelineTop), "l" + x, null);
            state.Stack.Execute(command);
            return lifeline;
        }).ToList();

        var empty = SequenceCommands.AddEmptyFragment(state.Model, interaction.Id, InteractionOperator.Alt, "x");
        state.Stack.Execute(empty.Command);

        var view = SequenceView.Of(diagram, state.Model);
        var row = view.Timeline.Rows.First(r => r.Kind == TimelineRowKind.EmptyOperand);
        var edges = state.EdgeTool!;
        edges.Kind = CanvasToolKind.MessageAsync;
        edges.MouseDown(new Vector2(view.LifelineX(lifelines[0].Id), SequenceGeometry.LifelineTop + 10));
        var end = new Vector2(view.LifelineX(lifelines[1].Id), view.RowCenter(row.Index));
        edges.MouseMove(end);
        edges.MouseUp(end);

        Assert.Single(Sequences.MessagesWithin(state.Model, empty.Fragment));
    }

    [Fact]
    public void ANewOperand_SplitsTheBranchAtTheClick_AndCanBeUndone()
    {
        var (state, diagram, _, m) = ThreeMessages();
        var alt = Wrap(state, diagram, YOf(state, diagram, m[0]), YOf(state, diagram, m[2]), InteractionOperator.Alt);
        var first = Sequences.Operands(state.Model, alt.Id).Single();
        var view = SequenceView.Of(diagram, state.Model);
        var click = YOf(state, diagram, m[0]) + 15f;

        var added = SequenceCommands.SplitOperand(state.Model, alt, first, view.ChildrenBelow(first.Id, click), "else");
        state.Stack.Execute(added.Command);

        Assert.Equal(new[] { first.Id, added.Operand.Id }, Sequences.Operands(state.Model, alt.Id).Select(o => o.Id));
        Assert.Equal(first.Id, m[0].OwnerId);
        Assert.All(new[] { m[1], m[2] }, x => Assert.Equal(added.Operand.Id, x.OwnerId));

        state.Stack.Undo();
        Assert.All(m, x => Assert.Equal(first.Id, x.OwnerId));
    }

    [Fact]
    public void MessagesCanGoBelowAnEmptyFrame()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var empty = SequenceCommands.AddEmptyFragment(state.Model, interaction.Id, InteractionOperator.Alt, null, m[2].Order + 1);
        state.Stack.Execute(empty.Command);
        var view = SequenceView.Of(diagram, state.Model);
        var below = view.RowTop(view.Timeline.FrameOf(empty.Fragment.Id)!.LastRow + 1) + 5f;

        var row = view.RowAtY(below);
        var (order, next) = view.Timeline.OrderAt(state.Model, row, m[0].Id);
        state.Stack.Execute(SequenceCommands.MoveMessageTo(state.Model, interaction.Id, m[0], order, next, interaction.Id)!);

        view = SequenceView.Of(diagram, state.Model);
        Assert.True(view.Timeline.RowOf(m[0].Id) > view.Timeline.FrameOf(empty.Fragment.Id)!.LastRow);
        Assert.True(view.Timeline.RowOf(m[2].Id) < view.Timeline.FrameOf(empty.Fragment.Id)!.FirstRow);
    }

    [Fact]
    public void ASyncCallDraggedBelowItsReply_TakesTheReplyAlong()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var a = m[0].Source;
        var b = m[0].Target;
        var sync = SequenceCommands.AddSyncCall(state.Model, diagram, interaction, a, b, "s", 0.25);
        state.Stack.Execute(sync.Command);
        var view = SequenceView.Of(diagram, state.Model);

        var (order, next) = view.Timeline.OrderAt(state.Model, view.Timeline.Count, sync.Call.Id);
        state.Stack.Execute(SequenceCommands.MoveMessageTo(state.Model, interaction.Id, sync.Call, order, next, interaction.Id)!);

        var ordered = Sequences.Messages(state.Model, interaction.Id);
        Assert.Equal(new[] { sync.Call.Id, sync.Reply.Id }, ordered.TakeLast(2).Select(x => x.Id));
    }

    [Fact]
    public void AFrame_CanBeDraggedWithItsContent_AndGrippedAtItsTab()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var loop = Wrap(state, diagram, YOf(state, diagram, m[0]), YOf(state, diagram, m[1]), InteractionOperator.Loop);
        var view = SequenceView.Of(diagram, state.Model);
        var (min, _) = view.FrameRect(view.Timeline.FrameOf(loop.Id)!);
        Assert.Equal(loop.Id, view.FrameGripAt(min + new Vector2(10, 8))!.Fragment.Id);

        state.Stack.Execute(SequenceCommands.MoveFragment(state.Model, view.Timeline, loop, view.Timeline.Count)!);

        Assert.Equal(new[] { m[2].Id, m[0].Id, m[1].Id }, Sequences.Messages(state.Model, interaction.Id).Select(x => x.Id));
        Assert.Equal(2, Sequences.MessagesWithin(state.Model, loop).Count());

        state.Stack.Undo();
        Assert.Equal(m.Select(x => x.Id), Sequences.Messages(state.Model, interaction.Id).Select(x => x.Id));
    }

    [Fact]
    public void TheBar_ReachesTheReplyOfTheLastBranch_AndCanBeStretchedByHand()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var (a, b) = (m[0].Source, m[0].Target);
        var sync = SequenceCommands.AddSyncCall(state.Model, diagram, interaction, a, b, "s", 10);
        state.Stack.Execute(sync.Command);
        var view = SequenceView.Of(diagram, state.Model);
        var alt = Wrap(state, diagram, YOf(state, diagram, sync.Reply), YOf(state, diagram, sync.Reply), InteractionOperator.Alt);
        var other = SequenceCommands.AddOperand(state.Model, alt, "else");
        state.Stack.Execute(other.Command);
        var second = SequenceCommands.AddMessage(state.Model, diagram, interaction, b, a, MessageKind.Reply, null, 20, other.Operand.Id);
        state.Stack.Execute(second.Command);

        view = SequenceView.Of(diagram, state.Model);
        var bar = view.ActivationBars().Single();
        Assert.Equal(YOf(state, diagram, second.Message), bar.Bottom);

        var grip = view.BarGripAt(new Vector2(view.LifelineX(b), bar.Bottom))!.Value;
        Assert.Equal(sync.Call.Id, grip.Call);
        state.Stack.Execute(SequenceCommands.SetBarOffset(sync.Call, 24f));
        Assert.Equal(bar.Bottom + 24f, SequenceView.Of(diagram, state.Model).ActivationBars().Single().Bottom);
    }

    [Fact]
    public void APinnedReply_MovesTogetherWithTheBarBottom()
    {
        var (state, diagram, interaction, m) = ThreeMessages();
        var sync = SequenceCommands.AddSyncCall(state.Model, diagram, interaction, m[0].Source, m[0].Target, "s", 10);
        state.Stack.Execute(sync.Command);
        state.Stack.Execute(SequenceCommands.SetReplyPinned(sync.Call, true));
        var view = SequenceView.Of(diagram, state.Model);
        var natural = view.BarOf(sync.Call.Id)!.Value.Bottom;

        state.Stack.Execute(state.MovePinnedReply(diagram, sync.Call.Id, natural + 30f)!);

        view = SequenceView.Of(diagram, state.Model);
        Assert.Equal(natural + 30f, view.BarOf(sync.Call.Id)!.Value.Bottom);
        Assert.Equal(natural + 30f, view.MessageRoute(sync.Reply)![0].Y);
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
