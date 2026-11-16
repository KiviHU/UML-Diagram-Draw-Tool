using UmlTool.Core.Model;

namespace UmlTool.Persistence;

/// <summary>Egy projekt: modell és diagramjai. A .umlproj formátumot a D szál valósítja meg.</summary>
public sealed class UmlProject
{
    public const int CurrentFormatVersion = 1;

    public UmlModel Model { get; init; } = new();
    public List<Diagram> Diagrams { get; } = new();
}

public interface IProjectStore
{
    UmlProject Load(string path);

    /// <summary>Atomi mentés: ideiglenes fájlba ír, majd átnevezi.</summary>
    void Save(UmlProject project, string path);
}
