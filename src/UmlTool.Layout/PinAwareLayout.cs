using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Az akcióhoz tapadt pinek és expansion csomópontok nem vesznek részt az elrendezésben; utána az akciójuk szélén, ugyanazon
/// a helyen maradnak. A pinhez futó él a rangsorolásnál az akció éle.
/// </summary>
public sealed class PinAwareLayout(IDiagramLayout inner) : IDiagramLayout
{
    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var pins = diagram.Nodes
            .Where(n => n.ParentNodeId is not null && model.Find(n.ElementId) is UmlActivityNode { IsPin: true })
            .ToDictionary(n => n.ElementId);
        if (pins.Count == 0) return inner.Compute(diagram, model);

        ElementId Host(ElementId id) => pins.TryGetValue(id, out var pin) ? pin.ParentNodeId!.Value : id;
        var plain = new Diagram(diagram.Id, diagram.Name, diagram.Kind);
        plain.Nodes.AddRange(diagram.Nodes.Where(n => !pins.ContainsKey(n.ElementId)));
        plain.Edges.AddRange(diagram.Edges.Select(e => pins.ContainsKey(e.SourceNodeId) || pins.ContainsKey(e.TargetNodeId)
            ? new DiagramEdge(e.ElementId, Host(e.SourceNodeId), Host(e.TargetNodeId))
            : e));

        var result = inner.Compute(plain, model);
        var positions = new Dictionary<ElementId, Vector2>(result.Positions);
        foreach (var pin in pins.Values)
        {
            var host = diagram.Nodes.FirstOrDefault(n => n.ElementId == pin.ParentNodeId);
            if (host is null || !positions.TryGetValue(host.ElementId, out var moved)) continue;
            positions[pin.ElementId] = pin.Position + (moved - host.Position);
        }
        return new LayoutResult(positions, result.Waypoints, result.Direction, result.Sizes);
    }
}
