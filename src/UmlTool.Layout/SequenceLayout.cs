using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// A szekvenciadiagram elrendezése: az életvonalak a mostani vízszintes sorrendjükben, egyenlő közökkel egymás mellé kerülnek,
/// a fejek egy sorban. A függőleges elrendezést az üzenetek sorrendje adja (nincs tárolt y), az üzenetek vonala vízszintes,
/// ezért nincs töréspont. Az életvonalak méretét nem érinti.
/// </summary>
public sealed class SequenceLayout : IDiagramLayout
{
    private const float Gap = 80f;

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var lifelines = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlLifeline)
            .OrderBy(n => n.Position.X).ThenBy(n => n.ZOrder).ToList();

        var positions = new Dictionary<ElementId, Vector2>();
        var x = 0f;
        foreach (var node in lifelines)
        {
            positions[node.ElementId] = new Vector2(x, SequenceGeometry.LifelineTop);
            x += node.Size.X + Gap;
        }

        var waypoints = diagram.Edges.ToDictionary(e => e.ElementId, _ => (IReadOnlyList<Vector2>)Array.Empty<Vector2>());
        return new LayoutResult(positions, waypoints, LayoutDirection.TopDown);
    }
}
