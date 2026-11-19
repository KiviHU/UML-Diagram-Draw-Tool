using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// A használati eset diagram elrendezése: a használati esetek rendszerenként (rendszerhatáronként, majd a határon kívüliek
/// együtt) a rétegzett elrendezéssel kerülnek helyre balról jobbra, az include, extend és általánosítás élei az irányuk szerint
/// rangsorolnak, és a rangokat átlépő élek töréspontokat kapnak, így nem futnak át más használati eseten. A rendszerhatár a
/// használati esetei köré méreteződik. A szereplők a rendszerek két oldalára kerülnek: az elsődlegesek (és a szerep nélküliek) balra,
/// a másodlagosak jobbra, a hozzájuk kapcsolódó használati esetek átlagos magassága szerint rendezve.
/// </summary>
public sealed class UseCaseLayout : IDiagramLayout
{
    private const float Pad = 32f;
    private const float ActorGap = 70f;
    private const float SystemGap = 60f;
    private const float Grid = 8f;

    private static readonly LayoutOptions Options = new()
    {
        Direction = LayoutDirection.LeftRight, NodeGap = 28f, RankGap = 90f, ComponentGap = 36f, TargetAspect = 1.5f,
    };

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var positions = new Dictionary<ElementId, Vector2>();
        var sizes = new Dictionary<ElementId, Vector2>();
        var waypoints = diagram.Edges.ToDictionary(e => e.ElementId, _ => (IReadOnlyList<Vector2>)Array.Empty<Vector2>());

