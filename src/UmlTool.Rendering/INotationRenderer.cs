using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>Diagramtípusonként egy: kiszámolja egy csomópont méretét és kirajzolja.</summary>
public interface INotationRenderer
{
    DiagramKind Kind { get; }

    /// <summary>A csomópont szükséges mérete a tartalma alapján.</summary>
    Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface);

    void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected);
    void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected);
}
