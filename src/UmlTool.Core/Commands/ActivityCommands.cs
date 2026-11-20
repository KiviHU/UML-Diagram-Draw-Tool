using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

/// <summary>Miért nem húzható egy él két aktivitás-csomópont között.</summary>
public enum ActivityEdgeIssue { None, NotANode, FromFinal, ToInitial, SelfOnControl, NotInRegion, TargetInsideRegion }

/// <summary>Az aktivitásdiagram méretei.</summary>
public static class ActivityGeometry
{
    public static readonly Vector2 ActionSize = new(120, 50);
    public static readonly Vector2 EventSize = new(120, 50);
    public static readonly Vector2 TimeEventSize = new(56, 56);
    public static readonly Vector2 InitialSize = new(16, 16);
    public static readonly Vector2 ActivityFinalSize = new(26, 26);
    public static readonly Vector2 FlowFinalSize = new(22, 22);
    public static readonly Vector2 DecisionSize = new(34, 34);
    public static readonly Vector2 BarSize = new(96, 8);
    public static readonly Vector2 ObjectSize = new(100, 44);
    public static readonly Vector2 PartitionSize = new(240, 420);
    public static readonly Vector2 RegionSize = new(260, 180);

    public static Vector2 DefaultSize(ActivityNodeKind kind) => kind switch
    {
        ActivityNodeKind.Initial => InitialSize,
        ActivityNodeKind.ActivityFinal => ActivityFinalSize,
        ActivityNodeKind.FlowFinal => FlowFinalSize,
        ActivityNodeKind.Decision or ActivityNodeKind.Merge => DecisionSize,
        ActivityNodeKind.Fork or ActivityNodeKind.Join => BarSize,
        ActivityNodeKind.Object => ObjectSize,
        ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal => EventSize,
        ActivityNodeKind.AcceptTimeEvent => TimeEventSize,
        _ => ActionSize,
    };
}

/// <summary>Az aktivitásdiagram parancsai: csomópont és él felvétele, szövegek, partíciók. Mind egy visszavonási lépés.</summary>
public static class ActivityCommands
{
    /// <summary>
    /// Az aktivitást a diagram azonosítójával hozza létre (üres diagram is hivatkozhat rá). Meglévőt nem ír felül:
    /// null parancsot ad, ha az aktivitás már megvan.
    /// </summary>
    public static ICommand? CreateActivity(UmlModel model, Diagram diagram, string name)
    {
        if (diagram.Kind != DiagramKind.Activity || model.Find(diagram.Id) is not null) return null;
        return new AddElementCommand(model, new UmlActivity(diagram.Id) { Name = name }, "Aktivitás létrehozása");
    }

    /// <summary>Új csomópont a modellbe és a diagramra. A név és szöveg opcionális.</summary>
    public static ICommand AddNode(UmlModel model, Diagram diagram, UmlActivity activity, ActivityNodeKind kind,
        Vector2 position, string? name = null, string? text = null) =>
        CreateNode(model, diagram, activity, kind, position, name, text).Command;

    /// <summary>
    /// Mint az <see cref="AddNode"/>, de a létrehozott csomópontot is visszaadja, és a méret megadható. Ha a csomópont
    /// közepe egy partíció (sáv) fölé esik, a csomópont abba a partícióba kerül.
    /// </summary>
    public static (ICommand Command, UmlActivityNode Node) CreateNode(UmlModel model, Diagram diagram, UmlActivity activity,
        ActivityNodeKind kind, Vector2 position, string? name = null, string? text = null, Vector2? size = null)
    {
        var nodeSize = size ?? ActivityGeometry.DefaultSize(kind);
        var node = new UmlActivityNode(ElementId.New(), kind)
        {
            Name = name, Text = text, OwnerId = activity.Id,
            PartitionId = PartitionAt(model, diagram, position + nodeSize / 2f),
        };
        var command = new CompositeCommand("Csomópont létrehozása", new ICommand[]
        {
            new AddElementCommand(model, node),
            new AddNodeCommand(diagram, new DiagramNode(node.Id, position, nodeSize)),
        });
        return (command, node);
    }

