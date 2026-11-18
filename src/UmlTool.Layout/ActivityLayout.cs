using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Az aktivitásdiagram elrendezése: a folyam fentről lefelé halad (rétegzett elrendezés). Ha az aktivitásnak vannak
/// partíciói, minden partíció egy függőleges sáv, a csomópontok a saját sávjukba kerülnek (a rang adja a magasságot,
/// a sáv az x-et), a sávon kívüli csomópontok egy sáv nélküli oszlopba. Sávos elrendezésben az élek egyenesek.
/// </summary>
public sealed class ActivityLayout : IDiagramLayout
{
    private const float Pad = 28f;
    private const float MinLaneWidth = 180f;
    private const float LaneHeader = 26f;
    private const float StackGap = 36f;

    private readonly LayoutOptions _options;

    public ActivityLayout(LayoutOptions? options = null) =>
        _options = options ?? new LayoutOptions { Direction = LayoutDirection.TopDown, NodeGap = 40f, RankGap = 56f };

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var laneNodes = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlPartition).ToList();

        // A sávok nélküli elrendezés a rétegzett algoritmus eredménye.
        var inner = new Diagram(diagram.Id, diagram.Name, diagram.Kind);
        inner.Nodes.AddRange(diagram.Nodes.Where(n => !laneNodes.Contains(n)));
        var members = inner.Nodes.Select(n => n.ElementId).ToHashSet();
        foreach (var edge in diagram.Edges.Where(e => members.Contains(e.SourceNodeId) && members.Contains(e.TargetNodeId)))
            inner.Edges.Add(edge);

        var layered = new LayeredLayout(_options).Compute(inner, model);
        if (laneNodes.Count == 0) return layered;

        // Oszlopok: a partíciók a diagram sorrendjében, majd a sáv nélküli csomópontok.
        var columns = laneNodes.Select(l => (Lane: l, Nodes: new List<DiagramNode>())).ToList();
        var loose = new List<DiagramNode>();
        foreach (var node in inner.Nodes)
        {
            var partition = (model.Find(node.ElementId) as UmlActivityNode)?.PartitionId;
            var column = columns.FirstOrDefault(c => c.Lane.ElementId == partition);
            (column.Nodes ?? loose).Add(node);
        }

        var positions = new Dictionary<ElementId, Vector2>();
        var sizes = new Dictionary<ElementId, Vector2>();
        var x = 0f;
        var top = float.MaxValue;
        var bottom = float.MinValue;
        var placed = new List<(float Left, float Width, DiagramNode? Lane)>();

        foreach (var (lane, nodes) in columns.Select(c => ((DiagramNode?)c.Lane, c.Nodes)).Append((null, loose)))
        {
            if (lane is null && nodes.Count == 0) continue;
            var width = Math.Max(MinLaneWidth, nodes.Count == 0 ? 0 : nodes.Max(n => n.Size.X) + 2 * Pad);
            var y = float.MinValue;
            foreach (var node in nodes.OrderBy(n => layered.Positions[n.ElementId].Y).ThenBy(n => layered.Positions[n.ElementId].X))
            {
                // A rang adja az alapmagasságot; egy oszlopon belül a csomópontok nem fedhetik egymást.
                var wanted = layered.Positions[node.ElementId].Y;
                var nodeY = Math.Max(wanted, y == float.MinValue ? wanted : y + StackGap);
                positions[node.ElementId] = new Vector2(x + (width - node.Size.X) / 2f, nodeY);
                y = nodeY + node.Size.Y;
                top = Math.Min(top, nodeY);
                bottom = Math.Max(bottom, y);
            }
            placed.Add((x, width, lane));
            x += width;
        }

        if (top == float.MaxValue) { top = 0; bottom = 0; }
        var laneTop = top - LaneHeader - Pad;
        var laneHeight = bottom - laneTop + Pad;
        foreach (var (left, width, lane) in placed)
        {
            if (lane is null) continue;
            positions[lane.ElementId] = new Vector2(left, laneTop);
            sizes[lane.ElementId] = new Vector2(width, laneHeight);
        }

        var waypoints = diagram.Edges.ToDictionary(e => e.ElementId, _ => (IReadOnlyList<Vector2>)Array.Empty<Vector2>());
        return new LayoutResult(positions, waypoints, LayoutDirection.TopDown, sizes);
    }
}
