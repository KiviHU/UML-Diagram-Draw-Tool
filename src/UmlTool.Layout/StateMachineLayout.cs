using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>
/// Állapotgép-diagram elrendezése: szintenként (a diagram gyökere, majd minden összetett állapot belseje) fut a
/// rétegzett elrendezés, alulról felfelé. Az összetett állapot a benne álló elemek befoglalójához igazodik (a méretét a
/// <see cref="LayoutResult.Sizes"/> adja), az ortogonális régiók egymás alatt, egyenlő magasságú sávokban állnak, a
/// be- és kilépési pontok pedig az állapot bal és jobb szélén. A hierarchiát átlépő éleket a legközelebbi közös szinten
/// kötjük össze (az éleket a saját szintjükre "emeljük"), a nem közvetlen élek egyenesek maradnak.
/// </summary>
public sealed class StateMachineLayout : IDiagramLayout
{
    private const float Padding = 24f;

    private readonly LayoutOptions _options;

    public StateMachineLayout(LayoutOptions? options = null) =>
        _options = options ?? new LayoutOptions { NodeGap = 40f, RankGap = 56f, ComponentGap = 48f };

    public LayoutResult Compute(Diagram diagram, UmlModel model)
    {
        var run = new Run(diagram, model, _options);
        return run.Execute();
    }

    private sealed class Run
    {
        private readonly Diagram _diagram;
        private readonly UmlModel _model;
        private readonly LayoutOptions _options;
        private readonly Dictionary<ElementId, DiagramNode> _nodes;
        private readonly Dictionary<ElementId, Vector2> _sizes = new();
        private readonly Dictionary<ElementId, Vector2> _relative = new();
        private readonly Dictionary<ElementId, List<Vector2>> _edgePoints = new();
        private readonly Dictionary<ElementId, ElementId> _edgeLevel = new();   // él -> az a szülő, amelyhez a hullámpontjai viszonyulnak
        private readonly ElementId _root = new("");

        public Run(Diagram diagram, UmlModel model, LayoutOptions options)
        {
            _diagram = diagram;
            _model = model;
            _options = options;
            _nodes = diagram.Nodes.ToDictionary(n => n.ElementId);
            foreach (var node in diagram.Nodes) _sizes[node.ElementId] = node.Size;
        }

        public LayoutResult Execute()
        {
            Process(null);

            var positions = new Dictionary<ElementId, Vector2>();
            var changedSizes = new Dictionary<ElementId, Vector2>();
            Place(null, Vector2.Zero, positions);
            PlaceBorderPoints(positions);

            foreach (var node in _diagram.Nodes)
                if (_sizes[node.ElementId] != node.Size) changedSizes[node.ElementId] = _sizes[node.ElementId];

            var waypoints = new Dictionary<ElementId, IReadOnlyList<Vector2>>();
            foreach (var edge in _diagram.Edges)
            {
                if (_edgePoints.TryGetValue(edge.ElementId, out var points) && _edgeLevel.TryGetValue(edge.ElementId, out var level))
                {
                    var origin = level == _root ? Vector2.Zero : AbsoluteOrigin(level, positions);
                    waypoints[edge.ElementId] = points.Select(p => p + origin).ToList();
                }
                else waypoints[edge.ElementId] = Array.Empty<Vector2>();
            }

            return new LayoutResult(positions, waypoints, LayoutDirection.Auto, changedSizes);
        }

        // ---- szintek ----

        private bool IsBorderPoint(DiagramNode node) =>
            node.ParentNodeId is not null && _model.Find(node.ElementId) is UmlPseudostate { IsConnectionPoint: true };

        private List<DiagramNode> ChildrenOf(ElementId? parent) =>
            _diagram.Nodes.Where(n => n.ParentNodeId == parent && !IsBorderPoint(n)).ToList();

        /// <summary>Egy szint elrendezése (előbb a benne álló összetett állapotoké); beállítja a gyerekek relatív helyét és a szülő méretét.</summary>
        private void Process(ElementId? parent)
        {
            var children = ChildrenOf(parent);
            foreach (var child in children)
                if (ChildrenOf(child.ElementId).Count > 0) Process(child.ElementId);

            if (children.Count == 0) return;

            // Régiónként külön csoport (ortogonális régiók egymás alatt); a gyökérszinten egyetlen csoport.
            var groups = parent is null
                ? new List<List<DiagramNode>> { children }
                : GroupByRegion(parent.Value, children);

            var header = parent is { } p && _model.Find(p) is UmlState state ? StateMachineGeometry.HeaderHeightOf(state) : 0f;
            var origin = parent is null ? Vector2.Zero : new Vector2(0, header);

            var layouts = groups.Select(group => LayoutGroup(group, parent)).ToList();
            var bandHeight = layouts.Max(l => l.Size.Y) + 2 * Padding;
            var width = layouts.Max(l => l.Size.X) + 2 * Padding;

            for (var i = 0; i < layouts.Count; i++)
            {
                var offset = origin + new Vector2(Padding, i * bandHeight + Padding);
                foreach (var (id, position) in layouts[i].Positions) _relative[id] = position + offset;
                foreach (var (id, points) in layouts[i].Points)
                {
                    _edgePoints[id] = points.Select(point => point + offset).ToList();
                    _edgeLevel[id] = parent ?? _root;
                }
            }

            if (parent is { } owner)
            {
                var current = _sizes[owner];
                _sizes[owner] = new Vector2(
                    Math.Max(Math.Max(current.X, StateMachineGeometry.StateSize.X * 1.5f), width),
                    Math.Max(StateMachineGeometry.StateSize.Y * 1.5f, header + bandHeight * layouts.Count));
            }
        }