    /// <summary>Új partíció (sáv) a diagramon: a modellelem és a háttérben álló, nagy csomópont egy lépésben.</summary>
    public static (ICommand Command, UmlPartition Partition) CreatePartition(UmlModel model, Diagram diagram, UmlActivity activity,
        string name, Vector2 position, Vector2? size = null)
    {
        var partition = new UmlPartition(ElementId.New()) { Name = name, OwnerId = activity.Id };
        var lane = new DiagramNode(partition.Id, position, size ?? ActivityGeometry.PartitionSize) { ZOrder = PartitionZOrder };
        var command = new CompositeCommand("Partíció létrehozása", new ICommand[]
        {
            new AddElementCommand(model, partition),
            new AddNodeCommand(diagram, lane),
        });
        return (command, partition);
    }

    /// <summary>A partíciók a csomópontok mögött állnak.</summary>
    public const int PartitionZOrder = -1000;

    /// <summary>A megszakítható régiók a partíciók fölött, de a csomópontok mögött állnak.</summary>
    public const int RegionZOrder = -900;

    /// <summary>Új megszakítható régió a diagramon: a modellelem és a háttérben álló szaggatott keret egy lépésben.</summary>
    public static (ICommand Command, UmlInterruptibleRegion Region) CreateRegion(UmlModel model, Diagram diagram, UmlActivity activity,
        string name, Vector2 position, Vector2? size = null)
    {
        var region = new UmlInterruptibleRegion(ElementId.New()) { Name = name, OwnerId = activity.Id };
        var frame = new DiagramNode(region.Id, position, size ?? ActivityGeometry.RegionSize) { ZOrder = RegionZOrder };
        var command = new CompositeCommand("Megszakítható régió létrehozása", new ICommand[]
        {
            new AddElementCommand(model, region),
            new AddNodeCommand(diagram, frame),
        });
        return (command, region);
    }

    /// <summary>A pontot körülvevő megszakítható régió (a legkisebb területű, ha több is körülveszi); null, ha nincs.</summary>
    public static DiagramNode? RegionAt(UmlModel model, Diagram diagram, Vector2 point)
    {
        DiagramNode? best = null;
        foreach (var frame in diagram.Nodes)
        {
            if (model.Find(frame.ElementId) is not UmlInterruptibleRegion) continue;
            var max = frame.Position + frame.Size;
            if (point.X < frame.Position.X || point.X > max.X || point.Y < frame.Position.Y || point.Y > max.Y) continue;
            if (best is null || frame.Size.X * frame.Size.Y < best.Size.X * best.Size.Y) best = frame;
        }
        return best;
    }

    /// <summary>
    /// A megszakító él húzhatósága: a forrás a régióban álló csomópont vagy maga a régió, a cél pedig a régión kívül álló
    /// csomópont. A közönséges folyam szabályai (nem kezdőbe fut, nem végsőből indul) itt is érvényesek.
    /// </summary>
    public static ActivityEdgeIssue CheckInterruptingEdge(UmlModel model, Diagram diagram, ElementId source, ElementId target)
    {
        if (model.Find(target) is not UmlActivityNode to) return ActivityEdgeIssue.NotANode;
        if (to.Kind == ActivityNodeKind.Initial) return ActivityEdgeIssue.ToInitial;

        DiagramNode? region;
        if (model.Find(source) is UmlInterruptibleRegion)
        {
            region = diagram.Nodes.FirstOrDefault(n => n.ElementId == source);
        }
        else if (model.Find(source) is UmlActivityNode from)
        {
            if (from.IsFinal) return ActivityEdgeIssue.FromFinal;
            var sourceNode = diagram.Nodes.FirstOrDefault(n => n.ElementId == source);
            region = sourceNode is null ? null : RegionAt(model, diagram, sourceNode.Position + sourceNode.Size / 2f);
        }
        else
        {
            return ActivityEdgeIssue.NotANode;
        }
        if (region is null) return ActivityEdgeIssue.NotInRegion;

        var targetNode = diagram.Nodes.FirstOrDefault(n => n.ElementId == target);
        if (targetNode is not null)
        {
            var center = targetNode.Position + targetNode.Size / 2f;
            var max = region.Position + region.Size;
            if (center.X >= region.Position.X && center.X <= max.X && center.Y >= region.Position.Y && center.Y <= max.Y)
                return ActivityEdgeIssue.TargetInsideRegion;
        }
        return ActivityEdgeIssue.None;
    }

