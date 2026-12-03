using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

public enum HitKind { None, Handle, Waypoint, SegmentMidpoint, Edge, Node, EdgeEnd, EdgeCorner, EdgeSegment }

public enum ResizeHandle
{
    None,
    TopLeft, Top, TopRight,
    Left, Right,
    BottomLeft, Bottom, BottomRight,
}

/// <param name="Index">Töréspontnál a töréspont sorszáma; szakaszfelezőnél a szakasz sorszáma (ide kerülne az új töréspont); élvégnél 0 a forrás, 1 a cél; derékszögű élnél a sarok (az útvonal pontjának indexe), illetve a szakasz sorszáma.</param>
public readonly record struct HitResult(HitKind Kind, ElementId? Id = null, ResizeHandle Handle = ResizeHandle.None, int Index = -1)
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
    public const float WaypointRadiusPixels = 6f;

    public static HitResult Hit(Diagram diagram, Vector2 world, float worldPerPixel,
        IReadOnlyCollection<ElementId>? selectedNodes = null, Func<DiagramNode, bool>? resizable = null,
        IReadOnlyCollection<ElementId>? selectedEdges = null, Func<DiagramNode, Vector2, bool>? hitArea = null,
        Func<DiagramEdge, List<Vector2>?>? routeOf = null)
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

        // Töréspontok és szakaszfelezők (derékszögű diagramon a végpont- és törésfogók): csak pontosan egy kijelölt él esetén kezelhetők.
        if (selectedEdges is { Count: 1 }
            && diagram.Edges.FirstOrDefault(e => e.ElementId == selectedEdges.First()) is { } selectedEdge)
        {
            var radius = WaypointRadiusPixels * worldPerPixel;
            var handleHit = EdgeGeometry.IsOrthogonal(diagram)
                ? OrthogonalHit(diagram, selectedEdge, world, radius, routeOf)
                : WaypointHit(diagram, selectedEdge, world, radius, routeOf);
            if (handleHit is { } found) return found;
        }

        var edgeTolerance = EdgeTolerancePixels * worldPerPixel;
        var routeFor = EdgeGeometry.RouteProvider(diagram);
        DiagramEdge? bestEdge = null;
        var bestDistance = float.PositiveInfinity;
        foreach (var edge in diagram.Edges)
        {
            var distance = EdgeGeometry.DistanceToPolyline(world, routeOf?.Invoke(edge) ?? routeFor(edge));
            if (distance <= edgeTolerance && distance < bestDistance)
            {
                bestEdge = edge;
                bestDistance = distance;
            }
        }
        if (bestEdge is not null) return new HitResult(HitKind.Edge, bestEdge.ElementId);

        foreach (var node in TopToBottom(diagram))
            if (hitArea?.Invoke(node, world) ?? Contains(node, world)) return new HitResult(HitKind.Node, node.ElementId);

        return HitResult.Nothing;
    }

    /// <summary>A derékszögű él végpontjának, sarkának vagy szakaszfogójának találata: a végpont, majd a sarok előnyt élvez.</summary>
    private static HitResult? OrthogonalHit(Diagram diagram, DiagramEdge edge, Vector2 world, float radius,
        Func<DiagramEdge, List<Vector2>?>? routeOf)
    {
        var route = routeOf?.Invoke(edge) ?? EdgeGeometry.Route(edge, diagram);
        if (route.Count < 2) return null;
        if (Vector2.Distance(world, route[0]) <= radius) return new HitResult(HitKind.EdgeEnd, edge.ElementId, Index: 0);
        if (Vector2.Distance(world, route[^1]) <= radius) return new HitResult(HitKind.EdgeEnd, edge.ElementId, Index: 1);
        foreach (var k in EdgeBends.MovableCorners(route))
            if (Vector2.Distance(world, route[k]) <= radius)
                return new HitResult(HitKind.EdgeCorner, edge.ElementId, Index: k);
        foreach (var k in EdgeBends.HandleSegments(route))
            if (Vector2.Distance(world, (route[k] + route[k + 1]) / 2f) <= radius)
                return new HitResult(HitKind.EdgeSegment, edge.ElementId, Index: k);
        return null;
    }

    /// <summary>A kijelölt él töréspontja vagy szakaszfelezője a pont közelében; a töréspont előnyt élvez.</summary>
    private static HitResult? WaypointHit(Diagram diagram, DiagramEdge edge, Vector2 world, float radius,
        Func<DiagramEdge, List<Vector2>?>? routeOf)
    {
        var route = routeOf?.Invoke(edge) ?? EdgeGeometry.Route(edge, diagram);
        for (var i = 0; i < edge.Waypoints.Count; i++)
            if (Vector2.Distance(world, edge.Waypoints[i]) <= radius)
                return new HitResult(HitKind.Waypoint, edge.ElementId, Index: i);

        for (var segment = 0; segment + 1 < route.Count; segment++)
        {
            var middle = (route[segment] + route[segment + 1]) / 2f;
            if (Vector2.Distance(world, middle) <= radius)
                return new HitResult(HitKind.SegmentMidpoint, edge.ElementId, Index: segment);
        }
        return null;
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
