using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

/// <summary>Elem felvétele a szemantikus modellbe (diagramra helyezés nélkül).</summary>
public sealed class AddElementCommand : ICommand
{
    private readonly UmlModel _model;
    private readonly UmlElement _element;

    public AddElementCommand(UmlModel model, UmlElement element, string name = "Elem létrehozása")
    {
        _model = model;
        _element = element;
        Name = name;
    }

    public string Name { get; }
    public void Execute() => _model.Add(_element);
    public void Undo() => _model.Remove(_element.Id);
}

/// <summary>Meglévő elem megjelenítése egy diagramon.</summary>
public sealed class AddNodeCommand : ICommand
{
    private readonly Diagram _diagram;
    private readonly DiagramNode _node;

    public AddNodeCommand(Diagram diagram, DiagramNode node, string name = "Elem elhelyezése")
    {
        _diagram = diagram;
        _node = node;
        Name = name;
    }

    public string Name { get; }
    public void Execute() => _diagram.Nodes.Add(_node);
    public void Undo() => _diagram.Nodes.Remove(_node);
}

public sealed class AddEdgeCommand : ICommand
{
    private readonly Diagram _diagram;
    private readonly DiagramEdge _edge;

    public AddEdgeCommand(Diagram diagram, DiagramEdge edge, string name = "Kapcsolat rajzolása")
    {
        _diagram = diagram;
        _edge = edge;
        Name = name;
    }

    public string Name { get; }
    public void Execute() => _diagram.Edges.Add(_edge);
    public void Undo() => _diagram.Edges.Remove(_edge);
}

/// <summary>Csomópontok eltolása. Egy húzás egy parancs: az egérgomb felengedésekor jön létre.</summary>
public sealed class MoveNodesCommand : ICommand
{
    private readonly List<(DiagramNode Node, Vector2 Old, Vector2 New)> _moves;

    public MoveNodesCommand(IEnumerable<DiagramNode> nodes, Vector2 delta, string name = "Mozgatás")
    {
        _moves = nodes.Select(n => (n, n.Position, n.Position + delta)).ToList();
        Name = name;
    }

    public string Name { get; }

    public void Execute()
    {
        foreach (var (node, _, target) in _moves) node.Position = target;
    }

    public void Undo()
    {
        foreach (var (node, old, _) in _moves) node.Position = old;
    }
}

/// <summary>Átméretezés: a bal felső sarok is változhat (pl. a bal oldali fogantyú húzásakor).</summary>
public sealed class ResizeNodeCommand : ICommand
{
    private readonly DiagramNode _node;
    private readonly Vector2 _oldPosition, _oldSize, _newPosition, _newSize;

    public ResizeNodeCommand(DiagramNode node, Vector2 newPosition, Vector2 newSize, string name = "Átméretezés")
    {
        _node = node;
        _oldPosition = node.Position;
        _oldSize = node.Size;
        _newPosition = newPosition;
        _newSize = newSize;
        Name = name;
    }

    public string Name { get; }

    public void Execute()
    {
        _node.Position = _newPosition;
        _node.Size = _newSize;
    }

    public void Undo()
    {
        _node.Position = _oldPosition;
        _node.Size = _oldSize;
    }
}

/// <summary>Egyetlen érték átírása (név, láthatóság, multiplicitás…). A régi értéket létrehozáskor rögzíti.</summary>
public sealed class SetValueCommand<T> : ICommand
{
    private readonly Action<T> _apply;
    private readonly T _old;
    private readonly T _new;

    public SetValueCommand(string name, T oldValue, T newValue, Action<T> apply)
    {
        Name = name;
        _old = oldValue;
        _new = newValue;
        _apply = apply;
    }

    public string Name { get; }
    public void Execute() => _apply(_new);
    public void Undo() => _apply(_old);
}

/// <summary>Elem beszúrása egy listába (tulajdonság vagy művelet felvétele egy osztályba).</summary>
public sealed class InsertItemCommand<T> : ICommand
{
    private readonly List<T> _list;
    private readonly T _item;
    private readonly int _index;

    public InsertItemCommand(string name, List<T> list, T item, int? index = null)
    {
        Name = name;
        _list = list;
        _item = item;
        _index = index ?? list.Count;
    }

    public string Name { get; }
    public void Execute() => _list.Insert(_index, _item);
    public void Undo() => _list.RemoveAt(_index);
}

/// <summary>Elem eltávolítása egy listából; az eredeti helyére állítja vissza.</summary>
public sealed class RemoveItemCommand<T> : ICommand
{
    private readonly List<T> _list;
    private readonly T _item;
    private int _index = -1;