    /// <summary>Megszakító él a régióból (vagy a benne álló csomópontból) a régión kívüli csomópontba. Érvénytelen élre kivételt dob.</summary>
    public static ICommand ConnectInterrupting(UmlModel model, Diagram diagram, ElementId source, ElementId target, string? guard = null)
    {
        var issue = CheckInterruptingEdge(model, diagram, source, target);
        if (issue != ActivityEdgeIssue.None)
            throw new InvalidOperationException($"A megszakító él nem húzható: {issue}.");

        var edge = new UmlActivityEdge(ElementId.New(), source, target)
        {
            Guard = string.IsNullOrWhiteSpace(guard) ? null : guard,
            IsInterrupting = true,
            OwnerId = model.Find(source)?.OwnerId,
        };
        return new CompositeCommand("Megszakító él rajzolása", new ICommand[]
        {
            new AddElementCommand(model, edge),
            new AddEdgeCommand(diagram, new DiagramEdge(edge.Id, source, target)),
        });
    }

    /// <summary>A pont alatti partíció (a diagramon álló sáv); több egymást fedő sávnál a legkisebb területű. Null, ha nincs.</summary>
    public static ElementId? PartitionAt(UmlModel model, Diagram diagram, Vector2 point)
    {
        DiagramNode? best = null;
        foreach (var lane in diagram.Nodes)
        {
            if (model.Find(lane.ElementId) is not UmlPartition) continue;
            var max = lane.Position + lane.Size;
            if (point.X < lane.Position.X || point.X > max.X || point.Y < lane.Position.Y || point.Y > max.Y) continue;
            if (best is null || lane.Size.X * lane.Size.Y < best.Size.X * best.Size.Y) best = lane;
        }
        return best?.ElementId;
    }

    /// <summary>
    /// Mozgatás után a csomópontok partícióhoz rendelését igazítja a sávok és a csomópontok új helyéhez. A <paramref name="moved"/>
    /// a mozgatott gyökércsomópontok, a <paramref name="delta"/> az eltolás (a modell még a mozgatás előtti állapotban van).
    /// Null, ha semmi sem változik.
    /// </summary>
    public static ICommand? ReassignPartitions(UmlModel model, Diagram diagram, IEnumerable<DiagramNode> moved, Vector2 delta)
    {
        var movedIds = moved.Select(n => n.ElementId).ToHashSet();
        Vector2 Shift(DiagramNode n) => movedIds.Contains(n.ElementId) ? delta : Vector2.Zero;

        // A sávok új helye.
        var lanes = diagram.Nodes
            .Where(n => model.Find(n.ElementId) is UmlPartition)
            .Select(n => (Node: n, Min: n.Position + Shift(n), Max: n.Position + Shift(n) + n.Size))
            .ToList();

        var commands = new List<ICommand>();
        foreach (var node in diagram.Nodes)
        {
            if (model.Find(node.ElementId) is not UmlActivityNode activityNode) continue;
            var center = node.Position + Shift(node) + node.Size / 2f;
            var inside = lanes.Where(l => center.X >= l.Min.X && center.X <= l.Max.X && center.Y >= l.Min.Y && center.Y <= l.Max.Y)
                .OrderBy(l => (l.Max.X - l.Min.X) * (l.Max.Y - l.Min.Y)).FirstOrDefault();
            var target = inside.Node?.ElementId;
            if (target != activityNode.PartitionId) commands.Add(SetPartition(activityNode, target));
        }
        return commands.Count == 0 ? null : new CompositeCommand("Partíció", commands);
    }

