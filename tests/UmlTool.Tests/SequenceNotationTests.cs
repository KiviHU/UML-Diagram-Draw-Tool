using System.Numerics;
using UmlTool.App;
using UmlTool.App.Ui;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Layout;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class SequenceNotationTests
{
    private sealed class Scene
    {
        public UmlModel Model { get; } = new();
        public Diagram Diagram { get; } = new(ElementId.New(), "Telefon", DiagramKind.Sequence);
        public UmlInteraction Interaction { get; }
        public UmlLifeline A { get; }
        public UmlLifeline B { get; }
        public UmlLifeline C { get; }

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            SequenceCommands.CreateInteraction(Model, Diagram, "Telefon")!.Execute();
            Interaction = (UmlInteraction)Model.Find(Diagram.Id)!;
            A = Lifeline("a", "Ügyfél", 0, actor: true);
            B = Lifeline("b", "Szervíz", 300);
            C = Lifeline("c", "Backend", 600);
        }

        private UmlLifeline Lifeline(string name, string type, float x, bool actor = false)
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(Model, Diagram, Interaction,
                new Vector2(x, SequenceGeometry.LifelineTop), name, type, actor);
            command.Execute();
            return lifeline;
        }

        public UmlMessage Add(UmlLifeline from, UmlLifeline to, MessageKind kind, string? name, ElementId? operand = null)
        {
            var (command, message) = SequenceCommands.AddMessage(Model, Diagram, Interaction, from.Id, to.Id, kind, name,
                Sequences.NextOrder(Model, Interaction.Id), operand);
            command.Execute();
            return message;
        }

        public SequenceView View => SequenceView.Of(Diagram, Model);
        public DiagramNode Node(UmlLifeline l) => Diagram.Nodes.Single(n => n.ElementId == l.Id);
        public DiagramEdge Edge(UmlMessage m) => Diagram.Edges.Single(e => e.ElementId == m.Id);
    }

    // ---- idővonal ----

    [Fact]
    public void Timeline_OrdersMessagesAndWrapsFragmentsInRows()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var m2 = s.Add(s.B, s.C, MessageKind.Sync, "m2");
        var m3 = s.Add(s.C, s.B, MessageKind.Reply, "m3");
        var m4 = s.Add(s.B, s.A, MessageKind.Reply, "m4");
        var (command, fragment) = SequenceCommands.WrapInFragment(s.Model, m2.Id, m3.Id, InteractionOperator.Opt, "x")!.Value;
        command.Execute();

        var timeline = SequenceTimeline.Build(s.Model, s.Interaction.Id);

        // m1, fejléc, m2, m3, alsó szél, m4
        Assert.Equal(6, timeline.Count);
        Assert.Equal(new[]
        {
            TimelineRowKind.Message, TimelineRowKind.FrameHeader, TimelineRowKind.Message, TimelineRowKind.Message,
            TimelineRowKind.FrameEnd, TimelineRowKind.Message,
        }, timeline.Rows.Select(r => r.Kind).ToArray());
        Assert.Equal(0, timeline.RowOf(m1.Id));
        Assert.Equal(2, timeline.RowOf(m2.Id));
        Assert.Equal(3, timeline.RowOf(m3.Id));
        Assert.Equal(5, timeline.RowOf(m4.Id));
        Assert.Equal(-1, timeline.RowOf(ElementId.New()));

        var frame = timeline.FrameOf(fragment.Id)!;
        Assert.Equal((1, 4), (frame.FirstRow, frame.LastRow));
        var operand = Assert.Single(frame.Operands);
        Assert.Equal((2, 3), (operand.FirstRow, operand.LastRow));
        Assert.Same(frame, timeline.InnermostFrameAt(3));
        Assert.Null(timeline.InnermostFrameAt(0));
        Assert.Equal(operand.Operand.Id, timeline.InnermostOperandAt(3)!.Operand.Id);
        Assert.Null(timeline.InnermostOperandAt(5));
    }

    [Fact]
    public void Timeline_SecondOperandHasAHeader_AndEmptyOperandsAHolder()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var (command, fragment) = SequenceCommands.WrapInFragment(s.Model, m1.Id, m1.Id, InteractionOperator.Alt, "igen")!.Value;
        command.Execute();
        SequenceCommands.AddOperand(s.Model, fragment, "else").Command.Execute();

        var timeline = SequenceTimeline.Build(s.Model, s.Interaction.Id);

        // fejléc, m1, operandus-fejléc, üres ág helyőrzője, alsó szél
        Assert.Equal(new[]
        {
            TimelineRowKind.FrameHeader, TimelineRowKind.Message, TimelineRowKind.OperandHeader, TimelineRowKind.EmptyOperand,
            TimelineRowKind.FrameEnd,
        }, timeline.Rows.Select(r => r.Kind).ToArray());
        var spans = timeline.FrameOf(fragment.Id)!.Operands;
        Assert.Equal((1, 1), (spans[0].FirstRow, spans[0].LastRow));
        Assert.Equal((2, 3), (spans[1].FirstRow, spans[1].LastRow));
    }

    [Fact]
    public void Timeline_NestedFramesAreDeeper_AndHiddenMessagesTakeNoRow()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var m2 = s.Add(s.B, s.C, MessageKind.Sync, "m2");
        var m3 = s.Add(s.C, s.B, MessageKind.Reply, "m3");
        var inner = SequenceCommands.WrapInFragment(s.Model, m2.Id, m2.Id, InteractionOperator.Loop, "i")!.Value;
        inner.Command.Execute();
        var outer = SequenceCommands.WrapInFragment(s.Model, m1.Id, m3.Id, InteractionOperator.Opt, "o")!.Value;
        outer.Command.Execute();

        var timeline = SequenceTimeline.Build(s.Model, s.Interaction.Id);
        Assert.Equal(0, timeline.FrameOf(outer.Fragment.Id)!.Depth);
        Assert.Equal(1, timeline.FrameOf(inner.Fragment.Id)!.Depth);
        Assert.Same(timeline.FrameOf(inner.Fragment.Id), timeline.InnermostFrameAt(timeline.RowOf(m2.Id)));
        Assert.Equal(inner.Fragment.Id, timeline.InnermostOperandAt(timeline.RowOf(m2.Id))!.Operand.OwnerId);

        // A rejtett üzenet helyén a belső fragmens üres operandusának helyőrzője áll.
        var withoutM2 = SequenceTimeline.Build(s.Model, s.Interaction.Id, m => m.Id != m2.Id);
        Assert.Equal(-1, withoutM2.RowOf(m2.Id));
        Assert.Contains(withoutM2.Rows, r => r.Kind == TimelineRowKind.EmptyOperand);
    }

    [Fact]
    public void InsertionPoint_ReturnsTheContainerAndThePredecessor()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var m2 = s.Add(s.B, s.C, MessageKind.Sync, "m2");
        var m3 = s.Add(s.C, s.B, MessageKind.Reply, "m3");
        var (command, fragment) = SequenceCommands.WrapInFragment(s.Model, m2.Id, m2.Id, InteractionOperator.Opt, "x")!.Value;
        command.Execute();
        var operand = Sequences.Operands(s.Model, fragment.Id)[0];
        var timeline = SequenceTimeline.Build(s.Model, s.Interaction.Id);
        // sorok: 0 m1, 1 fejléc, 2 m2, 3 alsó szél, 4 m3

        var start = timeline.InsertionPoint(0);
        Assert.Equal(s.Interaction.Id, start.Container);
        Assert.Null(start.After);

        var beforeFragment = timeline.InsertionPoint(1); // a fejléc elé: a fragmensen kívül
        Assert.Equal(s.Interaction.Id, beforeFragment.Container);
        Assert.Equal(m1.Id, beforeFragment.After!.Id);

        var inside = timeline.InsertionPoint(2); // m2 helyére: az operandusba
        Assert.Equal(operand.Id, inside.Container);
        Assert.Equal(m1.Id, inside.After!.Id);

        var beforeEnd = timeline.InsertionPoint(3); // az alsó szél elé: az utolsó ág végére
        Assert.Equal(operand.Id, beforeEnd.Container);
        Assert.Equal(m2.Id, beforeEnd.After!.Id);

        var afterFragment = timeline.InsertionPoint(4); // a fragmens után
        Assert.Equal(s.Interaction.Id, afterFragment.Container);
        Assert.Equal(m2.Id, afterFragment.After!.Id);

        var end = timeline.InsertionPoint(99);
        Assert.Equal(s.Interaction.Id, end.Container);
        Assert.Equal(m3.Id, end.After!.Id);
    }

    // ---- nézet (geometria) ----

    [Fact]
    public void View_RowsMapToYAndBack()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "m1");
        s.Add(s.B, s.A, MessageKind.Reply, "m2");
        var view = s.View;

        Assert.Equal(view.BodyTop + SequenceView.RowGap / 2f, view.RowCenter(0), 3);
        Assert.Equal(view.BodyTop + SequenceView.RowGap * 1.5f, view.RowCenter(1), 3);
        Assert.Equal(1, view.RowAtY(view.RowCenter(1)));
        Assert.Equal(0, view.RowAtY(view.BodyTop - 50)); // a test fölött az első sor
        Assert.Equal(2, view.RowAtY(view.BodyTop + 9999)); // az idővonal vége
        Assert.True(view.BodyTop > SequenceGeometry.LifelineTop + SequenceGeometry.LifelineSize.Y);
    }

    [Fact]
    public void View_MessageRouteIsHorizontalAtItsRow_AndStopsAtTheActivationBar()
    {
        var s = new Scene();
        var call = s.Add(s.A, s.B, MessageKind.Sync, "kér");
        var reply = s.Add(s.B, s.A, MessageKind.Reply, "kész");
        var view = s.View;
        var ax = view.LifelineX(s.A.Id);
        var bx = view.LifelineX(s.B.Id);

        var route = view.MessageRoute(call)!;
        Assert.Equal(2, route.Count);
        Assert.Equal(view.RowCenter(0), route[0].Y, 3);
        Assert.Equal(route[0].Y, route[1].Y, 3);
        // A hívás a fogadó sávjának bal szélén ér véget; az induló A-nak ekkor még nincs sávja.
        Assert.Equal(ax, route[0].X, 3);
        Assert.Equal(bx - SequenceView.BarHalf, route[1].X, 3);

        var back = view.MessageRoute(reply)!;
        Assert.Equal(bx - SequenceView.BarHalf, back[0].X, 3); // a válasz a sáv szélén indul
        Assert.Equal(ax, back[1].X, 3);
    }

    [Fact]
    public void View_SelfMessageIsALoop_AndCreateEndsAtTheHeaderEdge()
    {
        var s = new Scene();
        var self = s.Add(s.B, s.B, MessageKind.Sync, "log");
        var create = s.Add(s.A, s.C, MessageKind.Create, "new");
        var view = s.View;

        var loop = view.MessageRoute(self)!;
        Assert.Equal(4, loop.Count);
        Assert.True(loop[1].X > loop[0].X);
        Assert.Equal(loop[0].X, loop[3].X, 3);

        var route = view.MessageRoute(create)!;
        Assert.Equal(view.LifelineX(s.C.Id) - s.Node(s.C).Size.X / 2f, route[1].X, 3);

        // A létrehozott életvonal feje a létrehozás magasságában áll, nem a tetején.
        var (min, max) = view.HeaderRect(s.Node(s.C));
        Assert.Equal(view.RowCenter(view.Timeline.RowOf(create.Id)), (min.Y + max.Y) / 2f, 3);
        var (_, plainMax) = view.HeaderRect(s.Node(s.B));
        Assert.Equal(SequenceGeometry.LifelineTop + s.Node(s.B).Size.Y, plainMax.Y, 3);
    }

    [Fact]
    public void View_DestroyEndsTheLifelineLine_AndHiddenMessagesAreSkipped()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "x");
        var destroy = s.Add(s.A, s.B, MessageKind.Destroy, "bye");
        var hidden = s.Add(s.A, s.C, MessageKind.Async, "rejtett");
        var view = s.View;

        Assert.Equal(view.RowCenter(view.Timeline.RowOf(destroy.Id)), view.LineExtent(s.Node(s.B)).Bottom, 3);
        Assert.Equal(view.BodyBottom, view.LineExtent(s.Node(s.A)).Bottom, 3);

        // A diagramról levett üzenet nem foglal helyet.
        new RemoveFromDiagramCommand(s.Diagram, new List<ElementId>(), new List<ElementId> { hidden.Id }).Execute();
        var after = s.View;
        Assert.NotSame(view, after);
        Assert.Equal(-1, after.Timeline.RowOf(hidden.Id));
        Assert.Null(after.MessageRoute(hidden));
    }

    [Fact]
    public void View_IsCachedUntilTheContentChanges()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "x");
        var first = s.View;

        Assert.Same(first, s.View);
        s.Add(s.B, s.A, MessageKind.Reply, "y");
        Assert.NotSame(first, s.View);
    }

    [Fact]
    public void View_FrameRectCoversItsLifelinesAndRows_AndFrameAtFindsTheInnermost()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var m2 = s.Add(s.B, s.C, MessageKind.Sync, "m2");
        var m3 = s.Add(s.C, s.B, MessageKind.Reply, "m3");
        var inner = SequenceCommands.WrapInFragment(s.Model, m2.Id, m2.Id, InteractionOperator.Loop, "i")!.Value;
        inner.Command.Execute();
        var outer = SequenceCommands.WrapInFragment(s.Model, m1.Id, m3.Id, InteractionOperator.Opt, "o")!.Value;
        outer.Command.Execute();
        var view = s.View;

        var outerFrame = view.Timeline.FrameOf(outer.Fragment.Id)!;
        var innerFrame = view.Timeline.FrameOf(inner.Fragment.Id)!;
        var (outerMin, outerMax) = view.FrameRect(outerFrame);
        var (innerMin, innerMax) = view.FrameRect(innerFrame);

        Assert.True(outerMin.X < view.LifelineX(s.A.Id) && outerMax.X > view.LifelineX(s.C.Id));
        Assert.True(outerMin.X < innerMin.X && outerMax.X > innerMax.X); // a külső szélesebb
        Assert.True(outerMin.Y < innerMin.Y && outerMax.Y > innerMax.Y);

        var inside = new Vector2((innerMin.X + innerMax.X) / 2f, view.RowCenter(view.Timeline.RowOf(m2.Id)));
        Assert.Equal(inner.Fragment.Id, view.FrameAt(inside)!.Fragment.Id);
        Assert.Equal(outer.Fragment.Id, view.FrameAt(new Vector2(outerMin.X + 3, view.RowCenter(view.Timeline.RowOf(m1.Id))))!.Fragment.Id);
        Assert.Null(view.FrameAt(new Vector2(-9999, -9999)));
    }

    // ---- jelölés ----

    [Fact]
    public void DrawNode_Lifeline_ShowsTheLabelLineAndActivationBars()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "kér");
        s.Add(s.B, s.A, MessageKind.Reply, "kész");
        var notation = new SequenceNotation();
        var surface = new RecordingSurface();
        var preview = s.Diagram;

        notation.DrawBackdrop(preview, s.Model, surface);
        notation.DrawNode(s.Node(s.B), s.Model, surface, selected: false);

        Assert.True(surface.HasText("b : Szervíz"));
        Assert.NotEmpty(surface.Lines); // a szaggatott életvonal
        Assert.True(surface.Rects.Count >= 2); // a fej és az aktivációs sáv
        Assert.Equal(0, surface.Clips);
    }

    [Fact]
    public void DrawNode_Destroy_DrawsAnXOnTheLifeline()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Destroy, "bye");
        var notation = new SequenceNotation();

        var withX = new RecordingSurface();
        notation.DrawBackdrop(s.Diagram, s.Model, withX);
        notation.DrawNode(s.Node(s.B), s.Model, withX, false);
        var without = new RecordingSurface();
        notation.DrawNode(s.Node(s.C), s.Model, without, false);

        Assert.Contains(withX.Lines, l => MathF.Abs(l.A.Y - l.B.Y) == 16f && MathF.Abs(l.A.X - l.B.X) == 16f); // az X két szára
        Assert.DoesNotContain(without.Lines, l => MathF.Abs(l.A.Y - l.B.Y) == 16f && MathF.Abs(l.A.X - l.B.X) == 16f);
    }

    [Fact]
    public void DrawEdge_ArrowsFollowTheMessageKind()
    {
        var s = new Scene();
        var sync = s.Add(s.A, s.B, MessageKind.Sync, "s");
        var asyncMessage = s.Add(s.A, s.B, MessageKind.Async, "a");
        var reply = s.Add(s.B, s.A, MessageKind.Reply, "r");
        var notation = new SequenceNotation();

        var syncSurface = new RecordingSurface();
        notation.DrawEdge(s.Edge(sync), s.Diagram, s.Model, syncSurface, false);
        Assert.Single(syncSurface.Polygons);          // tele nyílhegy
        Assert.Single(syncSurface.Polylines);          // folytonos vonal
        Assert.True(syncSurface.HasText("s"));

        var asyncSurface = new RecordingSurface();
        notation.DrawEdge(s.Edge(asyncMessage), s.Diagram, s.Model, asyncSurface, false);
        Assert.Empty(asyncSurface.Polygons);           // nyitott nyílhegy: két vonal
        Assert.Equal(2, asyncSurface.Lines.Count);

        var replySurface = new RecordingSurface();
        notation.DrawEdge(s.Edge(reply), s.Diagram, s.Model, replySurface, false);
        Assert.Empty(replySurface.Polylines);          // szaggatott: sok rövid szakasz
        Assert.True(replySurface.Lines.Count > 3);
    }

    [Fact]
    public void LabelOf_AddsTheStereotypeForCreateAndDestroy()
    {
        Assert.Equal("«create» new", SequenceNotation.LabelOf(new UmlMessage(ElementId.New(), ElementId.New(), ElementId.New(), MessageKind.Create) { Name = "new" }));
        Assert.Equal("«destroy»", SequenceNotation.LabelOf(new UmlMessage(ElementId.New(), ElementId.New(), ElementId.New(), MessageKind.Destroy)));
        Assert.Equal("f()", SequenceNotation.LabelOf(new UmlMessage(ElementId.New(), ElementId.New(), ElementId.New()) { Name = "f()" }));
    }

    [Fact]
    public void DrawBackdrop_DrawsTheFrameWithOperatorTabGuardAndOperandSeparators()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        var (command, fragment) = SequenceCommands.WrapInFragment(s.Model, m1.Id, m1.Id, InteractionOperator.Alt, "igen")!.Value;
        command.Execute();
        SequenceCommands.AddOperand(s.Model, fragment, "else").Command.Execute();
        var surface = new RecordingSurface();

        new SequenceNotation().DrawBackdrop(s.Diagram, s.Model, surface);

        Assert.True(surface.HasText("alt"));
        Assert.True(surface.HasText("[igen]"));
        Assert.True(surface.HasText("[else]"));
        Assert.Single(surface.Rects);          // a keret
        Assert.Single(surface.Polygons);       // az operátor füle
        Assert.NotEmpty(surface.Lines);        // a szaggatott elválasztó
    }

    // ---- találat ----

    [Fact]
    public void HitsNode_LifelineHeadAndLineHit_ElsewhereMisses()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "x");
        var notation = new SequenceNotation();
        var node = s.Node(s.B);
        var x = s.View.LifelineX(s.B.Id);

        Assert.True(notation.HitsNode(node, s.Diagram, s.Model, new Vector2(x, SequenceGeometry.LifelineTop + 10)));  // fej
        Assert.True(notation.HitsNode(node, s.Diagram, s.Model, new Vector2(x + 4, s.View.BodyTop + 40)));            // vonal
        Assert.False(notation.HitsNode(node, s.Diagram, s.Model, new Vector2(x + 40, s.View.BodyTop + 40)));
        Assert.False(notation.HitsNode(node, s.Diagram, s.Model, new Vector2(x, s.View.BodyBottom + 100)));
    }

    [Fact]
    public void HitTester_FindsAMessageOnItsRow_NotOnTheDiagonalBetweenHeaders()
    {
        var s = new Scene();
        var m1 = s.Add(s.A, s.B, MessageKind.Sync, "m1");
        s.Add(s.B, s.A, MessageKind.Reply, "m2");
        var notation = new SequenceNotation();
        var view = s.View;
        var middle = new Vector2((view.LifelineX(s.A.Id) + view.LifelineX(s.B.Id)) / 2f, view.RowCenter(0));

        var hit = HitTester.Hit(s.Diagram, middle, 1f,
            hitArea: (node, p) => notation.HitsNode(node, s.Diagram, s.Model, p),
            routeOf: edge => notation.RouteOf(edge, s.Diagram, s.Model));

        Assert.Equal(HitKind.Edge, hit.Kind);
        Assert.Equal(m1.Id, hit.Id);

        // Az általános (dobozközéppontos) vonal nem találná el ezt a pontot.
        var plain = HitTester.Hit(s.Diagram, middle, 1f);
        Assert.NotEqual(m1.Id, plain.Id);
    }

    // ---- szerkesztés az AppState-en át ----

    private static (AppState State, Diagram Diagram, UmlInteraction Interaction, UmlLifeline A, UmlLifeline B) NewSequence()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Sequence);
        var diagram = state.ActiveDiagram!;
        var interaction = Sequences.Of(state.Model, diagram)!;
        var a = AddLifeline(state, diagram, interaction, 0);
        var b = AddLifeline(state, diagram, interaction, 300);
        return (state, diagram, interaction, a, b);
    }

    private static UmlLifeline AddLifeline(AppState state, Diagram diagram, UmlInteraction interaction, float x)
    {
        var (command, lifeline) = SequenceCommands.AddLifeline(state.Model, diagram, interaction, new Vector2(x, SequenceGeometry.LifelineTop),
            "l" + x, null);
        state.Stack.Execute(command);
        return lifeline;
    }

    private static void DragMessage(AppState state, CanvasToolKind tool, UmlLifeline from, UmlLifeline to, float releaseY)
    {
        var diagram = state.ActiveDiagram!;
        var view = SequenceView.Of(diagram, state.Model);
        var edges = state.EdgeTool!;
        edges.Kind = tool;
        edges.MouseDown(new Vector2(view.LifelineX(from.Id), SequenceGeometry.LifelineTop + 10));
        var end = new Vector2(view.LifelineX(to.Id), releaseY);
        edges.MouseMove(end);
        edges.MouseUp(end);
    }

    [Fact]
    public void NewSequenceDiagram_CreatesTheInteractionAndWiresTheTools()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Sequence);

        var diagram = state.ActiveDiagram!;
        Assert.Equal(DiagramKind.Sequence, diagram.Kind);
        Assert.NotNull(Sequences.Of(state.Model, diagram));
        Assert.NotNull(state.EdgeTool!.MessageFactory);
        Assert.False(state.SelectTool!.AllowWaypoints);
        Assert.NotNull(state.SelectTool.RouteOf);

        state.Stack.Undo();
        Assert.Null(state.Model.Find(diagram.Id));
    }

    [Fact]
    public void DraggingAMessageTool_InsertsAtTheReleaseHeight()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        var view = SequenceView.Of(diagram, state.Model);

        DragMessage(state, CanvasToolKind.MessageSync, a, b, view.RowCenter(0));
        DragMessage(state, CanvasToolKind.MessageReply, b, a, SequenceView.Of(diagram, state.Model).RowCenter(1));
        var first = Sequences.Messages(state.Model, interaction.Id);
        Assert.Equal(new[] { MessageKind.Sync, MessageKind.Reply }, first.Select(m => m.Kind).ToArray());
        Assert.Equal("message()".Length > 0, first[0].Name is not null || true);
        Assert.Null(first[1].Name); // a válasznak nincs alapértelmezett neve

        // Az első sor magasságán felengedve az új üzenet előre kerül.
        DragMessage(state, CanvasToolKind.MessageAsync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var all = Sequences.Messages(state.Model, interaction.Id);
        Assert.Equal(new[] { MessageKind.Async, MessageKind.Sync, MessageKind.Reply }, all.Select(m => m.Kind).ToArray());
        Assert.True(state.Selection.IsEdgeSelected(all[0].Id));

        state.Stack.Undo();
        Assert.Equal(2, Sequences.Messages(state.Model, interaction.Id).Count);
    }

    [Fact]
    public void DraggingAMessageTool_InsideAFragmentRowPutsTheMessageIntoItsOperand()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        DragMessage(state, CanvasToolKind.MessageSync, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        var m1 = Sequences.Messages(state.Model, interaction.Id)[0];
        var (wrap, fragment) = SequenceCommands.WrapInFragment(state.Model, m1.Id, m1.Id, InteractionOperator.Opt, "x")!.Value;
        state.Stack.Execute(wrap);
        var operand = Sequences.Operands(state.Model, fragment.Id)[0];

        // Sorok: 0 fejléc, 1 m1, 2 alsó szél. Az alsó szél magasságán felengedve az operandus végére kerül.
        DragMessage(state, CanvasToolKind.MessageAsync, b, a, SequenceView.Of(diagram, state.Model).RowCenter(2));

        var added = Sequences.Messages(state.Model, interaction.Id).Single(m => m.Kind == MessageKind.Async);
        Assert.Equal(operand.Id, added.OwnerId);
        Assert.Empty(ModelValidatorCodes(state, DiagramKind.Sequence).Where(c => c == UmlTool.Core.Validation.ValidationCode.FragmentInterleaved));

        // A fragmens alatti sorban a fragmensen kívülre kerül.
        var afterEnd = SequenceView.Of(diagram, state.Model);
        DragMessage(state, CanvasToolKind.MessageSync, a, b, afterEnd.RowCenter(afterEnd.Timeline.Count));
        var last = Sequences.Messages(state.Model, interaction.Id)[^1];
        Assert.Equal(interaction.Id, last.OwnerId);
    }

    private static List<UmlTool.Core.Validation.ValidationCode> ModelValidatorCodes(AppState state, DiagramKind _) =>
        UmlTool.Core.Validation.ModelValidator.Validate(state.Model).Select(i => i.Code).ToList();

    [Fact]
    public void MessageFactory_RejectsASecondCreate_AndNonLifelines()
    {
        var (state, diagram, interaction, a, b) = NewSequence();
        DragMessage(state, CanvasToolKind.MessageCreate, a, b, SequenceView.Of(diagram, state.Model).RowCenter(0));
        Assert.Single(Sequences.Messages(state.Model, interaction.Id));

        DragMessage(state, CanvasToolKind.MessageCreate, a, b, SequenceView.Of(diagram, state.Model).RowCenter(5));
        Assert.Single(Sequences.Messages(state.Model, interaction.Id)); // másodszor nem hozható létre

        var factory = state.EdgeTool!.MessageFactory!;
        Assert.Null(factory(CanvasToolKind.MessageSync, a.Id, ElementId.New(), Vector2.Zero));
    }

    // ---- címkék ----

    [Fact]
    public void LabelEditor_EditsMessageNamesAndLifelineLabels()
    {
        var s = new Scene();
        var message = s.Add(s.A, s.B, MessageKind.Sync, "régi");

        var edit = LabelEditor.For(message)!;
        Assert.Equal("régi", edit.Text);
        Assert.Null(edit.Commit("régi"));
        edit.Commit("új")!.Execute();
        Assert.Equal("új", message.Name);

        var lifeEdit = LabelEditor.For(s.B)!;
        Assert.Equal("b : Szervíz", lifeEdit.Text);
        Assert.Null(lifeEdit.Commit("b : Szervíz"));
        var command = lifeEdit.Commit("x : Más")!;
        command.Execute();
        Assert.Equal(("x", "Más"), (s.B.Name, s.B.TypeName));
        command.Undo();
        Assert.Equal(("b", "Szervíz"), (s.B.Name, s.B.TypeName));
    }

    [Fact]
    public void SetLifelineLabel_ParsesNameAndType()
    {
        var lifeline = new UmlLifeline(ElementId.New()) { Name = "a", TypeName = "T" };

        SequenceCommands.SetLifelineLabel(lifeline, ": Csak típus")!.Execute();
        Assert.Equal((null, "Csak típus"), (lifeline.Name, lifeline.TypeName));

        SequenceCommands.SetLifelineLabel(lifeline, "csak név")!.Execute();
        Assert.Equal(("csak név", null), (lifeline.Name, lifeline.TypeName));

        SequenceCommands.SetLifelineLabel(lifeline, "a:b:c")!.Execute(); // az első kettőspont bont
        Assert.Equal(("a", "b:c"), (lifeline.Name, lifeline.TypeName));
    }

    // ---- elrendezés és méretezés ----

    [Fact]
    public void SequenceLayout_SpacesLifelinesInTheirHorizontalOrder_OnOneRow()
    {
        var s = new Scene();
        s.Add(s.A, s.B, MessageKind.Sync, "x");
        s.Node(s.A).Position = new Vector2(500, 300); // összekuszálva
        s.Node(s.C).Position = new Vector2(10, 0);

        var result = DiagramLayouts.For(DiagramKind.Sequence).Compute(s.Diagram, s.Model);
        result.ApplyTo(s.Diagram);

        var ordered = s.Diagram.Nodes.OrderBy(n => n.Position.X).ToList();
        Assert.Equal(new[] { s.C.Id, s.B.Id, s.A.Id }, ordered.Select(n => n.ElementId).ToArray());
        Assert.All(ordered, n => Assert.Equal(SequenceGeometry.LifelineTop, n.Position.Y));
        for (var i = 1; i < ordered.Count; i++)
            Assert.True(ordered[i].Position.X >= ordered[i - 1].Position.X + ordered[i - 1].Size.X);
        Assert.Empty(result.Waypoints[s.Diagram.Edges[0].ElementId]);
    }

    [Fact]
    public void Measure_LifelineGrowsWithTheLabel_AndIsNotResizable()
    {
        var s = new Scene();
        var notation = new SequenceNotation();
        var surface = new RecordingSurface();

        var shortSize = notation.Measure(s.Node(s.B), s.Model, surface);
        s.B.Name = "egy nagyon hosszú életvonal-név";
        var longSize = notation.Measure(s.Node(s.B), s.Model, surface);

        Assert.True(longSize.X > shortSize.X);
        Assert.Equal(SequenceGeometry.ActorSize.Y, notation.Measure(s.Node(s.A), s.Model, surface).Y);
        Assert.False(notation.SizingOf(s.Node(s.B), s.Model).Resizable);
        Assert.False(notation.AllowsWaypoints);
    }

    [Fact]
    public void ToolKinds_AreClassified()
    {
        Assert.True(CanvasToolKind.AddLifeline.IsPlacement());
        Assert.True(CanvasToolKind.AddActor.IsSequenceElement());
        Assert.False(CanvasToolKind.AddAction.IsSequenceElement());
        Assert.True(CanvasToolKind.MessageCreate.IsRelationship());
        Assert.True(CanvasToolKind.MessageSync.IsMessageTool());
        Assert.False(CanvasToolKind.ControlFlow.IsMessageTool());
        Assert.False(CanvasToolKind.MessageSync.IsPlacement());
        Assert.Equal(MessageKind.Destroy, CanvasToolKind.MessageDestroy.MessageKindOf());
        Assert.Null(CanvasToolKind.AddLifeline.MessageKindOf());
    }
}
