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

        // Az osztálydiagram élei derékszögűek, rögzítési pontokkal (lásd EdgeRouter).
        if (IsOrthogonal(diagram)) return EdgeRouter.Route(edge, diagram);

        var sourceCenter = Center(source);
        var targetCenter = Center(target);

        // Két csomópont között több él is futhat (például általánosítás és kompozíció): ezeket párhuzamosan
        // széthúzzuk, hogy ne takarják egymást, és mindegyik vége külön látsszon.
        if (edge.Waypoints.Count == 0)
        {
            var shift = ParallelShift(edge, diagram, source, target);
            if (shift != Vector2.Zero)
                return new List<Vector2>
                {
                    BoxExit(source, sourceCenter + shift, targetCenter + shift),
                    BoxExit(target, targetCenter + shift, sourceCenter + shift),
                };
        }

        var towardTarget = edge.Waypoints.Count > 0 ? edge.Waypoints[0] : targetCenter;
        var towardSource = edge.Waypoints.Count > 0 ? edge.Waypoints[^1] : sourceCenter;

        var points = new List<Vector2> { BoxExit(source, towardTarget) };
        points.AddRange(edge.Waypoints);
        points.Add(BoxExit(target, towardSource));
        return points;
    }

    /// <summary>Az élek közötti távolság párhuzamos futásnál.</summary>
    public const float ParallelSpacing = 22f;

    /// <summary>
    /// A párhuzamos élek eltolása: a ugyanazt a csomópontpárt (bármelyik irányban) összekötő, töréspont nélküli
    /// élek a középvonal két oldalán, egyenletesen szétosztva futnak. Egyedüli élnél nulla.
    /// </summary>
    private static Vector2 ParallelShift(DiagramEdge edge, Diagram diagram, DiagramNode source, DiagramNode target)
    {
        var siblings = diagram.Edges
            .Where(e => e.Waypoints.Count == 0 && SamePair(e, edge))
            .ToList();
        if (siblings.Count < 2) return Vector2.Zero;

        var index = siblings.IndexOf(edge);
        if (index < 0) return Vector2.Zero;

        // Az irány a csomópontpár rögzített sorrendjéből adódik, így mindkét irányú él ugyanazon az oldalon marad.
        var from = string.CompareOrdinal(source.ElementId.Value, target.ElementId.Value) <= 0 ? source : target;
        var to = ReferenceEquals(from, source) ? target : source;
        var direction = Center(to) - Center(from);
        if (direction.LengthSquared() < 1e-4f) return Vector2.Zero;
        direction = Vector2.Normalize(direction);
        var normal = new Vector2(-direction.Y, direction.X);

        // Az eltolás nem lépheti túl a kisebbik doboz felét, különben az él a doboz mellett menne el.
        var room = MathF.Min(MathF.Min(source.Size.X, source.Size.Y), MathF.Min(target.Size.X, target.Size.Y)) * 0.8f;
        var spacing = MathF.Min(ParallelSpacing, room / MathF.Max(1, siblings.Count - 1));
        return normal * ((index - (siblings.Count - 1) / 2f) * spacing);
    }

    private static bool SamePair(DiagramEdge a, DiagramEdge b) =>
        (a.SourceNodeId == b.SourceNodeId && a.TargetNodeId == b.TargetNodeId)
        || (a.SourceNodeId == b.TargetNodeId && a.TargetNodeId == b.SourceNodeId);

    /// <summary>
    /// Az élek útvonalát adó függvény sok él gyors vizsgálatához: derékszögű diagramon egyszer számolja ki az összeset,
    /// másutt élenként. A visszaadott listát nem szabad módosítani.
    /// </summary>
    public static Func<DiagramEdge, List<Vector2>> RouteProvider(Diagram diagram)
    {
        if (!IsOrthogonal(diagram)) return edge => Route(edge, diagram);
        var snapshot = EdgeRouter.Snapshot(diagram);
        return edge => snapshot.TryGetValue(edge.ElementId, out var found) && ReferenceEquals(found.Edge, edge)
            ? found.Points
            : Route(edge, diagram);
    }

    /// <summary>
    /// Derékszögű, rögzítési pontos élvezetésű-e a diagram: az osztály-, az aktivitás- és az állapotgép-diagram. A használati eset
    /// diagram átlós vonalai (szereplő és használati eset között) megszokottak, a szekvenciadiagram üzenetei pedig vízszintesek.
    /// </summary>
    public static bool IsOrthogonal(Diagram diagram) =>
        diagram.Kind is DiagramKind.Class or DiagramKind.Activity or DiagramKind.StateMachine;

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
    public static Vector2 BoxExit(DiagramNode node, Vector2 toward) => BoxExit(node, Center(node), toward);

    /// <summary>
    /// Az a pont a doboz határán, ahol az <paramref name="origin"/>ból (a doboz belsejéből) a megadott pont felé
    /// induló sugár kilép. Az eltolt, párhuzamos éleknek van szükségük a nem középpontból induló változatra.
    /// </summary>
    public static Vector2 BoxExit(DiagramNode node, Vector2 origin, Vector2 toward)
    {
        var center = Center(node);
        var direction = toward - origin;
        if (direction == Vector2.Zero) return origin;

        var half = node.Size / 2f;
        var scaleX = direction.X == 0 ? float.PositiveInfinity : (half.X * MathF.Sign(direction.X) - (origin.X - center.X)) / direction.X;
        var scaleY = direction.Y == 0 ? float.PositiveInfinity : (half.Y * MathF.Sign(direction.Y) - (origin.Y - center.Y)) / direction.Y;
        return origin + direction * MathF.Max(0f, MathF.Min(scaleX, scaleY));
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
