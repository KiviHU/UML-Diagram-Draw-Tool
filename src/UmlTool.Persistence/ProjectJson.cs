using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Persistence;

// A .umlproj JSON-alakja. Külön DTO-k, hogy a Core modell belső szerkezete szabadon változhasson,
// miközben a fájlformátum verziózott és stabil marad. Az elemek egymásra ElementId-val hivatkoznak.

internal sealed class ProjectDto
{
    public int FormatVersion { get; set; }
    public string? Name { get; set; }
    public string? ModelId { get; set; }
    public List<ElementDto> Elements { get; set; } = new();
    public List<DiagramDto> Diagrams { get; set; } = new();
}

internal sealed class ElementDto
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? OwnerId { get; set; }

    // classifier
    public bool? IsAbstract { get; set; }
    public List<PropertyDto>? Properties { get; set; }
    public List<OperationDto>? Operations { get; set; }

    // enumeration
    public List<string>? Literals { get; set; }

    // kapcsolatok: association (end1/end2), generalization (specific/general), dependency (client/supplier)
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Role1 { get; set; }
    public string? Role2 { get; set; }
    public string? Multiplicity1 { get; set; }
    public string? Multiplicity2 { get; set; }
    public string? Aggregation { get; set; }

    // állapotgép: state/submachineState (entry, doActivity, exit, submachineId), pseudostate (pseudoKind),
    // transition (from/to + trigger, guard, effect)
    public string? Entry { get; set; }
    public string? DoActivity { get; set; }
    public string? Exit { get; set; }
    public string? SubmachineId { get; set; }
    public string? PseudoKind { get; set; }
    public string? Trigger { get; set; }
    public string? Guard { get; set; }
    public string? Effect { get; set; }

    // aktivitás: activityNode (activityKind, text, calledId, partitionId), activityEdge (from/to + guard, weight, objectFlow)
    public string? ActivityKind { get; set; }
    public string? Text { get; set; }

    // jegyzet: note (text, isConstraint), noteLink (from = jegyzet, to = magyarázott elem)
    public bool? IsConstraint { get; set; }

    // aktivitás: megszakító él (activityEdge) és megszakítható régió (interruptibleRegion)
    public bool? Interrupting { get; set; }
    public bool? ExceptionHandler { get; set; }
    public string? CalledId { get; set; }
    public string? PartitionId { get; set; }
    public string? Weight { get; set; }
    public bool? ObjectFlow { get; set; }

    // szekvencia: lifeline (typeName, representsId, isActor), message (from/to + messageKind, order),
    // combinedFragment (interactionOperator), operand (guard + position)
    public string? TypeName { get; set; }
    public string? RepresentsId { get; set; }
    public bool? IsActor { get; set; }
    public string? MessageKind { get; set; }
    public double? Order { get; set; }
    public float? BarOffset { get; set; }
    public bool? ReplyPinned { get; set; }
    public string? InteractionOperator { get; set; }
    public int? Position { get; set; }

    // használati eset: actor (actorRole), useCase (subjectId, extensionPoints), include (from = tartalmazó, to = tartalmazott),
    // extend (from = kiterjesztés, to = alap, extensionPoint, condition)
    public string? ActorRole { get; set; }
    public string? SubjectId { get; set; }
    public List<string>? ExtensionPoints { get; set; }
    public string? ExtensionPoint { get; set; }
    public string? Condition { get; set; }

    /// <summary>Csak akkor szerepel, ha hamis (a hiányzó érték igaz: a régi fájlok mindkét irányban navigálhatóak).</summary>
    public bool? Navigable1 { get; set; }
    public bool? Navigable2 { get; set; }
}

internal sealed class PropertyDto
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string Visibility { get; set; } = "Private";
    public string? Type { get; set; }
    public string? Multiplicity { get; set; }
    public string? DefaultValue { get; set; }
    public bool IsStatic { get; set; }
}

internal sealed class ParameterDto
{
    public string Name { get; set; } = "";
    public string? Type { get; set; }
}

internal sealed class OperationDto
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string Visibility { get; set; } = "Public";
    public string? ReturnType { get; set; }
    public string? ReturnMultiplicity { get; set; }
    public List<ParameterDto> Parameters { get; set; } = new();
    public bool IsStatic { get; set; }
    public bool IsAbstract { get; set; }
}

internal sealed class DiagramDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = nameof(DiagramKind.Class);
    public List<NodeDto> Nodes { get; set; } = new();
    public List<EdgeDto> Edges { get; set; } = new();
}

internal sealed class NodeDto
{
    public string ElementId { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public int ZOrder { get; set; }
    public string? ParentNodeId { get; set; }
}

internal sealed class EdgeDto
{
    public string ElementId { get; set; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public List<float[]> Waypoints { get; set; } = new();

    // A derékszögű útvonal kézzel mozgatott sarkai; hiányuk az automatikus útvonal.
    public List<float[]> Corners { get; set; } = new();

    // Rögzítési pontok (oldal: 0 felső, 1 jobb, 2 alsó, 3 bal) és a törés helye; hiányuk az automatikus útvonal.
    public int? SourceSide { get; set; }
    public float? SourceT { get; set; }
    public int? TargetSide { get; set; }
    public float? TargetT { get; set; }
    public float? Bend { get; set; }
}
