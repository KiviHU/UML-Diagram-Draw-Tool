using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Bármely elrendezés köré tehető: a jegyzetek és a kapcsolataik nem vesznek részt a számításban (nem rangsorolódnak, nem
/// torzítják az elrendezést), a jegyzet pedig az elemhez képesti helyét megtartva mozog az elemével.
/// </summary>
public sealed class NoteAwareLayout(IDiagramLayout inner) : IDiagramLayout
{
    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var notes = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlNote).ToList();
        if (notes.Count == 0) return inner.Compute(diagram, model);

        var plain = new Diagram(diagram.Id, diagram.Name, diagram.Kind);
        plain.Nodes.AddRange(diagram.Nodes.Where(n => model.Find(n.ElementId) is not UmlNote));
        plain.Edges.AddRange(diagram.Edges.Where(e => model.Find(e.ElementId) is not UmlNoteLink));

        var result = inner.Compute(plain, model);
        var positions = new Dictionary<ElementId, Vector2>(result.Positions);

        foreach (var note in notes)
        {
            var link = model.Elements.OfType<UmlNoteLink>().FirstOrDefault(l => l.Note == note.ElementId);
            var annotated = link is null ? null : diagram.Nodes.FirstOrDefault(n => n.ElementId == link.Annotated);
            if (annotated is not null && result.Positions.TryGetValue(annotated.ElementId, out var moved))
                positions[note.ElementId] = moved + (note.Position - annotated.Position);
        }

        return new LayoutResult(positions, result.Waypoints, result.Direction, result.Sizes);
    }
}
