using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using UmlTool.Core.Model;

namespace UmlTool.Persistence;

/// <summary>A .umlproj fájl (olvasható, behúzott JSON) mentése és betöltése. A mentés atomi.</summary>
public sealed class UmlProjectStore : IProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void Save(UmlProject project, string path)
    {
        ArgumentNullException.ThrowIfNull(project);
        var json = JsonSerializer.Serialize(ToDto(project), Options);

        // Ideiglenes fájlba írunk, majd átnevezzük: összeomlás közben sem csonkul a meglévő mentés.
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    public UmlProject Load(string path)
    {
        ProjectDto dto;
        try
        {
            dto = JsonSerializer.Deserialize<ProjectDto>(File.ReadAllText(path), Options)
                ?? throw new InvalidDataException("A projektfájl üres.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("A projektfájl nem érvényes JSON.", ex);
        }

        if (dto.FormatVersion < 1 || dto.FormatVersion > UmlProject.CurrentFormatVersion)
            throw new InvalidDataException($"Nem támogatott formátumverzió: {dto.FormatVersion}.");

        return FromDto(dto);
    }

    // ---- Core -> DTO ----

    private static ProjectDto ToDto(UmlProject project)
    {
        var dto = new ProjectDto
        {
            FormatVersion = UmlProject.CurrentFormatVersion,
            Name = project.Model.Name,
            ModelId = project.Model.Id.Value,
        };

        foreach (var element in project.Model.Elements)
            dto.Elements.Add(ToDto(element));

        foreach (var diagram in project.Diagrams)
        {
            var d = new DiagramDto { Id = diagram.Id.Value, Name = diagram.Name, Kind = diagram.Kind.ToString() };
            foreach (var n in diagram.Nodes)
                d.Nodes.Add(new NodeDto
                {
                    ElementId = n.ElementId.Value, X = n.Position.X, Y = n.Position.Y,
                    Width = n.Size.X, Height = n.Size.Y, ZOrder = n.ZOrder,
                    ParentNodeId = n.ParentNodeId?.Value,
                });
            foreach (var e in diagram.Edges)
                d.Edges.Add(new EdgeDto
                {
                    ElementId = e.ElementId.Value, Source = e.SourceNodeId.Value, Target = e.TargetNodeId.Value,
                    Waypoints = e.Waypoints.Select(w => new[] { w.X, w.Y }).ToList(),
                    Corners = e.Corners.Select(c => new[] { c.X, c.Y }).ToList(),
                    SourceSide = e.SourceAnchor is { } sa ? (int)sa.Side : null, SourceT = e.SourceAnchor?.T,
                    TargetSide = e.TargetAnchor is { } ta ? (int)ta.Side : null, TargetT = e.TargetAnchor?.T,
                    Bend = e.Bend,
                });
            dto.Diagrams.Add(d);
        }
        return dto;
    }

    private static ElementDto ToDto(UmlElement element)
    {
        var dto = new ElementDto { Id = element.Id.Value, Name = element.Name, OwnerId = element.OwnerId?.Value };
        switch (element)
        {
            case UmlPackage:
                dto.Kind = "package";
                break;
            case UmlClassifier classifier:
                dto.Kind = classifier is UmlInterface ? "interface" : "class";
                dto.IsAbstract = classifier.IsAbstract ? true : null;
                dto.Properties = classifier.Properties.Select(p => new PropertyDto
                {
                    Id = p.Id.Value, Name = p.Name, Visibility = p.Visibility.ToString(), Type = p.Type,
                    Multiplicity = p.Multiplicity, DefaultValue = p.DefaultValue, IsStatic = p.IsStatic,
                }).ToList();
                dto.Operations = classifier.Operations.Select(o => new OperationDto
                {
                    Id = o.Id.Value, Name = o.Name, Visibility = o.Visibility.ToString(), ReturnType = o.ReturnType, ReturnMultiplicity = o.ReturnMultiplicity,
                    Parameters = o.Parameters.Select(p => new ParameterDto { Name = p.Name, Type = p.Type }).ToList(),
                    IsStatic = o.IsStatic, IsAbstract = o.IsAbstract,
                }).ToList();
                break;
            case UmlEnumeration enumeration:
                dto.Kind = "enumeration";
                dto.Literals = enumeration.Literals.ToList();
                break;
            case UmlAssociation a:
                dto.Kind = "association";
                dto.From = a.End1.Value; dto.To = a.End2.Value;
                dto.Role1 = a.Role1; dto.Role2 = a.Role2;
                dto.Multiplicity1 = a.Multiplicity1; dto.Multiplicity2 = a.Multiplicity2;
                dto.Aggregation = a.Aggregation == AggregationKind.None ? null : a.Aggregation.ToString();
                dto.Navigable1 = a.Navigable1 ? null : false;
                dto.Navigable2 = a.Navigable2 ? null : false;
                break;
            case UmlGeneralization g:
                dto.Kind = "generalization";
                dto.From = g.Specific.Value; dto.To = g.General.Value;
                break;
            case UmlRealization realization:
                dto.Kind = "realization";
                dto.From = realization.Client.Value; dto.To = realization.Supplier.Value;
                break;
            case UmlDependency dep:
                dto.Kind = "dependency";
                dto.From = dep.Client.Value; dto.To = dep.Supplier.Value;
                break;
            case UmlNote note:
                dto.Kind = "note";
                dto.Text = note.Text;
                dto.IsConstraint = note.IsConstraint ? true : null;
                break;
            case UmlNoteLink noteLink:
                dto.Kind = "noteLink";
                dto.From = noteLink.Note.Value; dto.To = noteLink.Annotated.Value;
                break;
            case UmlStateMachine:
                dto.Kind = "stateMachine";
                break;
            case UmlRegion:
                dto.Kind = "region";
                break;
            case UmlSubmachineState submachine:
                dto.Kind = "submachineState";
                dto.Entry = submachine.Entry; dto.DoActivity = submachine.DoActivity; dto.Exit = submachine.Exit;
                dto.SubmachineId = submachine.SubmachineId?.Value;
                break;
            case UmlState state:
                dto.Kind = "state";
                dto.Entry = state.Entry; dto.DoActivity = state.DoActivity; dto.Exit = state.Exit;
                break;
            case UmlFinalState:
                dto.Kind = "finalState";
                break;
            case UmlPseudostate pseudostate:
                dto.Kind = "pseudostate";
                dto.PseudoKind = pseudostate.Kind.ToString();
                break;
            case UmlActivity:
                dto.Kind = "activity";
                break;
            case UmlInterruptibleRegion:
                dto.Kind = "interruptibleRegion";
                break;
            case UmlPartition:
                dto.Kind = "partition";
                break;
            case UmlActivityNode activityNode:
                dto.Kind = "activityNode";
                dto.ActivityKind = activityNode.Kind.ToString();
                dto.Text = activityNode.Text;
                dto.CalledId = activityNode.CalledActivityId?.Value;
                dto.PartitionId = activityNode.PartitionId?.Value;
                break;
            case UmlActivityEdge activityEdge:
                dto.Kind = "activityEdge";
                dto.From = activityEdge.Source.Value; dto.To = activityEdge.Target.Value;
                dto.Guard = activityEdge.Guard; dto.Weight = activityEdge.Weight;
                dto.ObjectFlow = activityEdge.IsObjectFlow ? true : null;
                dto.Interrupting = activityEdge.IsInterrupting ? true : null;
                dto.ExceptionHandler = activityEdge.IsExceptionHandler ? true : null;
                break;
            case UmlInteraction:
                dto.Kind = "interaction";
                break;
            case UmlLifeline lifeline:
                dto.Kind = "lifeline";
                dto.TypeName = lifeline.TypeName;
                dto.RepresentsId = lifeline.RepresentsId?.Value;
                dto.IsActor = lifeline.IsActor ? true : null;
                break;
            case UmlMessage message:
                dto.Kind = "message";
                dto.From = message.Source.Value; dto.To = message.Target.Value;
                dto.MessageKind = message.Kind.ToString();
                dto.Order = message.Order;
                dto.BarOffset = message.BarOffset == 0f ? null : message.BarOffset;
                dto.ReplyPinned = message.ReplyPinned ? true : null;
                break;
            case UmlCombinedFragment fragment:
                dto.Kind = "combinedFragment";
                dto.InteractionOperator = fragment.Operator.ToString();
                dto.Order = fragment.EmptyOrder;
                break;
            case UmlOperand operand:
                dto.Kind = "operand";
                dto.Guard = operand.Guard;
                dto.Position = operand.Position;
                break;
            case UmlActor actor:
                dto.Kind = "actor";
                dto.ActorRole = actor.Role == ActorRole.None ? null : actor.Role.ToString();
                break;
            case UmlUseCase useCase:
                dto.Kind = "useCase";
                dto.SubjectId = useCase.SubjectId?.Value;
                dto.ExtensionPoints = useCase.ExtensionPoints.Count == 0 ? null : useCase.ExtensionPoints.ToList();
                break;
            case UmlSubject:
                dto.Kind = "subject";
                break;
            case UmlInclude include:
                dto.Kind = "include";
                dto.From = include.Including.Value; dto.To = include.Included.Value;
                break;
            case UmlExtend extend:
                dto.Kind = "extend";
                dto.From = extend.Extension.Value; dto.To = extend.Base.Value;
                dto.ExtensionPoint = extend.ExtensionPoint; dto.Condition = extend.Condition;
                break;
            case UmlTransition transition:
                dto.Kind = "transition";
                dto.From = transition.Source.Value; dto.To = transition.Target.Value;
                dto.Trigger = transition.Trigger; dto.Guard = transition.Guard; dto.Effect = transition.Effect;
                break;
            default:
                throw new NotSupportedException($"A(z) {element.GetType().Name} mentése még nem támogatott.");
        }
        return dto;
    }

    // ---- DTO -> Core ----

    private static UmlProject FromDto(ProjectDto dto)
    {
        var project = new UmlProject();
        project.Model.Name = dto.Name;
        if (!string.IsNullOrEmpty(dto.ModelId)) project.Model.Id = new ElementId(dto.ModelId);

        foreach (var e in dto.Elements) project.Model.Add(FromDto(e));

        foreach (var d in dto.Diagrams)
        {
            var kind = Enum.TryParse<DiagramKind>(d.Kind, out var k)
                ? k
                : throw new InvalidDataException($"Ismeretlen diagramtípus: {d.Kind}.");
            var diagram = new Diagram(new ElementId(d.Id), d.Name, kind);
            foreach (var n in d.Nodes)
                diagram.Nodes.Add(new DiagramNode(new ElementId(n.ElementId), new Vector2(n.X, n.Y), new Vector2(n.Width, n.Height))
                {
                    ZOrder = n.ZOrder,
                    ParentNodeId = n.ParentNodeId is null ? null : new ElementId(n.ParentNodeId),
                });
            foreach (var e in d.Edges)
            {
                var edge = new DiagramEdge(new ElementId(e.ElementId), new ElementId(e.Source), new ElementId(e.Target));
                edge.Waypoints.AddRange(e.Waypoints.Select(w => new Vector2(w[0], w[1])));
                edge.Corners.AddRange((e.Corners ?? new()).Where(c => c.Length >= 2).Select(c => new Vector2(c[0], c[1])));
                if (e.SourceSide is { } sourceSide && e.SourceT is { } sourceT && Enum.IsDefined((NodeSide)sourceSide))
                    edge.SourceAnchor = new EdgeAnchor((NodeSide)sourceSide, Math.Clamp(sourceT, 0f, 1f));
                if (e.TargetSide is { } targetSide && e.TargetT is { } targetT && Enum.IsDefined((NodeSide)targetSide))
                    edge.TargetAnchor = new EdgeAnchor((NodeSide)targetSide, Math.Clamp(targetT, 0f, 1f));
                edge.Bend = e.Bend is { } bend ? Math.Clamp(bend, 0f, 1f) : null;
                diagram.Edges.Add(edge);
            }
            project.Model.Diagrams.Add(diagram);
        }
        return project;
    }

    private static UmlElement FromDto(ElementDto dto)
    {
        var id = new ElementId(dto.Id);
        ElementId? owner = dto.OwnerId is null ? null : new ElementId(dto.OwnerId);

        UmlElement element;
        switch (dto.Kind)
        {
            case "package":
                element = new UmlPackage(id);
                break;
            case "class" or "interface":
                UmlClassifier classifier = dto.Kind == "class" ? new UmlClass(id) : new UmlInterface(id);
                classifier.IsAbstract = dto.IsAbstract ?? false;
                foreach (var p in dto.Properties ?? new())
                    classifier.Properties.Add(new UmlProperty(new ElementId(p.Id))
                    {
                        Name = p.Name, OwnerId = id, Visibility = ParseEnum<Visibility>(p.Visibility), Type = p.Type,
                        Multiplicity = p.Multiplicity, DefaultValue = p.DefaultValue, IsStatic = p.IsStatic,
                    });
                foreach (var o in dto.Operations ?? new())
                {
                    var operation = new UmlOperation(new ElementId(o.Id))
                    {
                        Name = o.Name, OwnerId = id, Visibility = ParseEnum<Visibility>(o.Visibility),
                        ReturnType = o.ReturnType, ReturnMultiplicity = o.ReturnMultiplicity, IsStatic = o.IsStatic, IsAbstract = o.IsAbstract,
                    };
                    operation.Parameters.AddRange(o.Parameters.Select(p => new UmlParameter(p.Name, p.Type)));
                    classifier.Operations.Add(operation);
                }
                element = classifier;
                break;
            case "enumeration":
                var enumeration = new UmlEnumeration(id);
                enumeration.Literals.AddRange(dto.Literals ?? new());
                element = enumeration;
                break;
            case "association":
                element = new UmlAssociation(id, End(dto.From), End(dto.To))
                {
                    Role1 = dto.Role1, Role2 = dto.Role2,
                    Multiplicity1 = dto.Multiplicity1, Multiplicity2 = dto.Multiplicity2,
                    Aggregation = dto.Aggregation is null ? AggregationKind.None : ParseEnum<AggregationKind>(dto.Aggregation),
                    Navigable1 = dto.Navigable1 ?? true,
                    Navigable2 = dto.Navigable2 ?? true,
                };
                break;
            case "generalization":
                element = new UmlGeneralization(id, End(dto.From), End(dto.To));
                break;
            case "dependency":
                element = new UmlDependency(id, End(dto.From), End(dto.To));
                break;
            case "realization":
                element = new UmlRealization(id, End(dto.From), End(dto.To));
                break;
            case "note":
                element = new UmlNote(id) { Text = dto.Text ?? "", IsConstraint = dto.IsConstraint ?? false };
                break;
            case "noteLink":
                element = new UmlNoteLink(id, End(dto.From), End(dto.To));
                break;
            case "stateMachine":
                element = new UmlStateMachine(id);
                break;
            case "region":
                element = new UmlRegion(id);
                break;
            case "state":
                element = new UmlState(id) { Entry = dto.Entry, DoActivity = dto.DoActivity, Exit = dto.Exit };
                break;
            case "submachineState":
                element = new UmlSubmachineState(id)
                {
                    Entry = dto.Entry, DoActivity = dto.DoActivity, Exit = dto.Exit,
                    SubmachineId = dto.SubmachineId is null ? null : new ElementId(dto.SubmachineId),
                };
                break;
            case "finalState":
                element = new UmlFinalState(id);
                break;
            case "pseudostate":
                element = new UmlPseudostate(id, ParseEnum<PseudostateKind>(dto.PseudoKind ?? ""));
                break;
            case "activity":
                element = new UmlActivity(id);
                break;
            case "partition":
                element = new UmlPartition(id);
                break;
            case "activityNode":
                element = new UmlActivityNode(id, ParseEnum<ActivityNodeKind>(dto.ActivityKind ?? ""))
                {
                    Text = dto.Text,
                    CalledActivityId = dto.CalledId is null ? null : new ElementId(dto.CalledId),
                    PartitionId = dto.PartitionId is null ? null : new ElementId(dto.PartitionId),
                };
                break;
            case "interruptibleRegion":
                element = new UmlInterruptibleRegion(id);
                break;
            case "activityEdge":
                element = new UmlActivityEdge(id, End(dto.From), End(dto.To))
                {
                    Guard = dto.Guard, Weight = dto.Weight, IsObjectFlow = dto.ObjectFlow ?? false, IsInterrupting = dto.Interrupting ?? false,
                    IsExceptionHandler = dto.ExceptionHandler ?? false,
                };
                break;
            case "interaction":
                element = new UmlInteraction(id);
                break;
            case "lifeline":
                element = new UmlLifeline(id)
                {
                    TypeName = dto.TypeName,
                    RepresentsId = dto.RepresentsId is null ? null : new ElementId(dto.RepresentsId),
                    IsActor = dto.IsActor ?? false,
                };
                break;
            case "message":
                element = new UmlMessage(id, End(dto.From), End(dto.To), ParseEnum<MessageKind>(dto.MessageKind ?? ""))
                {
                    Order = dto.Order ?? 0,
                    BarOffset = dto.BarOffset ?? 0f,
                    ReplyPinned = dto.ReplyPinned ?? false,
                };
                break;
            case "combinedFragment":
                element = new UmlCombinedFragment(id, ParseEnum<InteractionOperator>(dto.InteractionOperator ?? ""))
                {
                    EmptyOrder = dto.Order,
                };
                break;
            case "operand":
                element = new UmlOperand(id) { Guard = dto.Guard, Position = dto.Position ?? 0 };
                break;
            case "actor":
                element = new UmlActor(id) { Role = dto.ActorRole is null ? ActorRole.None : ParseEnum<ActorRole>(dto.ActorRole) };
                break;
            case "useCase":
                var useCase = new UmlUseCase(id) { SubjectId = dto.SubjectId is null ? null : new ElementId(dto.SubjectId) };
                useCase.ExtensionPoints.AddRange(dto.ExtensionPoints ?? new());
                element = useCase;
                break;
            case "subject":
                element = new UmlSubject(id);
                break;
            case "include":
                element = new UmlInclude(id, End(dto.From), End(dto.To));
                break;
            case "extend":
                element = new UmlExtend(id, End(dto.From), End(dto.To)) { ExtensionPoint = dto.ExtensionPoint, Condition = dto.Condition };
                break;
            case "transition":
                element = new UmlTransition(id, End(dto.From), End(dto.To))
                {
                    Trigger = dto.Trigger, Guard = dto.Guard, Effect = dto.Effect,
                };
                break;
            default:
                throw new InvalidDataException($"Ismeretlen elemtípus: {dto.Kind}.");
        }

        element.Name = dto.Name;
        element.OwnerId = owner;
        return element;
    }

    private static ElementId End(string? value) =>
        value is null ? throw new InvalidDataException("Hiányzó kapcsolatvég.") : new ElementId(value);

    private static T ParseEnum<T>(string value) where T : struct, Enum =>
        Enum.TryParse<T>(value, out var result)
            ? result
            : throw new InvalidDataException($"Érvénytelen érték: {value}.");
}
