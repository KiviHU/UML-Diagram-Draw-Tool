using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A használati eset diagram jelölésrajzolója (EA06 szerint): szereplő emberalakkal és «primary» vagy «secondary» sztereotípiával,
/// használati eset ellipszissel (a kiterjesztési pontok a nevük alatt, külön rekeszben), rendszerhatár keret a használati esetek
/// mögött, asszociáció multiplicitással (az alapértelmezett 1..1 nem jelenik meg), általánosítás üres háromszöggel, valamint a
/// szaggatott «include» és «extend» nyíl (az extend a kiterjesztési pontot és a feltételt is mutatja). Csak az
/// <see cref="IDrawSurface"/>-re rajzol.
/// </summary>
public sealed class UseCaseNotation : INotationRenderer
{
    private const float BorderHit = 6f;
    private const float ExtensionRowHeight = 15f;
    private static Color SubjectFill => NotationStyle.SubjectFill;

    public DiagramKind Kind => DiagramKind.UseCase;

    // ---- méretezés ----

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface)
    {
        switch (model.Find(node.ElementId))
        {
            case UmlActor actor:
                var width = surface.MeasureText(actor.Name ?? "", NotationStyle.NameSize).X + 2 * NotationStyle.Padding;
                if (StereotypeOf(actor) is { } stereotype)
                    width = Math.Max(width, surface.MeasureText(stereotype, NotationStyle.LabelSize).X + 2 * NotationStyle.Padding);
                return new Vector2(Math.Max(UseCaseGeometry.ActorSize.X, width), UseCaseGeometry.ActorSize.Y);

            case UmlUseCase useCase:
                var text = Math.Max(surface.MeasureText(useCase.Name ?? "", NotationStyle.NameSize).X,
                    useCase.ExtensionPoints.Select(p => surface.MeasureText(p, NotationStyle.LabelSize).X).DefaultIfEmpty(0f).Max());
                var height = UseCaseGeometry.UseCaseSize.Y + (useCase.ExtensionPoints.Count == 0 ? 0f : (useCase.ExtensionPoints.Count + 1) * ExtensionRowHeight);
                // Az ellipszisbe írt szöveg sarkai nem érhetnek ki: a szélesség a szövegnél nagyobb.
                return new Vector2(Math.Max(UseCaseGeometry.UseCaseSize.X, text * 1.4f + 2 * NotationStyle.Padding), height);

            case UmlSubject:
                return UseCaseGeometry.SubjectSize;

            default:
                return UseCaseGeometry.UseCaseSize;
        }
    }

    public NodeSizing SizingOf(DiagramNode node, UmlModel model) => model.Find(node.ElementId) switch
    {
        UmlActor => new NodeSizing(node.Size, false),
        UmlSubject => new NodeSizing(new Vector2(160, 120), true),
        _ => NodeSizing.Default,
    };

    // ---- találat ----

    /// <summary>
    /// A rendszerhatár a háttérben áll: csak a fejléce és a szegélye találja el az egeret, a belseje átengedi (a használati esetek
    /// és a keretes kijelölés elérhető maradnak). A használati eset az ellipszisén belül található, a sarkaiban nem.
    /// </summary>
    public bool HitsNode(DiagramNode node, UmlModel model, Vector2 point)
    {
        if (!HitTester.Contains(node, point)) return false;

        switch (model.Find(node.ElementId))
        {
            case UmlSubject:
                var local = point - node.Position;
                return local.Y <= UseCaseGeometry.SubjectHeader || local.X <= BorderHit
                    || local.Y >= node.Size.Y - BorderHit || local.X >= node.Size.X - BorderHit;

            case UmlUseCase:
                var half = node.Size / 2f;
                var d = point - (node.Position + half);
                return d.X * d.X / (half.X * half.X) + d.Y * d.Y / (half.Y * half.Y) <= 1f;

            default:
                return true;
        }
    }

    // ---- csomópontok ----

    public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected)
    {
        var stroke = selected ? NotationStyle.Accent : NotationStyle.NodeStroke;
        var thickness = selected ? 2f : 1f;
        var min = node.Position;
        var max = node.Position + node.Size;

        switch (model.Find(node.ElementId))
        {
            case UmlActor actor:
                DrawActor(actor, node, surface, stroke, thickness);
                break;

            case UmlUseCase useCase:
                DrawUseCase(useCase, node, surface, stroke, thickness);
                break;

            case UmlSubject subject:
                surface.Rect(min, max, stroke, SubjectFill, thickness);
                surface.PushClip(min, max);
                var size = surface.MeasureText(subject.Name ?? "", NotationStyle.NameSize);
                surface.Text(new Vector2((min.X + max.X - size.X) / 2f, min.Y + 6f), subject.Name ?? "", NotationStyle.Text, NotationStyle.NameSize);
                surface.PopClip();
                break;

            default:
                surface.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                break;
        }
    }

    /// <summary>Az elsődleges és másodlagos szereplő sztereotípiája («primary», «secondary»); null, ha nincs.</summary>
    public static string? StereotypeOf(UmlActor actor) => actor.Role switch
    {
        ActorRole.Primary => "«primary»",
        ActorRole.Secondary => "«secondary»",
        _ => null,
    };

    private static void DrawActor(UmlActor actor, DiagramNode node, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var x = min.X + node.Size.X / 2f;
        var top = min.Y + 4f;

        // Emberalak: fej, törzs, kar és láb.
        s.Ellipse(new Vector2(x, top + 8f), new Vector2(8f), stroke, NotationStyle.Surface, thickness);
        s.Line(new Vector2(x, top + 16f), new Vector2(x, top + 40f), stroke, thickness);
        s.Line(new Vector2(x - 15f, top + 25f), new Vector2(x + 15f, top + 25f), stroke, thickness);
        s.Line(new Vector2(x, top + 40f), new Vector2(x - 12f, top + 58f), stroke, thickness);
        s.Line(new Vector2(x, top + 40f), new Vector2(x + 12f, top + 58f), stroke, thickness);

        var y = top + 62f;
        if (StereotypeOf(actor) is { } stereotype)
        {
            var size = s.MeasureText(stereotype, NotationStyle.LabelSize);
            s.Text(new Vector2(x - size.X / 2f, y), stereotype, NotationStyle.TextMuted, NotationStyle.LabelSize);
            y += size.Y;
        }
        var name = actor.Name ?? "";
        var nameSize = s.MeasureText(name, NotationStyle.NameSize);
        s.PushClip(min, min + node.Size);
        s.Text(new Vector2(x - nameSize.X / 2f, y), name, NotationStyle.Text, NotationStyle.NameSize);
        s.PopClip();
    }

    private static void DrawUseCase(UmlUseCase useCase, DiagramNode node, IDrawSurface s, Color stroke, float thickness)
    {
        var min = node.Position;
        var center = min + node.Size / 2f;
        var radii = node.Size / 2f;
        s.Ellipse(center, radii, stroke, NotationStyle.NodeFill, thickness);

        var name = useCase.Name ?? "";
        var nameSize = s.MeasureText(name, NotationStyle.NameSize);
        var hasPoints = useCase.ExtensionPoints.Count > 0;
        // A szövegtömb függőlegesen középre kerül: a név, majd (ha van) a vonal és a kiterjesztési pontok.
        var block = nameSize.Y + (hasPoints ? 6f + (useCase.ExtensionPoints.Count + 1) * ExtensionRowHeight : 0f);
        var y = center.Y - block / 2f;

        s.PushClip(min, min + node.Size);
        s.Text(new Vector2(center.X - nameSize.X / 2f, y), name, NotationStyle.Text, NotationStyle.NameSize);

        if (hasPoints)
        {
            y += nameSize.Y + 3f;
            // A vonal az ellipszis szélességéig tart a magasságában.
            var dy = (y - center.Y) / radii.Y;
            var half = radii.X * MathF.Sqrt(Math.Max(0f, 1f - dy * dy));
            s.Line(new Vector2(center.X - half, y), new Vector2(center.X + half, y), stroke, 1f);
            y += 3f;

            const string heading = "extension points";
            var headingSize = s.MeasureText(heading, NotationStyle.LabelSize);
            s.Text(new Vector2(center.X - headingSize.X / 2f, y), heading, NotationStyle.TextMuted, NotationStyle.LabelSize);
            y += ExtensionRowHeight;
            foreach (var point in useCase.ExtensionPoints)
            {
                var size = s.MeasureText(point, NotationStyle.LabelSize);
                s.Text(new Vector2(center.X - size.X / 2f, y), point, NotationStyle.Text, NotationStyle.LabelSize);
                y += ExtensionRowHeight;
            }
        }
        s.PopClip();
    }

    // ---- élek ----

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        var route = EdgeGeometry.Route(edge, diagram);
        if (route.Count < 2) return;
        FitEndsToShapes(route, edge, diagram, model);

        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;
        var relationship = model.Find(edge.ElementId);

        switch (relationship)
        {
            case UmlInclude:
                DashedPolyline(surface, route, color, thickness);
                OpenArrow(surface, route[^2], route[^1], color, thickness);
                DrawLabel(surface, route, "«include»");
                break;

            case UmlExtend extend:
                DashedPolyline(surface, route, color, thickness);
                OpenArrow(surface, route[^2], route[^1], color, thickness);
                DrawLabel(surface, route, ExtendLabel(extend));
                break;

            case UmlGeneralization:
                surface.Polyline(route.ToArray(), color, thickness);
                HollowTriangle(surface, route[^2], route[^1], color, thickness);
                break;

            case UmlAssociation association:
                surface.Polyline(route.ToArray(), color, thickness);
                DrawMultiplicities(surface, route, edge, association);
                break;

            default:
                surface.Polyline(route.ToArray(), color, thickness);
                break;
        }
    }

    /// <summary>Az extend felirata: «extend», alatta a kiterjesztési pont és a feltétel (ha meg vannak adva).</summary>
    public static string ExtendLabel(UmlExtend extend)
    {
        var lines = new List<string> { "«extend»" };
        var detail = new List<string>();
        if (!string.IsNullOrWhiteSpace(extend.ExtensionPoint)) detail.Add(extend.ExtensionPoint!.Trim());
        if (!string.IsNullOrWhiteSpace(extend.Condition)) detail.Add("[" + extend.Condition!.Trim() + "]");
        if (detail.Count > 0) lines.Add(string.Join(" ", detail));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Az asszociáció végein a megadott multiplicitás; az alapértelmezés (nincs megadva: 1..1) nem jelenik meg. Az első vég a
    /// szereplő, de a diagramon az él bármelyik irányban futhat, ezért a vég a csomópont azonosítójából derül ki.
    /// </summary>
    private static void DrawMultiplicities(IDrawSurface s, List<Vector2> route, DiagramEdge edge, UmlAssociation association)
    {
        var firstAtStart = edge.SourceNodeId == association.End1;
        PlaceMultiplicity(s, route[0], route[1], firstAtStart ? association.Multiplicity1 : association.Multiplicity2);
        PlaceMultiplicity(s, route[^1], route[^2], firstAtStart ? association.Multiplicity2 : association.Multiplicity1);
    }

    private static void PlaceMultiplicity(IDrawSurface s, Vector2 end, Vector2 inner, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var direction = inner - end;
        direction = direction.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(direction);
        var normal = new Vector2(-direction.Y, direction.X);
        var size = s.MeasureText(text!, NotationStyle.LabelSize);
        var at = end + direction * 18f + normal * 9f - size / 2f;
        s.Text(at, text!.Trim(), NotationStyle.Text, NotationStyle.LabelSize);
    }

    private static void DrawLabel(IDrawSurface s, List<Vector2> route, string text)
    {
        var (point, direction) = EdgeGeometry.PointAlong(route, 0.5f);
        var lines = text.Split('\n');
        var lineHeight = s.MeasureText("Ag", NotationStyle.LabelSize).Y;
        var horizontal = MathF.Abs(direction.X) >= MathF.Abs(direction.Y);

        for (var i = 0; i < lines.Length; i++)
        {
            var size = s.MeasureText(lines[i], NotationStyle.LabelSize);
            // Vízszintes vonalnál a felirat a vonal felett áll, függőlegesnél mellette.
            var position = horizontal
                ? new Vector2(point.X - size.X / 2f, point.Y - (lines.Length - i) * lineHeight - 2f)
                : new Vector2(point.X + 6f, point.Y - lines.Length * lineHeight / 2f + i * lineHeight);
            s.Text(position, lines[i], NotationStyle.Text, NotationStyle.LabelSize);
        }
    }

    // ---- az élek vége az alakzaton ----

    private static void FitEndsToShapes(List<Vector2> route, DiagramEdge edge, Diagram diagram, UmlModel model)
    {
        if (edge.SourceNodeId == edge.TargetNodeId) return;

        var source = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.SourceNodeId);
        var target = diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.TargetNodeId);
        if (source is not null && ShapeExit(source, model, route[1]) is { } start) route[0] = start;
        if (target is not null && ShapeExit(target, model, route[^2]) is { } end) route[^1] = end;
    }

    /// <summary>A használati eset ellipszisének határpontja a középpontból a megadott pont felé; null, ha az alak nem ellipszis.</summary>
    public static Vector2? ShapeExit(DiagramNode node, UmlModel model, Vector2 toward)
    {
        if (model.Find(node.ElementId) is not UmlUseCase) return null;

        var center = node.Position + node.Size / 2f;
        var direction = toward - center;
        if (direction == Vector2.Zero) return null;

        var half = node.Size / 2f;
        var scale = 1f / MathF.Sqrt(direction.X * direction.X / (half.X * half.X) + direction.Y * direction.Y / (half.Y * half.Y));
        return center + direction * scale;
    }

    // ---- nyilak ----

    private static void OpenArrow(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = Direction(from, tip);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Line(tip, back + normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
        s.Line(tip, back - normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
    }

    private static void HollowTriangle(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = Direction(from, tip);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * (NotationStyle.ArrowSize + 2f);
        s.Polygon(new[] { tip, back + normal * (NotationStyle.ArrowSize / 1.8f), back - normal * (NotationStyle.ArrowSize / 1.8f) },
            color, NotationStyle.Surface, thickness);
    }

    private static Vector2 Direction(Vector2 from, Vector2 tip)
    {
        var direction = tip - from;
        return direction.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(direction);
    }

    private static void DashedPolyline(IDrawSurface s, List<Vector2> route, Color color, float thickness)
    {
        const float dash = 7f, gap = 4f;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i];
            var b = route[i + 1];
            var length = Vector2.Distance(a, b);
            if (length < 0.001f) continue;
            var direction = (b - a) / length;
            for (var at = 0f; at < length; at += dash + gap)
                s.Line(a + direction * at, a + direction * Math.Min(at + dash, length), color, thickness);
        }
    }
}