    public RemoveItemCommand(string name, List<T> list, T item)
    {
        Name = name;
        _list = list;
        _item = item;
    }

    public string Name { get; }

    public void Execute()
    {
        _index = _list.IndexOf(_item);
        if (_index < 0) throw new InvalidOperationException("Az elem nincs a listában.");
        _list.RemoveAt(_index);
    }

    public void Undo() => _list.Insert(_index, _item);
}

/// <summary>Elemek törlése csak a diagramról: a modellben megmaradnak, a rájuk csatlakozó élekkel együtt tűnnek el.</summary>
public sealed class RemoveFromDiagramCommand : ICommand
{
    private readonly Diagram _diagram;
    private readonly HashSet<ElementId> _nodeIds;
    private readonly HashSet<ElementId> _edgeIds;
    private DiagramRemoval? _removed;

    public RemoveFromDiagramCommand(Diagram diagram, IEnumerable<ElementId> nodeIds, IEnumerable<ElementId>? edgeIds = null,
        string name = "Törlés a diagramról")
    {
        _diagram = diagram;
        _nodeIds = nodeIds.ToHashSet();
        // Az összetett állapot törlése a benne álló csomópontokat is viszi (a ParentNodeId alapján).
        foreach (var id in _nodeIds.ToList())
            foreach (var descendant in StateMachineGeometry.Descendants(diagram, id)) _nodeIds.Add(descendant.ElementId);
        _edgeIds = edgeIds?.ToHashSet() ?? new HashSet<ElementId>();
        Name = name;
    }

    public string Name { get; }
    public void Execute() => _removed = DiagramRemoval.Remove(_diagram, _nodeIds, _edgeIds);
    public void Undo() => _removed!.Restore();
}

/// <summary>
/// Törlés a modellből: az elem, a rá hivatkozó kapcsolatok, és minden diagramon a megjelenésük
/// (csomópontok, élek) eltűnik. A visszavonás mindent az eredeti helyére állít.
/// </summary>
public sealed class DeleteFromModelCommand : ICommand
{
    private readonly UmlModel _model;
    private readonly ElementId _elementId;
    private List<UmlElement> _removedElements = new();
    private List<DiagramRemoval> _removedFromDiagrams = new();
    private List<UmlUseCase> _releasedUseCases = new();

    public DeleteFromModelCommand(UmlModel model, ElementId elementId, string name = "Törlés a modellből")
    {
        _model = model;
        _elementId = elementId;
        Name = name;
    }

    public string Name { get; }

    public void Execute()
    {
        if (_model.Find(_elementId) is null)
            throw new InvalidOperationException("Az elem nincs a modellben.");

        var ids = new HashSet<ElementId> { _elementId };

        // Az állapotgép elemei (régiók, benne álló állapotok és pszeudoállapotok) és a szekvencia elemei (életvonalak, üzenetek,
        // fragmensek, operandusok) a tulajdonosukkal együtt mennek.
        bool grew;
        do
        {
            grew = false;
            foreach (var owned in _model.Elements)
                if ((StateMachines.IsStateMachineElement(owned) || Sequences.IsSequenceElement(owned)) && owned.OwnerId is { } ownerId && ids.Contains(ownerId) && ids.Add(owned.Id))
                    grew = true;
        } while (grew);

        // Az akció pinjei és expansion csomópontjai az akcióval együtt mennek.
        foreach (var node in _model.Diagrams.SelectMany(d => d.Nodes))
            if (node.ParentNodeId is { } host && ids.Contains(host) && _model.Find(node.ElementId) is UmlActivityNode { IsPin: true })
                ids.Add(node.ElementId);

        foreach (var relationship in _model.Elements.OfType<UmlRelationship>())
            if (relationship.Ends.Any(ids.Contains)) ids.Add(relationship.Id);

        // A törölt rendszerhatár használati esetei megmaradnak, csak kikerülnek a keretből.
        _releasedUseCases = _model.Elements.OfType<UmlUseCase>().Where(u => u.SubjectId is { } s && ids.Contains(s)).ToList();
        _releasedSubjects = _releasedUseCases.Select(u => u.SubjectId).ToList();
        foreach (var useCase in _releasedUseCases) useCase.SubjectId = null;

        _removedElements = ids.Select(id => _model.Find(id)!).ToList();
        _removedFromDiagrams = _model.Diagrams
            .Select(d => DiagramRemoval.Remove(d, ids, ids))
            .ToList();
        foreach (var removed in _removedElements) _model.Remove(removed.Id);
    }

