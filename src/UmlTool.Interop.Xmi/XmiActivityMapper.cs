using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>
/// Az aktivitásdiagram XMI-importjának (EclipseUML2Integration DTO-k) átalakítása Core modellé és diagrammá. Az eredeti
/// xmi:id-k megmaradnak. Az XMI nem tárol elrendezést: a csomópontok és a partíciók alapméretet kapnak, a helyüket az
/// UmlTool.Layout aktivitás-elrendezése adja. A nem támogatott csomópontfajták kimaradnak (a <see cref="XmiMappingResult.Skipped"/>-ben).
/// </summary>
public static class XmiActivityMapper
{
    public static XmiMappingResult Map(Dto.UmlActivityDiagram source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Mapper().Run(source);
    }

    private sealed class Mapper
    {
        private readonly UmlModel _model = new();
        private readonly List<string> _skipped = new();
        private readonly Dictionary<string, ElementId> _ids = new();
        private Diagram _diagram = null!;
        private UmlActivity _activity = null!;
        private int _z;

        public XmiMappingResult Run(Dto.UmlActivityDiagram source)
        {
            _activity = new UmlActivity(NewId(source.Id)) { Name = source.Name };
            _model.Add(_activity);
            _model.Name = source.Name;
            _diagram = new Diagram(_activity.Id, source.Name ?? "Activity", DiagramKind.Activity);
            _model.Diagrams.Add(_diagram);

            // A partíciók előbb jönnek, hogy a csomópontok hivatkozhassanak rájuk.
            var partitionOfNode = new Dictionary<string, ElementId>();
            foreach (var group in source.Partitions)
            {
                var partition = new UmlPartition(NewId(group.Id)) { Name = group.Name, OwnerId = _activity.Id };
                _model.Add(partition);
                _diagram.Nodes.Add(new DiagramNode(partition.Id, Vector2.Zero, ActivityGeometry.PartitionSize)
                {
                    ZOrder = ActivityCommands.PartitionZOrder,
                });
                foreach (var nodeId in group.NodeIds) partitionOfNode.TryAdd(nodeId, partition.Id);
            }

            foreach (var node in source.Nodes) MapNode(node, partitionOfNode);
            foreach (var edge in source.Edges) MapEdge(edge);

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

        private void MapNode(Dto.UmlActivityNode source, Dictionary<string, ElementId> partitionOfNode)
        {
            var kind = KindOf(source);
            if (kind is null)
            {
                _skipped.Add(source.Metaclass);
                return;
            }

            var node = new UmlActivityNode(NewId(source.Id), kind.Value) { OwnerId = _activity.Id };
            switch (kind.Value)
            {
                case ActivityNodeKind.AcceptEvent or ActivityNodeKind.AcceptTimeEvent:
                    node.Text = Blank(source.TriggerName) ?? Blank(source.Name);
                    break;
                case ActivityNodeKind.SendSignal:
                    node.Text = Blank(source.Name);
                    break;
                case ActivityNodeKind.Object or ActivityNodeKind.DataStore or ActivityNodeKind.ActivityParameter:
                    node.Name = Blank(source.Name);
                    node.Text = Blank(source.TypeName);
                    break;
                default:
                    node.Name = Blank(source.Name);
                    break;
            }

            if (source.Id is not null && partitionOfNode.TryGetValue(source.Id, out var partition)) node.PartitionId = partition;
            else if (source.PartitionIds.Select(id => _ids.TryGetValue(id, out var known) ? (ElementId?)known : null)
                         .FirstOrDefault(id => id is not null) is { } fromNode)
                node.PartitionId = fromNode;

            _model.Add(node);
            _diagram.Nodes.Add(new DiagramNode(node.Id, Vector2.Zero, ActivityGeometry.DefaultSize(kind.Value)) { ZOrder = _z++ });
        }

        private void MapEdge(Dto.UmlActivityEdge source)
        {
            if (source.SourceId is null || source.TargetId is null
                || !_ids.TryGetValue(source.SourceId, out var from) || !_ids.TryGetValue(source.TargetId, out var to)
                || _model.Find(from) is not UmlActivityNode || _model.Find(to) is not UmlActivityNode)
            {
                _skipped.Add(source.Metaclass.Length > 0 ? source.Metaclass : "ActivityEdge");
                return;
            }

            var edge = new UmlActivityEdge(NewId(source.Id), from, to)
            {
                OwnerId = _activity.Id,
                Name = Blank(source.Name),
                Guard = Blank(source.Guard),
                Weight = Blank(source.Weight),
                IsObjectFlow = source.Metaclass == "ObjectFlow",
            };
            _model.Add(edge);
            _diagram.Edges.Add(new DiagramEdge(edge.Id, from, to));
        }

        private static ActivityNodeKind? KindOf(Dto.UmlActivityNode source) => source.Metaclass switch
        {
            "OpaqueAction" or "Action" => ActivityNodeKind.Action,
            "CallBehaviorAction" => ActivityNodeKind.CallActivity,
            "InitialNode" => ActivityNodeKind.Initial,
            "ActivityFinalNode" => ActivityNodeKind.ActivityFinal,
            "FlowFinalNode" => ActivityNodeKind.FlowFinal,
            "DecisionNode" => ActivityNodeKind.Decision,
            "MergeNode" => ActivityNodeKind.Merge,
            "ForkNode" => ActivityNodeKind.Fork,
            "JoinNode" => ActivityNodeKind.Join,
            // A CentralBufferNode az egyszerű objektumcsomópontunk exportja is, ezért objektumként olvassuk vissza.
            "CentralBufferNode" => ActivityNodeKind.Object,
            "DataStoreNode" => ActivityNodeKind.DataStore,
            "ActivityParameterNode" => ActivityNodeKind.ActivityParameter,
            "SendSignalAction" => ActivityNodeKind.SendSignal,
            "AcceptEventAction" => source.EventMetaclass == "TimeEvent" ? ActivityNodeKind.AcceptTimeEvent : ActivityNodeKind.AcceptEvent,
            _ => null,
        };

        private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
