using System.Numerics;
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
            // Az élek útvonala egyszer: a kereszteződéseknél az egyik él kis ívvel átível a másik fölött. A szekvenciadiagram üzenetei
            // vízszintesek és a sorukhoz kötöttek, ott nincs átugrás.
            IReadOnlyList<IReadOnlyList<Vector2>>? routes = null;
            if (diagram.Kind != DiagramKind.Sequence && diagram.Edges.Count > 1)
            {
                var routeFor = EdgeGeometry.RouteProvider(diagram);
                routes = diagram.Edges.Select(e => (IReadOnlyList<Vector2>)(notation.RouteOf(e, diagram, model) ?? routeFor(e))).ToList();
            }

            for (var i = 0; i < diagram.Edges.Count; i++)
            {
                var edge = diagram.Edges[i];
                var target = routes is null ? surface : EdgeJumpSurface.For(surface, i, routes);
                notation.DrawEdge(edge, diagram, model, target, edgeSelected?.Invoke(edge.ElementId) ?? false);
            }
        }
    }
}
