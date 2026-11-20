using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// Derékszögű (Modelio-szerű) élvezetés: az él a doboz szélén egy rögzítési pontból indul merőlegesen, és
/// vízszintes és függőleges szakaszokból áll. A rögzítési pont lehet kézzel megadott (<see cref="DiagramEdge.SourceAnchor"/>)
/// vagy automatikus: a másik doboz helyzete dönti el az oldalt, az ugyanazon az oldalon csatlakozó élek pedig
/// egyenletesen elosztva, egymást nem keresztezve futnak.
/// </summary>
public static class EdgeRouter
{
    /// <summary>Az oldalanként felkínált rögzítési pontok osztása: a pontok az oldal 1/n..(n-1)/n helyén állnak.</summary>
    public const int PortSteps = 6;

    /// <summary>A merőleges kilépő szakasz legkisebb hossza, ha a vonalnak ki kell kerülnie a dobozt.</summary>
    public const float Stub = 20f;

    /// <summary>A párhuzamosan futó élek középső szakaszainak távolsága.</summary>
    public const float BendSpacing = 10f;

    /// <summary>
    /// Ennyi pixelnyi eltérésnél a két szemben álló pont közötti Z alakú élet egyenesre húzzuk: a pár pixeles jelentéktelen
    /// lépcső csak zavarná a szemet (a végpontok legfeljebb a fele értékkel csúsznak az oldal mentén).
    /// </summary>
    public const float StraightTolerance = 8f;

    public const float MinBend = 0.08f;
    public const float MaxBend = 0.92f;

    public static Vector2 Normal(NodeSide side) => side switch
    {
        NodeSide.Top => new Vector2(0, -1),
        NodeSide.Right => new Vector2(1, 0),
        NodeSide.Bottom => new Vector2(0, 1),
        _ => new Vector2(-1, 0),
    };

    public static Vector2 PointOn(DiagramNode node, EdgeAnchor anchor) => anchor.Side switch
    {
        NodeSide.Top => new Vector2(node.Position.X + node.Size.X * anchor.T, node.Position.Y),
        NodeSide.Right => new Vector2(node.Position.X + node.Size.X, node.Position.Y + node.Size.Y * anchor.T),
        NodeSide.Bottom => new Vector2(node.Position.X + node.Size.X * anchor.T, node.Position.Y + node.Size.Y),
        _ => new Vector2(node.Position.X, node.Position.Y + node.Size.Y * anchor.T),
    };

    /// <summary>A doboz kijelölhető rögzítési pontjai (a hover és a fogópont-húzás kínálja fel).</summary>
    public static IEnumerable<EdgeAnchor> Ports(bool centerOnly = false)
    {
        foreach (var side in new[] { NodeSide.Top, NodeSide.Right, NodeSide.Bottom, NodeSide.Left })
        {
            if (centerOnly)
            {
                yield return new EdgeAnchor(side, 0.5f);
                continue;
            }
            for (var k = 1; k < PortSteps; k++)
                yield return new EdgeAnchor(side, k / (float)PortSteps);
        }
    }

