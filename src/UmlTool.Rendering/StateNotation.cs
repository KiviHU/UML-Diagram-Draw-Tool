using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.Rendering;

/// <summary>
/// Az állapotgép-diagram jelölésrajzolója: állapot (entry/do/exit sorokkal), összetett állapot (régiókkal), alállapotgép-állapot,
/// a pszeudoállapotok (kezdő, döntés, elágazás, fork/join, terminate, történet, be- és kilépési pont), a végállapot és az átmenet
/// "trigger [guard] / effect" címkével. Csak az <see cref="IDrawSurface"/>-re rajzol.
/// </summary>
public sealed class StateNotation : INotationRenderer
{
    private const float CornerRadius = 10f;
    private const float BehaviorTextSize = 11f;
    private static Color CompositeFill => NotationStyle.CompositeFill;

    public DiagramKind Kind => DiagramKind.StateMachine;

    // ---- méretezés ----

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface)
    {
        var element = model.Find(node.ElementId);
        if (element is not UmlState state) return element is null ? StateMachineGeometry.StateSize : StateMachineGeometry.DefaultSize(element);

        var width = surface.MeasureText(StateTitle(state, model), NotationStyle.NameSize).X + 2 * NotationStyle.Padding + 8;
        foreach (var row in BehaviorRows(state))
            width = Math.Max(width, surface.MeasureText(row, BehaviorTextSize).X + 2 * NotationStyle.Padding);

        var composite = StateMachineGeometry.IsComposite(model, state);
        var height = StateMachineGeometry.HeaderHeightOf(state) + (composite ? 48f : NotationStyle.Padding);
        var minHeight = composite ? 0f : StateMachineGeometry.StateSize.Y;
        return new Vector2(Math.Max(StateMachineGeometry.StateSize.X, width), Math.Max(minHeight, height));
    }

    /// <summary>Az állapotgép élei derékszögűek, rögzítési pontokkal: nincsenek szabad töréspontok.</summary>
    public bool AllowsWaypoints => false;

    /// <summary>A végállapot, a kezdő- és a többi kis alakzat (kör, rombusz) csak az oldalak közepén fogad élt; az állapot és a vonal (fork/join) bárhol.</summary>
    public PortStyle PortStyleOf(DiagramNode node, UmlModel model) => model.Find(node.ElementId) switch
    {
        UmlFinalState => PortStyle.CenterOnly,
        UmlPseudostate { Kind: PseudostateKind.Fork or PseudostateKind.Join } => PortStyle.Full,
        UmlPseudostate => PortStyle.CenterOnly,
        _ => PortStyle.Full,
    };

    public NodeSizing SizingOf(DiagramNode node, UmlModel model) => model.Find(node.ElementId) switch
    {
        UmlState => NodeSizing.Default,
        UmlPseudostate { Kind: PseudostateKind.Fork or PseudostateKind.Join } => new NodeSizing(new Vector2(8, 8), true),
        UmlVertex => new NodeSizing(new Vector2(6, 6), false),
        _ => NodeSizing.Default,
    };

    // ---- csomópontok ----

    public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected)
    {
        var element = model.Find(node.ElementId);
        var min = node.Position;
        var max = node.Position + node.Size;
        var stroke = selected ? NotationStyle.Accent : NotationStyle.NodeStroke;
        var thickness = selected ? 2f : 1f;

        switch (element)
        {
            case UmlState state:
                DrawState(state, node, model, surface, stroke, thickness);
                return;

            case UmlFinalState:
                var radius = Math.Min(node.Size.X, node.Size.Y) / 2f;
                var center = (min + max) / 2f;
                surface.Ellipse(center, new Vector2(radius), stroke, NotationStyle.Surface, thickness);
                surface.Ellipse(center, new Vector2(Math.Max(2f, radius - 4f)), NotationStyle.NodeStroke, NotationStyle.NodeStroke, 1f);
                break;

            case UmlPseudostate pseudostate:
                DrawPseudostate(pseudostate, node, surface, stroke, thickness);
                break;

            default:
                surface.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                surface.Text(min + new Vector2(NotationStyle.Padding), element?.Name ?? "?", NotationStyle.Text, NotationStyle.TextSize);
                return;
        }

        // A kis, kitöltött alakzatoknak nincs fogópontja: a kijelölést keret mutatja.
        if (selected && element is UmlVertex && !ResizableBars(element))
            surface.Rect(min - new Vector2(3), max + new Vector2(3), NotationStyle.Accent, Color.Transparent, 1.5f);
    }

    private static bool ResizableBars(UmlElement element) =>
        element is UmlPseudostate { Kind: PseudostateKind.Fork or PseudostateKind.Join };

    private static void DrawState(UmlState state, DiagramNode node, UmlModel model, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var regions = StateMachines.RegionsOf(model, state.Id).ToList();
        var composite = regions.Count > 0;
        var rows = BehaviorRows(state).ToList();

        s.RoundRect(min, max, CornerRadius, stroke, composite ? CompositeFill : NotationStyle.NodeFill, thickness);
        s.PushClip(min, max);

        var header = StateMachineGeometry.HeaderHeightOf(state);
        var title = StateTitle(state, model);
        var hasDivider = composite || rows.Count > 0;
        if (hasDivider) CenteredText(s, min.X, max.X, min.Y + 6, title, NotationStyle.NameSize, NotationStyle.Text);
        else TextFit.DrawCentered(s, min, max, title, NotationStyle.Text, NotationStyle.NameSize);

        if (state is UmlSubmachineState) DrawSubmachineIcon(s, max, stroke);

        if (hasDivider)
        {
            var dividerY = min.Y + StateMachineGeometry.HeaderHeight;
            s.Line(new Vector2(min.X, dividerY), new Vector2(max.X, dividerY), stroke, 1f);
            var y = dividerY + 2;
            foreach (var row in rows)
            {
                s.Text(new Vector2(min.X + NotationStyle.Padding, y), row, NotationStyle.Text, BehaviorTextSize);
                y += StateMachineGeometry.BehaviorRowHeight;
            }
        }

        // Ortogonális régiók: a törzs egyenlő sávokra bomlik, a sávokat szaggatott vonal választja el.
        if (regions.Count > 1)
        {
            var band = (node.Size.Y - header) / regions.Count;
            for (var i = 1; i < regions.Count; i++)
            {
                var y = min.Y + header + i * band;
                Dashed(s, new Vector2(min.X, y), new Vector2(max.X, y), stroke);
            }
        }

        s.PopClip();
    }

    private static void DrawSubmachineIcon(IDrawSurface s, Vector2 max, Color stroke)
    {
        // A két összekötött kis téglalap az alállapotgép jele (a jobb alsó sarokban).
        var origin = max - new Vector2(30, 14);
        s.Rect(origin, origin + new Vector2(10, 7), stroke, NotationStyle.Surface, 1f);
        s.Rect(origin + new Vector2(16, 0), origin + new Vector2(26, 7), stroke, NotationStyle.Surface, 1f);
        s.Line(origin + new Vector2(10, 3.5f), origin + new Vector2(16, 3.5f), stroke, 1f);
    }

    private static void DrawPseudostate(UmlPseudostate pseudostate, DiagramNode node, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var max = node.Position + node.Size;
        var center = (min + max) / 2f;
        var radius = Math.Min(node.Size.X, node.Size.Y) / 2f;
        var ink = NotationStyle.NodeStroke;

        switch (pseudostate.Kind)
        {
            case PseudostateKind.Initial:
                s.Ellipse(center, new Vector2(radius), ink, ink, 1f);
                break;

            case PseudostateKind.Junction:
                s.Ellipse(center, new Vector2(radius), ink, ink, 1f);
                break;

            case PseudostateKind.Choice:
                s.Polygon(new[]
                {
                    new Vector2(center.X, min.Y), new Vector2(max.X, center.Y),
                    new Vector2(center.X, max.Y), new Vector2(min.X, center.Y),
                }, stroke, NotationStyle.Surface, thickness);
                break;

            case PseudostateKind.Fork or PseudostateKind.Join:
                s.Rect(min, max, stroke, ink, thickness);
                break;

            case PseudostateKind.Terminate:
                var arm = radius * 0.8f;
                s.Line(center - new Vector2(arm), center + new Vector2(arm), stroke, 2f);
                s.Line(center + new Vector2(-arm, arm), center + new Vector2(arm, -arm), stroke, 2f);
                break;

            case PseudostateKind.ShallowHistory or PseudostateKind.DeepHistory:
                s.Ellipse(center, new Vector2(radius), stroke, NotationStyle.Surface, thickness);
                var letter = pseudostate.Kind == PseudostateKind.DeepHistory ? "H*" : "H";
                var size = s.MeasureText(letter, 12f);
                s.Text(center - size / 2f, letter, NotationStyle.Text, 12f);
                break;

            case PseudostateKind.EntryPoint or PseudostateKind.ExitPoint:
                s.Ellipse(center, new Vector2(radius), stroke, NotationStyle.Surface, thickness);
                if (pseudostate.Kind == PseudostateKind.ExitPoint)
                {
                    var a = radius * 0.55f;
                    s.Line(center - new Vector2(a), center + new Vector2(a), stroke, 1.5f);
                    s.Line(center + new Vector2(-a, a), center + new Vector2(a, -a), stroke, 1.5f);
                }
                if (!string.IsNullOrEmpty(pseudostate.Name))
                {
                    var label = s.MeasureText(pseudostate.Name!, NotationStyle.LabelSize);
                    s.Text(new Vector2(center.X - label.X / 2f, max.Y + 2), pseudostate.Name!, NotationStyle.TextMuted, NotationStyle.LabelSize);
                }
                break;
        }
    }

    // ---- élek ----

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        var route = EdgeGeometry.Route(edge, diagram);
        if (route.Count < 2) return;

        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;

        surface.Polyline(route.ToArray(), color, thickness);
        OpenArrow(surface, route[^2], route[^1], color, thickness);

        if (model.Find(edge.ElementId) is UmlTransition transition)
        {
            var label = StateSyntax.FormatTransition(transition.Trigger, transition.Guard, transition.Effect);
            if (label.Length > 0) DrawLabel(surface, route, label);
        }
    }

    private static void DrawLabel(IDrawSurface s, List<Vector2> route, string text)
    {
        var (point, direction) = PointAlong(route, 0.5f);
        var size = s.MeasureText(text, NotationStyle.LabelSize);
        // Vízszintes vonalnál a címke a vonal felett áll, függőlegesnél mellette.
        var position = MathF.Abs(direction.X) >= MathF.Abs(direction.Y)
            ? new Vector2(point.X - size.X / 2f, point.Y - size.Y - 2f)
            : new Vector2(point.X + 5f, point.Y - size.Y / 2f);
        s.Text(position, text, NotationStyle.Text, NotationStyle.LabelSize);
    }

    /// <summary>A töröttvonal egy pontja a hossz adott töredékénél, és az ottani szakasz iránya.</summary>
    private static (Vector2 Point, Vector2 Direction) PointAlong(List<Vector2> route, float fraction)
    {
        var total = 0f;
        for (var i = 0; i + 1 < route.Count; i++) total += Vector2.Distance(route[i], route[i + 1]);
        var target = total * fraction;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var length = Vector2.Distance(route[i], route[i + 1]);
            if (target <= length || i == route.Count - 2)
            {
                var direction = length < 1e-4f ? new Vector2(1, 0) : (route[i + 1] - route[i]) / length;
                return (route[i] + direction * Math.Min(target, length), direction);
            }
            target -= length;
        }
        return (route[0], new Vector2(1, 0));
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

    private static string StateTitle(UmlState state, UmlModel model)
    {
        var name = state.Name ?? "";
        // A beillesztett gép saját nevén jelenik meg; csak ha az állapotot átnevezték, látszik mellette, melyik gépre mutat.
        if (state is UmlSubmachineState { SubmachineId: { } id } && model.Find(id) is { Name: { Length: > 0 } sub } && sub != name)
            return name + " : " + sub;
        return name;
    }

    /// <summary>A belépési, tevékenység és kilépési viselkedés sorai "entry / …" alakban (csak a nem üresek).</summary>
    private static IEnumerable<string> BehaviorRows(UmlState state)
    {
        if (!string.IsNullOrWhiteSpace(state.Entry)) yield return "entry / " + state.Entry!.Trim();
        if (!string.IsNullOrWhiteSpace(state.DoActivity)) yield return "do / " + state.DoActivity!.Trim();
        if (!string.IsNullOrWhiteSpace(state.Exit)) yield return "exit / " + state.Exit!.Trim();
    }

    private static void CenteredText(IDrawSurface s, float left, float right, float y, string text, float size, Color color)
    {
        var width = s.MeasureText(text, size).X;
        s.Text(new Vector2(left + (right - left - width) / 2, y), text, color, size);
    }

    private static void Dashed(IDrawSurface s, Vector2 a, Vector2 b, Color color)
    {
        const float dash = 7f, gap = 4f;
        var length = Vector2.Distance(a, b);
        if (length < 0.001f) return;
        var direction = (b - a) / length;
        for (var at = 0f; at < length; at += dash + gap)
            s.Line(a + direction * at, a + direction * Math.Min(at + dash, length), color, 1f);
    }
}
