using UmlTool.Core.Model;

namespace UmlTool.Core.Validation;

public enum ValidationSeverity { Warning, Error }

/// <summary>
/// A validációs hiba kódja. A Core nem tartalmaz szöveget: az App a kódot fordítja le (kulcs: "validation.&lt;kód&gt;").
/// </summary>
public enum ValidationCode
{
    EmptyName,
    DuplicateName,
    DuplicateMember,
    EmptyMemberName,
    EmptyEnumeration,
    DanglingRelationship,
    SelfGeneralization,
    InheritanceCycle,
    DanglingNode,
    DanglingEdge,
    UnknownEdgeElement,

    // aktivitásdiagram
    NoInitialNode,
    InitialHasIncoming,
    FinalHasOutgoing,
    DeadEndNode,
    DecisionTooFewOutgoing,
    DecisionEdgeWithoutGuard,
    MergeTooFewIncoming,
    ForkTooFewOutgoing,
    JoinTooFewIncoming,
    UnreachableNode,
    DanglingPartition,
    DanglingCall,
}

/// <param name="ElementId">A hibás elem (a panelből erre lehet ugrani); lehet null.</param>
/// <param name="Detail">Kiegészítő adat a szöveghez (például a duplikált név); nem lokalizált.</param>
public sealed record ValidationIssue(ValidationCode Code, ValidationSeverity Severity, ElementId? ElementId, string? Detail = null);

