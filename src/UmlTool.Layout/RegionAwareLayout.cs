using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Az aktivitás-elrendezés köré tehető: a megszakítható régiók nem vesznek részt a számításban, hanem utólag a bennük álló
/// csomópontok új helyét veszik körül. A régióból induló élek nem rangsorolódnak (a régió keretként követi a tartalmát).
/// </summary>
public sealed class RegionAwareLayout(IDiagramLayout inner) : IDiagramLayout
{
    /// <summary>A keret és a benne álló csomópontok távolsága; felül a felirat miatt nagyobb.</summary>
    public const float Padding = 24f;
    public const float TopPadding = 30f;

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var frames = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlInterruptibleRegion).ToList();
        if (frames.Count == 0) return inner.Compute(diagram, model);

        var frameIds = frames.Select(f => f.ElementId).ToHashSet();
        var plain = new Diagram(diagram.Id, diagram.Name, diagram.Kind);
        plain.Nodes.AddRange(diagram.Nodes.Where(n => !frameIds.Contains(n.ElementId)));
        plain.Edges.AddRange(diagram.Edges.Where(e => !frameIds.Contains(e.SourceNodeId) && !frameIds.Contains(e.TargetNodeId)));

        // Kik tartoznak a régióhoz: a középpontjuk a keret belsejében van (az elrendezés előtti helyük szerint).
        var members = frames.ToDictionary(
            f => f.ElementId,
            f => plain.Nodes.Where(n => model.Find(n.ElementId) is UmlActivityNode && Inside(f, n)).ToList());

        var result = inner.Compute(plain, model);
        var positions = new Dictionary<ElementId, Vector2>(result.Positions);
        var sizes = result.Sizes is null ? new Dictionary<ElementId, Vector2>() : new Dictionary<ElementId, Vector2>(result.Sizes);

        foreach (var frame in frames)
        {
            var inside = members[frame.ElementId];
            if (inside.Count == 0) continue;

            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var node in inside)
            {
                var position = result.Positions.TryGetValue(node.ElementId, out var p) ? p : node.Position;
                var size = sizes.TryGetValue(node.ElementId, out var s) ? s : node.Size;
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position + size);
            }
            positions[frame.ElementId] = min - new Vector2(Padding, TopPadding);
            sizes[frame.ElementId] = max - min + new Vector2(2 * Padding, TopPadding + Padding);
        }

        return new LayoutResult(positions, result.Waypoints, result.Direction, sizes);
    }

    private static bool Inside(DiagramNode frame, DiagramNode node)
    {
        var center = node.Position + node.Size / 2f;
        var max = frame.Position + frame.Size;
        return center.X >= frame.Position.X && center.X <= max.X && center.Y >= frame.Position.Y && center.Y <= max.Y;
    }
}
