using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>Az élek vonala világkoordinátában. A hit-teszt és a jelölésrajzolók közösen használják.</summary>
public static class EdgeGeometry
{
    /// <summary>
    /// Töröttvonal a két csomópont között: a vég a középpontokat összekötő egyenes (vagy az első/utolsó töréspont
    /// felé mutató irány) és a dobozhatár metszéspontjában kezdődik. Hiányzó csomópontnál üres.
    /// </summary>
    public static List<Vector2> Route(DiagramEdge edge, Diagram diagram)
    {
        var source = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.SourceNodeId);
        var target = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.TargetNodeId);
        if (source is null || target is null) return new List<Vector2>();

        // Önmagára mutató él (például állapot önátmenete): hurok a doboz jobb felső sarkánál.
        if (ReferenceEquals(source, target) && edge.Waypoints.Count == 0) return SelfLoop(source);

        var sourceCenter = Center(source);
        var targetCenter = Center(target);
        var towardTarget = edge.Waypoints.Count > 0 ? edge.Waypoints[0] : targetCenter;
        var towardSource = edge.Waypoints.Count > 0 ? edge.Waypoints[^1] : sourceCenter;

        var points = new List<Vector2> { BoxExit(source, towardTarget) };
        points.AddRange(edge.Waypoints);
        points.Add(BoxExit(target, towardSource));
        return points;
    }

    /// <summary>Derékszögű hurok a doboz tetejéről a jobb oldalára; a méret a doboz méretéhez igazodik.</summary>
    public static List<Vector2> SelfLoop(DiagramNode node)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var reach = 26f;
        var run = Math.Min(24f, node.Size.X / 3f);
        var drop = Math.Min(24f, node.Size.Y / 2f);
        return new List<Vector2>
        {
            new(max.X - run, min.Y),
            new(max.X - run, min.Y - reach),
            new(max.X + reach, min.Y - reach),
            new(max.X + reach, min.Y + drop),
            new(max.X, min.Y + drop),
        };
    }

    public static Vector2 Center(DiagramNode node) => node.Position + node.Size / 2f;

    /// <summary>Az a pont a doboz határán, ahol a középpontból a megadott pont felé induló sugár kilép.</summary>
    public static Vector2 BoxExit(DiagramNode node, Vector2 toward)
    {
        var center = Center(node);
        var direction = toward - center;
        if (direction == Vector2.Zero) return center;

        var half = node.Size / 2f;
        var scaleX = direction.X == 0 ? float.PositiveInfinity : half.X / MathF.Abs(direction.X);
        var scaleY = direction.Y == 0 ? float.PositiveInfinity : half.Y / MathF.Abs(direction.Y);
        return center + direction * MathF.Min(scaleX, scaleY);
    }

    /// <summary>A töröttvonal egy pontja a hossz adott töredékénél, és az ottani szakasz iránya.</summary>
    public static (Vector2 Point, Vector2 Direction) PointAlong(IReadOnlyList<Vector2> route, float fraction)
    {
        var total = 0f;
        for (var i = 0; i + 1 < route.Count; i++) total += Vector2.Distance(route[i], route[i + 1]);
        var target = total * fraction;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var length = Vector2.Distance(route[i], route[i + 1]);
            if (target <= length || i == route.Count - 2)
            {
                var direction = length < 1e-4f ? new Vector2(1, 0) : (route[i + 1] - route[i]) / length;
                return (route[i] + direction * Math.Min(target, length), direction);
            }
            target -= length;
        }
        return (route.Count > 0 ? route[0] : Vector2.Zero, new Vector2(1, 0));
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lengthSquared = ab.LengthSquared();
        if (lengthSquared == 0) return Vector2.Distance(p, a);
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / lengthSquared, 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    public static float DistanceToPolyline(Vector2 p, IReadOnlyList<Vector2> points)
    {
        var best = float.PositiveInfinity;
        for (var i = 0; i + 1 < points.Count; i++)
            best = MathF.Min(best, DistanceToSegment(p, points[i], points[i + 1]));
        return best;
    }
}