    /// <summary>Az él húzhatósága: a kezdőbe nem fut él, a végsőből nem indul, a vezérlő csomópont nem köthető önmagához.</summary>
    public static ActivityEdgeIssue CheckEdge(UmlModel model, ElementId source, ElementId target)
    {
        if (model.Find(source) is not UmlActivityNode from || model.Find(target) is not UmlActivityNode to)
            return ActivityEdgeIssue.NotANode;
        if (from.IsFinal) return ActivityEdgeIssue.FromFinal;
        if (to.Kind == ActivityNodeKind.Initial) return ActivityEdgeIssue.ToInitial;
        if (source == target && from.IsControl) return ActivityEdgeIssue.SelfOnControl;
        return ActivityEdgeIssue.None;
    }

    /// <summary>
    /// Él két csomópont között. Objektumfolyam, ha valamelyik vég objektumcsomópont. Érvénytelen élre
    /// <see cref="InvalidOperationException"/>-t dob (a hívó előbb a <see cref="CheckEdge"/>-et használja).
    /// </summary>
    public static ICommand Connect(UmlModel model, Diagram diagram, ElementId source, ElementId target, string? guard = null)
    {
        var issue = CheckEdge(model, source, target);
        if (issue != ActivityEdgeIssue.None)
            throw new InvalidOperationException($"Az él nem húzható: {issue}.");

        var edge = new UmlActivityEdge(ElementId.New(), source, target)
        {
            Guard = string.IsNullOrWhiteSpace(guard) ? null : guard,
            IsObjectFlow = model.Find(source) is UmlActivityNode { Kind: ActivityNodeKind.Object }
                        || model.Find(target) is UmlActivityNode { Kind: ActivityNodeKind.Object },
            OwnerId = (model.Find(source) as UmlActivityNode)?.OwnerId,
        };
        return new CompositeCommand("Folyam rajzolása", new ICommand[]
        {
            new AddElementCommand(model, edge),
            new AddEdgeCommand(diagram, new DiagramEdge(edge.Id, source, target)),
        });
    }

    /// <summary>A közönséges és a megszakító él közötti váltás.</summary>
    public static ICommand SetInterrupting(UmlActivityEdge edge, bool value) =>
        new SetValueCommand<bool>("Megszakító él", edge.IsInterrupting, value, v => edge.IsInterrupting = v);

    public static ICommand SetGuard(UmlActivityEdge edge, string? guard)
    {
        var value = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim();
        return new SetValueCommand<string?>("Őrfeltétel", edge.Guard, value, v => edge.Guard = v);
    }

    public static ICommand SetWeight(UmlActivityEdge edge, string? weight)
    {
        var value = string.IsNullOrWhiteSpace(weight) ? null : weight.Trim();
        return new SetValueCommand<string?>("Súly", edge.Weight, value, v => edge.Weight = v);
    }

    public static ICommand SetText(UmlActivityNode node, string? text)
    {
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return new SetValueCommand<string?>("Szöveg", node.Text, value, v => node.Text = v);
    }

    public static ICommand SetCalledActivity(UmlActivityNode node, ElementId? activity) =>
        new SetValueCommand<ElementId?>("Hívott aktivitás", node.CalledActivityId, activity, v => node.CalledActivityId = v);

    public static ICommand SetPartition(UmlActivityNode node, ElementId? partition) =>
        new SetValueCommand<ElementId?>("Partíció", node.PartitionId, partition, v => node.PartitionId = v);

    /// <summary>Új partíció az aktivitásban.</summary>
    public static ICommand AddPartition(UmlModel model, UmlActivity activity, string name) =>
        new AddElementCommand(model, new UmlPartition(ElementId.New()) { Name = name, OwnerId = activity.Id }, "Partíció létrehozása");

    /// <summary>A partíció törlése: a tagjai partíció nélkül maradnak (a csomópontok nem törlődnek).</summary>
    public static ICommand DeletePartition(UmlModel model, UmlPartition partition)
    {
        var commands = new List<ICommand>();
        foreach (var node in model.Elements.OfType<UmlActivityNode>().Where(n => n.PartitionId == partition.Id))
            commands.Add(SetPartition(node, null));
        commands.Add(new DeleteFromModelCommand(model, partition.Id, "Partíció törlése"));
        return new CompositeCommand("Partíció törlése", commands);
    }
}
