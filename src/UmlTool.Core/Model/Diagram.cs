using System.Numerics;

namespace UmlTool.Core.Model;

/// <summary>Egy elem megjelenése egy diagramon. Világkoordinátában (float).</summary>
public sealed class DiagramNode
{
    public DiagramNode(ElementId elementId, Vector2 position, Vector2 size)
    {
        ElementId = elementId;
        Position = position;
        Size = size;
    }

    public ElementId ElementId { get; }
    public Vector2 Position { get; set; }
    public Vector2 Size { get; set; }
    public int ZOrder { get; set; }
    public ElementId? ParentNodeId { get; set; }
}

/// <summary>Kapcsolat megjelenése: két csomópont között, opcionális töréspontokkal.</summary>
public sealed class DiagramEdge
{
    public DiagramEdge(ElementId elementId, ElementId sourceNodeId, ElementId targetNodeId)
    {
        ElementId = elementId;
        SourceNodeId = sourceNodeId;
        TargetNodeId = targetNodeId;
    }

    public ElementId ElementId { get; }
    public ElementId SourceNodeId { get; }
    public ElementId TargetNodeId { get; }
    public List<Vector2> Waypoints { get; } = new();
}

public sealed class Diagram
{
    public Diagram(ElementId id, string name, DiagramKind kind)
    {
        Id = id;
        Name = name;
        Kind = kind;
    }

    public ElementId Id { get; }
    public string Name { get; set; }
    public DiagramKind Kind { get; }
    public List<DiagramNode> Nodes { get; } = new();
    public List<DiagramEdge> Edges { get; } = new();
}