/// <summary>
/// Alapvető modellvalidáció: üres és duplikált nevek, lógó hivatkozások és élek, öröklési körök. Csak olvas: nem módosítja a
/// modellt, és sosem dob kivételt hibás modell esetén sem (a hibákat éppen jelenteni kell).
/// </summary>
public static class ModelValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(UmlModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var issues = new List<ValidationIssue>();

        CheckNames(model, issues);
        CheckMembers(model, issues);
        CheckRelationships(model, issues);
        CheckInheritanceCycles(model, issues);
        CheckActivities(model, issues);
        foreach (var diagram in model.Diagrams) CheckDiagram(model, diagram, issues);
        return issues;
    }

    // ---- nevek ----

    private static bool IsNamed(UmlElement e) => e is UmlClassifier or UmlEnumeration or UmlPackage;

    private static void CheckNames(UmlModel model, List<ValidationIssue> issues)
    {
        var seen = new HashSet<(string Owner, string Name)>();
        foreach (var element in model.Elements.Where(IsNamed))
        {
            if (string.IsNullOrWhiteSpace(element.Name))
            {
                issues.Add(new ValidationIssue(ValidationCode.EmptyName, ValidationSeverity.Warning, element.Id));
                continue;
            }

            // Egy csomagban (vagy a gyökérben) két azonos nevű elem zavaró: az első rendben van, a többi duplikált.
            if (!seen.Add((element.OwnerId?.Value ?? "", element.Name)))
                issues.Add(new ValidationIssue(ValidationCode.DuplicateName, ValidationSeverity.Warning, element.Id, element.Name));

            if (element is UmlEnumeration { Literals.Count: 0 })
                issues.Add(new ValidationIssue(ValidationCode.EmptyEnumeration, ValidationSeverity.Warning, element.Id));
        }
    }

    private static void CheckMembers(UmlModel model, List<ValidationIssue> issues)
    {
        foreach (var classifier in model.Elements.OfType<UmlClassifier>())
        {
            var properties = new HashSet<string>();
            foreach (var property in classifier.Properties)
            {
                if (string.IsNullOrWhiteSpace(property.Name))
                    issues.Add(new ValidationIssue(ValidationCode.EmptyMemberName, ValidationSeverity.Warning, classifier.Id));
                else if (!properties.Add(property.Name))
                    issues.Add(new ValidationIssue(ValidationCode.DuplicateMember, ValidationSeverity.Warning, classifier.Id, property.Name));
            }

            // A túlterhelés érvényes: csak az azonos névvel és azonos paramétertípusokkal rendelkező művelet duplikált.
            var operations = new HashSet<string>();
            foreach (var operation in classifier.Operations)
            {
                if (string.IsNullOrWhiteSpace(operation.Name))
                {
                    issues.Add(new ValidationIssue(ValidationCode.EmptyMemberName, ValidationSeverity.Warning, classifier.Id));
                    continue;
                }
                var signature = operation.Name + "(" + string.Join(",", operation.Parameters.Select(p => p.Type ?? "")) + ")";
                if (!operations.Add(signature))
                    issues.Add(new ValidationIssue(ValidationCode.DuplicateMember, ValidationSeverity.Warning, classifier.Id, signature));
            }
        }
    }

    // ---- kapcsolatok ----

    private static void CheckRelationships(UmlModel model, List<ValidationIssue> issues)
    {
        foreach (var relationship in model.Elements.OfType<UmlRelationship>())
        {
            if (relationship.Ends.Any(end => model.Find(end) is null))
                issues.Add(new ValidationIssue(ValidationCode.DanglingRelationship, ValidationSeverity.Error, relationship.Id));
            else if (relationship is UmlGeneralization g && g.Specific == g.General)
                issues.Add(new ValidationIssue(ValidationCode.SelfGeneralization, ValidationSeverity.Error, relationship.Id));
        }
    }

    private static void CheckInheritanceCycles(UmlModel model, List<ValidationIssue> issues)
    {
        var parents = new Dictionary<ElementId, List<ElementId>>();
        foreach (var g in model.Elements.OfType<UmlGeneralization>().Where(g => g.Specific != g.General))
        {
            if (!parents.TryGetValue(g.Specific, out var list)) parents[g.Specific] = list = new List<ElementId>();
            list.Add(g.General);
        }

        var reported = new HashSet<ElementId>();
        foreach (var start in parents.Keys)
        {
            if (!ReachesItself(start, parents) || !reported.Add(start)) continue;
            issues.Add(new ValidationIssue(ValidationCode.InheritanceCycle, ValidationSeverity.Error, start, model.Find(start)?.Name));
        }
    }

    private static bool ReachesItself(ElementId start, Dictionary<ElementId, List<ElementId>> parents)
    {
        var visited = new HashSet<ElementId>();
        var stack = new Stack<ElementId>(parents.GetValueOrDefault(start) ?? new List<ElementId>());
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == start) return true;
            if (!visited.Add(current)) continue;
            foreach (var next in parents.GetValueOrDefault(current) ?? new List<ElementId>()) stack.Push(next);
        }
        return false;
    }

    // ---- aktivitások ----

    private static void CheckActivities(UmlModel model, List<ValidationIssue> issues)
    {
        foreach (var activity in model.Elements.OfType<UmlActivity>())
        {
            var nodes = model.Elements.OfType<UmlActivityNode>().Where(n => n.OwnerId == activity.Id).ToList();
            if (nodes.Count == 0) continue;

            if (!nodes.Any(n => n.Kind == ActivityNodeKind.Initial))
                issues.Add(new ValidationIssue(ValidationCode.NoInitialNode, ValidationSeverity.Warning, activity.Id, activity.Name));

            foreach (var node in nodes)
            {
                var incoming = Activities.Incoming(model, node.Id).Count();
                var outgoing = Activities.Outgoing(model, node.Id).ToList();

                switch (node.Kind)
                {
                    case ActivityNodeKind.Initial when incoming > 0:
                        issues.Add(new ValidationIssue(ValidationCode.InitialHasIncoming, ValidationSeverity.Error, node.Id));
                        break;
                    case ActivityNodeKind.ActivityFinal or ActivityNodeKind.FlowFinal when outgoing.Count > 0:
                        issues.Add(new ValidationIssue(ValidationCode.FinalHasOutgoing, ValidationSeverity.Error, node.Id));
                        break;
                    case ActivityNodeKind.Decision:
                        if (outgoing.Count < 2)
                            issues.Add(new ValidationIssue(ValidationCode.DecisionTooFewOutgoing, ValidationSeverity.Warning, node.Id));
                        else if (outgoing.Any(e => string.IsNullOrWhiteSpace(e.Guard)))
                            issues.Add(new ValidationIssue(ValidationCode.DecisionEdgeWithoutGuard, ValidationSeverity.Warning, node.Id));
                        break;
                    case ActivityNodeKind.Merge when incoming < 2:
                        issues.Add(new ValidationIssue(ValidationCode.MergeTooFewIncoming, ValidationSeverity.Warning, node.Id));
                        break;
                    case ActivityNodeKind.Fork when outgoing.Count < 2:
                        issues.Add(new ValidationIssue(ValidationCode.ForkTooFewOutgoing, ValidationSeverity.Warning, node.Id));
                        break;
                    case ActivityNodeKind.Join when incoming < 2:
                        issues.Add(new ValidationIssue(ValidationCode.JoinTooFewIncoming, ValidationSeverity.Warning, node.Id));
                        break;
                }

                // zsákutca: a végsőn kívül minden csomópontnak kell kimenő éle (az objektumcsomópont is továbbad)
                if (!node.IsFinal && outgoing.Count == 0 && node.Kind != ActivityNodeKind.Decision)
                    issues.Add(new ValidationIssue(ValidationCode.DeadEndNode, ValidationSeverity.Warning, node.Id));

                if (node.PartitionId is { } partitionId
                    && (model.Find(partitionId) is not UmlPartition partition || partition.OwnerId != activity.Id))
                    issues.Add(new ValidationIssue(ValidationCode.DanglingPartition, ValidationSeverity.Error, node.Id));

                if (node.CalledActivityId is { } called && model.Find(called) is not UmlActivity)
                    issues.Add(new ValidationIssue(ValidationCode.DanglingCall, ValidationSeverity.Error, node.Id));
            }

            CheckReachability(model, nodes, issues);
        }
    }

    /// <summary>A kezdő csomópontokból az éleken át el nem érhető csomópontok (csak ha van kezdő csomópont).</summary>
    private static void CheckReachability(UmlModel model, List<UmlActivityNode> nodes, List<ValidationIssue> issues)
    {
        var starts = nodes.Where(n => n.Kind == ActivityNodeKind.Initial).Select(n => n.Id).ToList();
        if (starts.Count == 0) return;

        var reached = new HashSet<ElementId>(starts);
        var pending = new Stack<ElementId>(starts);
        while (pending.Count > 0)
            foreach (var edge in Activities.Outgoing(model, pending.Pop()))
                if (reached.Add(edge.Target)) pending.Push(edge.Target);

        foreach (var node in nodes.Where(n => !reached.Contains(n.Id)))
            issues.Add(new ValidationIssue(ValidationCode.UnreachableNode, ValidationSeverity.Warning, node.Id));
    }

    // ---- diagramok ----

    private static void CheckDiagram(UmlModel model, Diagram diagram, List<ValidationIssue> issues)
    {
        var nodeIds = diagram.Nodes.Select(n => n.ElementId).ToHashSet();

        foreach (var node in diagram.Nodes.Where(n => model.Find(n.ElementId) is null))
            issues.Add(new ValidationIssue(ValidationCode.DanglingNode, ValidationSeverity.Error, node.ElementId, diagram.Name));

        foreach (var edge in diagram.Edges)
        {
            if (model.Find(edge.ElementId) is null)
                issues.Add(new ValidationIssue(ValidationCode.UnknownEdgeElement, ValidationSeverity.Error, edge.ElementId, diagram.Name));
            else if (!nodeIds.Contains(edge.SourceNodeId) || !nodeIds.Contains(edge.TargetNodeId))
                issues.Add(new ValidationIssue(ValidationCode.DanglingEdge, ValidationSeverity.Error, edge.ElementId, diagram.Name));
        }
    }
}
