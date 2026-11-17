using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

/// <summary>Miért nem húzható egy él két aktivitás-csomópont között.</summary>
public enum ActivityEdgeIssue { None, NotANode, FromFinal, ToInitial, SelfOnControl }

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
        Vector2 position, string? name = null, string? text = null)
    {
        var node = new UmlActivityNode(ElementId.New(), kind) { Name = name, Text = text, OwnerId = activity.Id };
        return new CompositeCommand("Csomópont létrehozása", new ICommand[]
        {
            new AddElementCommand(model, node),
            new AddNodeCommand(diagram, new DiagramNode(node.Id, position, ActivityGeometry.DefaultSize(kind))),
        });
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
