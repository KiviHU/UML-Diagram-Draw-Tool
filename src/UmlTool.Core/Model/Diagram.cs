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

/// <summary>A doboz négy oldala, ahol egy kapcsolat csatlakozhat.</summary>
public enum NodeSide { Top, Right, Bottom, Left }

/// <summary>A doboz rögzítési pontjainak kínálata: a téglalap alakú elemeknél az oldalak mentén mindenhol, a kör és rombusz alakúaknál csak az oldalak közepén.</summary>
public enum PortStyle { Full, CenterOnly }

/// <summary>
/// Egy kapcsolat rögzítési pontja a doboz szélén: az oldal és a pozíció az oldal mentén (0 = bal/felső vége, 1 = jobb/alsó vége).
/// </summary>
public readonly record struct EdgeAnchor(NodeSide Side, float T);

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

    /// <summary>
    /// A kapcsolat rögzítési pontja a forrás, illetve a cél dobozán. Null: automatikus, a másik doboz helyzete szerint.
    /// Csak a derékszögű útvonalú diagramokon (osztálydiagram) számít.
    /// </summary>
    public EdgeAnchor? SourceAnchor { get; set; }

    public EdgeAnchor? TargetAnchor { get; set; }

    /// <summary>
    /// A derékszögű útvonal kézzel mozgatott sarkai (a két vég között, sorrendben). Üres: automatikus útvonal. A szakaszok
    /// felváltva vízszintesek és függőlegesek; a belső szakaszok helyét a sarkok adják, a két végső szakasz pedig a rögzítési
    /// pontokból indul, ezért a doboz mozgatásakor a vég követi a dobozt. Csak a derékszögű útvonalú diagramokon számít.
    /// </summary>
    public List<Vector2> Corners { get; } = new();

    /// <summary>A derékszögű útvonal középső szakaszának helye a két vég között (0..1). Null: középen.</summary>
    public float? Bend { get; set; }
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

    /// <summary>
    /// A csomópont rögzítési pontjainak fajtája (a jelölés dönti el az elem alakja szerint); nem mentődik.
    /// Null: minden csomópont téglalap, teljes kínálattal.
    /// </summary>
    public Func<DiagramNode, PortStyle>? PortStyleOf { get; set; }

    /// <summary>Igaz, ha a csomópontnak csak az oldalak közepén van rögzítési pontja (kör, rombusz).</summary>
    public bool IsCenterOnly(DiagramNode node) => PortStyleOf?.Invoke(node) == PortStyle.CenterOnly;
}