        private List<List<DiagramNode>> GroupByRegion(ElementId parent, List<DiagramNode> children)
        {
            var regions = StateMachines.RegionsOf(_model, parent).Select(r => r.Id).ToList();
            var groups = regions.Select(_ => new List<DiagramNode>()).ToList();
            foreach (var child in children)
            {
                var owner = _model.Find(child.ElementId)?.OwnerId;
                var index = owner is { } id ? regions.IndexOf(id) : -1;
                groups[index < 0 ? 0 : index].Add(child);
            }
            return groups.Count == 0 ? new List<List<DiagramNode>> { children } : groups;
        }

        private sealed record GroupLayout(Vector2 Size, Dictionary<ElementId, Vector2> Positions, Dictionary<ElementId, List<Vector2>> Points);

        /// <summary>Egy csoport rétegzett elrendezése az origóhoz igazítva.</summary>
        private GroupLayout LayoutGroup(List<DiagramNode> group, ElementId? parent)
        {
            var ids = group.Select(n => n.ElementId).ToHashSet();
            var temp = new Diagram(_diagram.Id, _diagram.Name, _diagram.Kind);
            foreach (var node in group)
                temp.Nodes.Add(new DiagramNode(node.ElementId, Vector2.Zero, _sizes[node.ElementId]) { ZOrder = node.ZOrder });

            var direct = new HashSet<ElementId>();
            foreach (var edge in _diagram.Edges)
            {
                var source = Lift(edge.SourceNodeId, ids);
                var target = Lift(edge.TargetNodeId, ids);
                if (source is null || target is null || source == target) continue;
                temp.Edges.Add(new DiagramEdge(edge.ElementId, source.Value, target.Value));
                if (source == edge.SourceNodeId && target == edge.TargetNodeId) direct.Add(edge.ElementId);
            }

            var result = new LayeredLayout(_options).Compute(temp, _model);

            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var node in group)
            {
                if (!result.Positions.TryGetValue(node.ElementId, out var position)) position = Vector2.Zero;
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position + _sizes[node.ElementId]);
            }

            var positions = new Dictionary<ElementId, Vector2>();
            foreach (var node in group)
                positions[node.ElementId] = (result.Positions.TryGetValue(node.ElementId, out var p) ? p : Vector2.Zero) - min;

            var points = new Dictionary<ElementId, List<Vector2>>();
            foreach (var (id, list) in result.Waypoints)
                if (direct.Contains(id) && list.Count > 0) points[id] = list.Select(w => w - min).ToList();

            return new GroupLayout(max - min, positions, points);
        }

        /// <summary>A csomópont (vagy a legközelebbi őse), amely a megadott szint csomópontjai között van; különben null.</summary>
        private ElementId? Lift(ElementId id, HashSet<ElementId> level)
        {
            var current = id;
            for (var depth = 0; depth < 64; depth++)
            {
                if (level.Contains(current)) return current;
                if (!_nodes.TryGetValue(current, out var node) || node.ParentNodeId is not { } parent) return null;
                current = parent;
            }
            return null;
        }

        // ---- abszolút helyek ----

        private void Place(ElementId? parent, Vector2 origin, Dictionary<ElementId, Vector2> positions)
        {
            foreach (var child in ChildrenOf(parent))
            {
                var position = origin + (_relative.TryGetValue(child.ElementId, out var r) ? r : Vector2.Zero);
                positions[child.ElementId] = position;
                Place(child.ElementId, position, positions);
            }
        }

        private Vector2 AbsoluteOrigin(ElementId level, Dictionary<ElementId, Vector2> positions) =>
            positions.TryGetValue(level, out var p) ? p : Vector2.Zero;

        /// <summary>A be- és kilépési pontok az állapot határán: a belépők a bal, a kilépők a jobb oldalon, egyenletesen elosztva.</summary>
        private void PlaceBorderPoints(Dictionary<ElementId, Vector2> positions)
        {
            foreach (var group in _diagram.Nodes.Where(IsBorderPoint).GroupBy(n => n.ParentNodeId!.Value))
            {
                if (!positions.TryGetValue(group.Key, out var parentPosition)) continue;
                var parentSize = _sizes[group.Key];

                foreach (var side in group.GroupBy(n => _model.Find(n.ElementId) is UmlPseudostate { Kind: PseudostateKind.EntryPoint }))
                {
                    var points = side.ToList();
                    for (var i = 0; i < points.Count; i++)
                    {
                        var y = parentPosition.Y + parentSize.Y * (i + 1) / (points.Count + 1);
                        var x = side.Key ? parentPosition.X : parentPosition.X + parentSize.X;
                        positions[points[i].ElementId] = new Vector2(x, y) - points[i].Size / 2f;
                    }
                }
            }
        }
    }
}

/// <summary>A diagramtípushoz tartozó automatikus elrendezés.</summary>
public static class DiagramLayouts
{
    /// <summary>A diagramtípus elrendezése; a jegyzeteket külön kezeli (<see cref="NoteAwareLayout"/>).</summary>
    public static IDiagramLayout For(DiagramKind kind) =>
        new NoteAwareLayout(kind == DiagramKind.Activity ? new PinAwareLayout(new RegionAwareLayout(Plain(kind))) : Plain(kind));

    private static IDiagramLayout Plain(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => new StateMachineLayout(),
        DiagramKind.Activity => new ActivityLayout(),
        DiagramKind.Sequence => new SequenceLayout(),
        DiagramKind.UseCase => new UseCaseLayout(),
        _ => new LayeredLayout(),
    };
}
