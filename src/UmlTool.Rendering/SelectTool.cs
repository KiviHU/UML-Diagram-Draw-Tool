using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

public enum SelectState { Idle, Pressed, DragNodes, Resize, RubberBand, DragWaypoint, DragEdgeEnd, DragCorner, DragSegment, DragEdgeRow }

/// <summary>
/// A Select eszköz állapotgépe: kijelölés, húzás, átméretezés és keretes kijelölés. Nem függ a grafikától:
/// a vászon az egéreseményeket világkoordinátában adja át. Húzás közben csak előnézet készül
/// (a modell nem változik), a parancs az egérgomb felengedésekor jön létre, így egy húzás egy visszavonási lépés.
/// </summary>
public sealed class SelectTool
{
    public static readonly Vector2 MinNodeSize = new(40, 30);
    private const float DragThresholdPixels = 3f;

    private readonly Diagram _diagram;
    private readonly CommandStack _stack;
    private readonly Selection _selection;
    private readonly Viewport _viewport;

    private Vector2 _pressWorld;
    private HitResult _pressHit;
    private bool _additive;
    private bool _pressedWasSelected;
    private ResizeHandle _handle;
    private DiagramNode? _resizing;
    private Vector2 _delta;
    private Vector2 _previewPosition, _previewSize;
    private Vector2 _rubberCurrent;
    private DiagramEdge? _wpEdge;
    private List<Vector2>? _wpPoints;
    private int _wpIndex = -1;
    private bool _wpInserted;
    private DiagramEdge? _routeEdge;
    private EdgeAnchor? _routeSource, _routeTarget;
    private float? _routeBend;
    private int _routeEnd;
    private DiagramEdge? _bendEdge;
    private List<Vector2>? _bendRoute;
    private int _bendIndex = -1;
    private List<Vector2>? _bendCorners;
    private DiagramEdge? _movingEdge;
    private float _edgeDragY;

    /// <summary>Csomópontonkénti méretkorlát és átméretezhetőség (a jelölésrajzolótól); alapértelmezés: <see cref="MinNodeSize"/>, átméretezhető.</summary>
    public Func<DiagramNode, NodeSizing>? Sizing { get; set; }

    /// <summary>A csomópont találati területe (a jelölésrajzolótól); alapértelmezés a befoglaló téglalap.</summary>
    public Func<DiagramNode, Vector2, bool>? HitArea { get; set; }

    /// <summary>Az él vonala, ha a jelölés számolja (szekvenciadiagram); null: az általános vonal.</summary>
    public Func<DiagramEdge, List<Vector2>?>? RouteOf { get; set; }

    /// <summary>
    /// Az él áthelyezése a húzás végén (a szekvenciadiagramon az üzenet másik sorba húzása): az élt és az egér helyét kapja, és a
    /// parancsot adja vissza (null: nincs változás). Ha nincs megadva, az élet nem lehet húzni.
    /// </summary>
    public Func<DiagramEdge, Vector2, ICommand?>? MoveEdgeTo { get; set; }

    /// <summary>
    /// A kijelölt élekkel együtt törlendő további élek (például a szinkron hívás válasza): a kijelölt élek azonosítóit kapja.
    /// </summary>
    public Func<IReadOnlyCollection<ElementId>, IEnumerable<ElementId>>? RelatedEdges { get; set; }

    /// <summary>Hamis: az élek töréspontjai nem szerkeszthetők (nincsenek fogópontok, és a szakaszfelező húzása sem tör).</summary>
    public bool AllowWaypoints { get; set; } = true;

    /// <summary>
    /// Mozgatás után lefut: a kijelölt gyökércsomópontokat és az eltolást kapja, és egy kiegészítő parancsot adhat vissza
    /// (például az állapotgépben az áthelyezés másik összetett állapotba). A mozgatással egyetlen visszavonási lépés lesz.
    /// </summary>
    public Func<IReadOnlyList<DiagramNode>, Vector2, ICommand?>? AfterMove { get; set; }

    public SelectTool(Diagram diagram, CommandStack stack, Selection selection, Viewport viewport)
    {
        _diagram = diagram;
        _stack = stack;
        _selection = selection;
        _viewport = viewport;
    }

    public SelectState State { get; private set; } = SelectState.Idle;

