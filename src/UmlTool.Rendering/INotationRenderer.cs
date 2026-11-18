using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>Egy csomópont legkisebb mérete és az, hogy átméretezhető-e (a kis pszeudoállapotoké nem).</summary>
public readonly record struct NodeSizing(Vector2 Min, bool Resizable)
{
    public static readonly NodeSizing Default = new(SelectTool.MinNodeSize, true);
}

/// <summary>Diagramtípusonként egy: kiszámolja egy csomópont méretét és kirajzolja.</summary>
public interface INotationRenderer
{
    DiagramKind Kind { get; }

    /// <summary>A csomópont szükséges mérete a tartalma alapján.</summary>
    Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface);

    /// <summary>A csomópont méretkorlátja; alapértelmezés az általános minimum, átméretezhetően.</summary>
    NodeSizing SizingOf(DiagramNode node, UmlModel model) => NodeSizing.Default;

    /// <summary>
    /// Találja-e a pont a csomópontot. Alapértelmezés a befoglaló téglalap; a háttérben álló, nagy elemek (partíció)
    /// csak a szegélyükön és a fejlécükön találhatók, így a belsejükben a keretes kijelölés és a mögöttük álló elemek elérhetők.
    /// </summary>
    bool HitsNode(DiagramNode node, UmlModel model, Vector2 point) => HitTester.Contains(node, point);

    void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected);
    void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected);
}
