using System.Numerics;
using System.Xml.Linq;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using Xunit;

namespace UmlTool.Tests;

public class SequenceXmiTests
{
    private static readonly XNamespace XmiNs = "http://schema.omg.org/spec/XMI/2.1";

    /// <summary>Aktor, három életvonal, minden üzenetfajta, egy alt fragmens else ággal és benne egy loop fragmens.</summary>
    private static (UmlModel Model, Diagram Diagram, UmlInteraction Interaction, Dictionary<string, UmlMessage> Messages,
        Dictionary<string, UmlLifeline> Lifelines) Scene()
    {
        var model = new UmlModel { Name = "Telefon" };
        var diagram = new Diagram(ElementId.New(), "Telefonos ügyintézés", DiagramKind.Sequence);
        model.Diagrams.Add(diagram);
        SequenceCommands.CreateInteraction(model, diagram, "Telefonos ügyintézés")!.Execute();
        var interaction = (UmlInteraction)model.Find(diagram.Id)!;

        var lifelines = new Dictionary<string, UmlLifeline>();
        void Life(string key, string? name, string type, float x, bool actor)
        {
            var (command, lifeline) = SequenceCommands.AddLifeline(model, diagram, interaction, new Vector2(x, SequenceGeometry.LifelineTop), name, type, actor);
            command.Execute();
            lifelines[key] = lifeline;
        }
        Life("caller", "ügyfél", "Ügyfél", 0, actor: true);
        Life("service", "szervíz", "Szervíz", 300, actor: false);
        Life("backend", "backend", "Backend", 600, actor: false);
        Life("logger", null, "Logger", 900, actor: false);

        var messages = new Dictionary<string, UmlMessage>();
        void Msg(string key, string from, string to, MessageKind kind, string? name)
        {
            var (command, message) = SequenceCommands.AddMessage(model, diagram, interaction, lifelines[from].Id, lifelines[to].Id, kind, name,
                Sequences.NextOrder(model, interaction.Id));
            command.Execute();
            messages[key] = message;
        }

        Msg("call", "caller", "service", MessageKind.Sync, "hívás()");
        Msg("token", "service", "backend", MessageKind.Sync, "kérTokent()");
        Msg("tokenReply", "backend", "service", MessageKind.Reply, "token");
        Msg("log", "service", "backend", MessageKind.Async, "naplóz(token)");
        Msg("menu", "caller", "service", MessageKind.Sync, "menü()");
        Msg("self", "service", "service", MessageKind.Sync, "ellenőriz()");
        Msg("menuReply", "service", "caller", MessageKind.Reply, "menüpontok");
        Msg("create", "service", "logger", MessageKind.Create, null);
        Msg("destroy", "caller", "logger", MessageKind.Destroy, null);
        Msg("callReply", "service", "caller", MessageKind.Reply, "kész");

        var alt = SequenceCommands.WrapInFragment(model, messages["menu"].Id, messages["menuReply"].Id, InteractionOperator.Alt, "1-es menüpont")!.Value;
        alt.Command.Execute();
        SequenceCommands.AddOperand(model, alt.Fragment, "else").Command.Execute();
        SequenceCommands.WrapInFragment(model, messages["self"].Id, messages["self"].Id, InteractionOperator.Loop, "amíg hibás")!.Value.Command.Execute();
        return (model, diagram, interaction, messages, lifelines);
    }

    private static string Temp() => Path.Combine(Path.GetTempPath(), "umltool_" + Guid.NewGuid().ToString("N") + ".xmi");