    /// <summary>A világkoordinátához legközelebbi rögzítési pont; ha a legközelebbi is messzebb van a megadott távolságnál, null.</summary>
    public static EdgeAnchor? NearestPort(DiagramNode node, Vector2 world, float maxDistance = float.PositiveInfinity, bool centerOnly = false)
    {
        EdgeAnchor? best = null;
        var bestDistance = maxDistance;
        foreach (var port in Ports(centerOnly))
        {
            var distance = Vector2.Distance(PointOn(node, port), world);
            if (distance <= bestDistance)
            {
                best = port;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>A két doboz egymáshoz képesti helyzete szerinti oldalpár: a nagyobb hézag tengelye mentén egymással szemben.</summary>
    public static (NodeSide Source, NodeSide Target) AutoSides(DiagramNode a, DiagramNode b)
    {
        var gapX = MathF.Max(b.Position.X - (a.Position.X + a.Size.X), a.Position.X - (b.Position.X + b.Size.X));
        var gapY = MathF.Max(b.Position.Y - (a.Position.Y + a.Size.Y), a.Position.Y - (b.Position.Y + b.Size.Y));
        var centerA = EdgeGeometry.Center(a);
        var centerB = EdgeGeometry.Center(b);

        if (gapX >= gapY)
            return centerB.X >= centerA.X ? (NodeSide.Right, NodeSide.Left) : (NodeSide.Left, NodeSide.Right);
        return centerB.Y >= centerA.Y ? (NodeSide.Bottom, NodeSide.Top) : (NodeSide.Top, NodeSide.Bottom);
    }

    /// <summary>
    /// Az él útvonala. Az éleken megadott töréspontokat a derékszögű diagram nem használja: az útvonalat a két rögzítési
    /// pont és a törés helye adja. Az eredményt a diagram állapotához kötve megőrzi, mert egy élhez a többi él helyzete is kell.
    /// </summary>
    public static List<Vector2> Route(DiagramEdge edge, Diagram diagram)
    {
        var routes = Snapshot(diagram);
        if (routes.TryGetValue(edge.ElementId, out var cached) && ReferenceEquals(cached.Edge, edge))
            return new List<Vector2>(cached.Points);

        // A diagramban nem szereplő (például előnézeti) él: egyedi számítás.
        return RouteWith(edge, diagram, new Context(diagram));
    }

    /// <summary>
    /// A diagram összes élének útvonala egyszerre (a diagram változatlan állapotánál a korábbi számítást adja vissza).
    /// Sok élt vizsgáló hívó (találatvizsgálat) egyszer kéri le, így az állapot ellenőrzése nem élenként ismétlődik.
    /// A visszaadott listákat nem szabad módosítani.
    /// </summary>
    public static IReadOnlyDictionary<ElementId, (DiagramEdge Edge, List<Vector2> Points)> Snapshot(Diagram diagram)
    {
        var cache = Caches.GetOrCreateValue(diagram);
        var signature = Signature(diagram);
        if (cache.Routes is null || cache.Signature != signature)
        {
            cache.Routes = ComputeAll(diagram);
            cache.Signature = signature;
        }
        return cache.Routes;
    }

    private sealed class RouteCache
    {
        public int Signature;
        public Dictionary<ElementId, (DiagramEdge Edge, List<Vector2> Points)>? Routes;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Diagram, RouteCache> Caches = new();

    /// <summary>
    /// A diagram útvonalat érintő állapotának olcsó ujjlenyomata (helyek, méretek, rögzítések, törések). Egy találatvizsgálat
    /// minden élnél lekéri, ezért objektumazonosságot és bitkeverést használ, nem szöveges azonosító-hash-t.
    /// </summary>
    private static int Signature(Diagram diagram)
    {
        unchecked
        {
            var h = 17;
            foreach (var node in diagram.Nodes)
            {
                h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(node);
                h = h * 31 + BitConverter.SingleToInt32Bits(node.Position.X);
                h = h * 31 + BitConverter.SingleToInt32Bits(node.Position.Y);
                h = h * 31 + BitConverter.SingleToInt32Bits(node.Size.X);
                h = h * 31 + BitConverter.SingleToInt32Bits(node.Size.Y);
            }
            foreach (var edge in diagram.Edges)
            {
                h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(edge);
                h = h * 31 + (edge.SourceAnchor is { } sa ? 1 + (int)sa.Side + 8 * BitConverter.SingleToInt32Bits(sa.T) : 0);
                h = h * 31 + (edge.TargetAnchor is { } ta ? 1 + (int)ta.Side + 8 * BitConverter.SingleToInt32Bits(ta.T) : 0);
                h = h * 31 + (edge.Bend is { } bend ? BitConverter.SingleToInt32Bits(bend) : 0);
            }
            return h;
        }
    }

    private static Dictionary<ElementId, (DiagramEdge Edge, List<Vector2> Points)> ComputeAll(Diagram diagram)
    {
        var context = new Context(diagram);
        var routes = new Dictionary<ElementId, (DiagramEdge, List<Vector2>)>();
        foreach (var edge in diagram.Edges)
            routes[edge.ElementId] = (edge, RouteWith(edge, diagram, context));
        return routes;
    }

    private static List<Vector2> RouteWith(DiagramEdge edge, Diagram diagram, Context context)
    {
        if (!context.Nodes.TryGetValue(edge.SourceNodeId, out var source)
            || !context.Nodes.TryGetValue(edge.TargetNodeId, out var target))
            return new List<Vector2>();

        // Az önmagára mutató él (például állapot önátmenete) hurok a doboz sarkánál.
        if (ReferenceEquals(source, target)) return EdgeGeometry.SelfLoop(source);

        var (sourceSide, targetSide) = AutoSides(source, target);
        var sourceAnchor = edge.SourceAnchor ?? context.AutoAnchor(edge, source, sourceSide);
        var targetAnchor = edge.TargetAnchor ?? context.AutoAnchor(edge, target, targetSide);
        var offset = context.ParallelOffset(edge, source, target, sourceAnchor, targetAnchor);
        return Connect(PointOn(source, sourceAnchor), sourceAnchor.Side, PointOn(target, targetAnchor), targetAnchor.Side,
            edge.Bend ?? 0.5f, offset);
    }

    /// <summary>
    /// A diagram egyszeri előfeldolgozása: melyik doboz melyik oldalán csatlakozó automatikus végek vannak (ezeket a másik
    /// végpontjuk szerint rendezve egyenletesen osztjuk el), és mely élek futnak ugyanazon csomópontpár között.
    /// </summary>
    private sealed class Context
    {
        public readonly Dictionary<ElementId, DiagramNode> Nodes = new();
        private readonly Dictionary<(ElementId Node, NodeSide Side), List<(DiagramEdge Edge, float Key)>> _sharing = new();
        private readonly Dictionary<(string, string), List<DiagramEdge>> _groups = new();

        private readonly Diagram _diagram;

        public Context(Diagram diagram)
        {
            _diagram = diagram;
            foreach (var node in diagram.Nodes) Nodes[node.ElementId] = node;

            foreach (var edge in diagram.Edges)
            {
                if (edge.SourceNodeId == edge.TargetNodeId) continue;
                if (!Nodes.TryGetValue(edge.SourceNodeId, out var source) || !Nodes.TryGetValue(edge.TargetNodeId, out var target)) continue;

                var (sourceSide, targetSide) = AutoSides(source, target);
                if (edge.SourceAnchor is null) Add(source, sourceSide, edge, target);
                if (edge.TargetAnchor is null) Add(target, targetSide, edge, source);

                if (edge.Bend is null)
                {
                    var a = edge.SourceNodeId.Value;
                    var b = edge.TargetNodeId.Value;
                    var key = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
                    if (!_groups.TryGetValue(key, out var list)) _groups[key] = list = new List<DiagramEdge>();
                    list.Add(edge);
                }
            }

            foreach (var list in _sharing.Values)
                list.Sort((x, y) =>
                {
                    var byKey = x.Key.CompareTo(y.Key);
                    return byKey != 0 ? byKey : string.CompareOrdinal(x.Edge.ElementId.Value, y.Edge.ElementId.Value);
                });
            foreach (var list in _groups.Values)
                list.Sort((x, y) => string.CompareOrdinal(x.ElementId.Value, y.ElementId.Value));
        }

        private void Add(DiagramNode node, NodeSide side, DiagramEdge edge, DiagramNode other)
        {
            var center = EdgeGeometry.Center(other);
            var key = side is NodeSide.Top or NodeSide.Bottom ? center.X : center.Y;
            if (!_sharing.TryGetValue((node.ElementId, side), out var list)) _sharing[(node.ElementId, side)] = list = new();
            list.Add((edge, key));
        }

        /// <summary>Az automatikus pont: az oldalra csatlakozó élek között a sorrendjének megfelelő, egyenletesen elosztott hely.</summary>
        public EdgeAnchor AutoAnchor(DiagramEdge edge, DiagramNode node, NodeSide side)
        {
            if (edge.SourceNodeId == edge.TargetNodeId || _diagram.IsCenterOnly(node)
                || !_sharing.TryGetValue((node.ElementId, side), out var list))
                return new EdgeAnchor(side, 0.5f);
            var index = list.FindIndex(x => ReferenceEquals(x.Edge, edge));
            return index < 0 ? new EdgeAnchor(side, 0.5f) : new EdgeAnchor(side, (index + 1f) / (list.Count + 1f));
        }

        /// <summary>
        /// Az azonos csomópontpár közötti élek középső szakaszának eltolása, hogy a Z alakú élek függőleges (illetve
        /// vízszintes) szakaszai ne essenek egybe és ne keresztezzék egymást.
        /// </summary>
        public float ParallelOffset(DiagramEdge edge, DiagramNode source, DiagramNode target, EdgeAnchor sourceAnchor, EdgeAnchor targetAnchor)
        {
            if (edge.Bend is not null) return 0f;
            var a = edge.SourceNodeId.Value;
            var b = edge.TargetNodeId.Value;
            var key = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
            if (!_groups.TryGetValue(key, out var group) || group.Count < 2) return 0f;

            var rank = group.FindIndex(e => ReferenceEquals(e, edge));
            if (rank < 0) return 0f;

            var s = PointOn(source, sourceAnchor);
            var d = PointOn(target, targetAnchor);
            var horizontal = Normal(sourceAnchor.Side).X != 0;
            var travelAcross = horizontal ? d.X - s.X : d.Y - s.Y;
            var travelAlong = horizontal ? d.Y - s.Y : d.X - s.X;
            var direction = MathF.Sign(travelAcross) * -MathF.Sign(travelAlong);
            return (rank - (group.Count - 1) / 2f) * BendSpacing * (direction == 0 ? 1 : direction);
        }
    }

    /// <summary>
    /// A derékszögű töröttvonal két rögzítési pont között. A <paramref name="bend"/> a szemben álló pároknál a középső
    /// szakasz helye (0..1), az <paramref name="offset"/> ehhez adódó eltolás.
    /// </summary>
    public static List<Vector2> Connect(Vector2 s, NodeSide sideS, Vector2 d, NodeSide sideD, float bend, float offset = 0f)
    {
        var ns = Normal(sideS);
        var nd = Normal(sideD);
        var points = new List<Vector2> { s };
        var horizontalS = ns.X != 0;
        var horizontalD = nd.X != 0;

        if (horizontalS && horizontalD)
        {
            if (ns == -nd && (d.X - s.X) * ns.X > 0)
            {
                // Szemben álló oldalak: Z alak, vagy egyenes, ha a két pont majdnem egy vonalban van.
                if (MathF.Abs(d.Y - s.Y) <= StraightTolerance)
                {
                    var y = (s.Y + d.Y) / 2f;
                    return new List<Vector2> { new(s.X, y), new(d.X, y) };
                }
                var x = s.X + (d.X - s.X) * bend + offset;
                points.Add(new Vector2(x, s.Y));
                points.Add(new Vector2(x, d.Y));
            }
            else if (ns == nd)
            {
                // Ugyanarra az oldalra mutatók: C alak a közös oldal előtt.
                var x = ns.X > 0 ? MathF.Max(s.X, d.X) + Stub : MathF.Min(s.X, d.X) - Stub;
                points.Add(new Vector2(x, s.Y));
                points.Add(new Vector2(x, d.Y));
            }
            else
            {
                // Hátat fordító oldalak: kikerülő S alak.
                var out0 = s.X + ns.X * Stub;
                var out1 = d.X + nd.X * Stub;
                var y = (s.Y + d.Y) / 2f;
                points.Add(new Vector2(out0, s.Y));
                points.Add(new Vector2(out0, y));
                points.Add(new Vector2(out1, y));
                points.Add(new Vector2(out1, d.Y));
            }
        }
        else if (!horizontalS && !horizontalD)
        {
            if (ns == -nd && (d.Y - s.Y) * ns.Y > 0)
            {
                if (MathF.Abs(d.X - s.X) <= StraightTolerance)
                {
                    var x = (s.X + d.X) / 2f;
                    return new List<Vector2> { new(x, s.Y), new(x, d.Y) };
                }
                var y = s.Y + (d.Y - s.Y) * bend + offset;
                points.Add(new Vector2(s.X, y));
                points.Add(new Vector2(d.X, y));
            }
            else if (ns == nd)
            {
                var y = ns.Y > 0 ? MathF.Max(s.Y, d.Y) + Stub : MathF.Min(s.Y, d.Y) - Stub;
                points.Add(new Vector2(s.X, y));
                points.Add(new Vector2(d.X, y));
            }
            else
            {
                var out0 = s.Y + ns.Y * Stub;
                var out1 = d.Y + nd.Y * Stub;
                var x = (s.X + d.X) / 2f;
                points.Add(new Vector2(s.X, out0));
                points.Add(new Vector2(x, out0));
                points.Add(new Vector2(x, out1));
                points.Add(new Vector2(d.X, out1));
            }
        }
        else if (horizontalS)
        {
            // Vízszintesen indul, függőlegesen érkezik: egyetlen sarok, ha az előre esik.
            var corner = new Vector2(d.X, s.Y);
            if ((corner.X - s.X) * ns.X > 0 && (s.Y - d.Y) * nd.Y > 0)
                points.Add(corner);
            else
            {
                var out0 = s.X + ns.X * Stub;
                var out1 = d.Y + nd.Y * Stub;
                points.Add(new Vector2(out0, s.Y));
                points.Add(new Vector2(out0, out1));
                points.Add(new Vector2(d.X, out1));
            }
        }
        else
        {
            var corner = new Vector2(s.X, d.Y);
            if ((corner.Y - s.Y) * ns.Y > 0 && (s.X - d.X) * nd.X > 0)
                points.Add(corner);
            else
            {
                var out0 = s.Y + ns.Y * Stub;
                var out1 = d.X + nd.X * Stub;
                points.Add(new Vector2(s.X, out0));
                points.Add(new Vector2(out1, out0));
                points.Add(new Vector2(out1, d.Y));
            }
        }

        points.Add(d);
        return Simplify(points);
    }

    /// <summary>Az egymásra eső és az egy egyenesbe eső pontok elhagyása.</summary>
    private static List<Vector2> Simplify(List<Vector2> points)
    {
        var result = new List<Vector2>();
        foreach (var p in points)
        {
            if (result.Count > 0 && Vector2.DistanceSquared(result[^1], p) < 1e-4f) continue;
            while (result.Count >= 2 && Collinear(result[^2], result[^1], p)) result.RemoveAt(result.Count - 1);
            result.Add(p);
        }
        if (result.Count == 1) result.Add(points[^1]);
        return result;
    }

    private static bool Collinear(Vector2 a, Vector2 b, Vector2 c) =>
        (MathF.Abs(a.X - b.X) < 1e-3f && MathF.Abs(b.X - c.X) < 1e-3f)
        || (MathF.Abs(a.Y - b.Y) < 1e-3f && MathF.Abs(b.Y - c.Y) < 1e-3f);

    /// <summary>
    /// A törés fogópontjának helye és a húzás tengelye: csak a három szakaszos (Z alakú) útvonalnak van; különben null.
    /// A tengely igaz, ha a középső szakasz függőleges (a törés az X mentén állítható).
    /// </summary>
    public static (Vector2 Handle, bool AlongX)? BendHandle(IReadOnlyList<Vector2> route)
    {
        if (route.Count != 4) return null;
        var alongX = MathF.Abs(route[1].X - route[2].X) < 1e-3f;
        // A C alakú útvonal középső szakasza nem állítható: ott a két külső szakasz ellentétes irányú.
        var first = alongX ? route[1].X - route[0].X : route[1].Y - route[0].Y;
        var last = alongX ? route[3].X - route[2].X : route[3].Y - route[2].Y;
        if (MathF.Sign(first) != MathF.Sign(last) || first == 0f) return null;
        return ((route[1] + route[2]) / 2f, alongX);
    }

    /// <summary>A törés új értéke az egér helyéből a Z alakú útvonalon (a két végpont között arányosan).</summary>
    public static float BendFrom(IReadOnlyList<Vector2> route, Vector2 world)
    {
        var s = route[0];
        var d = route[^1];
        var alongX = MathF.Abs(route[1].X - route[2].X) < 1e-3f;
        var span = alongX ? d.X - s.X : d.Y - s.Y;
        if (MathF.Abs(span) < 1e-3f) return 0.5f;
        var value = ((alongX ? world.X - s.X : world.Y - s.Y) / span);
        return Math.Clamp(value, MinBend, MaxBend);
    }
}