    /// <summary>A keretes kijelölés téglalapja (világkoordináta), ha éppen aktív.</summary>
    public (Vector2 Min, Vector2 Max)? RubberBand => State == SelectState.RubberBand
        ? (Vector2.Min(_pressWorld, _rubberCurrent), Vector2.Max(_pressWorld, _rubberCurrent))
        : null;

    /// <summary>
    /// Az él töréspontjai húzás közben (előnézet); null, ha az élt nem húzzuk. A modell csak felengedéskor változik.
    /// </summary>
    public IReadOnlyList<Vector2>? PreviewWaypoints(DiagramEdge edge) =>
        State == SelectState.DragWaypoint && ReferenceEquals(edge, _wpEdge) ? _wpPoints : null;

    /// <summary>
    /// Az él rögzítési pontjai és törése húzás közben (előnézet); null, ha az élt nem húzzuk. A modell csak felengedéskor változik.
    /// </summary>
    public (EdgeAnchor? Source, EdgeAnchor? Target, float? Bend)? PreviewRoute(DiagramEdge edge) =>
        State == SelectState.DragEdgeEnd && ReferenceEquals(edge, _routeEdge)
            ? (_routeSource, _routeTarget, _routeBend)
            : null;

    /// <summary>
    /// Az él kézzel mozgatott sarkai húzás közben (előnézet): a húzott sarok vagy szakasz új sarokrendje, illetve a csomópontokkal együtt
    /// mozgatott él eltolt sarkai. Null, ha az él sarkait a húzás nem érinti (vagy még nem történt érvényes mozdulat).
    /// </summary>
    public IReadOnlyList<Vector2>? PreviewCorners(DiagramEdge edge)
    {
        if (State is SelectState.DragCorner or SelectState.DragSegment) return ReferenceEquals(edge, _bendEdge) ? _bendCorners : null;
        if (State == SelectState.DragNodes && edge.Corners.Count > 0 && MovesBothEnds(edge))
            return edge.Corners.Select(c => c + _delta).ToList();
        return null;
    }

    /// <summary>Átméretezés kísérő parancsa (az aktivitás pinjei követik az akciót).</summary>
    public Func<DiagramNode, Vector2, Vector2, ICommand?>? AfterResize { get; set; }

    /// <summary>Az áthelyezett él új magassága húzás közben (a vászon vezetővonalat rajzolhat); null, ha nem húzunk élt.</summary>
    public float? EdgeDragY => State == SelectState.DragEdgeRow ? _edgeDragY : null;

    /// <summary>A csomópont megjelenítendő helye és mérete húzás közben; ha nem érinti a húzás, a modell értékei.</summary>
    public (Vector2 Position, Vector2 Size) PreviewOf(DiagramNode node)
    {
        switch (State)
        {
            case SelectState.DragNodes when MovesWithSelection(node):
                return (node.Position + _delta, node.Size);
            case SelectState.Resize when ReferenceEquals(node, _resizing):
                return (_previewPosition, _previewSize);
            default:
                return (node.Position, node.Size);
        }
    }

    public void MouseDown(Vector2 world, bool additive = false)
    {
        Cancel();
        _pressWorld = world;
        _additive = additive;
        _delta = Vector2.Zero;
        _pressHit = HitTester.Hit(_diagram, world, 1f / _viewport.Scale, _selection.Nodes, ResizableOf, EdgeHandlesEnabled ? _selection.Edges : null, HitArea, RouteOf);
        State = SelectState.Pressed;

        switch (_pressHit.Kind)
        {
            case HitKind.Handle:
                _resizing = _diagram.Nodes.First(n => n.ElementId == _pressHit.Id);
                _handle = _pressHit.Handle;
                _previewPosition = _resizing.Position;
                _previewSize = _resizing.Size;
                break;

            case HitKind.Node:
                _pressedWasSelected = _selection.IsNodeSelected(_pressHit.Id!.Value);
                // Kijelöletlen elemre kattintva azonnal kijelöljük, hogy húzni lehessen; kijelölt elemnél a
                // kijelölés csak felengedéskor szűkül, hogy a többes kijelölés együtt mozgatható maradjon.
                if (!_pressedWasSelected)
                {
                    if (additive) _selection.ToggleNode(_pressHit.Id.Value);
                    else _selection.SelectNode(_pressHit.Id.Value);
                }
                break;

            case HitKind.Edge:
                if (additive) _selection.ToggleEdge(_pressHit.Id!.Value);
                else _selection.SelectEdge(_pressHit.Id!.Value);
                if (MoveEdgeTo is not null && !additive) _movingEdge = _diagram.Edges.FirstOrDefault(e => e.ElementId == _pressHit.Id);
                break;

            case HitKind.Waypoint or HitKind.SegmentMidpoint:
                BeginWaypointDrag();
                break;

            case HitKind.EdgeEnd:
                BeginRouteDrag();
                break;

            case HitKind.EdgeCorner or HitKind.EdgeSegment:
                BeginBendDrag();
                break;
        }
    }

