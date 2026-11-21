using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A szekvenciadiagram jelölésrajzolója (EA03 szerint): életvonal (név : típus fejjel, szaggatott vonallal), aktor (emberalak),
/// futási specifikáció (aktivációs sáv), üzenetek (szinkron: tele nyíl; aszinkron: nyitott nyíl; válasz: szaggatott vonal;
/// létrehozás és megszüntetés sztereotípiával és X jellel; belső hívás: kitérő hurok) és kombinált fragmensek
/// (keret az operátor fülével, az operandusokat szaggatott vonal választja el, őrfeltétellel). Csak az
/// <see cref="IDrawSurface"/>-re rajzol. Az állapotmentes interfészhez egy rajzolás idejére megjegyzi a diagram nézetét.
/// </summary>
public sealed class SequenceNotation : INotationRenderer
{
    /// <summary>A kijelölt életvonal kiemelt oszlopának fél szélessége.</summary>
    public const float SelectedColumnHalf = 40f;

    private static Color FrameFill => NotationStyle.FrameFill;
    private static Color BarFill => NotationStyle.BarFill;

    [ThreadStatic] private static SequenceView? _current;

    public DiagramKind Kind => DiagramKind.Sequence;

    // ---- méretezés ----

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface)
    {
        if (model.Find(node.ElementId) is not UmlLifeline lifeline) return SequenceGeometry.LifelineSize;

        var label = SequenceCommands.LifelineLabel(lifeline);
        var width = surface.MeasureText(label, NotationStyle.NameSize).X + 2 * NotationStyle.Padding;
        var baseSize = SequenceGeometry.DefaultSize(lifeline);
        return new Vector2(Math.Max(baseSize.X, width), baseSize.Y);
    }

    /// <summary>Az életvonal feje a felirathoz igazodik, kézzel nem méretezhető (a magassága az alakból adódik).</summary>
    public NodeSizing SizingOf(DiagramNode node, UmlModel model) =>
        new(node.Size, false);

    // ---- találati terület és vonal ----

    public bool HitsNode(DiagramNode node, UmlModel model, Vector2 point) => HitTester.Contains(node, point);

    /// <summary>Az életvonal a fején és a szaggatott vonala mentén találja el az egeret.</summary>
    public bool HitsNode(DiagramNode node, Diagram diagram, UmlModel model, Vector2 point)
    {
        var view = SequenceView.Of(diagram, model);
        var (min, max) = view.HeaderRect(node);
        if (point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y) return true;

        var (top, bottom) = view.LineExtent(node);
        var x = view.LifelineX(node.ElementId);
        return MathF.Abs(point.X - x) <= 6f && point.Y >= top && point.Y <= bottom;
    }

    public List<Vector2>? RouteOf(DiagramEdge edge, Diagram diagram, UmlModel model) =>
        model.Find(edge.ElementId) is UmlMessage message ? SequenceView.Of(diagram, model).MessageRoute(message) : null;

    public bool AllowsWaypoints => false;

    /// <summary>A fejek, az életvonalak alja, a fragmenskeretek és az üzenetek együttes befoglalója.</summary>
    public (Vector2 Min, Vector2 Max)? ContentBounds(Diagram diagram, UmlModel model)
    {
        var view = SequenceView.Of(diagram, model);
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        var any = false;

        void Include(Vector2 point)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
            any = true;
        }

        foreach (var node in diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlLifeline))
        {
            var (headMin, headMax) = view.HeaderRect(node);
            Include(headMin);
            Include(headMax);
            Include(new Vector2(headMin.X, view.LineExtent(node).Bottom));
            Include(new Vector2(headMax.X, view.LineExtent(node).Bottom));
        }
        foreach (var frame in view.Timeline.Frames)
        {
            var (frameMin, frameMax) = view.FrameRect(frame);
            Include(frameMin);
            Include(frameMax);
        }
        foreach (var edge in diagram.Edges)
            if (RouteOf(edge, diagram, model) is { } route)
                foreach (var point in route) Include(point);

        return any ? (min, max) : null;
    }

    // ---- háttér: a fragmenskeretek ----

    public void DrawBackdrop(Diagram diagram, UmlModel model, IDrawSurface surface)
    {
        var view = SequenceView.Of(diagram, model);
        _current = view;

        // A külső keret előbb, hogy a belső ráférjen.
        foreach (var frame in view.Timeline.Frames.OrderBy(f => f.Depth))
            DrawFrame(view, frame, surface);
    }

    private static void DrawFrame(SequenceView view, FrameSpan frame, IDrawSurface s)
    {
        var (min, max) = view.FrameRect(frame);
        s.Rect(min, max, NotationStyle.NodeStroke, FrameFill, 1f);

        // Az operátor füle: ötszög a bal felső sarokban.
        var op = frame.Fragment.Operator.ToString().ToLowerInvariant();
        var textSize = s.MeasureText(op, NotationStyle.LabelSize);
        var tabWidth = textSize.X + 16f;
        var tabHeight = textSize.Y + 6f;
        s.Polygon(new[]
        {
            min, new Vector2(min.X + tabWidth, min.Y), new Vector2(min.X + tabWidth, min.Y + tabHeight - 6f),
            new Vector2(min.X + tabWidth - 6f, min.Y + tabHeight), new Vector2(min.X, min.Y + tabHeight),
        }, NotationStyle.NodeStroke, NotationStyle.Surface, 1f);
        s.Text(new Vector2(min.X + 8f, min.Y + 3f), op, NotationStyle.Text, NotationStyle.LabelSize);

        for (var i = 0; i < frame.Operands.Count; i++)
        {
            var span = frame.Operands[i];
            var guard = string.IsNullOrWhiteSpace(span.Operand.Guard) ? "" : "[" + span.Operand.Guard!.Trim() + "]";

            if (i == 0)
            {
                if (guard.Length > 0) s.Text(new Vector2(min.X + tabWidth + 8f, min.Y + 3f), guard, NotationStyle.Text, NotationStyle.LabelSize);
                continue;
            }

            // A további operandusokat szaggatott vonal választja el, az őrfeltétel alatta áll.
            var y = view.RowTop(span.FirstRow) + SequenceView.FrameTopInset;
            Dashed(s, new Vector2(min.X, y), new Vector2(max.X, y), NotationStyle.NodeStroke);
            if (guard.Length > 0) s.Text(new Vector2(min.X + 8f, y + 3f), guard, NotationStyle.Text, NotationStyle.LabelSize);
        }
    }

    // ---- életvonal ----

    public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected)
    {
        var stroke = selected ? NotationStyle.Accent : NotationStyle.NodeStroke;
        var thickness = selected ? 2f : 1f;
        if (model.Find(node.ElementId) is not UmlLifeline lifeline)
        {
            surface.Rect(node.Position, node.Position + node.Size, stroke, NotationStyle.NodeFill, thickness);
            return;
        }

        var view = _current is { } known && known.HasLifeline(node.ElementId) ? known : null;
        var (min, max) = view?.HeaderRect(node) ?? (node.Position, node.Position + node.Size);
        var x = (min.X + max.X) / 2f;
        var label = SequenceCommands.LifelineLabel(lifeline);

        // A szaggatott vonal és a sávok a fej alatt; a vonal a megszüntetés sorában véget ér az X jellel.
        if (view is not null)
        {
            var (top, bottom) = view.LineExtent(node);

            // A kijelölt életvonal oszlopa kiemelkedik (mint a Modelióban): a fejtől az életvonal aljáig.
            if (selected)
                surface.Rect(new Vector2(x - SelectedColumnHalf, min.Y), new Vector2(x + SelectedColumnHalf, bottom),
                    NotationStyle.Accent, NotationStyle.AccentFill, 1f);
            Dashed(surface, new Vector2(x, top), new Vector2(x, bottom), stroke);

            if (view.DestroyRow(node.ElementId) is { } destroyRow)
            {
                var y = view.RowCenter(destroyRow);
                surface.Line(new Vector2(x - 8f, y - 8f), new Vector2(x + 8f, y + 8f), stroke, 2f);
                surface.Line(new Vector2(x - 8f, y + 8f), new Vector2(x + 8f, y - 8f), stroke, 2f);
            }

            foreach (var bar in view.ActivationBars().Where(b => b.Lifeline == node.ElementId))
            {
                var left = x - SequenceView.BarHalf + bar.Index * SequenceView.BarHalf;
                surface.Rect(new Vector2(left, bar.Top), new Vector2(left + 2 * SequenceView.BarHalf, bar.Bottom), stroke, BarFill, 1f);
            }
        }

        if (lifeline.IsActor) DrawActor(surface, min, max, label, stroke, thickness);
        else
        {
            surface.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
            surface.PushClip(min, max);
            var size = surface.MeasureText(label, NotationStyle.NameSize);
            surface.Text(new Vector2(x - size.X / 2f, (min.Y + max.Y) / 2f - size.Y / 2f), label, NotationStyle.Text, NotationStyle.NameSize);
            surface.PopClip();
        }
    }

    private static void DrawActor(IDrawSurface s, Vector2 min, Vector2 max, string label, Color stroke, float thickness)
    {
        // Emberalak: fej, törzs, kar és láb; a felirat alatta.
        var x = (min.X + max.X) / 2f;
        var top = min.Y + 2f;
        s.Ellipse(new Vector2(x, top + 7f), new Vector2(7f), stroke, NotationStyle.Surface, thickness);
        s.Line(new Vector2(x, top + 14f), new Vector2(x, top + 36f), stroke, thickness);
        s.Line(new Vector2(x - 12f, top + 22f), new Vector2(x + 12f, top + 22f), stroke, thickness);
        s.Line(new Vector2(x, top + 36f), new Vector2(x - 10f, top + 50f), stroke, thickness);
        s.Line(new Vector2(x, top + 36f), new Vector2(x + 10f, top + 50f), stroke, thickness);

        var size = s.MeasureText(label, NotationStyle.NameSize);
        s.Text(new Vector2(x - size.X / 2f, max.Y - size.Y - 2f), label, NotationStyle.Text, NotationStyle.NameSize);
    }

    // ---- üzenetek ----

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        if (model.Find(edge.ElementId) is not UmlMessage message) return;
        var route = SequenceView.Of(diagram, model).MessageRoute(message);
        if (route is null || route.Count < 2) return;

        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;
        var dashed = message.Kind is MessageKind.Reply or MessageKind.Create;

        // A kijelölt hívás vagy válasz kiemeli a sávot, amelyet nyit vagy zár.
        if (selected)
            foreach (var (barMin, barMax) in SequenceView.Of(diagram, model).BarRectsOfMessage(message.Id))
                surface.Rect(barMin, barMax, NotationStyle.Accent, NotationStyle.AccentFill, 2f);

        if (dashed)
            for (var i = 0; i + 1 < route.Count; i++) Dashed(surface, route[i], route[i + 1], color, thickness);
        else
            surface.Polyline(route.ToArray(), color, thickness);

        // Nyílhegy: szinkron és megszüntetés tele, a többi nyitott.
        if (message.Kind is MessageKind.Sync or MessageKind.Destroy) FilledArrow(surface, route[^2], route[^1], color);
        else OpenArrow(surface, route[^2], route[^1], color, thickness);

        var label = LabelOf(message);
        if (label.Length == 0) return;
        var size = surface.MeasureText(label, NotationStyle.LabelSize);
        var position = route.Count == 4
            ? new Vector2(route[1].X + 6f, route[1].Y + (route[2].Y - route[1].Y) / 2f - size.Y / 2f)
            : new Vector2((route[0].X + route[^1].X) / 2f - size.X / 2f, route[0].Y - size.Y - 3f);
        surface.Text(position, label, NotationStyle.Text, NotationStyle.LabelSize);
    }

    /// <summary>Az üzenet felirata: a név, a létrehozásnál és megszüntetésnél a sztereotípia is.</summary>
    public static string LabelOf(UmlMessage message)
    {
        var name = message.Name ?? "";
        return message.Kind switch
        {
            MessageKind.Create => ("«create» " + name).Trim(),
            MessageKind.Destroy => ("«destroy» " + name).Trim(),
            _ => name,
        };
    }

    private static void FilledArrow(IDrawSurface s, Vector2 from, Vector2 tip, Color color)
    {
        var direction = Direction(from, tip);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Polygon(new[] { tip, back + normal * (NotationStyle.ArrowSize / 2.6f), back - normal * (NotationStyle.ArrowSize / 2.6f) }, color, color, 1f);
    }

    private static void OpenArrow(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = Direction(from, tip);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Line(tip, back + normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
        s.Line(tip, back - normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
    }

    private static Vector2 Direction(Vector2 from, Vector2 tip)
    {
        var direction = tip - from;
        return direction.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(direction);
    }

    private static void Dashed(IDrawSurface s, Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        const float dash = 7f, gap = 4f;
        var length = Vector2.Distance(a, b);
        if (length < 0.001f) return;
        var direction = (b - a) / length;
        for (var at = 0f; at < length; at += dash + gap)
            s.Line(a + direction * at, a + direction * Math.Min(at + dash, length), color, thickness);
    }
}
