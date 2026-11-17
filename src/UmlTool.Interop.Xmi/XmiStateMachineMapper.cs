using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>
/// Az állapotgép XMI-importjának (EclipseUML2Integration DTO-k) átalakítása Core modellé és diagrammá. Az eredeti
/// xmi:id-k megmaradnak. Az XMI nem tárol elrendezést: a csomópontok alapméretet kapnak, a helyüket az
/// UmlTool.Layout állapotgép-elrendezése adja. Az összetett állapotok tartalma a csomópontok ParentNodeId-jében él.
/// </summary>
public static class XmiStateMachineMapper
{
    public static XmiMappingResult Map(Dto.UmlStateMachineDiagram source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Mapper().Run(source);
    }

    private sealed class Mapper
    {
        private readonly UmlModel _model = new();
        private readonly List<string> _skipped = new();
        private readonly Dictionary<string, ElementId> _ids = new();
        private readonly List<Dto.UmlStateTransition> _transitions = new();
        private readonly List<ElementId> _transitionOwners = new();
        private Diagram _diagram = null!;
        private int _z;

        public XmiMappingResult Run(Dto.UmlStateMachineDiagram source)
        {
            _model.Name = source.ModelName ?? source.Name;
            if (!string.IsNullOrEmpty(source.ModelId)) _model.Id = new ElementId(source.ModelId);

            var machine = new UmlStateMachine(NewId(source.Id)) { Name = source.Name };
            _model.Add(machine);
            _diagram = new Diagram(machine.Id, source.Name ?? "State Machine", DiagramKind.StateMachine);
            _model.Diagrams.Add(_diagram);

            foreach (var region in source.Regions) MapRegion(region, machine.Id, parentNode: null);

            // Az átmenetek a csúcspontokra hivatkoznak, ezért csak az összes csúcspont felvétele után jönnek.
            for (var i = 0; i < _transitions.Count; i++) MapTransition(_transitions[i], _transitionOwners[i]);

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

        private ElementId? Resolve(string? xmiId) =>
            xmiId is not null && _ids.TryGetValue(xmiId, out var id) ? id : null;

        // ---- régiók és csúcspontok ----

        private void MapRegion(Dto.UmlStateRegion source, ElementId owner, ElementId? parentNode)
        {
            var region = new UmlRegion(NewId(source.Id)) { Name = source.Name, OwnerId = owner };
            _model.Add(region);

            foreach (var vertex in source.Vertices) MapVertex(vertex, region.Id, parentNode);
            foreach (var transition in source.Transitions)
            {
                _transitions.Add(transition);
                _transitionOwners.Add(region.Id);
            }
        }

        private void MapVertex(Dto.UmlStateVertex source, ElementId region, ElementId? parentNode)
        {
            UmlVertex? vertex = source.Metaclass switch
            {
                "State" => MapState(source),
                "FinalState" => new UmlFinalState(NewId(source.Id)),
                "Pseudostate" => new UmlPseudostate(NewId(source.Id), ParseKind(source.Kind)),
                _ => null,
            };
            if (vertex is null)
            {
                _skipped.Add(source.Metaclass);
                return;
            }

            vertex.Name = source.Name;
            vertex.OwnerId = region;
            _model.Add(vertex);

            var node = AddNode(vertex, parentNode, source.Regions.Count > 0);

            if (vertex is not UmlState) return;

            // Az összetett állapot tartalma és a határán álló be- és kilépési pontok.
            foreach (var point in source.ConnectionPoints)
            {
                var connection = new UmlPseudostate(NewId(point.Id), ParseKind(point.Kind))
                {
                    Name = point.Name, OwnerId = vertex.Id,
                };
                _model.Add(connection);
                AddNode(connection, node.ElementId, composite: false);
            }
            foreach (var child in source.Regions) MapRegion(child, vertex.Id, node.ElementId);
        }

        private UmlState MapState(Dto.UmlStateVertex source)
        {
            var id = NewId(source.Id);
            UmlState state = string.IsNullOrEmpty(source.SubmachineId)
                ? new UmlState(id)
                : new UmlSubmachineState(id) { SubmachineId = new ElementId(source.SubmachineId) };

            foreach (var behavior in source.Behaviors)
            {
                switch (behavior.Feature)
                {
                    case "entry": state.Entry = behavior.Body; break;
                    case "doActivity": state.DoActivity = behavior.Body; break;
                    case "exit": state.Exit = behavior.Body; break;
                }
            }
            return state;
        }

        private DiagramNode AddNode(UmlVertex vertex, ElementId? parent, bool composite)
        {
            var size = composite ? StateMachineGeometry.CompositeSize : StateMachineGeometry.DefaultSize(vertex);
            var node = new DiagramNode(vertex.Id, Vector2.Zero, size) { ParentNodeId = parent, ZOrder = _z++ };
            _diagram.Nodes.Add(node);
            return node;
        }

        // ---- átmenetek ----

        private void MapTransition(Dto.UmlStateTransition source, ElementId region)
        {
            var from = Resolve(source.SourceId);
            var to = Resolve(source.TargetId);
            if (from is null || to is null) { _skipped.Add("Transition"); return; }

            var transition = new UmlTransition(NewId(source.Id), from.Value, to.Value)
            {
                Name = source.Name,
                OwnerId = region,
                Trigger = source.TriggerNames.Count > 0 ? string.Join(", ", source.TriggerNames) : null,
                Guard = Blank(source.GuardExpression) ?? Blank(source.GuardName),
                Effect = Blank(source.Effect),
            };
            _model.Add(transition);
            _diagram.Edges.Add(new DiagramEdge(transition.Id, from.Value, to.Value));
        }

        private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static PseudostateKind ParseKind(string? kind) => kind switch
        {
            "choice" => PseudostateKind.Choice,
            "junction" => PseudostateKind.Junction,
            "fork" => PseudostateKind.Fork,
            "join" => PseudostateKind.Join,
            "terminate" => PseudostateKind.Terminate,
            "shallowHistory" => PseudostateKind.ShallowHistory,
            "deepHistory" => PseudostateKind.DeepHistory,
            "entryPoint" => PseudostateKind.EntryPoint,
            "exitPoint" => PseudostateKind.ExitPoint,
            _ => PseudostateKind.Initial, // a "kind" hiánya az UML-ben initial
        };
    }
}