    /// <summary>A rögzítési pont vagy a törés húzásának előkészítése (a modell még nem változik).</summary>
    private void BeginRouteDrag()
    {
        _routeEdge = _diagram.Edges.First(e => e.ElementId == _pressHit.Id);
        _routeEnd = _pressHit.Index;
        _routeSource = _routeEdge.SourceAnchor;
        _routeTarget = _routeEdge.TargetAnchor;
        _routeBend = _routeEdge.Bend;
    }

    /// <summary>Sarok- vagy szakaszhúzás előkészítése: az útvonal a húzás elején rögzül, minden egérmozdulat ebből számol (a modell még nem változik).</summary>
    private void BeginBendDrag()
    {
        _bendEdge = _diagram.Edges.First(e => e.ElementId == _pressHit.Id);
        _bendIndex = _pressHit.Index;
        _bendRoute = EdgeGeometry.Route(_bendEdge, _diagram);
        _bendCorners = null;
    }

    /// <summary>A törésponthúzás előkészítése: a szakaszfelezőből új töréspont lesz (a modell még nem változik).</summary>
    private void BeginWaypointDrag()
    {
        _wpEdge = _diagram.Edges.First(e => e.ElementId == _pressHit.Id);
        _wpPoints = _wpEdge.Waypoints.ToList();
        _wpIndex = _pressHit.Index;
        _wpInserted = _pressHit.Kind == HitKind.SegmentMidpoint;
        if (_wpInserted)
        {
            var route = EdgeGeometry.Route(_wpEdge, _diagram);
            _wpPoints.Insert(_wpIndex, (route[_wpIndex] + route[_wpIndex + 1]) / 2f);
        }
    }

    /// <summary>
    /// Dupla kattintás egy töréspontra: törli azt. Null, ha a pont közelében nincs a kijelölt élnek töréspontja.
    /// </summary>
    /// <summary>
    /// Dupla kattintás a kijelölt derékszögű él sarkára vagy szakaszfogójára: visszaáll az automatikus útvonal. Null, ha nincs ott fogó,
    /// vagy az él útvonala amúgy is automatikus.
    /// </summary>
    public ICommand? ResetCornersAt(Vector2 world)
    {
        var hit = HitTester.Hit(_diagram, world, 1f / _viewport.Scale, _selection.Nodes, ResizableOf, EdgeHandlesEnabled ? _selection.Edges : null, HitArea, RouteOf);
        if (hit.Kind is not (HitKind.EdgeCorner or HitKind.EdgeSegment)) return null;

        var edge = _diagram.Edges.First(e => e.ElementId == hit.Id);
        return edge.Corners.Count == 0 ? null : new SetEdgeCornersCommand(edge, Array.Empty<Vector2>(), "Automatikus útvonal");
    }

    public ICommand? RemoveWaypointAt(Vector2 world)
    {
        var hit = HitTester.Hit(_diagram, world, 1f / _viewport.Scale, _selection.Nodes, ResizableOf, EdgeHandlesEnabled ? _selection.Edges : null, HitArea, RouteOf);
        if (hit.Kind != HitKind.Waypoint) return null;

        var edge = _diagram.Edges.First(e => e.ElementId == hit.Id);
        var points = edge.Waypoints.ToList();
        points.RemoveAt(hit.Index);
        return new SetWaypointsCommand(edge, points, "Töréspont törlése");
    }

