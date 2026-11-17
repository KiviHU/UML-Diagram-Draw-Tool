using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Rétegzett (Sugiyama-féle) elrendezés osztálydiagramokhoz:
/// 1. a kapcsolatok irányt kapnak (az általánosításnál a szülő a forrás), a körök megszakadnak;
/// 2. rangok a leghosszabb út szerint, a forrás-csomópontok a követőikhez húzódnak;
/// 3. a hosszú élek virtuális csomópontokon mennek át, ezek adják az élek töréspontjait (így nem metszik a dobozokat);
/// 4. keresztezéscsökkentés baricentrikus söprésekkel;
/// 5. keresztirányú koordináták izotonikus regresszióval (a szomszédok alá igazodnak, a távolság megmarad);
/// 6. az összefüggő részek külön készülnek, majd polcokra pakolva kerülnek egymás mellé.
/// Determinisztikus: ugyanarra a bemenetre mindig ugyanazt adja.
/// </summary>
public sealed class LayeredLayout : IDiagramLayout
{
    private const float DummyBreadth = 8f;
    private const float DummyGap = 16f;
    private const int MaxSweeps = 24;
    private const int PositionRounds = 6;

    private readonly LayoutOptions _options;

    public LayeredLayout(LayoutOptions? options = null) => _options = options ?? new LayoutOptions();

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(model);

        var graph = BuildGraph(diagram, model);
        if (graph.NodeCount == 0)
            return new LayoutResult(new Dictionary<ElementId, Vector2>(), EmptyWaypoints(diagram), LayoutDirection.TopDown);

        var directions = _options.Direction == LayoutDirection.Auto
            ? new[] { LayoutDirection.TopDown, LayoutDirection.LeftRight }
            : new[] { _options.Direction };

        Candidate? best = null;
        foreach (var direction in directions)
        {
            var candidate = LayoutAll(graph, diagram, direction);
            if (best is null || candidate.Score < best.Score) best = candidate;
        }

