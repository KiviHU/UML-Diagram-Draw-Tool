using UmlTool.App;
using UmlTool.Core.Model;
using Xunit;

namespace UmlTool.Tests;

public class AppStateTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    [Fact]
    public void NewProject_HasEmptyClassDiagram()
    {
        var state = new AppState();

        Assert.NotNull(state.ActiveDiagram);
        Assert.Equal(DiagramKind.Class, state.ActiveDiagram!.Kind);
        Assert.Empty(state.Model.Elements);
        Assert.False(state.Stack.CanUndo);
    }

    [Fact]
    public void ImportXmi_LoadsModelAndResetsState()
    {
        var state = new AppState();
        state.Selection.SelectNode(ElementId.New());

        state.ImportXmi(Sample("lab02_3.xmi"));

        Assert.Null(state.LastError);
        Assert.Equal("lab02_3", state.Model.Name);
        Assert.NotEmpty(state.ActiveDiagram!.Nodes);
        Assert.True(state.Selection.IsEmpty);
        Assert.False(state.Stack.CanUndo);
    }

    [Fact]
    public void ImportMissingFile_SetsErrorAndKeepsModel()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        var before = state.Model;

        state.ImportXmi(Path.Combine(Path.GetTempPath(), "nincs-ilyen-" + Guid.NewGuid().ToString("N") + ".xmi"));

        Assert.NotNull(state.LastError);
        Assert.Same(before, state.Model);
    }

    [Fact]
    public void SaveThenOpen_RestoresProject()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");

        try
        {
            state.Save(path);
            Assert.Null(state.LastError);
            Assert.Equal(path, state.FilePath);

            var other = new AppState();
            other.Open(path);

            Assert.Null(other.LastError);
            Assert.Equal(state.Model.Elements.Count, other.Model.Elements.Count);
            Assert.Equal(state.ActiveDiagram!.Nodes.Count, other.ActiveDiagram!.Nodes.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FocusedElement_ClearsWhenSelectionChanges_ButBrowserClickSurvives()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        var node = state.ActiveDiagram!.Nodes[0];

        state.Selection.SelectNode(node.ElementId);
        state.FocusedElement = node.ElementId;
        Assert.Equal(node.ElementId, state.CurrentElement()!.Id);

        state.Selection.Clear();
        Assert.Null(state.FocusedElement);
        Assert.Null(state.CurrentElement());
    }
}
