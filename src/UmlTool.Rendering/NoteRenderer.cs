using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A jegyzet és a megszorítás rajza: sarkán behajtott téglalap, benne a szöveg a doboz szélességére tördelve. A kapcsolat az
/// elemhez szaggatott vonal nyílhegy nélkül. Mindegyik diagramtípuson ugyanígy néz ki, ezért nem a jelölésrajzolók része
/// (lásd <see cref="NoteAwareNotation"/>).
/// </summary>
public static class NoteRenderer
{
    public const float Fold = 12f;
    public const float MinWidth = 140f;
    public const float MinHeight = 40f;
    private const float Pad = 7f;
    private const float LineFactor = 1.3f;

    /// <summary>A jegyzet mérete: a szélesség megmarad (legalább <see cref="MinWidth"/>), a magasság a szöveghez nő.</summary>
    public static Vector2 Measure(DiagramNode node, UmlNote note, IDrawSurface surface)
    {
        var width = MathF.Max(node.Size.X, MinWidth);
        var lines = Wrap(surface, note.DisplayText, width - 2 * Pad);
        var height = lines.Count * NotationStyle.TextSize * LineFactor + 2 * Pad;
        return new Vector2(width, MathF.Max(MathF.Max(node.Size.Y, height), MinHeight));
    }

    public static void DrawNode(DiagramNode node, UmlNote note, IDrawSurface s, bool selected)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var stroke = selected ? NotationStyle.Accent : NotationStyle.NodeStroke;
        var thickness = selected ? 2f : 1f;
        var fold = MathF.Min(Fold, MathF.Min(node.Size.X, node.Size.Y) / 2f);

        s.Polygon(new[]
        {
            min, new Vector2(max.X - fold, min.Y), new Vector2(max.X, min.Y + fold), max, new Vector2(min.X, max.Y),
        }, stroke, NotationStyle.HeaderFill, thickness);
        s.Polyline(new[]
        {
            new Vector2(max.X - fold, min.Y), new Vector2(max.X - fold, min.Y + fold), new Vector2(max.X, min.Y + fold),
        }, stroke, 1f);

        s.PushClip(min, max);
        var y = min.Y + Pad;
        foreach (var line in Wrap(s, note.DisplayText, node.Size.X - 2 * Pad))
        {
            s.Text(new Vector2(min.X + Pad, y), line, NotationStyle.Text, NotationStyle.TextSize);
            y += NotationStyle.TextSize * LineFactor;
        }
        s.PopClip();
    }

    /// <summary>A jegyzet és az elem közti szaggatott vonal.</summary>
    public static void DrawLink(List<Vector2> route, IDrawSurface s, bool selected)
    {
        if (route.Count < 2) return;
        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;
        const float dash = 4f, gap = 3f;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i];
            var b = route[i + 1];
            var length = Vector2.Distance(a, b);
            if (length < 0.001f) continue;
            var direction = (b - a) / length;
            for (var at = 0f; at < length; at += dash + gap)
                s.Line(a + direction * at, a + direction * MathF.Min(at + dash, length), color, thickness);
        }
    }

    /// <summary>
    /// A szöveg sorokra tördelése a megadott szélességre: a sortörések megmaradnak, a hosszú sorok szóközöknél törnek,
    /// a szélességnél hosszabb szó karakterenként.
    /// </summary>
    public static List<string> Wrap(IDrawSurface surface, string text, float maxWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' '))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length == 0 || surface.MeasureText(candidate, NotationStyle.TextSize).X <= maxWidth)
                {
                    current = candidate;
                    continue;
                }
                lines.Add(current);
                current = word;
            }

            // A szélességnél hosszabb egyetlen szó karakterenként törik.
            while (current.Length > 1 && surface.MeasureText(current, NotationStyle.TextSize).X > maxWidth)
            {
                var cut = current.Length - 1;
                while (cut > 1 && surface.MeasureText(current[..cut], NotationStyle.TextSize).X > maxWidth) cut--;
                lines.Add(current[..cut]);
                current = current[cut..];
            }
            lines.Add(current);
        }
        return lines;
    }
}

/// <summary>
/// Bármely jelölésrajzoló köré tehető: a jegyzeteket és a jegyzetkapcsolatokat maga kezeli, minden mást a belső rajzolóra bíz.
/// Így a jegyzet mind az öt diagramtípuson ugyanúgy működik, a diagramspecifikus rajzolók érintetlenek maradnak.
/// </summary>
public sealed class NoteAwareNotation(INotationRenderer inner) : INotationRenderer
{
    public DiagramKind Kind => inner.Kind;

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface) =>
        model.Find(node.ElementId) is UmlNote note ? NoteRenderer.Measure(node, note, surface) : inner.Measure(node, model, surface);

    public NodeSizing SizingOf(DiagramNode node, UmlModel model) =>
        model.Find(node.ElementId) is UmlNote ? new NodeSizing(new Vector2(60, 30), true) : inner.SizingOf(node, model);

    public bool HitsNode(DiagramNode node, UmlModel model, Vector2 point) =>
        model.Find(node.ElementId) is UmlNote ? HitTester.Contains(node, point) : inner.HitsNode(node, model, point);

    public bool HitsNode(DiagramNode node, Diagram diagram, UmlModel model, Vector2 point) =>
        model.Find(node.ElementId) is UmlNote ? HitTester.Contains(node, point) : inner.HitsNode(node, diagram, model, point);

    /// <summary>A jegyzetkapcsolat általános vonal (a szekvenciadiagram sorokból számolt vonala csak az üzeneteké).</summary>
    public List<Vector2>? RouteOf(DiagramEdge edge, Diagram diagram, UmlModel model) =>
        model.Find(edge.ElementId) is UmlNoteLink ? null : inner.RouteOf(edge, diagram, model);

    public bool AllowsWaypoints => inner.AllowsWaypoints;

    public PortStyle PortStyleOf(DiagramNode node, UmlModel model) =>
        model.Find(node.ElementId) is UmlNote ? PortStyle.Full : inner.PortStyleOf(node, model);

    public void DrawBackdrop(Diagram diagram, UmlModel model, IDrawSurface surface) => inner.DrawBackdrop(diagram, model, surface);

    /// <summary>A diagram befoglalója a jegyzetekkel együtt (a szekvenciadiagram levezetett befoglalója nem tud róluk).</summary>
    public (Vector2 Min, Vector2 Max)? ContentBounds(Diagram diagram, UmlModel model)
    {
        var bounds = inner.ContentBounds(diagram, model);
        foreach (var node in diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlNote))
        {
            var (min, max) = (node.Position, node.Position + node.Size);
            bounds = bounds is { } b ? (Vector2.Min(b.Min, min), Vector2.Max(b.Max, max)) : (min, max);
        }
        return bounds;
    }

    public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected)
    {
        if (model.Find(node.ElementId) is UmlNote note) NoteRenderer.DrawNode(node, note, surface, selected);
        else inner.DrawNode(node, model, surface, selected);
    }

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        if (model.Find(edge.ElementId) is UmlNoteLink) NoteRenderer.DrawLink(EdgeGeometry.Route(edge, diagram), surface, selected);
        else inner.DrawEdge(edge, diagram, model, surface, selected);
    }
}