        return new LayoutResult(best!.Positions, best.Waypoints, best.Direction);
    }

    // ---- gráf ----

    private sealed class Graph
    {
        public List<DiagramNode> Nodes = new();
        public List<GraphEdge> Edges = new();
        public int NodeCount => Nodes.Count;
    }

    /// <param name="Index">Az él sorszáma a diagram Edges listájában.</param>
    /// <param name="Source">A DiagramEdge.Source csomópontjának sorszáma.</param>
    /// <param name="Target">A DiagramEdge.Target csomópontjának sorszáma.</param>
    /// <param name="From">A rangsoroláshoz használt irány kezdete (általánosításnál a szülő).</param>
    private sealed record GraphEdge(int Index, ElementId Id, int Source, int Target, int From, int To);

    private static Graph BuildGraph(Diagram diagram, UmlModel model)
    {
        var graph = new Graph();
        graph.Nodes.AddRange(diagram.Nodes);
        var indexOf = new Dictionary<ElementId, int>();
        for (var i = 0; i < graph.Nodes.Count; i++) indexOf[graph.Nodes[i].ElementId] = i;

        for (var i = 0; i < diagram.Edges.Count; i++)
        {
            var edge = diagram.Edges[i];
            if (!indexOf.TryGetValue(edge.SourceNodeId, out var source)
                || !indexOf.TryGetValue(edge.TargetNodeId, out var target)
                || source == target)
                continue;

            // Az általánosítás forrása a leszármazott: a szülő (cél) kerül előre, hogy felül/bal oldalt álljon.
            var isGeneralization = model.Find(edge.ElementId) is UmlGeneralization;
            var (from, to) = isGeneralization ? (target, source) : (source, target);
            graph.Edges.Add(new GraphEdge(i, edge.ElementId, source, target, from, to));
        }
        return graph;
    }

    private static IReadOnlyDictionary<ElementId, IReadOnlyList<Vector2>> EmptyWaypoints(Diagram diagram)
    {
        var result = new Dictionary<ElementId, IReadOnlyList<Vector2>>();
        foreach (var edge in diagram.Edges) result[edge.ElementId] = Array.Empty<Vector2>();
        return result;
    }

    // ---- összes részdiagram, egy irányban ----

    private sealed class Candidate
    {
        public required Dictionary<ElementId, Vector2> Positions;
        public required Dictionary<ElementId, IReadOnlyList<Vector2>> Waypoints;
        public required LayoutDirection Direction;
        public required double Score;
    }

    private Candidate LayoutAll(Graph graph, Diagram diagram, LayoutDirection direction)
    {
        var leftRight = direction == LayoutDirection.LeftRight;
        var components = FindComponents(graph);

        var laidOut = new List<ComponentLayout>();
        foreach (var component in components)
            laidOut.Add(new ComponentLayouter(graph, component, leftRight, _options).Run());

        // Nagyobb részdiagramok előre, egyenlőknél az eredeti sorrend.
        var order = Enumerable.Range(0, laidOut.Count)
            .OrderByDescending(i => laidOut[i].NodeCount)
            .ThenBy(i => i)
            .ToList();

        var totalArea = laidOut.Sum(c => (double)(c.Width + _options.ComponentGap) * (c.Height + _options.ComponentGap));
        var rowWidth = (float)Math.Max(laidOut.Max(c => c.Width), Math.Sqrt(totalArea * _options.TargetAspect));

        var positions = new Dictionary<ElementId, Vector2>();
        var waypoints = EmptyWaypoints(diagram).ToDictionary(p => p.Key, p => p.Value);

        float x = 0, y = 0, rowHeight = 0, maxRight = 0;
        foreach (var i in order)
        {
            var c = laidOut[i];
            if (x > 0 && x + c.Width > rowWidth)
            {
                x = 0;
                y += rowHeight + _options.ComponentGap;
                rowHeight = 0;
            }

            var offset = new Vector2(x, y);
            foreach (var (node, topLeft) in c.NodePositions) positions[graph.Nodes[node].ElementId] = topLeft + offset;
            foreach (var (edge, points) in c.EdgeWaypoints)
                waypoints[graph.Edges[edge].Id] = points.Select(p => p + offset).ToList();

            x += c.Width + _options.ComponentGap;
            rowHeight = Math.Max(rowHeight, c.Height);
            maxRight = Math.Max(maxRight, x - _options.ComponentGap);
        }

        var width = Math.Max(maxRight, 1f);
        var height = Math.Max(y + rowHeight, 1f);

        Snap(positions, waypoints);

        var score = Math.Abs(Math.Log(width / height / _options.TargetAspect));
        return new Candidate { Positions = positions, Waypoints = waypoints, Direction = direction, Score = score };
    }

    private void Snap(Dictionary<ElementId, Vector2> positions, Dictionary<ElementId, IReadOnlyList<Vector2>> waypoints)
    {
        if (_options.Grid <= 0) return;
        var g = _options.Grid;
        Vector2 Round(Vector2 v) => new(MathF.Round(v.X / g) * g, MathF.Round(v.Y / g) * g);

        foreach (var key in positions.Keys.ToList()) positions[key] = Round(positions[key]);
        foreach (var key in waypoints.Keys.ToList())
            if (waypoints[key].Count > 0) waypoints[key] = waypoints[key].Select(Round).ToList();
    }

    private static List<List<int>> FindComponents(Graph graph)
    {
        var parent = Enumerable.Range(0, graph.NodeCount).ToArray();
        int Find(int a)
        {
            while (parent[a] != a) a = parent[a] = parent[parent[a]];
            return a;
        }
        foreach (var e in graph.Edges)
        {
            var a = Find(e.From);
            var b = Find(e.To);
            if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
        }

        var byRoot = new SortedDictionary<int, List<int>>();
        for (var i = 0; i < graph.NodeCount; i++)
        {
            var root = Find(i);
            if (!byRoot.TryGetValue(root, out var list)) byRoot[root] = list = new List<int>();
            list.Add(i);
        }
        return byRoot.Values.ToList();
    }

    // ---- egy összefüggő rész ----

    private sealed class ComponentLayout
    {
        public int NodeCount;
        public float Width, Height;
        public List<(int Node, Vector2 TopLeft)> NodePositions = new();
        public List<(int Edge, List<Vector2> Points)> EdgeWaypoints = new();
    }

    private sealed class Vertex
    {
        public int Node = -1;                 // -1: virtuális csomópont
        public float Thickness;               // a rang tengelye mentén (TopDown: magasság)
        public float Breadth;                 // keresztirányban (TopDown: szélesség)
        public float Weight = 1f;
        public int Layer;
        public int Order;
        public double V;                      // keresztirányú középpont
        public readonly List<Vertex> Up = new();
        public readonly List<Vertex> Down = new();
        public bool IsDummy => Node < 0;
    }

    private sealed class Oriented
    {
        public int EdgeIndex;                 // a Graph.Edges listában
        public int From, To;                  // helyi csomópontsorszámok, a rangirányban
        public readonly List<Vertex> Dummies = new();
    }

    private sealed class ComponentLayouter
    {
        private readonly Graph _graph;
        private readonly List<int> _nodes;
        private readonly bool _leftRight;
        private readonly LayoutOptions _o;
        private readonly Dictionary<int, int> _local = new();
        private List<Vertex>[] _layers = Array.Empty<List<Vertex>>();
        private int _layerCount;

        public ComponentLayouter(Graph graph, List<int> nodes, bool leftRight, LayoutOptions options)
        {
            _graph = graph;
            _nodes = nodes;
            _leftRight = leftRight;
            _o = options;
            for (var i = 0; i < nodes.Count; i++) _local[nodes[i]] = i;
        }

        public ComponentLayout Run()
        {
            var edges = _graph.Edges.Select((e, i) => (e, i)).Where(p => _local.ContainsKey(p.e.From)).ToList();
            var oriented = Orient(edges);
            var rank = Rank(oriented);

            var (vertices, links) = Build(oriented, rank);
            Order(links);
            Position();

            return Collect(vertices, oriented);
        }

        // 1. irányítás: a DFS visszaélei megfordulnak, így a gráf körmentes lesz

        private List<Oriented> Orient(List<(GraphEdge Edge, int Index)> edges)
        {
            var n = _nodes.Count;
            var outgoing = new List<(int To, int EdgeSlot)>[n];
            var indegree = new int[n];
            for (var i = 0; i < n; i++) outgoing[i] = new List<(int, int)>();

            var result = new List<Oriented>();
            for (var slot = 0; slot < edges.Count; slot++)
            {
                var (edge, index) = edges[slot];
                var from = _local[edge.From];
                var to = _local[edge.To];
                result.Add(new Oriented { EdgeIndex = index, From = from, To = to });
                outgoing[from].Add((to, slot));
                indegree[to]++;
            }

            // 0 = fehér, 1 = szürke (a veremben), 2 = fekete
            var color = new int[n];
            var starts = Enumerable.Range(0, n).Where(i => indegree[i] == 0)
                .Concat(Enumerable.Range(0, n).Where(i => indegree[i] != 0)).ToList();

            foreach (var start in starts)
            {
                if (color[start] != 0) continue;
                var stack = new Stack<(int Node, int Next)>();
                stack.Push((start, 0));
                color[start] = 1;

                while (stack.Count > 0)
                {
                    var (node, next) = stack.Pop();
                    if (next < outgoing[node].Count)
                    {
                        stack.Push((node, next + 1));
                        var (to, slot) = outgoing[node][next];
                        if (color[to] == 1)
                        {
                            // visszaél: megfordítjuk
                            (result[slot].From, result[slot].To) = (result[slot].To, result[slot].From);
                        }
                        else if (color[to] == 0)
                        {
                            color[to] = 1;
                            stack.Push((to, 0));
                        }
                    }
                    else
                    {
                        color[node] = 2;
                    }
                }
            }
            return result;
        }

        // 2. rangok: leghosszabb út, majd a forrás-csomópontok a követőikhez húzódnak

        private int[] Rank(List<Oriented> oriented)
        {
            var n = _nodes.Count;
            var preds = new List<int>[n];
            var succs = new List<int>[n];
            for (var i = 0; i < n; i++) { preds[i] = new List<int>(); succs[i] = new List<int>(); }
            foreach (var e in oriented) { succs[e.From].Add(e.To); preds[e.To].Add(e.From); }

            var indegree = preds.Select(p => p.Count).ToArray();
            var queue = new Queue<int>(Enumerable.Range(0, n).Where(i => indegree[i] == 0));
            var topological = new List<int>();
            var rank = new int[n];
            while (queue.Count > 0)
            {
                var u = queue.Dequeue();
                topological.Add(u);
                foreach (var v in succs[u])
                {
                    rank[v] = Math.Max(rank[v], rank[u] + 1);
                    if (--indegree[v] == 0) queue.Enqueue(v);
                }
            }

            for (var i = topological.Count - 1; i >= 0; i--)
            {
                var u = topological[i];
                if (preds[u].Count == 0 && succs[u].Count > 0) rank[u] = succs[u].Min(v => rank[v]) - 1;
            }

            var min = rank.Min();
            for (var i = 0; i < n; i++) rank[i] -= min;
            return rank;
        }

        // 3. csomópontok és virtuális csomópontok rangonként

        private (List<Vertex> Vertices, List<(Vertex A, Vertex B)>[] Links) Build(List<Oriented> oriented, int[] rank)
        {
            _layerCount = rank.Max() + 1;
            _layers = new List<Vertex>[_layerCount];
            for (var i = 0; i < _layerCount; i++) _layers[i] = new List<Vertex>();
            var links = new List<(Vertex, Vertex)>[Math.Max(_layerCount - 1, 0)];
            for (var i = 0; i < links.Length; i++) links[i] = new List<(Vertex, Vertex)>();

            var vertices = new List<Vertex>();
            var real = new Vertex[_nodes.Count];
            for (var i = 0; i < _nodes.Count; i++)
            {
                var size = _graph.Nodes[_nodes[i]].Size;
                real[i] = new Vertex
                {
                    Node = i, Layer = rank[i],
                    Thickness = _leftRight ? size.X : size.Y,
                    Breadth = _leftRight ? size.Y : size.X,
                };
                vertices.Add(real[i]);
                _layers[rank[i]].Add(real[i]);
            }

            foreach (var e in oriented)
            {
                var previous = real[e.From];
                for (var layer = rank[e.From] + 1; layer < rank[e.To]; layer++)
                {
                    var dummy = new Vertex { Layer = layer, Thickness = 0, Breadth = DummyBreadth, Weight = 2f };
                    vertices.Add(dummy);
                    _layers[layer].Add(dummy);
                    e.Dummies.Add(dummy);
                    Link(previous, dummy, links);
                    previous = dummy;
                }
                Link(previous, real[e.To], links);
            }

            for (var i = 0; i < _layerCount; i++) Renumber(_layers[i]);
            return (vertices, links);
        }

        private static void Link(Vertex a, Vertex b, List<(Vertex, Vertex)>[] links)
        {
            a.Down.Add(b);
            b.Up.Add(a);
            links[a.Layer].Add((a, b));
        }

        private static void Renumber(List<Vertex> layer)
        {
            for (var i = 0; i < layer.Count; i++) layer[i].Order = i;
        }

        // 4. keresztezések csökkentése

        private void Order(List<(Vertex A, Vertex B)>[] links)
        {
            if (_layerCount < 2) return;

            var best = Snapshot();
            var bestCrossings = Crossings(links);
            var stale = 0;

            for (var sweep = 0; sweep < MaxSweeps && bestCrossings > 0 && stale < 4; sweep++)
            {
                var down = sweep % 2 == 0;
                if (down) for (var i = 1; i < _layerCount; i++) SortByBarycenter(_layers[i], useUp: true);
                else for (var i = _layerCount - 2; i >= 0; i--) SortByBarycenter(_layers[i], useUp: false);

                var crossings = Crossings(links);
                if (crossings < bestCrossings)
                {
                    bestCrossings = crossings;
                    best = Snapshot();
                    stale = 0;
                }
                else
                {
                    stale++;
                }
            }

            Restore(best);
        }

        private static void SortByBarycenter(List<Vertex> layer, bool useUp)
        {
            var keyed = layer.Select(v =>
            {
                var neighbors = useUp ? v.Up : v.Down;
                var barycenter = neighbors.Count == 0 ? v.Order : neighbors.Average(n => (double)n.Order);
                return (Vertex: v, Key: barycenter);
            }).OrderBy(p => p.Key).ThenBy(p => p.Vertex.Order).Select(p => p.Vertex).ToList();

            layer.Clear();
            layer.AddRange(keyed);
            Renumber(layer);
        }

        private List<Vertex>[] Snapshot() => _layers.Select(l => l.ToList()).ToArray();

        private void Restore(List<Vertex>[] snapshot)
        {
            for (var i = 0; i < _layerCount; i++)
            {
                _layers[i].Clear();
                _layers[i].AddRange(snapshot[i]);
                Renumber(_layers[i]);
            }
        }

        private static int Crossings(List<(Vertex A, Vertex B)>[] links)
        {
            var total = 0;
            foreach (var layer in links)
            {
                for (var i = 0; i < layer.Count; i++)
                    for (var j = i + 1; j < layer.Count; j++)
                    {
                        var (a1, b1) = layer[i];
                        var (a2, b2) = layer[j];
                        if ((a1.Order - a2.Order) * (b1.Order - b2.Order) < 0) total++;
                    }
            }
            return total;
        }

        // 5. koordináták

        private float Separation(Vertex a, Vertex b)
        {
            var gap = a.IsDummy && b.IsDummy ? DummyGap : a.IsDummy || b.IsDummy ? DummyGap + 8f : _o.NodeGap;
            return (a.Breadth + b.Breadth) / 2f + gap;
        }

        private void Position()
        {
            // kezdeti, sűrű elhelyezés
            foreach (var layer in _layers)
            {
                double v = 0;
                for (var i = 0; i < layer.Count; i++)
                {
                    if (i > 0) v += Separation(layer[i - 1], layer[i]);
                    layer[i].V = v;
                }
            }

            for (var round = 0; round < PositionRounds; round++)
            {
                for (var i = 1; i < _layerCount; i++) Relax(_layers[i], useUp: true);
                for (var i = _layerCount - 2; i >= 0; i--) Relax(_layers[i], useUp: false);
            }

            var min = _layers.SelectMany(l => l).Min(v => v.V - v.Breadth / 2.0);
            foreach (var v in _layers.SelectMany(l => l)) v.V -= min;
        }

        /// <summary>Egy réteg a szomszédai alá igazodik, a szükséges távolságokat megtartva (izotonikus regresszió).</summary>
        private void Relax(List<Vertex> layer, bool useUp)
        {
            var count = layer.Count;
            if (count == 0) return;

            var cumulative = new double[count];
            for (var i = 1; i < count; i++) cumulative[i] = cumulative[i - 1] + Separation(layer[i - 1], layer[i]);

            var values = new double[count];
            var weights = new double[count];
            for (var i = 0; i < count; i++)
            {
                var neighbors = useUp ? layer[i].Up : layer[i].Down;
                var target = neighbors.Count == 0 ? layer[i].V : neighbors.Average(n => n.V);
                values[i] = target - cumulative[i];
                weights[i] = neighbors.Count == 0 ? 0.25 * layer[i].Weight : layer[i].Weight * neighbors.Count;
            }

            var fitted = IsotonicRegression(values, weights);
            for (var i = 0; i < count; i++) layer[i].V = fitted[i] + cumulative[i];
        }

        /// <summary>Pool Adjacent Violators: a súlyozott legkisebb négyzetes nemcsökkenő illesztés.</summary>
        private static double[] IsotonicRegression(double[] values, double[] weights)
        {
            var blocks = new List<(double SumWeightedValue, double SumWeight, int Count)>();
            for (var i = 0; i < values.Length; i++)
            {
                blocks.Add((values[i] * weights[i], weights[i], 1));
                while (blocks.Count > 1)
                {
                    var last = blocks[^1];
                    var previous = blocks[^2];
                    if (previous.SumWeightedValue / previous.SumWeight <= last.SumWeightedValue / last.SumWeight) break;
                    blocks.RemoveRange(blocks.Count - 2, 2);
                    blocks.Add((previous.SumWeightedValue + last.SumWeightedValue,
                                previous.SumWeight + last.SumWeight, previous.Count + last.Count));
                }
            }

            var result = new double[values.Length];
            var at = 0;
            foreach (var (sum, weight, count) in blocks)
                for (var k = 0; k < count; k++) result[at++] = sum / weight;
            return result;
        }

        // 6. eredmény: a (rang, kereszt) koordináták képpé alakítása

        private ComponentLayout Collect(List<Vertex> vertices, List<Oriented> oriented)
        {
            var thickness = new float[_layerCount];
            foreach (var v in vertices) thickness[v.Layer] = Math.Max(thickness[v.Layer], v.Thickness);

            var start = new float[_layerCount];
            for (var i = 1; i < _layerCount; i++) start[i] = start[i - 1] + thickness[i - 1] + _o.RankGap;
            var extentU = start[^1] + thickness[^1];
            var extentV = (float)vertices.Max(v => v.V + v.Breadth / 2.0);

            Vector2 Center(Vertex v)
            {
                var u = start[v.Layer] + thickness[v.Layer] / 2f;
                return _leftRight ? new Vector2(u, (float)v.V) : new Vector2((float)v.V, u);
            }

            var result = new ComponentLayout
            {
                NodeCount = _nodes.Count,
                Width = _leftRight ? extentU : extentV,
                Height = _leftRight ? extentV : extentU,
            };

            foreach (var v in vertices.Where(v => !v.IsDummy))
            {
                var size = _graph.Nodes[_nodes[v.Node]].Size;
                result.NodePositions.Add((_nodes[v.Node], Center(v) - size / 2f));
            }

            foreach (var e in oriented)
            {
                if (e.Dummies.Count == 0) continue;
                var points = e.Dummies.Select(Center).ToList();

                // A töréspontok a DiagramEdge forrásától a célja felé sorolandók.
                var edge = _graph.Edges[e.EdgeIndex];
                if (_nodes[e.From] != edge.Source) points.Reverse();
                result.EdgeWaypoints.Add((e.EdgeIndex, points));
            }
            return result;
        }
    }
}
