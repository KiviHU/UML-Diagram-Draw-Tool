using UmlTool.Core.Model;

namespace UmlTool.Layout;

/// <summary>Automatikus elrendezés importált diagramokhoz (a D szál valósítja meg).</summary>
public interface IDiagramLayout
{
    void Apply(Diagram diagram);
}
