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
    public void NewName_IsUniqueWithinModel()
    {
        var state = new AppState();
        Assert.Equal("Class1", state.NewName("Class"));

        state.Model.Add(new UmlClass(ElementId.New()) { Name = "Class1" });
        state.Model.Add(new UmlClass(ElementId.New()) { Name = "Class2" });

        Assert.Equal("Class3", state.NewName("Class"));
    }

    [Fact]
    public void OpenFromPath_ImportsXmiByExtension_AndRequestsFit()
    {
        var state = new AppState();

        state.OpenFromPath(Sample("lab02_3.xmi"));

        Assert.Null(state.LastError);
        Assert.Equal("lab02_3", state.Model.Name);
        Assert.True(state.NeedsFit);
        Assert.NotNull(state.SelectTool);
        Assert.NotNull(state.EdgeTool);
    }

    [Fact]
    public void NewProject_ResetsViewportAndTool()
    {
        var state = new AppState();
        state.ActiveTool = UmlTool.Rendering.CanvasToolKind.Generalization;
        state.Viewport.ZoomAt(System.Numerics.Vector2.Zero, 2f);

        state.NewProject();

        Assert.Equal(UmlTool.Rendering.CanvasToolKind.Select, state.ActiveTool);
        Assert.Equal(1f, state.Viewport.Zoom);
        Assert.False(state.NeedsFit);
    }

    [Fact]
    public void OpenMissingFile_FromPath_SetsError()
    {
        var state = new AppState();
        state.OpenFromPath(Path.Combine(Path.GetTempPath(), "nincs-" + Guid.NewGuid().ToString("N") + ".umlproj"));
        Assert.NotNull(state.LastError);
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

public class AppStateLayoutTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static AppState Imported()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        return state;
    }

    [Fact]
    public void AutoLayout_IsOneUndoStepAndRequestsFit()
    {
        var state = Imported();
        var before = state.ActiveDiagram!.Nodes.Select(n => n.Position).ToList();

        state.AutoLayout();

        Assert.True(state.Stack.CanUndo);
        Assert.True(state.FitViewRequested);
        var after = state.ActiveDiagram.Nodes.Select(n => n.Position).ToList();
        Assert.NotEqual(before, after);

        state.Stack.Undo();
        Assert.Equal(before, state.ActiveDiagram.Nodes.Select(n => n.Position).ToList());
        Assert.False(state.Stack.CanUndo);
    }

    [Fact]
    public void AutoLayout_OnEmptyDiagram_DoesNothing()
    {
        var state = new AppState();

        state.AutoLayout();

        Assert.False(state.Stack.CanUndo);
        Assert.False(state.FitViewRequested);
    }

    [Fact]
    public void AutoLayout_KeepsNodeSizes()
    {
        var state = Imported();
        var sizes = state.ActiveDiagram!.Nodes.Select(n => n.Size).ToList();

        state.AutoLayout();

        Assert.Equal(sizes, state.ActiveDiagram.Nodes.Select(n => n.Size).ToList());
    }
}
