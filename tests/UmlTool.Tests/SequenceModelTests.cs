using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Persistence;
using Xunit;

namespace UmlTool.Tests;

public class SequenceModelTests
{
    private sealed class Scene
    {
        public UmlModel Model { get; } = new();
        public Diagram Diagram { get; } = new(ElementId.New(), "Telefon", DiagramKind.Sequence);
        public UmlInteraction Interaction { get; }
        public UmlLifeline Caller { get; }
        public UmlLifeline Service { get; }
        public UmlLifeline Backend { get; }

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            SequenceCommands.CreateInteraction(Model, Diagram, "Telefon")!.Execute();
            Interaction = (UmlInteraction)Model.Find(Diagram.Id)!;
            Caller = Lifeline("hívó", "Ügyfél", actor: true, x: 0);
            Service = Lifeline("szervíz", "Szervíz", actor: false, x: 200);
            Backend = Lifeline("szerver", "Backend", actor: false, x: 400);
        }

        private UmlLifeline Lifeline(string name, string type, bool actor, float x)
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(Model, Diagram, Interaction, new Vector2(x, SequenceGeometry.LifelineTop),
                name, type, actor);
            command.Execute();
            return lifeline;
        }

        /// <summary>Üzenet az interakció végére.</summary>
        public UmlMessage Add(UmlLifeline from, UmlLifeline to, MessageKind kind, string? name, ElementId? operand = null)
        {
            var (command, message) = SequenceCommands.AddMessage(Model, Diagram, Interaction, from.Id, to.Id, kind, name,
                Sequences.NextOrder(Model, Interaction.Id), operand);
            command.Execute();
            return message;
        }

        public List<string?> Names() => Sequences.Messages(Model, Interaction.Id).Select(m => m.Name).ToList();
    }

    // ---- életvonalak ----

    [Fact]
    public void CreateInteraction_OnlyOnceAndOnlyForSequenceDiagrams()
    {
        var model = new UmlModel();
        var sequence = new Diagram(ElementId.New(), "s", DiagramKind.Sequence);
        var activity = new Diagram(ElementId.New(), "a", DiagramKind.Activity);

        Assert.Null(SequenceCommands.CreateInteraction(model, activity, "x"));
        var create = SequenceCommands.CreateInteraction(model, sequence, "s");
        Assert.NotNull(create);
        create!.Execute();
        Assert.Null(SequenceCommands.CreateInteraction(model, sequence, "s"));
        Assert.NotNull(Sequences.Of(model, sequence));
        Assert.Null(Sequences.Of(model, activity));
    }

    [Fact]
    public void AddLifeline_CreatesElementAndHeaderNode_AndUndoes()
    {
        var scene = new Scene();

        Assert.Equal(3, scene.Diagram.Nodes.Count);
        var node = scene.Diagram.Nodes.Single(n => n.ElementId == scene.Caller.Id);
        Assert.Equal(SequenceGeometry.ActorSize, node.Size);
        Assert.Equal(SequenceGeometry.LifelineSize, scene.Diagram.Nodes.Single(n => n.ElementId == scene.Service.Id).Size);
        Assert.Equal(scene.Interaction.Id, scene.Service.OwnerId);

        var (command, extra) = SequenceCommands.AddLifeline(scene.Model, scene.Diagram, scene.Interaction, Vector2.Zero);
        command.Execute();
        Assert.Equal(4, scene.Diagram.Nodes.Count);
        command.Undo();
        Assert.Equal(3, scene.Diagram.Nodes.Count);
        Assert.Null(scene.Model.Find(extra.Id));
    }

    [Fact]
    public void LifelineLabel_JoinsNameAndType()
    {
        Assert.Equal("a : Ügyfél", SequenceCommands.LifelineLabel(new UmlLifeline(ElementId.New()) { Name = "a", TypeName = "Ügyfél" }));
        Assert.Equal(" : Ügyfél", SequenceCommands.LifelineLabel(new UmlLifeline(ElementId.New()) { TypeName = "Ügyfél" }));
        Assert.Equal("a", SequenceCommands.LifelineLabel(new UmlLifeline(ElementId.New()) { Name = "a" }));
        Assert.Equal("", SequenceCommands.LifelineLabel(new UmlLifeline(ElementId.New())));
    }

    // ---- üzenetek ----

    [Fact]
    public void CheckMessage_RejectsNonLifelinesSelfCreateAndSecondCreate()
    {
        var scene = new Scene();
        var id = scene.Interaction.Id;

        Assert.Equal(MessageIssue.None, SequenceCommands.CheckMessage(scene.Model, id, scene.Caller.Id, scene.Service.Id, MessageKind.Sync));
        Assert.Equal(MessageIssue.None, SequenceCommands.CheckMessage(scene.Model, id, scene.Service.Id, scene.Service.Id, MessageKind.Sync)); // belső hívás
        Assert.Equal(MessageIssue.NotALifeline, SequenceCommands.CheckMessage(scene.Model, id, scene.Caller.Id, ElementId.New(), MessageKind.Sync));
        Assert.Equal(MessageIssue.NotALifeline, SequenceCommands.CheckMessage(scene.Model, id, scene.Caller.Id, id, MessageKind.Sync));
        Assert.Equal(MessageIssue.CreateToSelf, SequenceCommands.CheckMessage(scene.Model, id, scene.Service.Id, scene.Service.Id, MessageKind.Create));

        scene.Add(scene.Caller, scene.Service, MessageKind.Create, "new");
        Assert.Equal(MessageIssue.AlreadyCreated,
            SequenceCommands.CheckMessage(scene.Model, id, scene.Backend.Id, scene.Service.Id, MessageKind.Create));
    }

    [Fact]
    public void AddMessage_ThrowsForInvalidMessage_AndAddsEdgeForValid()
    {
        var scene = new Scene();
        Assert.Throws<InvalidOperationException>(() => SequenceCommands.AddMessage(scene.Model, scene.Diagram, scene.Interaction,
            scene.Caller.Id, ElementId.New(), MessageKind.Sync, "x", 1));

        var message = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "  kérés  ");
        Assert.Equal("kérés", message.Name);
        Assert.Equal(scene.Interaction.Id, message.OwnerId);
        Assert.Single(scene.Diagram.Edges);
        Assert.Equal(message.Id, scene.Diagram.Edges[0].ElementId);
    }

    [Fact]
    public void InsertedMessage_GetsAnOrderBetweenItsNeighbours_WithoutRenumbering()
    {
        var scene = new Scene();
        var first = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "elso");
        var last = scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "utolso");
        var firstOrder = first.Order;
        var lastOrder = last.Order;

        var middleOrder = Sequences.OrderAfter(scene.Model, scene.Interaction.Id, first.Id);
        var (command, middle) = SequenceCommands.AddMessage(scene.Model, scene.Diagram, scene.Interaction,
            scene.Caller.Id, scene.Backend.Id, MessageKind.Async, "kozep", middleOrder);
        command.Execute();

        Assert.Equal(new[] { "elso", "kozep", "utolso" }, scene.Names());
        Assert.Equal(firstOrder, first.Order);
        Assert.Equal(lastOrder, last.Order);

        // Az elejére is be lehet szúrni, és a végére is.
        var head = Sequences.OrderAfter(scene.Model, scene.Interaction.Id, null);
        Assert.True(head < firstOrder);
        Assert.True(Sequences.NextOrder(scene.Model, scene.Interaction.Id) > lastOrder);

        command.Undo();
        Assert.Equal(new[] { "elso", "utolso" }, scene.Names());
        Assert.NotNull(middle);
    }

    [Fact]
    public void MoveMessage_ChangesTheOrderAndTheContainer_AndUndoes()
    {
        var scene = new Scene();
        var a = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "a");
        var b = scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "b");
        var c = scene.Add(scene.Backend, scene.Service, MessageKind.Reply, "c");

        var move = SequenceCommands.MoveMessage(a, c.Order + 1, scene.Interaction.Id);
        move.Execute();
        Assert.Equal(new[] { "b", "c", "a" }, scene.Names());

        move.Undo();
        Assert.Equal(new[] { "a", "b", "c" }, scene.Names());
        Assert.NotNull(b);
    }

    [Fact]
    public void SetCommands_ChangeAndRestoreValues()
    {
        var scene = new Scene();
        var message = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "a");

        var rename = SequenceCommands.SetMessageName(message, "  b  ");
        rename.Execute();
        Assert.Equal("b", message.Name);
        rename.Undo();
        Assert.Equal("a", message.Name);

        var kind = SequenceCommands.SetMessageKind(message, MessageKind.Async);
        kind.Execute();
        Assert.Equal(MessageKind.Async, message.Kind);
        kind.Undo();
        Assert.Equal(MessageKind.Sync, message.Kind);

        SequenceCommands.SetLifelineType(scene.Service, " Más ").Execute();
        Assert.Equal("Más", scene.Service.TypeName);
        SequenceCommands.SetLifelineActor(scene.Service, true).Execute();
        Assert.True(scene.Service.IsActor);
    }

    // ---- aktivációk és élettartam ----

    [Fact]
    public void Activations_NestedCallsPairWithTheirReplies()
    {
        var scene = new Scene();
        var call1 = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "kér");
        var call2 = scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "token");
        var reply2 = scene.Add(scene.Backend, scene.Service, MessageKind.Reply, "tok");
        scene.Add(scene.Service, scene.Backend, MessageKind.Async, "log");
        var reply1 = scene.Add(scene.Service, scene.Caller, MessageKind.Reply, "kész");

        var activations = Sequences.Activations(scene.Model, scene.Interaction.Id);

        Assert.Equal(2, activations.Count); // az aszinkron hívás nem nyit sávot
        var outer = activations.Single(a => a.Lifeline == scene.Service.Id);
        Assert.Equal(call1.Order, outer.Start);
        Assert.Equal(reply1.Order, outer.End);
        Assert.Equal(reply1.Id, outer.EndMessage);
        var inner = activations.Single(a => a.Lifeline == scene.Backend.Id);
        Assert.Equal(call2.Order, inner.Start);
        Assert.Equal(reply2.Order, inner.End);
    }

    [Fact]
    public void Activations_CallWithoutReplyRunsToTheEnd()
    {
        var scene = new Scene();
        scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "kér");
        var last = scene.Add(scene.Service, scene.Backend, MessageKind.Async, "log");

        var activation = Assert.Single(Sequences.Activations(scene.Model, scene.Interaction.Id));
        Assert.Equal(last.Order, activation.End);
        Assert.Null(activation.EndMessage);
    }

    [Fact]
    public void SpanOf_ReportsCreateAndDestroy()
    {
        var scene = new Scene();
        var create = scene.Add(scene.Caller, scene.Service, MessageKind.Create, "new");
        scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "x");
        var destroy = scene.Add(scene.Caller, scene.Service, MessageKind.Destroy, "delete");

        var span = Sequences.SpanOf(scene.Model, scene.Interaction.Id, scene.Service.Id);
        Assert.Equal(create.Order, span.CreatedAt);
        Assert.Equal(destroy.Order, span.DestroyedAt);
        Assert.Equal(new LifelineSpan(null, null), Sequences.SpanOf(scene.Model, scene.Interaction.Id, scene.Caller.Id));
    }

    // ---- kombinált fragmensek ----

    private static (Scene Scene, UmlMessage A, UmlMessage B, UmlMessage C, UmlMessage D) FourMessages()
    {
        var scene = new Scene();
        var a = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "a");
        var b = scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "b");
        var c = scene.Add(scene.Backend, scene.Service, MessageKind.Reply, "c");
        var d = scene.Add(scene.Service, scene.Caller, MessageKind.Reply, "d");
        return (scene, a, b, c, d);
    }

    [Fact]
    public void WrapInFragment_MovesTheRangeIntoANewOperand_AndUndoes()
    {
        var (scene, a, b, c, d) = FourMessages();

        var (command, fragment) = SequenceCommands.WrapInFragment(scene.Model, b.Id, c.Id, InteractionOperator.Opt, " ha kell ")!.Value;
        command.Execute();

        var operand = Assert.Single(Sequences.Operands(scene.Model, fragment.Id));
        Assert.Equal("ha kell", operand.Guard);
        Assert.Equal(operand.Id, b.OwnerId);
        Assert.Equal(operand.Id, c.OwnerId);
        Assert.Equal(scene.Interaction.Id, a.OwnerId);
        Assert.Equal(scene.Interaction.Id, d.OwnerId);
        Assert.Equal(scene.Interaction.Id, fragment.OwnerId);
        Assert.Equal((b.Order, c.Order), Sequences.Extent(scene.Model, fragment));
        Assert.Equal(4, Sequences.Messages(scene.Model, scene.Interaction.Id).Count); // a fragmensben állók is az interakció üzenetei

        command.Undo();
        Assert.Equal(scene.Interaction.Id, b.OwnerId);
        Assert.Null(scene.Model.Find(fragment.Id));
        Assert.Null(scene.Model.Find(operand.Id));
    }

    [Fact]
    public void WrapInFragment_NestedFragmentsMustFitCompletely()
    {
        var (scene, a, b, c, d) = FourMessages();
        var inner = SequenceCommands.WrapInFragment(scene.Model, b.Id, c.Id, InteractionOperator.Loop, "i < 3")!.Value;
        inner.Command.Execute();

        // A belső fragmenst félig belevágó szakasz nem csomagolható be.
        Assert.Null(SequenceCommands.WrapInFragment(scene.Model, a.Id, b.Id, InteractionOperator.Alt));
        // A teljesen tartalmazó szakasz igen: a belső fragmens a külső operandusába kerül.
        var outer = SequenceCommands.WrapInFragment(scene.Model, a.Id, d.Id, InteractionOperator.Opt, "x")!.Value;
        outer.Command.Execute();

        var outerOperand = Sequences.Operands(scene.Model, outer.Fragment.Id).Single();
        Assert.Equal(outerOperand.Id, inner.Fragment.OwnerId);
        Assert.Equal(outerOperand.Id, a.OwnerId);
        Assert.Equal(inner.Fragment.Id, Sequences.Operands(scene.Model, inner.Fragment.Id).Single().OwnerId);
        Assert.Equal((a.Order, d.Order), Sequences.Extent(scene.Model, outer.Fragment));
    }

    [Fact]
    public void WrapInFragment_RejectsDifferentContainersAndUnknownMessages()
    {
        var (scene, a, b, c, _) = FourMessages();
        SequenceCommands.WrapInFragment(scene.Model, b.Id, c.Id, InteractionOperator.Opt)!.Value.Command.Execute();

        Assert.Null(SequenceCommands.WrapInFragment(scene.Model, a.Id, b.Id, InteractionOperator.Opt)); // a a az interakcióban, a b az operandusban
        Assert.Null(SequenceCommands.WrapInFragment(scene.Model, a.Id, ElementId.New(), InteractionOperator.Opt));
    }

    [Fact]
    public void AddOperand_AppendsInOrder_AndUnwrapReturnsTheContent()
    {
        var (scene, a, b, c, d) = FourMessages();
        var (command, fragment) = SequenceCommands.WrapInFragment(scene.Model, b.Id, b.Id, InteractionOperator.Alt, "igen")!.Value;
        command.Execute();
        var (addCommand, second) = SequenceCommands.AddOperand(scene.Model, fragment, "else");
        addCommand.Execute();

        var operands = Sequences.Operands(scene.Model, fragment.Id);
        Assert.Equal(new[] { "igen", "else" }, operands.Select(o => o.Guard).ToArray());
        Assert.Equal(new[] { 0, 1 }, operands.Select(o => o.Position).ToArray());

        // A c az "else" ágba kerül: áthelyezéssel (a tároló az operandus).
        SequenceCommands.MoveMessage(c, c.Order, second.Id).Execute();
        Assert.Equal(second.Id, c.OwnerId);

        var unwrap = SequenceCommands.UnwrapFragment(scene.Model, fragment);
        unwrap.Execute();
        Assert.Null(scene.Model.Find(fragment.Id));
        Assert.Empty(scene.Model.Elements.OfType<UmlOperand>());
        Assert.All(new[] { a, b, c, d }, m => Assert.Equal(scene.Interaction.Id, m.OwnerId));
        Assert.Equal(4, scene.Model.Elements.OfType<UmlMessage>().Count());

        unwrap.Undo();
        Assert.NotNull(scene.Model.Find(fragment.Id));
        Assert.Equal(second.Id, c.OwnerId);
        Assert.Equal(operands[0].Id, b.OwnerId);
    }

    [Fact]
    public void SetGuardAndOperator_AreUndoable()
    {
        var (scene, _, b, _, _) = FourMessages();
        var (command, fragment) = SequenceCommands.WrapInFragment(scene.Model, b.Id, b.Id, InteractionOperator.Opt, "a")!.Value;
        command.Execute();
        var operand = Sequences.Operands(scene.Model, fragment.Id)[0];

        var guard = SequenceCommands.SetGuard(operand, " b ");
        guard.Execute();
        Assert.Equal("b", operand.Guard);
        guard.Undo();
        Assert.Equal("a", operand.Guard);

        var op = SequenceCommands.SetOperator(fragment, InteractionOperator.Loop);
        op.Execute();
        Assert.Equal(InteractionOperator.Loop, fragment.Operator);
        op.Undo();
        Assert.Equal(InteractionOperator.Opt, fragment.Operator);
    }

    // ---- törlés ----

    [Fact]
    public void DeleteLifeline_RemovesItsMessagesAndDiagramEdges_AndUndoes()
    {
        var scene = new Scene();
        scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "a");
        scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "b");
        scene.Add(scene.Caller, scene.Backend, MessageKind.Async, "c");

        var delete = new DeleteFromModelCommand(scene.Model, scene.Service.Id);
        delete.Execute();

        Assert.Equal(new[] { "c" }, scene.Names());
        Assert.Single(scene.Diagram.Edges);
        Assert.Equal(2, scene.Diagram.Nodes.Count);

        delete.Undo();
        Assert.Equal(new[] { "a", "b", "c" }, scene.Names());
        Assert.Equal(3, scene.Diagram.Edges.Count);
        Assert.Equal(3, scene.Diagram.Nodes.Count);
    }

    [Fact]
    public void DeleteFragmentFromTheModel_TakesItsOperandsAlong()
    {
        var (scene, _, b, _, _) = FourMessages();
        var (command, fragment) = SequenceCommands.WrapInFragment(scene.Model, b.Id, b.Id, InteractionOperator.Opt)!.Value;
        command.Execute();
        SequenceCommands.MoveMessage(b, b.Order, scene.Interaction.Id).Execute(); // a tartalom előbb kimegy

        new DeleteFromModelCommand(scene.Model, fragment.Id).Execute();

        Assert.Empty(scene.Model.Elements.OfType<UmlCombinedFragment>());
        Assert.Empty(scene.Model.Elements.OfType<UmlOperand>());
        Assert.Equal(4, scene.Model.Elements.OfType<UmlMessage>().Count());
    }

    // ---- validáció ----

    private static List<ValidationCode> Codes(Scene scene) =>
        ModelValidator.Validate(scene.Model).Select(i => i.Code).ToList();

    [Fact]
    public void Validate_CleanSequenceHasNoSequenceIssues()
    {
        var (scene, _, b, c, _) = FourMessages();
        SequenceCommands.WrapInFragment(scene.Model, b.Id, c.Id, InteractionOperator.Loop, "i < 3")!.Value.Command.Execute();

        Assert.Empty(Codes(scene));
    }

    [Fact]
    public void Validate_MessagesAroundCreateAndDestroy()
    {
        var scene = new Scene();
        var early = scene.Add(scene.Caller, scene.Service, MessageKind.Sync, "korai");
        scene.Add(scene.Caller, scene.Service, MessageKind.Create, "new");
        var middle = scene.Add(scene.Service, scene.Backend, MessageKind.Sync, "kozep");
        scene.Add(scene.Backend, scene.Service, MessageKind.Reply, "r");
        scene.Add(scene.Caller, scene.Service, MessageKind.Destroy, "delete");
        var late = scene.Add(scene.Caller, scene.Service, MessageKind.Async, "kesei");

        var issues = ModelValidator.Validate(scene.Model);

        Assert.Contains(issues, i => i.Code == ValidationCode.MessageBeforeCreate && i.ElementId == early.Id);
        Assert.Contains(issues, i => i.Code == ValidationCode.MessageAfterDestroy && i.ElementId == late.Id);
        Assert.DoesNotContain(issues, i => i.ElementId == middle.Id);
    }

    [Fact]
    public void Validate_DuplicateCreateAndCreateToSelf_ReplyAndNames()
    {
        var scene = new Scene();
        scene.Add(scene.Caller, scene.Service, MessageKind.Create, "new");
        // A második létrehozás és az önmagára mutató létrehozás a parancson át nem vehető fel, ezért közvetlenül a modellbe tesszük.
        scene.Model.Add(new UmlMessage(ElementId.New(), scene.Backend.Id, scene.Service.Id, MessageKind.Create)
            { Name = "again", Order = 10, OwnerId = scene.Interaction.Id });
        scene.Model.Add(new UmlMessage(ElementId.New(), scene.Backend.Id, scene.Backend.Id, MessageKind.Create)
            { Name = "self", Order = 11, OwnerId = scene.Interaction.Id });
        scene.Add(scene.Backend, scene.Caller, MessageKind.Reply, "nincs hívás");
        scene.Add(scene.Caller, scene.Backend, MessageKind.Sync, "  ");

        var codes = Codes(scene);

        Assert.Contains(ValidationCode.DuplicateCreate, codes);
        Assert.Contains(ValidationCode.CreateToSelf, codes);
        Assert.Contains(ValidationCode.ReplyWithoutCall, codes);
        Assert.Contains(ValidationCode.EmptyMessageName, codes);
    }

    [Fact]
    public void Validate_Fragments()
    {
        var (scene, a, b, c, d) = FourMessages();

        // egy operandusos alt + üres második operandus
        var (command, alt) = SequenceCommands.WrapInFragment(scene.Model, b.Id, b.Id, InteractionOperator.Alt, "x")!.Value;
        command.Execute();
        Assert.Contains(ValidationCode.AltSingleOperand, Codes(scene));

        SequenceCommands.AddOperand(scene.Model, alt, "else").Command.Execute();
        var codes = Codes(scene);
        Assert.DoesNotContain(ValidationCode.AltSingleOperand, codes);
        Assert.Contains(ValidationCode.EmptyOperand, codes);

        // idegen üzenet a fragmens területén: a c az interakcióban marad, de időben a b és a (kiterjesztett) d közé esik
        var second = Sequences.Operands(scene.Model, alt.Id)[1];
        SequenceCommands.MoveMessage(d, d.Order, second.Id).Execute();
        Assert.Contains(ValidationCode.FragmentInterleaved, Codes(scene));
        Assert.NotNull(a);
        Assert.NotNull(c);

        // operandus nélküli fragmens
        var empty = new UmlCombinedFragment(ElementId.New(), InteractionOperator.Par) { OwnerId = scene.Interaction.Id };
        scene.Model.Add(empty);
        Assert.Contains(ValidationCode.FragmentWithoutOperand, Codes(scene));
    }

    // ---- mentés ----

    [Fact]
    public void ProjectStore_RoundTripsASequenceDiagram()
    {
        var (scene, a, b, c, _) = FourMessages();
        scene.Add(scene.Caller, scene.Service, MessageKind.Create, "new");
        var (command, fragment) = SequenceCommands.WrapInFragment(scene.Model, b.Id, c.Id, InteractionOperator.Alt, "igen")!.Value;
        command.Execute();
        SequenceCommands.AddOperand(scene.Model, fragment, "else").Command.Execute();
        scene.Service.RepresentsId = ElementId.New();

        var path = Path.Combine(Path.GetTempPath(), "umltool_" + Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            var store = new UmlProjectStore();
            store.Save(new UmlProject { Model = scene.Model }, path);
            var loaded = store.Load(path).Model;

            var diagram = Assert.Single(loaded.Diagrams);
            Assert.Equal(DiagramKind.Sequence, diagram.Kind);
            Assert.NotNull(Sequences.Of(loaded, diagram));
            Assert.Equal(3, diagram.Nodes.Count);
            Assert.Equal(5, diagram.Edges.Count);

            var service = (UmlLifeline)loaded.Find(scene.Service.Id)!;
            Assert.Equal("Szervíz", service.TypeName);
            Assert.Equal(scene.Service.RepresentsId, service.RepresentsId);
            Assert.True(((UmlLifeline)loaded.Find(scene.Caller.Id)!).IsActor);

            var original = Sequences.Messages(scene.Model, scene.Interaction.Id);
            var back = Sequences.Messages(loaded, scene.Interaction.Id);
            Assert.Equal(original.Select(m => (m.Id, m.Name, m.Kind, m.Order, m.OwnerId)), back.Select(m => (m.Id, m.Name, m.Kind, m.Order, m.OwnerId)));

            var loadedFragment = (UmlCombinedFragment)loaded.Find(fragment.Id)!;
            Assert.Equal(InteractionOperator.Alt, loadedFragment.Operator);
            Assert.Equal(new[] { "igen", "else" }, Sequences.Operands(loaded, fragment.Id).Select(o => o.Guard).ToArray());
            Assert.Equal(a.Order, back[0].Order);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