    public void Undo()
    {
        foreach (var element in _removedElements) _model.Add(element);
        foreach (var removal in _removedFromDiagrams) removal.Restore();
        for (var i = 0; i < _releasedUseCases.Count; i++) _releasedUseCases[i].SubjectId = _releasedSubjects[i];
    }

    private List<ElementId?> _releasedSubjects = new();
}

/// <summary>Egy diagramból kivett csomópontok és élek, az eredeti indexükkel a pontos visszaállításhoz.</summary>
internal sealed class DiagramRemoval
{
    private readonly Diagram _diagram;
    private readonly List<(int Index, DiagramNode Node)> _nodes = new();
    private readonly List<(int Index, DiagramEdge Edge)> _edges = new();

    private DiagramRemoval(Diagram diagram) => _diagram = diagram;

    /// <summary>Kiveszi a megadott csomópontokat, a megadott éleket, és minden olyan élt, amely kivett csomópontra csatlakozott.</summary>
    public static DiagramRemoval Remove(Diagram diagram, ISet<ElementId> nodeIds, ISet<ElementId> edgeIds)
    {
        var removal = new DiagramRemoval(diagram);

        for (var i = 0; i < diagram.Edges.Count; i++)
        {
            var edge = diagram.Edges[i];
            if (edgeIds.Contains(edge.ElementId) || nodeIds.Contains(edge.SourceNodeId) || nodeIds.Contains(edge.TargetNodeId))
                removal._edges.Add((i, edge));
        }
        for (var i = 0; i < diagram.Nodes.Count; i++)
            if (nodeIds.Contains(diagram.Nodes[i].ElementId)) removal._nodes.Add((i, diagram.Nodes[i]));

        // Hátulról törlünk, hogy az előbbi indexek ne csússzanak el.
        for (var i = removal._edges.Count - 1; i >= 0; i--) diagram.Edges.RemoveAt(removal._edges[i].Index);
        for (var i = removal._nodes.Count - 1; i >= 0; i--) diagram.Nodes.RemoveAt(removal._nodes[i].Index);
        return removal;
    }

    public void Restore()
    {
        // Előrefelé szúrunk vissza: a növekvő indexek így az eredeti sorrendet adják.
        foreach (var (index, node) in _nodes) _diagram.Nodes.Insert(index, node);
        foreach (var (index, edge) in _edges) _diagram.Edges.Insert(index, edge);
    }
}

/// <summary>
/// Automatikus elrendezés alkalmazása egyetlen visszavonási lépésként: a csomópontok új helye és az élek új töréspontjai.
/// A régi állapotot a létrehozáskor rögzíti.
/// </summary>
public sealed class ApplyLayoutCommand : ICommand
{
    private readonly Diagram _diagram;
    private readonly Dictionary<ElementId, Vector2> _newPositions;
    private readonly Dictionary<ElementId, List<Vector2>> _newWaypoints;
    private readonly Dictionary<ElementId, Vector2> _oldPositions = new();
    private readonly Dictionary<ElementId, List<Vector2>> _oldWaypoints = new();
    private readonly Dictionary<ElementId, List<Vector2>> _oldCorners = new();
    private readonly Dictionary<ElementId, Vector2>? _newSizes;
    private readonly Dictionary<ElementId, Vector2> _oldSizes = new();

    public ApplyLayoutCommand(Diagram diagram, IReadOnlyDictionary<ElementId, Vector2> positions,
        IReadOnlyDictionary<ElementId, IReadOnlyList<Vector2>> waypoints, string name = "Automatikus elrendezés",
        IReadOnlyDictionary<ElementId, Vector2>? sizes = null)
    {
        _diagram = diagram;
        Name = name;
        _newSizes = sizes?.ToDictionary(p => p.Key, p => p.Value);
        foreach (var node in diagram.Nodes) _oldSizes[node.ElementId] = node.Size;
        _newPositions = positions.ToDictionary(p => p.Key, p => p.Value);
        _newWaypoints = waypoints.ToDictionary(p => p.Key, p => p.Value.ToList());

        foreach (var node in diagram.Nodes) _oldPositions[node.ElementId] = node.Position;
        foreach (var edge in diagram.Edges)
        {
            _oldWaypoints[edge.ElementId] = edge.Waypoints.ToList();
            _oldCorners[edge.ElementId] = edge.Corners.ToList();
        }
    }

    public string Name { get; }

