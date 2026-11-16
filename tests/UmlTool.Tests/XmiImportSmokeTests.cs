using EclipseUML2Integration;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Biztosítja, hogy az áthelyezett importerek a samples/ mappa fájljait beolvassák.</summary>
public class XmiImportSmokeTests
{
    private static string Sample(string name) =>
        Path.Combine(AppContext.BaseDirectory, "samples", name);

    [Fact]
    public void ClassImporter_ReadsLab02()
    {
        var diagram = new XmiClassDiagramImporter().Import(Sample("lab02_3.xmi"));

        Assert.Equal("lab02_3", diagram.Name);
        Assert.NotEmpty(diagram.PackagedElements);
    }
}