    public void MouseMove(Vector2 world)
    {
        if (State == SelectState.Idle) return;

        if (State == SelectState.Pressed)
        {
            if (Vector2.Distance(world, _pressWorld) * _viewport.Scale < DragThresholdPixels) return;

            State = _pressHit.Kind switch
            {
                HitKind.Handle => SelectState.Resize,
                HitKind.Node when _selection.IsNodeSelected(_pressHit.Id!.Value) => SelectState.DragNodes,
                HitKind.Waypoint or HitKind.SegmentMidpoint => SelectState.DragWaypoint,
                HitKind.EdgeEnd => SelectState.DragEdgeEnd,
                HitKind.EdgeCorner => SelectState.DragCorner,
                HitKind.EdgeSegment => SelectState.DragSegment,
                HitKind.Edge when _movingEdge is not null => SelectState.DragEdgeRow,
                HitKind.None => SelectState.RubberBand,
                _ => SelectState.Idle, // magát az élt nem húzzuk, csak a töréspontjait
            };
            if (State == SelectState.Idle) return;
        }

        switch (State)
        {
            case SelectState.DragNodes:
                _delta = SnapDelta(world - _pressWorld);
                break;
            case SelectState.Resize:
                var snappedDelta = world - _pressWorld;
                (_previewPosition, _previewSize) = ResizeRect(_resizing!.Position, _resizing.Size, _handle, snappedDelta, snap: true,
                    minSize: (Sizing?.Invoke(_resizing) ?? NodeSizing.Default).Min);
                break;
            case SelectState.RubberBand:
                _rubberCurrent = world;
                break;
            case SelectState.DragWaypoint:
                _wpPoints![_wpIndex] = Viewport.SnapToGrid(world);
                break;
            case SelectState.DragEdgeEnd:
                var endNodeId = _routeEnd == 0 ? _routeEdge!.SourceNodeId : _routeEdge!.TargetNodeId;
                if (_diagram.Nodes.FirstOrDefault(n => n.ElementId == endNodeId) is { } endNode
                    && EdgeRouter.NearestPort(endNode, world, centerOnly: _diagram.IsCenterOnly(endNode)) is { } port)
                {
                    if (_routeEnd == 0) _routeSource = port; else _routeTarget = port;
                }
                break;
            case SelectState.DragCorner:
                // Érvénytelen helyen (a végszakasz a dobozba fordulna) az utolsó érvényes alak marad.
                if (EdgeBends.MoveCorner(_bendRoute!, _bendIndex, Viewport.SnapToGrid(world)) is { } moved) _bendCorners = moved;
                break;
            case SelectState.DragSegment:
                var snapped = Viewport.SnapToGrid(world);
                var horizontal = EdgeBends.IsHorizontal(_bendRoute![_bendIndex], _bendRoute[_bendIndex + 1]);
                if (EdgeBends.MoveSegment(_bendRoute, _bendIndex, horizontal ? snapped.Y : snapped.X) is { } shifted) _bendCorners = shifted;
                break;
            case SelectState.DragEdgeRow:
                _edgeDragY = world.Y;
                break;
        }
    }

