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

    // szekvenciadiagram
    MessageBeforeCreate,
    MessageAfterDestroy,
    DuplicateCreate,
    CreateToSelf,
    ReplyWithoutCall,
    EmptyMessageName,
    FragmentWithoutOperand,
    EmptyOperand,
    AltSingleOperand,
    FragmentInterleaved,

    // használati eset diagram
    IsolatedActor,
    IsolatedUseCase,
    IncludeCycle,
    MixedGeneralization,
    UnknownExtensionPoint,
    DanglingSubject,

    // osztálydiagram
    InvalidRealization,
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
        CheckSequences(model, issues);
        CheckUseCases(model, issues);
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
            else if (relationship is UmlRealization r && !(model.Find(r.Client) is UmlClass && model.Find(r.Supplier) is UmlInterface))
                issues.Add(new ValidationIssue(ValidationCode.InvalidRealization, ValidationSeverity.Error, relationship.Id));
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
                // Az akció pinjein át futó folyamok az akció folyamai is.
                var ids = WithPins(model, node.Id);
                var incoming = ids.Sum(id => Activities.Incoming(model, id).Count());
                var outgoing = ids.SelectMany(id => Activities.Outgoing(model, id)).ToList();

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
                if (!node.IsFinal && !node.IsPin && outgoing.Count == 0 && node.Kind is not (ActivityNodeKind.Decision
                        or ActivityNodeKind.DataStore or ActivityNodeKind.ActivityParameter))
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

    private static ElementId? HostOf(UmlModel model, ElementId node) =>
        model.Find(node) is UmlActivityNode { IsPin: true }
            ? model.Diagrams.SelectMany(d => d.Nodes).FirstOrDefault(n => n.ElementId == node && n.ParentNodeId is not null)?.ParentNodeId
            : null;

    private static List<ElementId> WithPins(UmlModel model, ElementId node)
    {
        var ids = new List<ElementId> { node };
        ids.AddRange(model.Diagrams.SelectMany(d => d.Nodes)
            .Where(n => n.ParentNodeId == node && model.Find(n.ElementId) is UmlActivityNode { IsPin: true })
            .Select(n => n.ElementId).Distinct());
        return ids;
    }

    /// <summary>A kezdő csomópontokból az éleken át el nem érhető csomópontok (csak ha van kezdő csomópont).</summary>
    private static void CheckReachability(UmlModel model, List<UmlActivityNode> nodes, List<ValidationIssue> issues)
    {
        var starts = nodes.Where(n => n.Kind == ActivityNodeKind.Initial).Select(n => n.Id).ToList();
        if (starts.Count == 0) return;

        var reached = new HashSet<ElementId>(starts);
        var pending = new Stack<ElementId>(starts);
        while (pending.Count > 0)
            foreach (var edge in WithPins(model, pending.Pop()).SelectMany(id => Activities.Outgoing(model, id)))
            {
                var target = HostOf(model, edge.Target) ?? edge.Target;
                if (reached.Add(target)) pending.Push(target);
            }

        foreach (var node in nodes.Where(n => !reached.Contains(n.Id) && !n.IsPin
                     && n.Kind is not (ActivityNodeKind.DataStore or ActivityNodeKind.ActivityParameter)))
            issues.Add(new ValidationIssue(ValidationCode.UnreachableNode, ValidationSeverity.Warning, node.Id));
    }

    // ---- használati esetek ----

    private static void CheckUseCases(UmlModel model, List<ValidationIssue> issues)
    {
        foreach (var element in model.Elements.Where(e => e is UmlActor or UmlUseCase or UmlSubject))
            if (string.IsNullOrWhiteSpace(element.Name))
                issues.Add(new ValidationIssue(ValidationCode.EmptyName, ValidationSeverity.Warning, element.Id));

        foreach (var actor in model.Elements.OfType<UmlActor>())
            if (!UseCases.RelationshipsOf(model, actor.Id).Any())
                issues.Add(new ValidationIssue(ValidationCode.IsolatedActor, ValidationSeverity.Warning, actor.Id, actor.Name));

        foreach (var useCase in model.Elements.OfType<UmlUseCase>())
        {
            if (!UseCases.RelationshipsOf(model, useCase.Id).Any())
                issues.Add(new ValidationIssue(ValidationCode.IsolatedUseCase, ValidationSeverity.Warning, useCase.Id, useCase.Name));

            if (useCase.SubjectId is { } subjectId && model.Find(subjectId) is not UmlSubject)
                issues.Add(new ValidationIssue(ValidationCode.DanglingSubject, ValidationSeverity.Error, useCase.Id, useCase.Name));

            // A körkörös tartalmazás értelmetlen: a használati eset (közvetve) önmagát tartalmazná.
            if (UseCases.IncludedBy(model, useCase.Id).Contains(useCase.Id))
                issues.Add(new ValidationIssue(ValidationCode.IncludeCycle, ValidationSeverity.Error, useCase.Id, useCase.Name));
        }

        foreach (var generalization in model.Elements.OfType<UmlGeneralization>())
        {
            var specific = model.Find(generalization.Specific);
            var general = model.Find(generalization.General);
            if (specific is UmlActor && general is UmlUseCase || specific is UmlUseCase && general is UmlActor)
                issues.Add(new ValidationIssue(ValidationCode.MixedGeneralization, ValidationSeverity.Error, generalization.Id));
        }

        foreach (var extend in model.Elements.OfType<UmlExtend>())
        {
            if (string.IsNullOrWhiteSpace(extend.ExtensionPoint) || model.Find(extend.Base) is not UmlUseCase baseCase) continue;
            if (!baseCase.ExtensionPoints.Contains(extend.ExtensionPoint!.Trim()))
                issues.Add(new ValidationIssue(ValidationCode.UnknownExtensionPoint, ValidationSeverity.Warning, extend.Id, extend.ExtensionPoint));
        }
    }

    // ---- szekvenciák ----

    private static void CheckSequences(UmlModel model, List<ValidationIssue> issues)
    {
        foreach (var interaction in model.Elements.OfType<UmlInteraction>())
        {
            var messages = Sequences.Messages(model, interaction.Id);
            var fragments = model.Elements.OfType<UmlCombinedFragment>()
                .Where(f => Sequences.OwningInteraction(model, f)?.Id == interaction.Id).ToList();
            if (messages.Count == 0 && fragments.Count == 0) continue;

            // Életvonalak: legfeljebb egy létrehozás.
            foreach (var group in messages.Where(m => m.Kind == MessageKind.Create).GroupBy(m => m.Target).Where(g => g.Count() > 1))
                issues.Add(new ValidationIssue(ValidationCode.DuplicateCreate, ValidationSeverity.Error, group.Key, model.Find(group.Key)?.Name));

            var paired = Sequences.Activations(model, interaction.Id)
                .Where(a => a.EndMessage is not null).Select(a => a.EndMessage!.Value).ToHashSet();
            var spans = new Dictionary<ElementId, LifelineSpan>();

            foreach (var message in messages)
            {
                if (message.Kind == MessageKind.Create && message.Source == message.Target)
                    issues.Add(new ValidationIssue(ValidationCode.CreateToSelf, ValidationSeverity.Error, message.Id, message.Name));
                if (message.Kind is MessageKind.Sync or MessageKind.Async && string.IsNullOrWhiteSpace(message.Name))
                    issues.Add(new ValidationIssue(ValidationCode.EmptyMessageName, ValidationSeverity.Warning, message.Id));
                if (message.Kind == MessageKind.Reply && !paired.Contains(message.Id))
                    issues.Add(new ValidationIssue(ValidationCode.ReplyWithoutCall, ValidationSeverity.Warning, message.Id, message.Name));

                foreach (var end in new[] { message.Source, message.Target }.Distinct())
                {
                    if (model.Find(end) is not UmlLifeline) continue; // a lógó véget a DanglingRelationship jelzi
                    if (!spans.TryGetValue(end, out var span)) spans[end] = span = Sequences.SpanOf(model, interaction.Id, end);

                    if (span.CreatedAt is { } created && message.Order < created)
                        issues.Add(new ValidationIssue(ValidationCode.MessageBeforeCreate, ValidationSeverity.Error, message.Id, model.Find(end)?.Name));
                    else if (span.DestroyedAt is { } destroyed && message.Order > destroyed)
                        issues.Add(new ValidationIssue(ValidationCode.MessageAfterDestroy, ValidationSeverity.Error, message.Id, model.Find(end)?.Name));
                }
            }

            foreach (var fragment in fragments) CheckFragment(model, fragment, messages, issues);
        }
    }

    private static void CheckFragment(UmlModel model, UmlCombinedFragment fragment, List<UmlMessage> messages, List<ValidationIssue> issues)
    {
        var operands = Sequences.Operands(model, fragment.Id);
        var op = fragment.Operator.ToString().ToLowerInvariant();
        if (operands.Count == 0)
        {
            issues.Add(new ValidationIssue(ValidationCode.FragmentWithoutOperand, ValidationSeverity.Error, fragment.Id, op));
            return;
        }
        if (fragment.Operator == InteractionOperator.Alt && operands.Count == 1)
            issues.Add(new ValidationIssue(ValidationCode.AltSingleOperand, ValidationSeverity.Warning, fragment.Id));

        // Az operandusok egymás után állnak, és a fragmens területére nem esik idegen üzenet.
        var interleaved = false;
        (double First, double Last)? previous = null;
        foreach (var operand in operands)
        {
            if (Sequences.Extent(model, operand) is not { } extent)
            {
                issues.Add(new ValidationIssue(ValidationCode.EmptyOperand, ValidationSeverity.Warning, operand.Id, operand.Guard));
                continue;
            }
            if (previous is { } p && p.Last >= extent.First) interleaved = true;
            previous = extent;
        }

        if (Sequences.Extent(model, fragment) is { } whole)
        {
            var own = Sequences.MessagesWithin(model, fragment).Select(m => m.Id).ToHashSet();
            if (messages.Any(m => !own.Contains(m.Id) && m.Order > whole.First && m.Order < whole.Last)) interleaved = true;
        }
        if (interleaved)
            issues.Add(new ValidationIssue(ValidationCode.FragmentInterleaved, ValidationSeverity.Error, fragment.Id, op));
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