        var useCaseNodes = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlUseCase).ToList();
        var subjectNodes = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlSubject)
            .OrderBy(n => n.Position.X).ThenBy(n => n.Position.Y).ToList();

        var x = 0f;
        var useCaseY = new Dictionary<ElementId, float>();

        // Egy rendszer: a tagok rétegzett elrendezése, a keret köréjük. A keret nélküli csoportnak nincs párnázata és fejléce.
        void PlaceSystem(List<DiagramNode> members, DiagramNode? frame)
        {
            var header = frame is null ? 0f : UseCaseGeometry.SubjectHeader;
            var padding = frame is null ? 0f : Pad;
            var (relative, routes, extent) = LayoutMembers(diagram, model, members);

            var width = extent.X + 2 * padding;
            var height = extent.Y + header + 2 * padding;
            var origin = new Vector2(x + padding, header + padding);

            foreach (var node in members)
            {
                var at = relative[node.ElementId] + origin;
                positions[node.ElementId] = Snap(at);
                useCaseY[node.ElementId] = at.Y + node.Size.Y / 2f;
            }
            foreach (var (edge, points) in routes) waypoints[edge] = points.Select(p => p + origin).ToList();

            if (frame is not null)
            {
                positions[frame.ElementId] = Snap(new Vector2(x, 0f));
                sizes[frame.ElementId] = new Vector2(MathF.Ceiling(Math.Max(width, 160f) / Grid) * Grid, MathF.Ceiling(Math.Max(height, 120f) / Grid) * Grid);
                width = sizes[frame.ElementId].X;
            }
            x += width + SystemGap;
        }

        foreach (var frame in subjectNodes)
            PlaceSystem(useCaseNodes.Where(n => (model.Find(n.ElementId) as UmlUseCase)?.SubjectId == frame.ElementId).ToList(), frame);

        var loose = useCaseNodes.Where(n => (model.Find(n.ElementId) as UmlUseCase)?.SubjectId is not { } s
                                            || subjectNodes.All(f => f.ElementId != s)).ToList();
        if (loose.Count > 0) PlaceSystem(loose, null);

        var systemRight = Math.Max(0f, x - SystemGap);

        // Szereplők: az oldalt a kapcsolódó használati esetek helye dönti el (a közelebbi oldalra kerülnek, hogy a kapcsolatuk ne
        // fusson át a rendszeren); kapcsolat nélkül a szerep: az elsődlegesek balra, a másodlagosak jobbra. A magasságot a
        // kapcsolódó használati esetek átlaga adja.
        var useCaseX = useCaseNodes.ToDictionary(n => n.ElementId, n => positions[n.ElementId].X + n.Size.X / 2f);
        var actors = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlActor).ToList();
        var middle = systemRight / 2f;

        bool IsRight(DiagramNode actor)
        {
            var related = UseCases.RelationshipsOf(model, actor.ElementId).OfType<UmlAssociation>()
                .Select(a => a.End1 == actor.ElementId ? a.End2 : a.End1)
                .Where(useCaseX.ContainsKey).Select(id => useCaseX[id]).ToList();
            return related.Count == 0
                ? ((UmlActor)model.Find(actor.ElementId)!).Role == ActorRole.Secondary
                : related.Average() > middle;
        }
        PlaceActors(actors.Where(n => !IsRight(n)).ToList(), left: true);
        PlaceActors(actors.Where(IsRight).ToList(), left: false);

        void PlaceActors(List<DiagramNode> nodes, bool left)
        {
            if (nodes.Count == 0) return;

            float Wanted(DiagramNode actor)
            {
                var related = UseCases.RelationshipsOf(model, actor.ElementId).OfType<UmlAssociation>()
                    .Select(a => a.End1 == actor.ElementId ? a.End2 : a.End1)
                    .Where(useCaseY.ContainsKey).Select(id => useCaseY[id]).ToList();
                return related.Count == 0 ? actor.Position.Y : related.Average();
            }

            var ordered = nodes.OrderBy(Wanted).ThenBy(n => n.Position.X).ToList();
            var widest = ordered.Max(n => n.Size.X);
            var bottom = float.MinValue;
            foreach (var node in ordered)
            {
                var top = Math.Max(Wanted(node) - node.Size.Y / 2f, bottom == float.MinValue ? 0f : bottom + 24f);
                var column = left ? -ActorGap - widest : systemRight + ActorGap;
                positions[node.ElementId] = Snap(new Vector2(column + (widest - node.Size.X) / 2f, Math.Max(top, 0f)));
                bottom = positions[node.ElementId].Y + node.Size.Y;
            }
        }

        return new LayoutResult(positions, waypoints, LayoutDirection.LeftRight, sizes.Count == 0 ? null : sizes);
    }

    /// <summary>
    /// A csoport tagjainak rétegzett elrendezése a (0,0) sarokhoz igazítva: a tagok helye, a tagok közti élek töréspontjai és a
    /// csoport befoglalójának mérete. A szereplők élei nem vesznek részt benne.
    /// </summary>
    private static (Dictionary<ElementId, Vector2> Positions, Dictionary<ElementId, List<Vector2>> Routes, Vector2 Extent) LayoutMembers(
        Diagram diagram, UmlModel model, List<DiagramNode> members)
    {
        var positions = new Dictionary<ElementId, Vector2>();
        var routes = new Dictionary<ElementId, List<Vector2>>();
        if (members.Count == 0) return (positions, routes, Vector2.Zero);

        var inner = new Diagram(diagram.Id, diagram.Name, DiagramKind.UseCase);
        inner.Nodes.AddRange(members);
        var ids = members.Select(n => n.ElementId).ToHashSet();
        foreach (var edge in diagram.Edges.Where(e => ids.Contains(e.SourceNodeId) && ids.Contains(e.TargetNodeId)))
            inner.Edges.Add(edge);

        var result = new LayeredLayout(Options).Compute(inner, model);

        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var node in members)
        {
            var at = result.Positions.TryGetValue(node.ElementId, out var p) ? p : node.Position;
            positions[node.ElementId] = at;
            min = Vector2.Min(min, at);
            max = Vector2.Max(max, at + node.Size);
        }
        foreach (var edge in inner.Edges)
        {
            if (!result.Waypoints.TryGetValue(edge.ElementId, out var points) || points.Count == 0) continue;
            routes[edge.ElementId] = points.ToList();
            foreach (var point in points)
            {
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
        }

        foreach (var id in positions.Keys.ToList()) positions[id] -= min;
        foreach (var key in routes.Keys.ToList()) routes[key] = routes[key].Select(p => p - min).ToList();
        return (positions, routes, max - min);
    }

    private static Vector2 Snap(Vector2 v) => new(MathF.Round(v.X / Grid) * Grid, MathF.Round(v.Y / Grid) * Grid);
}