    public void MouseUp(Vector2 world)
    {
        MouseMove(world);

        switch (State)
        {
            case SelectState.Pressed:
                // Húzás nélküli kattintás.
                if (_pressHit.Kind == HitKind.None && !_additive) _selection.Clear();
                else if (_pressHit.Kind == HitKind.Node && _pressedWasSelected)
                {
                    if (_additive) _selection.ToggleNode(_pressHit.Id!.Value);
                    else _selection.SelectNode(_pressHit.Id!.Value);
                }
                break;

            case SelectState.DragNodes:
                if (_delta != Vector2.Zero)
                {
                    // A kijelölt csomópontokkal együtt mozognak a bennük álló (ParentNodeId) csomópontok is.
                    var moving = _diagram.Nodes.Where(MovesWithSelection).ToList();
                    var roots = _diagram.Nodes.Where(n => _selection.IsNodeSelected(n.ElementId) && !HasSelectedAncestor(n)).ToList();
                    var move = new MoveNodesCommand(moving, _delta);
                    var commands = new List<ICommand> { move };
                    // A kézzel mozgatott sarkok a két végükkel együtt mozgó éleken együtt mozdulnak a dobozokkal.
                    foreach (var edge in _diagram.Edges.Where(e => e.Corners.Count > 0 && MovesBothEnds(e)))
                        commands.Add(new SetEdgeCornersCommand(edge, edge.Corners.Select(c => c + _delta), move.Name));
                    if (AfterMove?.Invoke(roots, _delta) is { } extra) commands.Add(extra);
                    _stack.Execute(commands.Count == 1 ? move : new CompositeCommand(move.Name, commands));
                }
                break;

            case SelectState.Resize:
                if (_previewPosition != _resizing!.Position || _previewSize != _resizing.Size)
                {
                    // A kísérő parancs a régi méretből számol, ezért az átméretezés előtt készül el, de utána fut.
                    var follow = AfterResize?.Invoke(_resizing, _previewPosition, _previewSize);
                    var resize = new ResizeNodeCommand(_resizing, _previewPosition, _previewSize);
                    _stack.Execute(follow is null ? resize : new CompositeCommand(resize.Name, new ICommand[] { resize, follow }));
                }
                break;

            case SelectState.RubberBand:
                var hits = HitTester.NodesInRect(_diagram, _pressWorld, _rubberCurrent).Select(n => n.ElementId);
                _selection.SelectNodes(hits, _additive);
                break;

            case SelectState.DragEdgeRow:
                if (MoveEdgeTo?.Invoke(_movingEdge!, world) is { } moveCommand) _stack.Execute(moveCommand);
                break;

            case SelectState.DragEdgeEnd:
                if (_routeSource != _routeEdge!.SourceAnchor || _routeTarget != _routeEdge.TargetAnchor || _routeBend != _routeEdge.Bend)
                    _stack.Execute(new SetEdgeRouteCommand(_routeEdge, _routeSource, _routeTarget, _routeBend, "Él rögzítési pontja"));
                break;

            case SelectState.DragCorner or SelectState.DragSegment:
                // A változatlan alak (például a rácshoz igazítás után ugyanoda érkezett húzás) nem parancs.
                var original = _bendEdge!.Corners.Count > 0 ? _bendEdge.Corners : _bendRoute!.Skip(1).Take(_bendRoute.Count - 2).ToList();
                if (_bendCorners is not null && !_bendCorners.SequenceEqual(original))
                    _stack.Execute(new SetEdgeCornersCommand(_bendEdge, _bendCorners,
                        State == SelectState.DragCorner ? "Él sarkának mozgatása" : "Él szakaszának mozgatása"));
                break;

            case SelectState.DragWaypoint:
                // Szakaszfelezőből húzott új pont akkor is új töréspont, ha éppen a helyén engedtük el; a változatlan nem parancs.
                if (_wpInserted || !_wpPoints!.SequenceEqual(_wpEdge!.Waypoints))
                    _stack.Execute(new SetWaypointsCommand(_wpEdge!, _wpPoints!, _wpInserted ? "Töréspont felvétele" : "Töréspont mozgatása"));
                break;
        }

        Reset();
    }

    /// <summary>Esc: a félbehagyott húzás eldobása, a modell érintetlen marad.</summary>
    public void Cancel() => Reset();

    /// <summary>Del: törlés a diagramról; Shift+Del: törlés a modellből is. Null, ha nincs mit törölni.</summary>
    public ICommand? DeleteSelected(UmlModel model, bool fromModel)
    {
        if (_selection.IsEmpty) return null;

        // A kapcsolt élek (például a szinkron hívás válasza) a kijelöltekkel együtt törlődnek.
        var edgeIds = _selection.Edges.ToList();
        if (RelatedEdges?.Invoke(edgeIds) is { } related)
            edgeIds = edgeIds.Concat(related).Distinct().ToList();

        if (!fromModel)
            return new RemoveFromDiagramCommand(_diagram, _selection.Nodes.ToList(), edgeIds);

        // Előbb az élek, utána a csomópontok: az osztály törlése a rá csatlakozó kapcsolatokat is viszi,
        // így a kapcsolat külön törlése már nem találná meg az elemet.
        var commands = new List<ICommand>();
        commands.AddRange(edgeIds.Select(id => new DeleteFromModelCommand(model, id)));
        // Az összetett állapot törlése a benne állókat is viszi, ezért azok külön parancsot nem kapnak.
        commands.AddRange(_selection.Nodes
            .Where(id => _diagram.Nodes.FirstOrDefault(n => n.ElementId == id) is not { } node || !HasSelectedAncestor(node))
            .Select(id => new DeleteFromModelCommand(model, id)));
        return new CompositeCommand("Törlés a modellből", commands);
    }

    // ---- segédek ----

