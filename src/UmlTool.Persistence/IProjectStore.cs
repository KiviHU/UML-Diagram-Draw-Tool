using UmlTool.Core.Model;

namespace UmlTool.Persistence;

/// <summary>Egy projekt: a modell és diagramjai. A diagramok a modellben élnek, a projekt csak nézi őket.</summary>
public sealed class UmlProject
{
    public const int CurrentFormatVersion = 1;

    public UmlModel Model { get; init; } = new();
    public List<Diagram> Diagrams => Model.Diagrams;
}

public interface IProjectStore
{
    UmlProject Load(string path);

    /// <summary>Atomi mentés: ideiglenes fájlba ír, majd átnevezi.</summary>
    void Save(UmlProject project, string path);
}