    private static XmiMappingResult RoundTrip(UmlModel model)
    {
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(model, path);
            Assert.Equal(XmiDiagramKind.Sequence, XmiFileKind.Detect(path));
            return XmiSequenceMapper.Map(new Dto.XmiSequenceDiagramImporter().Import(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- export ----

    [Fact]
    public void Export_WritesInteractionLifelinesOccurrencesFragmentsAndMessages()
    {
        var (model, _, _, _, _) = Scene();
        var xml = XmiCoreExporter.ToXml(model);

        foreach (var type in new[]
                 {
                     "uml:Interaction", "uml:MessageOccurrenceSpecification", "uml:DestructionOccurrenceSpecification",
                     "uml:CombinedFragment", "uml:InteractionConstraint", "uml:BehaviorExecutionSpecification", "uml:Actor",
                 })
            Assert.Contains("\"" + type + "\"", xml);
        foreach (var sort in new[] { "synchCall", "asynchCall", "reply", "createMessage", "deleteMessage" })
            Assert.Contains("messageSort=\"" + sort + "\"", xml);
        Assert.Contains("interactionOperator=\"alt\"", xml);
        Assert.Contains("interactionOperator=\"loop\"", xml);

        var document = XDocument.Parse(xml);
        var ids = document.Descendants().Select(e => (string?)e.Attribute(XmiNs + "id")).Where(id => id is not null).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count()); // minden xmi:id egyedi
    }

    [Fact]
    public void Export_LifelinesRepresentTypedPartsAndAreCoveredByTheirOccurrences()
    {
        var (model, _, _, messages, lifelines) = Scene();
        var document = XDocument.Parse(XmiCoreExporter.ToXml(model));
        var interaction = document.Descendants("packagedElement").Single(e => (string?)e.Attribute(XmiNs + "type") == "uml:Interaction");

        var service = interaction.Elements("lifeline").Single(l => (string?)l.Attribute(XmiNs + "id") == lifelines["service"].Id.Value);
        var part = interaction.Elements("ownedAttribute").Single(p => (string?)p.Attribute(XmiNs + "id") == (string?)service.Attribute("represents"));
        Assert.Equal("szervíz", (string?)part.Attribute("name"));
        Assert.NotNull(part.Attribute("type")); // a Szervíz típus helyi típusként

        var covered = ((string?)service.Attribute("coveredBy"))!.Split(' ');
        var occurrences = interaction.Descendants("fragment")
            .Where(f => (string?)f.Attribute("covered") == lifelines["service"].Id.Value
                        && ((string?)f.Attribute(XmiNs + "type"))!.EndsWith("OccurrenceSpecification"))
            .Select(f => (string)f.Attribute(XmiNs + "id")!).ToList();
        Assert.All(occurrences, id => Assert.Contains(id, covered));
        Assert.NotEmpty(occurrences);

        // Az üzenet két előfordulása a két életvonalon áll, a message attribútum visszahivatkozik.
        var sent = interaction.Descendants("fragment").Single(f => (string?)f.Attribute(XmiNs + "id") == (string?)interaction.Elements("message")
            .Single(m => (string?)m.Attribute(XmiNs + "id") == messages["call"].Id.Value).Attribute("sendEvent"));
        Assert.Equal(lifelines["caller"].Id.Value, (string?)sent.Attribute("covered"));
        Assert.Equal(messages["call"].Id.Value, (string?)sent.Attribute("message"));
    }

    [Fact]
    public void Export_NestsFragmentsAsOperandsWithGuards()
    {
        var (model, _, _, messages, _) = Scene();
        var document = XDocument.Parse(XmiCoreExporter.ToXml(model));

        var alt = document.Descendants("fragment").Single(f => (string?)f.Attribute("interactionOperator") == "alt");
        var operands = alt.Elements("operand").ToList();
        Assert.Equal(2, operands.Count);
        Assert.Equal("1-es menüpont", (string?)operands[0].Descendants("specification").First().Attribute("value"));
        Assert.Equal("else", (string?)operands[1].Descendants("specification").First().Attribute("value"));

        // A loop az alt első operandusában áll, a self üzenet előfordulásai benne.
        var loop = operands[0].Elements("fragment").Single(f => (string?)f.Attribute("interactionOperator") == "loop");
        Assert.Equal(2, loop.Descendants("fragment").Count(f => (string?)f.Attribute("message") == messages["self"].Id.Value));
        Assert.Empty(operands[1].Elements("fragment")); // az else ág üres
    }

    // ---- körút ----

    [Fact]
    public void RoundTrip_KeepsLifelinesTypesActorsAndMessages()
    {
        var (model, _, interaction, messages, lifelines) = Scene();
        var result = RoundTrip(model);

        Assert.Empty(result.Skipped);
        Assert.Equal(DiagramKind.Sequence, result.Diagram.Kind);
        var backInteraction = Sequences.Of(result.Model, result.Diagram)!;
        Assert.Equal(interaction.Id, backInteraction.Id);

        foreach (var (key, original) in lifelines)
        {
            var back = (UmlLifeline)result.Model.Find(original.Id)!;
            Assert.Equal(original.Name, back.Name);
            Assert.Equal(original.TypeName, back.TypeName);
            Assert.Equal(original.IsActor, back.IsActor);
            Assert.NotNull(key);
        }

        var originalMessages = Sequences.Messages(model, interaction.Id);
        var backMessages = Sequences.Messages(result.Model, interaction.Id);
        Assert.Equal(originalMessages.Select(m => (m.Id, m.Name, m.Kind, m.Source, m.Target)),
            backMessages.Select(m => (m.Id, m.Name, m.Kind, m.Source, m.Target)));
        Assert.Equal(messages.Count, result.Diagram.Edges.Count);
        Assert.Equal(lifelines.Count, result.Diagram.Nodes.Count);
    }

    [Fact]
    public void RoundTrip_KeepsFragmentStructureGuardsAndMessageOwners()
    {
        var (model, _, interaction, messages, _) = Scene();
        var result = RoundTrip(model);

        var fragments = result.Model.Elements.OfType<UmlCombinedFragment>().ToList();
        Assert.Equal(new[] { InteractionOperator.Alt, InteractionOperator.Loop },
            fragments.OrderBy(f => f.Operator).Select(f => f.Operator).ToArray());

        var alt = fragments.Single(f => f.Operator == InteractionOperator.Alt);
        var loop = fragments.Single(f => f.Operator == InteractionOperator.Loop);
        var altOperands = Sequences.Operands(result.Model, alt.Id);
        Assert.Equal(new[] { "1-es menüpont", "else" }, altOperands.Select(o => o.Guard).ToArray());
        Assert.Equal(new[] { 0, 1 }, altOperands.Select(o => o.Position).ToArray());
        Assert.Equal(altOperands[0].Id, loop.OwnerId);
        Assert.Equal(interaction.Id, alt.OwnerId);
        Assert.Equal("amíg hibás", Sequences.Operands(result.Model, loop.Id).Single().Guard);

        var loopOperand = Sequences.Operands(result.Model, loop.Id).Single();
        Assert.Equal(loopOperand.Id, ((UmlMessage)result.Model.Find(messages["self"].Id)!).OwnerId);
        Assert.Equal(altOperands[0].Id, ((UmlMessage)result.Model.Find(messages["menu"].Id)!).OwnerId);
        Assert.Equal(altOperands[0].Id, ((UmlMessage)result.Model.Find(messages["menuReply"].Id)!).OwnerId);
        Assert.Equal(interaction.Id, ((UmlMessage)result.Model.Find(messages["call"].Id)!).OwnerId);

        // Az importált modell érvényes: nincs szekvencia-hiba.
        var errors = ModelValidator.Validate(result.Model).Where(i => i.Severity == ValidationSeverity.Error).ToList();
        Assert.Empty(errors);
    }

    [Fact]
    public void RoundTrip_ThenLayout_PlacesLifelinesLeftToRight()
    {
        var (model, _, _, _, lifelines) = Scene();
        var result = RoundTrip(model);

        DiagramLayouts.For(DiagramKind.Sequence).Compute(result.Diagram, result.Model).ApplyTo(result.Diagram);

        var xs = result.Diagram.Nodes.OrderBy(n => n.ZOrder).Select(n => n.Position.X).ToList();
        Assert.Equal(xs.OrderBy(x => x).ToList(), xs); // az XMI sorrendje megmarad
        Assert.Equal(lifelines.Count, xs.Distinct().Count());
        Assert.All(result.Diagram.Nodes, n => Assert.Equal(SequenceGeometry.LifelineTop, n.Position.Y));
    }

    // ---- nem támogatott és hiányos ----

    private static Dto.UmlSequenceDiagram Dto2()
    {
        var diagram = new Dto.UmlSequenceDiagram { Id = "i1", Name = "d" };
        diagram.Lifelines.Add(new Dto.UmlLifeline { Id = "l1", Name = "a" });
        diagram.Lifelines.Add(new Dto.UmlLifeline { Id = "l2", Name = "b" });
        diagram.Messages.Add(new Dto.UmlMessage { Id = "m1", Name = "x", MessageSort = "synchCall", SendEventId = "o1", ReceiveEventId = "o2" });
        return diagram;
    }

    private static Dto.UmlInteractionFragment Occurrence(string id, string lifeline, string message, string type = "MessageOccurrenceSpecification") =>
        new() { Id = id, Metaclass = type, CoveredIds = lifeline, MessageId = message };

    [Fact]
    public void Mapper_UnsupportedOperator_IsSkippedButItsMessagesStay()
    {
        var dto = Dto2();
        var fragment = new Dto.UmlInteractionFragment { Id = "f1", Metaclass = "CombinedFragment", InteractionOperator = "break" };
        var operand = new Dto.UmlInteractionOperand { Id = "p1", Guard = "g" };
        operand.Fragments.Add(Occurrence("o1", "l1", "m1"));
        operand.Fragments.Add(Occurrence("o2", "l2", "m1"));
        fragment.Operands.Add(operand);
        dto.Fragments.Add(fragment);

        var result = XmiSequenceMapper.Map(dto);

        Assert.Contains("CombinedFragment:break", result.Skipped);
        Assert.Empty(result.Model.Elements.OfType<UmlCombinedFragment>());
        var message = Assert.Single(result.Model.Elements.OfType<UmlMessage>());
        Assert.Equal(result.Diagram.Id, message.OwnerId);
        Assert.Equal("x", message.Name);
    }

    [Fact]
    public void Mapper_OrphanMessagesAndMissingEndsAreSkipped()
    {
        var dto = Dto2();
        dto.Fragments.Add(Occurrence("o1", "l1", "m1")); // a fogadó előfordulás hiányzik (elveszett üzenet)
        dto.Messages.Add(new Dto.UmlMessage { Id = "m2", Name = "árva", MessageSort = "synchCall" });

        var result = XmiSequenceMapper.Map(dto);

        Assert.Empty(result.Model.Elements.OfType<UmlMessage>());
        Assert.Equal(2, result.Skipped.Count(s => s == "Message"));
        Assert.Empty(result.Diagram.Edges);
    }

    [Fact]
    public void Mapper_MessageSortsAndTheOrderOfSendOccurrencesDecideKindAndTime()
    {
        var dto = new Dto.UmlSequenceDiagram { Id = "i1", Name = "d" };
        dto.Lifelines.Add(new Dto.UmlLifeline { Id = "l1", Name = "a", TypeName = "T", TypeMetaclass = "Actor" });
        dto.Lifelines.Add(new Dto.UmlLifeline { Id = "l2", Name = "b" });
        var sorts = new[] { "asynchSignal", "reply", "createMessage", "deleteMessage", null };
        for (var i = 0; i < sorts.Length; i++)
        {
            dto.Messages.Add(new Dto.UmlMessage { Id = "m" + i, MessageSort = sorts[i], SendEventId = "s" + i, ReceiveEventId = "r" + i });
            dto.Fragments.Add(Occurrence("s" + i, "l1", "m" + i));
            dto.Fragments.Add(Occurrence("r" + i, "l2", "m" + i));
        }

        var result = XmiSequenceMapper.Map(dto);

        var messages = Sequences.Messages(result.Model, result.Diagram.Id);
        Assert.Equal(new[] { MessageKind.Async, MessageKind.Reply, MessageKind.Create, MessageKind.Destroy, MessageKind.Sync },
            messages.Select(m => m.Kind).ToArray());
        Assert.Equal(new[] { "m0", "m1", "m2", "m3", "m4" }, messages.Select(m => m.Id.Value).ToArray());
        Assert.True(((UmlLifeline)result.Model.Find(new ElementId("l1"))!).IsActor);
    }

    [Fact]
    public void FileKind_DistinguishesAnInteractionFromClassFiles()
    {
        var (model, _, _, _, _) = Scene();
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(model, path);
            Assert.Equal(XmiDiagramKind.Sequence, XmiFileKind.Detect(path));

            // Osztály mellett az osztálydiagram a döntő (ahogy az aktivitásnál is).
            model.Add(new UmlClass(ElementId.New()) { Name = "C" });
            XmiCoreExporter.Save(model, path);
            Assert.Equal(XmiDiagramKind.Class, XmiFileKind.Detect(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AppState_ImportXmi_OpensASequenceFile()
    {
        var (model, _, _, messages, _) = Scene();
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(model, path);
            var state = new UmlTool.App.AppState();
            state.ImportXmi(path);

            Assert.Null(state.LastError);
            Assert.Equal(DiagramKind.Sequence, state.ActiveDiagram!.Kind);
            Assert.Equal(messages.Count, state.ActiveDiagram.Edges.Count);
            Assert.True(state.NeedsFit);
            Assert.NotNull(state.EdgeTool!.MessageFactory);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