    /// <summary>A kijelölt él fogópontjai kezelhetők: szabad töréspontok, vagy derékszögű diagramon a végpont- és törésfogók.</summary>
    private bool EdgeHandlesEnabled => AllowWaypoints || EdgeGeometry.IsOrthogonal(_diagram);

    /// <summary>Igaz, ha az él mindkét végén álló csomópont mozog a húzott kijelöléssel.</summary>
    private bool MovesBothEnds(DiagramEdge edge) =>
        _diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.SourceNodeId) is { } source && MovesWithSelection(source)
        && _diagram.Nodes.FirstOrDefault(n => n.ElementId == edge.TargetNodeId) is { } target && MovesWithSelection(target);

    private bool ResizableOf(DiagramNode node) => (Sizing?.Invoke(node) ?? NodeSizing.Default).Resizable;

    /// <summary>Igaz, ha a csomópont vagy valamelyik őse ki van jelölve: ilyenkor húzás közben vele mozog.</summary>
    private bool MovesWithSelection(DiagramNode node) =>
        _selection.IsNodeSelected(node.ElementId) || HasSelectedAncestor(node);

    private bool HasSelectedAncestor(DiagramNode node)
    {
        var current = node;
        for (var depth = 0; depth < 64 && current.ParentNodeId is { } parentId; depth++)
        {
            if (_selection.IsNodeSelected(parentId)) return true;
            current = _diagram.Nodes.FirstOrDefault(n => n.ElementId == parentId);
            if (current is null) return false;
        }
        return false;
    }

    private void Reset()
    {
        State = SelectState.Idle;
        _wpEdge = null;
        _wpPoints = null;
        _wpIndex = -1;
        _wpInserted = false;
        _routeEdge = null;
        _routeSource = _routeTarget = null;
        _routeBend = null;
        _routeEnd = 0;
        _bendEdge = null;
        _bendRoute = null;
        _bendIndex = -1;
        _bendCorners = null;
        _movingEdge = null;
        _resizing = null;
        _delta = Vector2.Zero;
        _handle = ResizeHandle.None;
    }

    /// <summary>A húzás úgy igazodik a rácshoz, hogy a megfogott csomópont bal felső sarka rácspontra essen.</summary>
    private Vector2 SnapDelta(Vector2 delta)
    {
        var anchor = _pressHit.Kind == HitKind.Node
            ? _diagram.Nodes.First(n => n.ElementId == _pressHit.Id).Position
            : Vector2.Zero;
        return Viewport.SnapToGrid(anchor + delta) - anchor;
    }

    /// <summary>Az új téglalap egy fogópont húzása után: az ellenkező oldal marad a helyén, a méret legalább MinNodeSize.</summary>
    public static (Vector2 Position, Vector2 Size) ResizeRect(
        Vector2 position, Vector2 size, ResizeHandle handle, Vector2 delta, bool snap = false, Vector2? minSize = null)
    {
        var minimum = minSize ?? MinNodeSize;
        var min = position;
        var max = position + size;

        var left = handle is ResizeHandle.TopLeft or ResizeHandle.Left or ResizeHandle.BottomLeft;
        var right = handle is ResizeHandle.TopRight or ResizeHandle.Right or ResizeHandle.BottomRight;
        var top = handle is ResizeHandle.TopLeft or ResizeHandle.Top or ResizeHandle.TopRight;
        var bottom = handle is ResizeHandle.BottomLeft or ResizeHandle.Bottom or ResizeHandle.BottomRight;

        if (left) min.X += delta.X;
        if (right) max.X += delta.X;
        if (top) min.Y += delta.Y;
        if (bottom) max.Y += delta.Y;

        if (snap)
        {
            if (left) min.X = Viewport.SnapToGrid(min).X;
            if (right) max.X = Viewport.SnapToGrid(max).X;
            if (top) min.Y = Viewport.SnapToGrid(min).Y;
            if (bottom) max.Y = Viewport.SnapToGrid(max).Y;
        }

        // A minimum a mozgó oldalt tartja vissza, a rögzített oldal marad.
        if (max.X - min.X < minimum.X)
        {
            if (left) min.X = max.X - minimum.X; else max.X = min.X + minimum.X;
        }
        if (max.Y - min.Y < minimum.Y)
        {
            if (top) min.Y = max.Y - minimum.Y; else max.Y = min.Y + minimum.Y;
        }

        return (min, max - min);
    }
}
