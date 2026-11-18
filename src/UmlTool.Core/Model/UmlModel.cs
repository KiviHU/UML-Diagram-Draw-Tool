namespace UmlTool.Core.Model;

public enum DiagramKind { Class, StateMachine, Activity, Sequence, UseCase }

/// <summary>Szemantikus elem. A C szál bővíti az osztálydiagram-, állapotgép-, aktivitás- és szekvenciaelemekkel.</summary>
public abstract class UmlElement
{
    protected UmlElement(ElementId id) => Id = id;

    public ElementId Id { get; }
    public string? Name { get; set; }

    public ElementId? OwnerId { get; set; }
}

/// <summary>A modell gyökere: indexelt elemtár a gyors kereséshez.</summary>
public sealed class UmlModel
{
    private readonly Dictionary<ElementId, UmlElement> _elements = new();

    public string? Name { get; set; }
    /// <summary>A modell azonosítója; XMI importnál az eredeti xmi:id, hogy az export változatlanul visszaírhassa.</summary>
    public ElementId Id { get; set; } = ElementId.New();
    public IReadOnlyCollection<UmlElement> Elements => _elements.Values;
    public List<Diagram> Diagrams { get; } = new();

    public void Add(UmlElement element) => _elements.Add(element.Id, element);
    public bool Remove(ElementId id) => _elements.Remove(id);

    public UmlElement? Find(ElementId id) =>
        _elements.TryGetValue(id, out var element) ? element : null;
}
