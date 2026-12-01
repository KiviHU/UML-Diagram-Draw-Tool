using System.Numerics;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.Rendering;

/// <summary>
/// Az osztálydiagram jelölésrajzolója: osztály, interfész, felsorolás és csomag dobozai, valamint az élek
/// (asszociáció, aggregáció, kompozíció, általánosítás, függőség) nyílhegyekkel és címkékkel.
/// Nem függ a grafikától: csak az <see cref="IDrawSurface"/>-re rajzol, így ugyanez ad képernyőképet, SVG-t és PNG-t.
/// </summary>
public sealed class ClassNotation : INotationRenderer
{
    public DiagramKind Kind => DiagramKind.Class;

    // ---- méretezés ----

    public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface)
    {
        var element = model.Find(node.ElementId);
        return element switch
        {
            UmlClassifier c => MeasureBox(c, surface),
            UmlEnumeration e => MeasureEnumeration(e, surface),
            UmlPackage p => new Vector2(
                Math.Max(NotationStyle.MinWidth, surface.MeasureText(p.Name ?? "", NotationStyle.NameSize).X + 2 * NotationStyle.Padding),
                70f),
            _ => new Vector2(NotationStyle.MinWidth, 50f),
        };
    }

    private static Vector2 MeasureBox(UmlClassifier c, IDrawSurface s)
    {
        var width = Math.Max(NotationStyle.MinWidth, HeaderWidth(c, s));
        var attributes = c.Properties.Select(UmlSyntax.Display).ToList();
        var operations = c.Operations.Select(UmlSyntax.Display).ToList();
        foreach (var line in attributes.Concat(operations))
            width = Math.Max(width, s.MeasureText(line, NotationStyle.TextSize).X + 2 * NotationStyle.Padding);

        return new Vector2(width, HeaderHeight(c) + CompartmentHeight(attributes.Count) + CompartmentHeight(operations.Count));
    }

    private static Vector2 MeasureEnumeration(UmlEnumeration e, IDrawSurface s)
    {
        var width = Math.Max(NotationStyle.MinWidth,
            NameWidth(s, e.Name ?? "") + 2 * NotationStyle.Padding);
        foreach (var literal in e.Literals)
            width = Math.Max(width, s.MeasureText(literal, NotationStyle.TextSize).X + 2 * NotationStyle.Padding);

        return new Vector2(width, 2 * NotationStyle.HeaderLine + 2 * NotationStyle.Padding - 4 + CompartmentHeight(e.Literals.Count));
    }

    private static float HeaderWidth(UmlClassifier c, IDrawSurface s)
    {
        var width = NameWidth(s, DisplayName(c));
        if (Stereotype(c) is { } stereotype)
            width = Math.Max(width, s.MeasureText(stereotype, NotationStyle.StereotypeSize).X);
        return width + 2 * NotationStyle.Padding;
    }

    private static float HeaderHeight(UmlClassifier c) =>
        NotationStyle.HeaderLine + 2 * NotationStyle.Padding - 4
        + (Stereotype(c) is null ? 0 : NotationStyle.HeaderLine - 4);

    private static float CompartmentHeight(int rows) =>
        Math.Max(rows, 1) * NotationStyle.RowHeight + NotationStyle.Padding;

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
            case UmlClassifier c:
                DrawBox(c, min, max, surface, stroke, thickness);
                break;
            case UmlEnumeration e:
                DrawEnumeration(e, min, max, surface, stroke, thickness);
                break;
            case UmlPackage p:
                DrawPackage(p, min, max, surface, stroke, thickness);
                break;
            default:
                surface.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
                surface.Text(min + new Vector2(NotationStyle.Padding, NotationStyle.Padding), element?.Name ?? "?",
                    NotationStyle.Text, NotationStyle.TextSize);
                break;
        }
    }

    private static void DrawBox(UmlClassifier c, Vector2 min, Vector2 max, IDrawSurface s, Color stroke, float thickness)
    {
        s.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
        s.PushClip(min, max);

        var y = min.Y + NotationStyle.Padding - 2;
        if (Stereotype(c) is { } stereotype)
        {
            CenteredText(s, min.X, max.X, y, stereotype, NotationStyle.StereotypeSize, NotationStyle.TextMuted);
            y += NotationStyle.HeaderLine - 4;
        }
        HeaderName(s, min.X, max.X, y - 1, DisplayName(c));

        var attributes = c.Properties.Select(p => (Text: UmlSyntax.Display(p), p.IsStatic)).ToList();
        var operations = c.Operations.Select(o => (Text: UmlSyntax.Display(o), o.IsStatic)).ToList();

        var attributesTop = min.Y + HeaderHeight(c);
        s.Line(new Vector2(min.X, attributesTop), new Vector2(max.X, attributesTop), stroke, 1f);
        DrawRows(s, min.X, attributesTop, attributes);

        var operationsTop = attributesTop + CompartmentHeight(attributes.Count);
        s.Line(new Vector2(min.X, operationsTop), new Vector2(max.X, operationsTop), stroke, 1f);
        DrawRows(s, min.X, operationsTop, operations);

        s.PopClip();
    }

    private static void DrawEnumeration(UmlEnumeration e, Vector2 min, Vector2 max, IDrawSurface s, Color stroke, float thickness)
    {
        s.Rect(min, max, stroke, NotationStyle.NodeFill, thickness);
        s.PushClip(min, max);

        var y = min.Y + NotationStyle.Padding - 2;
        CenteredText(s, min.X, max.X, y, "«enumeration»", NotationStyle.StereotypeSize, NotationStyle.TextMuted);
        HeaderName(s, min.X, max.X, y + NotationStyle.HeaderLine - 5, e.Name ?? "");

        var top = min.Y + 2 * NotationStyle.HeaderLine + 2 * NotationStyle.Padding - 4;
        s.Line(new Vector2(min.X, top), new Vector2(max.X, top), stroke, 1f);
        DrawRows(s, min.X, top, e.Literals.Select(l => (Text: l, IsStatic: false)).ToList());

        s.PopClip();
    }

    private static void DrawPackage(UmlPackage p, Vector2 min, Vector2 max, IDrawSurface s, Color stroke, float thickness)
    {
        var tab = new Vector2(Math.Min(70f, (max.X - min.X) / 2), 16f);
        s.Rect(min, min + tab, stroke, NotationStyle.HeaderFill, thickness);
        s.Rect(new Vector2(min.X, min.Y + tab.Y), max, stroke, NotationStyle.NodeFill, thickness);
        s.PushClip(min, max);
        HeaderName(s, min.X, max.X, min.Y + tab.Y + 7, p.Name ?? "");
        s.PopClip();
    }

    private static void DrawRows(IDrawSurface s, float left, float top, List<(string Text, bool IsStatic)> rows)
    {
        var y = top + NotationStyle.Padding / 2;
        foreach (var (text, isStatic) in rows)
        {
            var position = new Vector2(left + NotationStyle.Padding, y);
            s.Text(position, text, NotationStyle.Text, NotationStyle.TextSize);
            if (isStatic)
            {
                // A statikus tagot aláhúzás jelöli.
                var width = s.MeasureText(text, NotationStyle.TextSize).X;
                var baseline = y + NotationStyle.TextSize + 1;
                s.Line(new Vector2(position.X, baseline), new Vector2(position.X + width, baseline), NotationStyle.Text, 1f);
            }
            y += NotationStyle.RowHeight;
        }
    }

    private static float NameWidth(IDrawSurface s, string name) =>
        s.MeasureText(name, NotationStyle.ClassNameSize).X + NotationStyle.BoldOffset;

    /// <summary>A fejléc neve középre, kiemelve (nagyobb betű, vastagítás).</summary>
    private static void HeaderName(IDrawSurface s, float left, float right, float y, string name)
    {
        var x = left + (right - left - NameWidth(s, name)) / 2;
        s.Text(new Vector2(x, y), name, NotationStyle.Text, NotationStyle.ClassNameSize);
        s.Text(new Vector2(x + NotationStyle.BoldOffset, y), name, NotationStyle.Text, NotationStyle.ClassNameSize);
    }

    private static void CenteredText(IDrawSurface s, float left, float right, float y, string text, float size, Color color)
    {
        var width = s.MeasureText(text, size).X;
        s.Text(new Vector2(left + (right - left - width) / 2, y), text, color, size);
    }

    private static string DisplayName(UmlClassifier c)
    {
        var name = c.Name ?? "";
        // A tárgy az absztrakt osztály nevét dőlten jelöli. Dőlt betűtípus még nincs a csomagban,
        // ezért addig a szabványos {abstract} jelölés áll a név mellett.
        return c is UmlClass { IsAbstract: true } ? name + " {abstract}" : name;
    }

    private static string? Stereotype(UmlClassifier c) => c is UmlInterface ? "«interface»" : null;

    // ---- élek ----

    /// <summary>Az osztálydiagram élei derékszögűek, rögzítési pontokkal: nincsenek szabad töréspontok.</summary>
    public bool AllowsWaypoints => false;

    public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected)
    {
        var route = EdgeGeometry.Route(edge, diagram);
        if (route.Count < 2) return;

        var color = selected ? NotationStyle.Accent : NotationStyle.EdgeStroke;
        var thickness = selected ? 2f : 1f;
        var relationship = model.Find(edge.ElementId);

        switch (relationship)
        {
            case UmlGeneralization:
                surface.Polyline(route.ToArray(), color, thickness);
                Triangle(surface, route[^2], route[^1], color, thickness);
                break;

            case UmlRealization:
                Dashed(surface, route, color, thickness);
                Triangle(surface, route[^2], route[^1], color, thickness);
                break;

            case UmlDependency dependency:
                Dashed(surface, route, color, thickness);
                OpenArrow(surface, route[^2], route[^1], color, thickness);
                if (!string.IsNullOrEmpty(dependency.Name)) MidLabel(surface, route, dependency.Name!);
                break;

            case UmlAssociation association:
                DrawAssociation(association, route, surface, color, thickness);
                break;

            default:
                surface.Polyline(route.ToArray(), color, thickness);
                break;
        }
    }

    private static void DrawAssociation(UmlAssociation a, List<Vector2> route, IDrawSurface s, Color color, float thickness)
    {
        // A rombusz az End1 oldalán áll (az "egész" oldalán), ahol az él indul.
        var drawn = route.ToList();
        if (a.Aggregation != AggregationKind.None)
        {
            var diamond = DiamondPoints(route[0], route[1]);
            drawn[0] = diamond[2]; // a vonal a rombusz túlsó csúcsától indul (a [1] és [3] az oldalsó csúcs)
            s.Polygon(diamond, color,
                a.Aggregation == AggregationKind.Composite ? color : NotationStyle.Surface,
                thickness);
        }
        s.Polyline(drawn.ToArray(), color, thickness);

        // Egyirányú navigálhatóság: nyílhegy a navigálható végen (ahol a rombusz áll, ott nem, mert az az "egész" oldala).
        // Ha mindkét vég navigálható, nincs jelölés; ha egyik sem, szintén nincs (a navigálhatóság nincs megadva).
        if (a.Navigable1 && !a.Navigable2 && a.Aggregation == AggregationKind.None)
            OpenArrow(s, route[1], route[0], color, thickness);
        else if (a.Navigable2 && !a.Navigable1)
            OpenArrow(s, route[^2], route[^1], color, thickness);

        EndLabels(s, route[0], route[1], a.Role1, a.Multiplicity1);
        EndLabels(s, route[^1], route[^2], a.Role2, a.Multiplicity2);
        if (!string.IsNullOrEmpty(a.Name)) MidLabel(s, route, a.Name!);
    }

    private static Vector2[] DiamondPoints(Vector2 tip, Vector2 toward)
    {
        var direction = Normalize(toward - tip);
        var normal = new Vector2(-direction.Y, direction.X);
        var length = NotationStyle.ArrowSize;
        var half = NotationStyle.ArrowSize / 3.2f;
        var middle = tip + direction * (length / 2);
        return new[]
        {
            tip,
            middle + normal * half,
            tip + direction * length,
            middle - normal * half,
        };
    }

    private static void Triangle(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = Normalize(tip - from);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Polygon(new[] { tip, back + normal * (NotationStyle.ArrowSize / 2.2f), back - normal * (NotationStyle.ArrowSize / 2.2f) },
            color, NotationStyle.Surface, thickness);
    }

    private static void OpenArrow(IDrawSurface s, Vector2 from, Vector2 tip, Color color, float thickness)
    {
        var direction = Normalize(tip - from);
        var normal = new Vector2(-direction.Y, direction.X);
        var back = tip - direction * NotationStyle.ArrowSize;
        s.Line(tip, back + normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
        s.Line(tip, back - normal * (NotationStyle.ArrowSize / 2.6f), color, thickness);
    }

    /// <summary>Szaggatott vonal: az IDrawSurface-nek nincs szaggatás, ezért rövid szakaszokból építjük.</summary>
    private static void Dashed(IDrawSurface s, List<Vector2> route, Color color, float thickness)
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

    private static void EndLabels(IDrawSurface s, Vector2 end, Vector2 next, string? role, string? multiplicity)
    {
        var direction = Normalize(next - end);
        var normal = new Vector2(-direction.Y, direction.X);
        var anchor = end + direction * 10f;

        if (!string.IsNullOrEmpty(multiplicity))
            PlaceLabel(s, anchor + normal * 4f, direction, multiplicity!, NotationStyle.Text, above: normal.Y <= 0);
        if (!string.IsNullOrEmpty(role))
            PlaceLabel(s, anchor - normal * 4f, direction, role!, NotationStyle.TextMuted, above: normal.Y > 0);
    }

    /// <summary>
    /// A címke az él mellett áll, és a doboz felől elfelé nő: balra induló vonalnál jobbra igazított, így sosem lóg
    /// a doboz alá. A "fent" és "lent" oldal a vonal két oldalát jelöli.
    /// </summary>
    private static void PlaceLabel(IDrawSurface s, Vector2 point, Vector2 direction, string text, Color color, bool above)
    {
        var size = s.MeasureText(text, NotationStyle.LabelSize);
        var x = direction.X < -0.2f ? point.X - size.X : point.X;
        var y = above ? point.Y - size.Y - 1f : point.Y + 1f;
        s.Text(new Vector2(x, y), text, color, NotationStyle.LabelSize);
    }

    private static void MidLabel(IDrawSurface s, List<Vector2> route, string text)
    {
        // A címke a vonal felezőpontján áll: vízszintes szakasznál fölötte, függőlegesnél mellette.
        var (middle, direction) = EdgeGeometry.PointAlong(route, 0.5f);
        var size = s.MeasureText(text, NotationStyle.LabelSize);
        var position = MathF.Abs(direction.X) >= MathF.Abs(direction.Y)
            ? middle - new Vector2(size.X / 2, NotationStyle.LabelSize + 3)
            : middle + new Vector2(5, -size.Y / 2);
        s.Text(position, text, NotationStyle.TextMuted, NotationStyle.LabelSize);
    }

    private static Vector2 Normalize(Vector2 v) =>
        v.LengthSquared() < 1e-6f ? new Vector2(1, 0) : Vector2.Normalize(v);
}
