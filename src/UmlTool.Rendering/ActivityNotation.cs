using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// Az aktivitásdiagram jelölésrajzolója (EA05 szerint): akció, hívás aktivitás (gereblye jellel), kezdő és végső csomópont,
/// folyam vége, döntés és összevonás (rombusz), fork/join (vastag sáv), objektumcsomópont, esemény fogadása és küldése
/// (öt szögű alakzatok), időesemény (homokóra), partíció (sáv) és a vezérlési vagy objektumfolyam "[őrfeltétel] {súly}" címkével.
/// Csak az <see cref="IDrawSurface"/>-re rajzol.
/// </summary>
public sealed class ActivityNotation : INotationRenderer
{
    private const float CornerRadius = 12f;
    private const float LaneHeaderHeight = 26f;
    private static Color LaneFill => NotationStyle.LaneFill;

    public DiagramKind Kind => DiagramKind.Activity;

    // ---- méretezés ----

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface)
    {
        var element = model.Find(node.ElementId);
        if (element is UmlPartition) return ActivityGeometry.PartitionSize;
        if (element is UmlInterruptibleRegion) return node.Size;
        if (element is not UmlActivityNode activityNode) return ActivityGeometry.ActionSize;

        var size = ActivityGeometry.DefaultSize(activityNode.Kind);
        if (activityNode.IsControl || activityNode.IsPin || activityNode.Kind == ActivityNodeKind.AcceptTimeEvent) return size;

        var width = surface.MeasureText(LabelOf(activityNode, model), NotationStyle.NameSize).X + 2 * NotationStyle.Padding + 8;
        // Az esemény-alakzatok egyik oldalán a csúcs vagy a bevágás elvesz a szélességből.
        if (activityNode.Kind is ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal) width += 16;
        if (activityNode.Kind == ActivityNodeKind.CallActivity) width += 18;
        if (KeywordOf(activityNode.Kind) is { } stereotype)
            width = Math.Max(width, surface.MeasureText(stereotype, NotationStyle.LabelSize).X + 2 * NotationStyle.Padding);
        return new Vector2(Math.Max(size.X, width), size.Y);
    }

    /// <summary>Az aktivitásdiagram élei derékszögűek, rögzítési pontokkal: nincsenek szabad töréspontok.</summary>
    public bool AllowsWaypoints => false;

    /// <summary>A kezdő- és végpontok (kör) és a döntés/összevonás (rombusz) csak az oldalak közepén fogad élt.</summary>
    public PortStyle PortStyleOf(DiagramNode node, UmlModel model) =>
        model.Find(node.ElementId) is UmlActivityNode
        {
            Kind: ActivityNodeKind.Initial or ActivityNodeKind.ActivityFinal or ActivityNodeKind.FlowFinal
                or ActivityNodeKind.Decision or ActivityNodeKind.Merge or ActivityNodeKind.InputPin
                or ActivityNodeKind.OutputPin or ActivityNodeKind.ValuePin,
        }
            ? PortStyle.CenterOnly
            : PortStyle.Full;

    public NodeSizing SizingOf(DiagramNode node, UmlModel model) => model.Find(node.ElementId) switch
    {
        UmlPartition => new NodeSizing(new Vector2(100, 120), true),
        UmlInterruptibleRegion => new NodeSizing(new Vector2(80, 60), true),
        UmlActivityNode { Kind: ActivityNodeKind.Fork or ActivityNodeKind.Join } => new NodeSizing(new Vector2(8, 8), true),
        UmlActivityNode { IsControl: true } or UmlActivityNode { Kind: ActivityNodeKind.AcceptTimeEvent } =>
            new NodeSizing(ActivityGeometry.DefaultSize(((UmlActivityNode)model.Find(node.ElementId)!).Kind), false),
        UmlActivityNode { IsPin: true } pin => new NodeSizing(ActivityGeometry.DefaultSize(pin.Kind), false),
        _ => NodeSizing.Default,
    };

    // ---- csomópontok ----

    /// <summary>A partíció a háttérben áll: csak a fejléce és a szegélye találja el az egeret, a belseje átengedi.</summary>
    public bool HitsNode(DiagramNode node, UmlModel model, Vector2 point)
    {
        if (!HitTester.Contains(node, point)) return false;

        // A megszakítható régió is a háttérben áll: csak a szegélye és a felirata találja el az egeret, a belseje átengedi.
        if (model.Find(node.ElementId) is UmlInterruptibleRegion)
        {
            var inside = point - node.Position;
            const float frame = 8f;
            return inside.X <= frame || inside.Y <= frame || inside.X >= node.Size.X - frame || inside.Y >= node.Size.Y - frame;
        }
        if (model.Find(node.ElementId) is not UmlPartition) return true;

        var local = point - node.Position;
        const float border = 6f;
        return local.Y <= LaneHeaderHeight || local.X <= border || local.Y >= node.Size.Y - border || local.X >= node.Size.X - border;
    }

    public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected)
    {
        var element = model.Find(node.ElementId);
        var stroke = selected ? NotationStyle.Accent : NotationStyle.NodeStroke;
        var thickness = selected ? 2f : 1f;

        switch (element)
        {
            case UmlPartition partition:
                DrawLane(partition, node, surface, stroke, thickness);
                return;

            case UmlInterruptibleRegion region:
                DrawRegion(region, node, surface, selected ? NotationStyle.Accent : NotationStyle.EdgeStroke, thickness);
                return;

            case UmlActivityNode activityNode:
                DrawActivityNode(activityNode, node, model, surface, stroke, thickness);
                break;

            default:
                surface.Rect(node.Position, node.Position + node.Size, stroke, NotationStyle.NodeFill, thickness);
                surface.Text(node.Position + new Vector2(NotationStyle.Padding), element?.Name ?? "?", NotationStyle.Text, NotationStyle.TextSize);
                return;
        }

        // A kis, kitöltött alakzatoknak nincs fogópontja: a kijelölést keret mutatja.
        if (selected && element is UmlActivityNode { IsControl: true } control
            && control.Kind is not (ActivityNodeKind.Fork or ActivityNodeKind.Join))
            surface.Rect(node.Position - new Vector2(3), node.Position + node.Size + new Vector2(3),
                NotationStyle.Accent, Color.Transparent, 1.5f);
    }

    /// <summary>A megszakítható régió: szaggatott, lekerekített sarkú keret, bal felső sarkában a névvel.</summary>
    private static void DrawRegion(UmlInterruptibleRegion region, DiagramNode node, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var r = MathF.Min(10f, MathF.Min(node.Size.X, node.Size.Y) / 4f);
        const int arcSteps = 4;

        // A keret útvonala: négy oldal és a sarkok negyedkörívei.
        var path = new List<Vector2>();
        void Arc(Vector2 center, float from)
        {
            for (var i = 0; i <= arcSteps; i++)
            {
                var angle = (from + 90f * i / arcSteps) * MathF.PI / 180f;
                path.Add(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r);
            }
        }
        Arc(new Vector2(min.X + r, min.Y + r), 180f);
        Arc(new Vector2(max.X - r, min.Y + r), 270f);
        Arc(new Vector2(max.X - r, max.Y - r), 0f);
        Arc(new Vector2(min.X + r, max.Y - r), 90f);
        path.Add(path[0]);

        // A szaggatás az egész keret mentén folytonos (a szakaszhatárokon sem indul újra).
        const float dash = 8f, gap = 5f, period = dash + gap;
        var travelled = 0f;
        for (var i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            var length = Vector2.Distance(a, b);
            if (length < 0.001f) continue;
            var direction = (b - a) / length;
            var t = 0f;
            while (t < length)
            {
                var phase = (travelled + t) % period;
                if (phase < dash)
                {
                    var end = MathF.Min(length, t + (dash - phase));
                    s.Line(a + direction * t, a + direction * end, stroke, thickness);
                    t = end;
                }
                else
                {
                    t += period - phase;
                }
            }
            travelled += length;
        }

        if (!string.IsNullOrWhiteSpace(region.Name))
        {
            s.PushClip(min, max);
            s.Text(new Vector2(min.X + r + 2, min.Y + 4), region.Name!, NotationStyle.TextMuted, NotationStyle.LabelSize);
            s.PopClip();
        }
    }

    private static void DrawLane(UmlPartition partition, DiagramNode node, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        s.Rect(min, max, stroke, LaneFill, thickness);
        s.Line(new Vector2(min.X, min.Y + LaneHeaderHeight), new Vector2(max.X, min.Y + LaneHeaderHeight), stroke, 1f);
        s.PushClip(min, max);
        CenteredText(s, min.X, max.X, min.Y + 6, partition.Name ?? "", NotationStyle.NameSize, NotationStyle.Text);
        s.PopClip();
    }

    private static void DrawActivityNode(UmlActivityNode element, DiagramNode node, UmlModel model, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var center = (min + max) / 2f;
        var ink = NotationStyle.NodeStroke;
        var label = LabelOf(element, model);

        switch (element.Kind)
        {
            case ActivityNodeKind.Action:
                s.RoundRect(min, max, CornerRadius, stroke, NotationStyle.NodeFill, thickness);
                LabelInside(s, min, max, label);
                break;

            case ActivityNodeKind.CallActivity:
                s.RoundRect(min, max, CornerRadius, stroke, NotationStyle.NodeFill, thickness);
                LabelInside(s, min, max - new Vector2(18, 0), label);
                DrawRake(s, new Vector2(max.X - 18, max.Y - 18), ink);
                break;

            case ActivityNodeKind.Initial:
                s.Ellipse(center, new Vector2(Math.Min(node.Size.X, node.Size.Y) / 2f), ink, ink, 1f);
                break;

            case ActivityNodeKind.ActivityFinal:
                var outer = Math.Min(node.Size.X, node.Size.Y) / 2f;
                s.Ellipse(center, new Vector2(outer), stroke, NotationStyle.Surface, thickness);
                s.Ellipse(center, new Vector2(Math.Max(2f, outer - 5f)), ink, ink, 1f);
                break;

            case ActivityNodeKind.FlowFinal:
                var radius = Math.Min(node.Size.X, node.Size.Y) / 2f;
                s.Ellipse(center, new Vector2(radius), stroke, NotationStyle.Surface, thickness);
                var arm = radius * 0.7f;
                s.Line(center - new Vector2(arm), center + new Vector2(arm), ink, 1.5f);
                s.Line(center + new Vector2(-arm, arm), center + new Vector2(arm, -arm), ink, 1.5f);
                break;

            case ActivityNodeKind.Decision or ActivityNodeKind.Merge:
                s.Polygon(new[]
                {
                    new Vector2(center.X, min.Y), new Vector2(max.X, center.Y),
                    new Vector2(center.X, max.Y), new Vector2(min.X, center.Y),
                }, stroke, NotationStyle.Surface, thickness);
                break;

            case ActivityNodeKind.Fork or ActivityNodeKind.Join:
                s.Rect(min, max, stroke, ink, thickness);
                break;

            case ActivityNodeKind.Object:
                s.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                LabelInside(s, min, max, label);
                break;

            case ActivityNodeKind.DataStore or ActivityNodeKind.CentralBuffer or ActivityNodeKind.ActivityParameter:
                s.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                var keyword = KeywordOf(element.Kind)!;
                var keywordSize = s.MeasureText(keyword, NotationStyle.LabelSize);
                s.Text(new Vector2(center.X - keywordSize.X / 2f, min.Y + 4), keyword, NotationStyle.TextMuted, NotationStyle.LabelSize);
                LabelInside(s, new Vector2(min.X, min.Y + keywordSize.Y), max, label);
                break;

            case ActivityNodeKind.InputPin or ActivityNodeKind.OutputPin or ActivityNodeKind.ValuePin:
                s.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                if (element.Kind == ActivityNodeKind.ValuePin) s.Ellipse(center, new Vector2(2.5f), ink, ink, 1f);
                if (label.Length > 0) s.Text(new Vector2(max.X + 3, max.Y + 1), label, NotationStyle.Text, NotationStyle.LabelSize);
                break;

            case ActivityNodeKind.ExpansionInput or ActivityNodeKind.ExpansionOutput:
                // Négy összeérő rekesz: gyűjtemény.
                var cell = node.Size.X / 4f;
                for (var i = 0; i < 4; i++)
                    s.Rect(new Vector2(min.X + i * cell, min.Y), new Vector2(min.X + (i + 1) * cell, max.Y),
                        stroke, NotationStyle.NodeFill, thickness);
                if (label.Length > 0) s.Text(new Vector2(max.X + 3, max.Y + 1), label, NotationStyle.Text, NotationStyle.LabelSize);
                break;

            case ActivityNodeKind.AcceptEvent:
                // Bevágott bal oldal: a beérkező eseményre vár.
                s.Polygon(new[]
                {
                    new Vector2(min.X, min.Y), new Vector2(max.X, min.Y), new Vector2(max.X, max.Y),
                    new Vector2(min.X, max.Y), new Vector2(min.X + 14, center.Y),
                }, stroke, NotationStyle.NodeFill, thickness);
                LabelInside(s, new Vector2(min.X + 14, min.Y), max, label);
                break;

            case ActivityNodeKind.SendSignal:
                // Kiálló jobb oldal: a jelzést küldi.
                s.Polygon(new[]
                {
                    new Vector2(min.X, min.Y), new Vector2(max.X - 14, min.Y), new Vector2(max.X, center.Y),
                    new Vector2(max.X - 14, max.Y), new Vector2(min.X, max.Y),
                }, stroke, NotationStyle.NodeFill, thickness);
                LabelInside(s, min, new Vector2(max.X - 14, max.Y), label);
                break;

            case ActivityNodeKind.AcceptTimeEvent:
                DrawHourglass(s, center, node.Size, stroke, thickness);
                if (label.Length > 0)
                {
                    var size = s.MeasureText(label, NotationStyle.LabelSize);
                    s.Text(new Vector2(center.X - size.X / 2f, max.Y + 3), label, NotationStyle.Text, NotationStyle.LabelSize);
                }
                break;
        }

        // A vezérlő csomópontok neve (ha van) a csomópont alatt áll.
        if (element.IsControl && !string.IsNullOrEmpty(element.Name) && element.Kind is not (ActivityNodeKind.Fork or ActivityNodeKind.Join))
        {
            var size = s.MeasureText(element.Name!, NotationStyle.LabelSize);
            s.Text(new Vector2(center.X - size.X / 2f, max.Y + 3), element.Name!, NotationStyle.TextMuted, NotationStyle.LabelSize);
        }
    }

    private static void DrawRake(IDrawSurface s, Vector2 origin, Color ink)
    {
        // A gereblye jel: egy vízszintes szár és három lefelé induló ág, a hívó akció jele.
        s.Line(origin + new Vector2(8, 2), origin + new Vector2(8, 10), ink, 1.2f);
        s.Line(origin + new Vector2(3, 10), origin + new Vector2(13, 10), ink, 1.2f);
        s.Line(origin + new Vector2(3, 10), origin + new Vector2(3, 15), ink, 1.2f);
        s.Line(origin + new Vector2(13, 10), origin + new Vector2(13, 15), ink, 1.2f);
        s.Line(origin + new Vector2(8, 10), origin + new Vector2(8, 15), ink, 1.2f);
    }

    private static void DrawHourglass(IDrawSurface s, Vector2 center, Vector2 size, Color stroke, float thickness)
    {
        var halfW = Math.Min(size.X, size.Y) * 0.28f;
        var halfH = Math.Min(size.X, size.Y) * 0.4f;
        s.Polygon(new[]
        {
            center + new Vector2(-halfW, -halfH), center + new Vector2(halfW, -halfH),
            center, center + new Vector2(halfW, halfH), center + new Vector2(-halfW, halfH), center,
        }, stroke, NotationStyle.Surface, thickness);
    }

    // ---- élek ----

    /// <summary>A megszakító él jele: villám az él felezőpontján, kis üres háttéren, hogy a vonal ne zavarja.</summary>
    private static void DrawLightning(IDrawSurface s, List<Vector2> route, Color color, float thickness)
    {
        var (middle, _) = EdgeGeometry.PointAlong(route, 0.5f);
        var half = new Vector2(7f, 10f);
        s.Rect(middle - half, middle + half, Color.Transparent, NotationStyle.Background, 0f);
        s.Polyline(new[]
        {
            middle + new Vector2(3f, -9f), middle + new Vector2(-4f, 0.5f), middle + new Vector2(3f, -0.5f), middle + new Vector2(-3f, 9f),
        }, color, MathF.Max(thickness, 1.5f));
    }

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        var route = EdgeGeometry.Route(edge, diagram);
        if (route.Count < 2) return;
        // A derékszögű élek a kör és a rombusz oldalfelezőjéből indulnak, ami már az alakon van: nincs mit utánuk igazítani.
        if (!EdgeGeometry.IsOrthogonal(diagram)) FitEndsToShapes(route, edge, diagram, model);

        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;

        surface.Polyline(route.ToArray(), color, thickness);
        OpenArrow(surface, route[^2], route[^1], color, thickness);

        if (model.Find(edge.ElementId) is UmlActivityEdge activityEdge)
        {
            if (activityEdge.IsInterrupting || activityEdge.IsExceptionHandler) DrawLightning(surface, route, color, thickness);
            if (activityEdge.IsExceptionHandler)
            {
                // A kivételt fogadó bemenet: kis négyzet a nyíl hegye előtt, így eltér a megszakító éltől.
                var direction = route[^1] - route[^2];
                direction = direction.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(direction);
                var input = route[^1] - direction * (NotationStyle.ArrowSize + 6f);
                surface.Rect(input - new Vector2(4), input + new Vector2(4), color, NotationStyle.Background, thickness);
            }
            var label = EdgeLabel(activityEdge);
            if (label.Length > 0) DrawLabel(surface, route, label);
        }
    }

    /// <summary>
    /// A vonal végeit a csomópont tényleges alakjára húzza: a rombusz oldalára és a kör kerületére (a befoglaló doboz
    /// széle helyett), így a nyíl hegye nem lóg ki az alakzat mellé. Egyéb alaknál a doboz széle marad.
    /// </summary>
    private static void FitEndsToShapes(List<Vector2> route, DiagramEdge edge, Diagram diagram, UmlModel model)
    {
        if (edge.SourceNodeId == edge.TargetNodeId) return; // az önmagára mutató hurok a doboz szélén marad

        var source = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.SourceNodeId);
        var target = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.TargetNodeId);
        if (source is not null && ShapeExit(source, model, route[1]) is { } start) route[0] = start;
        if (target is not null && ShapeExit(target, model, route[^2]) is { } end) route[^1] = end;
    }

    /// <summary>A csomópont alakjának határpontja a középpontból a megadott pont felé; null, ha az alak téglalap.</summary>
    public static Vector2? ShapeExit(DiagramNode node, UmlModel model, Vector2 toward)
    {
        if (model.Find(node.ElementId) is not UmlActivityNode element) return null;

        var center = node.Position + node.Size / 2f;
        var direction = toward - center;
        if (direction == Vector2.Zero) return null;

        switch (element.Kind)
        {
            case ActivityNodeKind.Decision or ActivityNodeKind.Merge:
                // |dx|/a + |dy|/b = 1 a rombusz határa.
                var half = node.Size / 2f;
                var scale = 1f / (MathF.Abs(direction.X) / half.X + MathF.Abs(direction.Y) / half.Y);
                return center + direction * scale;

            case ActivityNodeKind.Initial or ActivityNodeKind.ActivityFinal or ActivityNodeKind.FlowFinal:
                return center + Vector2.Normalize(direction) * (Math.Min(node.Size.X, node.Size.Y) / 2f);

            default:
                return null;
        }
    }

    /// <summary>Az él címkéje:"[őrfeltétel] {súly}"; a nem üresek egymás mellett.</summary>
    public static string EdgeLabel(UmlActivityEdge edge)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(edge.Guard)) parts.Add("[" + edge.Guard!.Trim() + "]");
        if (!string.IsNullOrWhiteSpace(edge.Weight)) parts.Add("{weight = " + edge.Weight!.Trim() + "}");
        return string.Join(" ", parts);
    }

    /// <summary>A csomópont felirata: eseményeknél a szöveg, objektumnál "név : típus", egyébként a név.</summary>
    public static string LabelOf(UmlActivityNode node, UmlModel model) => node.Kind switch
    {
        ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal or ActivityNodeKind.AcceptTimeEvent =>
            node.Text ?? node.Name ?? "",
        ActivityNodeKind.ValuePin => node.Text ?? node.Name ?? "",
        ActivityNodeKind.Object or ActivityNodeKind.DataStore or ActivityNodeKind.CentralBuffer
            or ActivityNodeKind.ActivityParameter => string.IsNullOrEmpty(node.Text)
            ? node.Name ?? ""
            : string.IsNullOrEmpty(node.Name) ? ":" + node.Text : node.Name + " : " + node.Text,
        ActivityNodeKind.CallActivity when node.CalledActivityId is { } id && model.Find(id) is { Name: { Length: > 0 } called }
            && string.IsNullOrEmpty(node.Name) => called,
        _ => node.Name ?? "",
    };

    private static string? KeywordOf(ActivityNodeKind kind) => kind switch
    {
        ActivityNodeKind.DataStore => "«datastore»",
        ActivityNodeKind.CentralBuffer => "«centralBuffer»",
        ActivityNodeKind.ActivityParameter => "«parameter»",
        _ => null,
    };

    private static void DrawLabel(IDrawSurface s, List<Vector2> route, string text)
    {
        var (point, direction) = EdgeGeometry.PointAlong(route, 0.5f);
        var size = s.MeasureText(text, NotationStyle.LabelSize);
        var position = MathF.Abs(direction.X) >= MathF.Abs(direction.Y)
            ? new Vector2(point.X - size.X / 2f, point.Y - size.Y - 2f)
            : new Vector2(point.X + 5f, point.Y - size.Y / 2f);
        s.Text(position, text, NotationStyle.Text, NotationStyle.LabelSize);
    }

    private static void OpenArrow(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = tip - from;
        direction = direction.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(direction);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Line(tip, back + normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
        s.Line(tip, back - normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
    }

    // ---- segédek ----

    private static void LabelInside(IDrawSurface s, Vector2 min, Vector2 max, string text)
    {
        if (text.Length == 0) return;
        s.PushClip(min, max);
        var size = s.MeasureText(text, NotationStyle.NameSize);
        s.Text(new Vector2(min.X + (max.X - min.X - size.X) / 2f, min.Y + (max.Y - min.Y - size.Y) / 2f - 1), text,
            NotationStyle.Text, NotationStyle.NameSize);
        s.PopClip();
    }

    private static void CenteredText(IDrawSurface s, float left, float right, float y, string text, float size, Color color)
    {
        var width = s.MeasureText(text, size).X;
        s.Text(new Vector2(left + (right - left - width) / 2, y), text, color, size);
    }
}
