using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A diagram rajzolási sorrendje egy helyen: a háttér, az élek és a csomópontok. A képernyő (CanvasView) és az export (SVG, PNG)
/// ugyanezt hívja, így a kép pontosan azt mutatja, amit a vászon. A kijelölés csak a vásznon számít (az export nem jelöl ki semmit).
/// </summary>
public static class DiagramPainter
{
    /// <summary>
    /// Az osztálydiagramon az élek a dobozok alatt futnak. Az állapotgépen az összetett állapot kitöltése eltakarná a belsejében
    /// futó átmeneteket, az aktivitás és a szekvencia sávjai, életvonalai és a használati eset rendszerhatára pedig háttérként
    /// állnak, ezért ezeken az élek a csomópontok fölé kerülnek.
    /// </summary>
    public static bool EdgesOnTop(DiagramKind kind) =>
        kind is DiagramKind.StateMachine or DiagramKind.Activity or DiagramKind.Sequence or DiagramKind.UseCase;

    public static void Paint(Diagram diagram, UmlModel model, INotationRenderer notation, IDrawSurface surface,
        Func<ElementId, bool>? nodeSelected = null, Func<ElementId, bool>? edgeSelected = null)
    {
        diagram.PortStyleOf = node => notation.PortStyleOf(node, model);
        if (NotationStyle.Current.Glow) surface = new GlowDrawSurface(surface);
        notation.DrawBackdrop(diagram, model, surface);

        var edgesOnTop = EdgesOnTop(diagram.Kind);
        if (!edgesOnTop) DrawEdges();

        foreach (var (node, _) in diagram.Nodes.Select((n, i) => (n, i)).OrderBy(x => x.n.ZOrder).ThenBy(x => x.i))
            notation.DrawNode(node, model, surface, nodeSelected?.Invoke(node.ElementId) ?? false);

        if (edgesOnTop) DrawEdges();

        void DrawEdges()
        {
            foreach (var edge in diagram.Edges)
                notation.DrawEdge(edge, diagram, model, surface, edgeSelected?.Invoke(edge.ElementId) ?? false);
        }
    }
}
