using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>A kijelölt csomópontok és élek (a diagramon belüli azonosítóik alapján).</summary>
public sealed class Selection
{
    private readonly HashSet<ElementId> _nodes = new();
    private readonly HashSet<ElementId> _edges = new();

    public event Action? Changed;

    public IReadOnlyCollection<ElementId> Nodes => _nodes;
    public IReadOnlyCollection<ElementId> Edges => _edges;
    public bool IsEmpty => _nodes.Count == 0 && _edges.Count == 0;

    public bool IsNodeSelected(ElementId id) => _nodes.Contains(id);
    public bool IsEdgeSelected(ElementId id) => _edges.Contains(id);

    public void Clear()
    {
        if (IsEmpty) return;
        _nodes.Clear();
        _edges.Clear();
        Changed?.Invoke();
    }

    public void SelectNode(ElementId id)
    {
        _nodes.Clear();
        _edges.Clear();
        _nodes.Add(id);
        Changed?.Invoke();
    }

    public void SelectEdge(ElementId id)
    {
        _nodes.Clear();
        _edges.Clear();
        _edges.Add(id);
        Changed?.Invoke();
    }

    public void ToggleNode(ElementId id)
    {
        if (!_nodes.Remove(id)) _nodes.Add(id);
        Changed?.Invoke();
    }

    public void ToggleEdge(ElementId id)
    {
        if (!_edges.Remove(id)) _edges.Add(id);
        Changed?.Invoke();
    }

    /// <summary>Keretes kijelölés: additív módban a meglévő kijelölés megmarad.</summary>
    public void SelectNodes(IEnumerable<ElementId> ids, bool additive)
    {
        if (!additive)
        {
            _nodes.Clear();
            _edges.Clear();
        }
        foreach (var id in ids) _nodes.Add(id);
        Changed?.Invoke();
    }

    /// <summary>Törlés után: eltávolítja a már nem létező elemeket a kijelölésből.</summary>
    public void Prune(Diagram diagram)
    {
        var removed = _nodes.RemoveWhere(id => diagram.Nodes.All(n => n.ElementId != id))
                    + _edges.RemoveWhere(id => diagram.Edges.All(e => e.ElementId != id));
        if (removed > 0) Changed?.Invoke();
    }
}
