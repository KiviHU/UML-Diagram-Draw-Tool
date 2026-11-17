using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

public enum HitKind { None, Handle, Edge, Node }

public enum ResizeHandle
{
    None,
    TopLeft, Top, TopRight,
    Left, Right,
    BottomLeft, Bottom, BottomRight,
}

public readonly record struct HitResult(HitKind Kind, ElementId? Id = null, ResizeHandle Handle = ResizeHandle.None)
{
    public static readonly HitResult Nothing = new(HitKind.None);
}

/// <summary>
/// Találatvizsgálat világkoordinátában. A tűrések képernyőpixelben adottak, a hívó a nézetablak
/// skálájából (worldPerPixel) számolja át. Sorrend: fogópontok, élek, majd a csomópontok fordított Z-sorrendben.
/// </summary>
public static class HitTester
{
    public const float HandleRadiusPixels = 6f;
    public const float EdgeTolerancePixels = 5f;

    public static HitResult Hit(Diagram diagram, Vector2 world, float worldPerPixel,
        IReadOnlyCollection<ElementId>? selectedNodes = null, Func<DiagramNode, bool>? resizable = null)
    {
        // Fogópont csak akkor van, ha pontosan egy csomópont van kijelölve.
        if (selectedNodes is { Count: 1 })
        {
            var selected = diagram.Nodes.FirstOrDefault(n => n.ElementId == selectedNodes.First());
            if (selected is not null && (resizable?.Invoke(selected) ?? true))
            {
                var handle = HandleAt(selected, world, HandleRadiusPixels * worldPerPixel);
                if (handle != ResizeHandle.None) return new HitResult(HitKind.Handle, selected.ElementId, handle);
            }
        }

        var edgeTolerance = EdgeTolerancePixels * worldPerPixel;
        DiagramEdge? bestEdge = null;
        var bestDistance = float.PositiveInfinity;
        foreach (var edge in diagram.Edges)
        {
            var distance = EdgeGeometry.DistanceToPolyline(world, EdgeGeometry.Route(edge, diagram));
            if (distance <= edgeTolerance && distance < bestDistance)
            {
                bestEdge = edge;
                bestDistance = distance;
            }
        }
        if (bestEdge is not null) return new HitResult(HitKind.Edge, bestEdge.ElementId);

        foreach (var node in TopToBottom(diagram))
            if (Contains(node, world)) return new HitResult(HitKind.Node, node.ElementId);

        return HitResult.Nothing;
    }

    /// <summary>A téglalappal metsző csomópontok (keretes kijelöléshez).</summary>
    public static List<DiagramNode> NodesInRect(Diagram diagram, Vector2 a, Vector2 b)
    {
        var min = Vector2.Min(a, b);
        var max = Vector2.Max(a, b);
        return diagram.Nodes
            .Where(n => n.Position.X <= max.X && n.Position.X + n.Size.X >= min.X
                     && n.Position.Y <= max.Y && n.Position.Y + n.Size.Y >= min.Y)
            .ToList();
    }

    public static IEnumerable<DiagramNode> TopToBottom(Diagram diagram) =>
        diagram.Nodes
            .Select((node, index) => (node, index))
            .OrderByDescending(x => x.node.ZOrder)
            .ThenByDescending(x => x.index)
            .Select(x => x.node);

    public static bool Contains(DiagramNode node, Vector2 p) =>
        p.X >= node.Position.X && p.X <= node.Position.X + node.Size.X
        && p.Y >= node.Position.Y && p.Y <= node.Position.Y + node.Size.Y;

    public static Vector2 HandlePosition(DiagramNode node, ResizeHandle handle)
    {
        var (x, y) = (node.Position.X, node.Position.Y);
        var (w, h) = (node.Size.X, node.Size.Y);
        return handle switch
        {
            ResizeHandle.TopLeft => new Vector2(x, y),
            ResizeHandle.Top => new Vector2(x + w / 2, y),
            ResizeHandle.TopRight => new Vector2(x + w, y),
            ResizeHandle.Left => new Vector2(x, y + h / 2),
            ResizeHandle.Right => new Vector2(x + w, y + h / 2),
            ResizeHandle.BottomLeft => new Vector2(x, y + h),
            ResizeHandle.Bottom => new Vector2(x + w / 2, y + h),
            ResizeHandle.BottomRight => new Vector2(x + w, y + h),
            _ => throw new ArgumentOutOfRangeException(nameof(handle)),
        };
    }

    private static ResizeHandle HandleAt(DiagramNode node, Vector2 world, float radius)
    {
        // A sarkok a középső fogópontok előtt: kis dobozon is elérhetők maradnak.
        ResizeHandle[] order =
        {
            ResizeHandle.TopLeft, ResizeHandle.TopRight, ResizeHandle.BottomLeft, ResizeHandle.BottomRight,
            ResizeHandle.Top, ResizeHandle.Bottom, ResizeHandle.Left, ResizeHandle.Right,
        };
        foreach (var handle in order)
            if (Vector2.Distance(world, HandlePosition(node, handle)) <= radius) return handle;
        return ResizeHandle.None;
    }
}
