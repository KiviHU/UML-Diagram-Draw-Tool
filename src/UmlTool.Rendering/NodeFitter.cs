using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// Az importált diagram kezdeti elrendezése: a csomópontok a tartalmukhoz mért méretet kapnak, és rácsba kerülnek.
/// Az XMI nem tárol elrendezést; az igazi automatikus elrendezés (UmlTool.Layout) később váltja le ezt.
/// </summary>
public static class NodeFitter
{
    /// <summary>Minden csomópont a tartalmához mért méretet kapja (legalább a minimális méretet).</summary>
    public static void FitSizes(Diagram diagram, UmlModel model, INotationRenderer renderer, IDrawSurface surface)
    {
        foreach (var node in diagram.Nodes)
            node.Size = Vector2.Max(renderer.Measure(node, model, surface), renderer.SizingOf(node, model).Min);
    }

    /// <summary>Méretezés és egyszerű rács (tartalék, ha nincs automatikus elrendezés).</summary>
    public static void FitAndArrange(Diagram diagram, UmlModel model, INotationRenderer renderer, IDrawSurface surface,
        int columns = 4, float gap = 56f)
    {
        FitSizes(diagram, model, renderer, surface);

        var x = 0f;
        var y = 0f;
        var rowHeight = 0f;
        var column = 0;
        foreach (var node in diagram.Nodes)
        {
            node.Position = Viewport.SnapToGrid(new Vector2(x, y));
            x += node.Size.X + gap;
            rowHeight = Math.Max(rowHeight, node.Size.Y);

            if (++column == columns)
            {
                column = 0;
                x = 0;
                y += rowHeight + gap;
                rowHeight = 0;
            }
        }
    }

    /// <summary>A diagram tartalmának befoglaló téglalapja; null, ha üres.</summary>
    public static (Vector2 Min, Vector2 Max)? Bounds(Diagram diagram)
    {
        if (diagram.Nodes.Count == 0) return null;
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var node in diagram.Nodes)
        {
            min = Vector2.Min(min, node.Position);
            max = Vector2.Max(max, node.Position + node.Size);
        }
        return (min, max);
    }
}