    public void Execute()
    {
        Set(_newPositions, _newWaypoints, _newSizes);
        // Az új elrendezés új útvonalakat ad: a kézzel mozgatott sarkok az előző helyekhez készültek.
        foreach (var edge in _diagram.Edges) edge.Corners.Clear();
    }

    public void Undo()
    {
        Set(_oldPositions, _oldWaypoints, _newSizes is null ? null : _oldSizes);
        foreach (var edge in _diagram.Edges)
        {
            edge.Corners.Clear();
            if (_oldCorners.TryGetValue(edge.ElementId, out var corners)) edge.Corners.AddRange(corners);
        }
    }

    private void Set(Dictionary<ElementId, Vector2> positions, Dictionary<ElementId, List<Vector2>> waypoints,
        Dictionary<ElementId, Vector2>? sizes)
    {
        foreach (var node in _diagram.Nodes)
        {
            if (positions.TryGetValue(node.ElementId, out var position)) node.Position = position;
            if (sizes is not null && sizes.TryGetValue(node.ElementId, out var size)) node.Size = size;
        }

        foreach (var edge in _diagram.Edges)
        {
            if (!waypoints.TryGetValue(edge.ElementId, out var points)) continue;
            edge.Waypoints.Clear();
            edge.Waypoints.AddRange(points);
        }
    }
}

/// <summary>Egy él rögzítési pontjainak és törésének beállítása: egy visszavonási lépés.</summary>
public sealed class SetEdgeRouteCommand : ICommand
{
    private readonly DiagramEdge _edge;
    private readonly (EdgeAnchor? Source, EdgeAnchor? Target, float? Bend) _old;
    private readonly (EdgeAnchor? Source, EdgeAnchor? Target, float? Bend) _new;
    private readonly List<Vector2> _oldCorners;

    /// <summary>A rögzítési pont vagy a törés megváltoztatása a kézzel mozgatott sarkokat elveti: azok a régi végekhez készültek.</summary>
    public SetEdgeRouteCommand(DiagramEdge edge, EdgeAnchor? source, EdgeAnchor? target, float? bend, string name = "Él útvonala")
    {
        _edge = edge;
        _oldCorners = edge.Corners.ToList();
        _old = (edge.SourceAnchor, edge.TargetAnchor, edge.Bend);
        _new = (source, target, bend);
        Name = name;
    }

    public string Name { get; }

    public void Execute()
    {
        Set(_new);
        _edge.Corners.Clear();
    }

    public void Undo()
    {
        Set(_old);
        _edge.Corners.Clear();
        _edge.Corners.AddRange(_oldCorners);
    }

    private void Set((EdgeAnchor? Source, EdgeAnchor? Target, float? Bend) value)
    {
        _edge.SourceAnchor = value.Source;
        _edge.TargetAnchor = value.Target;
        _edge.Bend = value.Bend;
    }
}

/// <summary>
/// Az él kézzel mozgatott sarkainak cseréje (sarok vagy szakasz húzása, az automatikus útvonalra visszaállítás): egy visszavonási lépés.
/// Üres lista: automatikus útvonal.
/// </summary>
public sealed class SetEdgeCornersCommand : ICommand
{
    private readonly DiagramEdge _edge;
    private readonly List<Vector2> _old;
    private readonly List<Vector2> _new;

    public SetEdgeCornersCommand(DiagramEdge edge, IEnumerable<Vector2> corners, string name = "Él sarkai")
    {
        _edge = edge;
        _old = edge.Corners.ToList();
        _new = corners.ToList();
        Name = name;
    }

    public string Name { get; }

    public void Execute() => Set(_new);

    public void Undo() => Set(_old);

    private void Set(List<Vector2> corners)
    {
        _edge.Corners.Clear();
        _edge.Corners.AddRange(corners);
    }
}

/// <summary>Egy él töréspontjainak cseréje (hozzáadás, mozgatás, törlés): egy visszavonási lépés. A régi pontokat létrehozáskor rögzíti.</summary>
public sealed class SetWaypointsCommand : ICommand
{
    private readonly DiagramEdge _edge;
    private readonly List<Vector2> _old;
    private readonly List<Vector2> _new;

    public SetWaypointsCommand(DiagramEdge edge, IEnumerable<Vector2> newPoints, string name = "Töréspont")
    {
        _edge = edge;
        _old = edge.Waypoints.ToList();
        _new = newPoints.ToList();
        Name = name;
    }

    public string Name { get; }

    public void Execute() => Set(_new);

    public void Undo() => Set(_old);

    private void Set(List<Vector2> points)
    {
        _edge.Waypoints.Clear();
        _edge.Waypoints.AddRange(points);
    }
}
