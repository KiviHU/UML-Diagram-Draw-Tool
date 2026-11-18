using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>
/// A szekvenciadiagram XMI-importjának (EclipseUML2Integration DTO-k) átalakítása Core modellé és diagrammá. Az eredeti
/// xmi:id-k megmaradnak. Az üzenetek időrendjét a küldő előfordulások sorrendje adja (a fragmensek mélységi bejárásában), a
/// kombinált fragmensek (alt, opt, loop, par) a szerkezetükkel együtt jönnek át. A nem támogatott operátorú fragmens (például
/// seq, break) nem készül el, de a tartalma a tárolójában marad, és az operátor neve a <see cref="XmiMappingResult.Skipped"/>-ben
/// jelenik meg. Az XMI nem tárol elrendezést: az életvonalak alapméretet kapnak, a helyüket az UmlTool.Layout adja.
/// </summary>
public static class XmiSequenceMapper
{
    public static XmiMappingResult Map(Dto.UmlSequenceDiagram source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Mapper().Run(source);
    }

    private sealed class Mapper
    {
        private readonly UmlModel _model = new();
        private readonly List<string> _skipped = new();
        private readonly Dictionary<string, ElementId> _ids = new();
        private readonly Dictionary<string, ElementId> _lifelines = new();
        private readonly Dictionary<string, string> _occurrenceLifeline = new();
        private readonly Dictionary<string, Dto.UmlMessage> _messages = new();
        private readonly HashSet<string> _built = new();
        private Diagram _diagram = null!;
        private UmlInteraction _interaction = null!;
        private double _order = 1;
        private int _z;

        public XmiMappingResult Run(Dto.UmlSequenceDiagram source)
        {
            _interaction = new UmlInteraction(NewId(source.Id)) { Name = source.Name };
            _model.Add(_interaction);
            _model.Name = source.Name;
            _diagram = new Diagram(_interaction.Id, source.Name ?? "Sequence", DiagramKind.Sequence);
            _model.Diagrams.Add(_diagram);

            foreach (var lifeline in source.Lifelines) MapLifeline(lifeline);
            foreach (var message in source.Messages.Where(m => m.Id is not null)) _messages[message.Id!] = message;
            IndexOccurrences(source.Fragments);

            Walk(source.Fragments, _interaction.Id);

            foreach (var message in source.Messages.Where(m => m.Id is null || !_built.Contains(m.Id)))
                _skipped.Add("Message");

            return new XmiMappingResult(_model, _diagram, _skipped);
        }

        private ElementId NewId(string? xmiId)
        {
            if (xmiId is not null && !_ids.ContainsKey(xmiId))
            {
                var id = new ElementId(xmiId);
                _ids[xmiId] = id;
                return id;
            }
            return ElementId.New();
        }

        private void MapLifeline(Dto.UmlLifeline source)
        {
            var lifeline = new UmlLifeline(NewId(source.Id))
            {
                Name = Blank(source.Name),
                TypeName = Blank(source.TypeName),
                IsActor = source.TypeMetaclass == "Actor",
                OwnerId = _interaction.Id,
            };
            _model.Add(lifeline);
            if (source.Id is not null) _lifelines[source.Id] = lifeline.Id;

            _diagram.Nodes.Add(new DiagramNode(lifeline.Id, Vector2.Zero, SequenceGeometry.DefaultSize(lifeline)) { ZOrder = _z++ });
        }

        /// <summary>Az előfordulás → életvonal megfeleltetés az összes (beágyazott) fragmensből.</summary>
        private void IndexOccurrences(IEnumerable<Dto.UmlInteractionFragment> fragments)
        {
            foreach (var fragment in fragments)
            {
                if (fragment.Id is not null && fragment.MessageId is not null
                    && FirstId(fragment.CoveredIds) is { } lifeline)
                    _occurrenceLifeline[fragment.Id] = lifeline;

                foreach (var operand in fragment.Operands) IndexOccurrences(operand.Fragments);
            }
        }

        /// <summary>A fragmensek mélységi bejárása: az üzenetek a küldő előfordulásuknál születnek, ez adja a sorrendet.</summary>
        private void Walk(IEnumerable<Dto.UmlInteractionFragment> fragments, ElementId container)
        {
            foreach (var fragment in fragments)
            {
                if (fragment.Metaclass == "CombinedFragment")
                {
                    MapCombinedFragment(fragment, container);
                    continue;
                }

                // Küldő előfordulás: itt jön létre az üzenet (a fogadó előfordulás és a futási specifikációk nem külön elemek).
                if (fragment.Id is not null && fragment.MessageId is not null
                    && _messages.TryGetValue(fragment.MessageId, out var message) && message.SendEventId == fragment.Id)
                    MapMessage(message, container);
            }
        }

        private void MapCombinedFragment(Dto.UmlInteractionFragment source, ElementId container)
        {
            if (ParseOperator(source.InteractionOperator) is not { } op)
            {
                // A nem támogatott operátor fragmense nem készül el, a tartalma a tárolóba kerül.
                _skipped.Add("CombinedFragment:" + (source.InteractionOperator ?? "seq"));
                foreach (var operand in source.Operands) Walk(operand.Fragments, container);
                return;
            }

            var fragment = new UmlCombinedFragment(NewId(source.Id), op) { OwnerId = container };
            _model.Add(fragment);

            for (var i = 0; i < source.Operands.Count; i++)
            {
                var operandSource = source.Operands[i];
                var operand = new UmlOperand(NewId(operandSource.Id)) { Guard = Blank(operandSource.Guard), Position = i, OwnerId = fragment.Id };
                _model.Add(operand);
                Walk(operandSource.Fragments, operand.Id);
            }
        }

        private void MapMessage(Dto.UmlMessage source, ElementId container)
        {
            if (source.SendEventId is null || source.ReceiveEventId is null
                || !_occurrenceLifeline.TryGetValue(source.SendEventId, out var from) || !_lifelines.TryGetValue(from, out var fromId)
                || !_occurrenceLifeline.TryGetValue(source.ReceiveEventId, out var to) || !_lifelines.TryGetValue(to, out var toId))
                return; // a hiányzó vég (elveszett vagy talált üzenet) nem támogatott: a Skipped-ben marad

            var message = new UmlMessage(NewId(source.Id), fromId, toId, KindOf(source.MessageSort))
            {
                Name = Blank(source.Name), Order = _order++, OwnerId = container,
            };
            _model.Add(message);
            _diagram.Edges.Add(new DiagramEdge(message.Id, fromId, toId));
            if (source.Id is not null) _built.Add(source.Id);
        }

        private static MessageKind KindOf(string? sort) => sort switch
        {
            "asynchCall" or "asynchSignal" => MessageKind.Async,
            "reply" => MessageKind.Reply,
            "createMessage" => MessageKind.Create,
            "deleteMessage" => MessageKind.Destroy,
            _ => MessageKind.Sync,
        };

        private static InteractionOperator? ParseOperator(string? op) => op?.ToLowerInvariant() switch
        {
            "alt" => InteractionOperator.Alt,
            "opt" => InteractionOperator.Opt,
            "loop" => InteractionOperator.Loop,
            "par" => InteractionOperator.Par,
            _ => null,
        };

        /// <summary>Az első azonosító egy szóközzel elválasztott listából.</summary>
        private static string? FirstId(string? ids) =>
            ids?.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

        private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
