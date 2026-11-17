using System.Numerics;
using System.Text.Json;
using UmlTool.App;
using UmlTool.App.Ui;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using Xunit;

namespace UmlTool.Tests;

public class AppClipboardTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static AppState Lab02()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        return state;
    }

    private static ElementId IdOf(AppState state, string name) => state.Model.Elements.First(e => e.Name == name).Id;

    [Fact]
    public void CopyThenPaste_AddsSelectedCopiesAsOneUndoStep()
    {
        var state = Lab02();
        var before = state.Model.Elements.Count;
        state.Selection.SelectNodes(new[] { IdOf(state, "Table"), IdOf(state, "Order") }, additive: false);

        Assert.True(state.CopySelection());
        Assert.True(state.Paste());

        Assert.Equal(before + 3, state.Model.Elements.Count); // 2 osztály + a köztük lévő asszociáció
        Assert.Contains(state.Model.Elements, e => e.Name == "Table_copy");
        Assert.Equal(2, state.Selection.Nodes.Count);
        Assert.All(state.Selection.Nodes, id => Assert.Contains("_copy", state.Model.Find(id)!.Name));
        Assert.Empty(state.Issues); // a másolatok neve egyedi

        state.Stack.Undo();
        Assert.Equal(before, state.Model.Elements.Count);
    }

    [Fact]
    public void RepeatedPaste_GetsUniqueNamesAndShiftedPositions()
    {
        var state = Lab02();
        state.Selection.SelectNode(IdOf(state, "Guest"));
        state.CopySelection();

        state.Paste();
        state.Paste();

        var copies = state.Model.Elements.Where(e => e.Name is { } n && n.StartsWith("Guest_copy")).ToList();
        Assert.Equal(new[] { "Guest_copy", "Guest_copy2" }, copies.Select(c => c.Name!).OrderBy(n => n));
        var positions = copies.Select(c => state.ActiveDiagram!.Nodes.First(n => n.ElementId == c.Id).Position).ToList();
        Assert.NotEqual(positions[0], positions[1]);
    }

    [Fact]
    public void Cut_RemovesFromTheModel_AndCanBePastedBack()
    {
        var state = Lab02();
        var name = "LoyalGuest";
        state.Selection.SelectNode(IdOf(state, name));

        Assert.True(state.CutSelection());
        Assert.DoesNotContain(state.Model.Elements, e => e.Name == name);
        Assert.True(state.Selection.IsEmpty);

        Assert.True(state.Paste());
        Assert.Contains(state.Model.Elements, e => e.Name == name + "_copy");
    }

    [Fact]
    public void NothingToCopy_OrPaste_ReturnsFalse()
    {
        var state = new AppState();
        Assert.False(state.CopySelection());
        Assert.False(state.CutSelection());
        Assert.False(state.Paste());
        Assert.False(state.CanPaste);
    }

    [Fact]
    public void StateMachineElements_AreNotCopied()
    {
        var state = new AppState();
        state.ImportXmi(Sample("allapotgepbase.xmi"));
        Assert.Equal(DiagramKind.StateMachine, state.ActiveDiagram!.Kind);
        state.Selection.SelectNodes(state.ActiveDiagram.Nodes.Select(n => n.ElementId), additive: false);

        Assert.False(state.CopySelection());
    }

    [Fact]
    public void Clipboard_SurvivesOpeningAnotherProject()
    {
        var state = Lab02();
        state.Selection.SelectNode(IdOf(state, "Table"));
        state.CopySelection();

        state.NewProject();
        Assert.True(state.CanPaste);
        Assert.True(state.Paste());
        Assert.Single(state.Model.Elements.OfType<UmlClass>());
    }

    // ---- mentés és validáció ----

    [Fact]
    public void SaveToCurrentFile_NeedsAFirst_SaveAs()
    {
        var state = new AppState();
        Assert.False(state.SaveToCurrentFile()); // még nincs fájl: a felület a "Mentés másként" párbeszédet nyitja

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            state.Save(path);
            File.Delete(path);

            Assert.True(state.SaveToCurrentFile());
            Assert.True(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Issues_FollowTheModel_AfterEveryCommandAndUndo()
    {
        var state = new AppState();
        Assert.Empty(state.Issues);

        var c = new UmlClass(ElementId.New()) { Name = "" };
        state.Stack.Execute(ClassDiagramCommands.CreateElement(state.Model, state.ActiveDiagram!, c, Vector2.Zero, "x"));
        Assert.Contains(state.Issues, i => i.Code == ValidationCode.EmptyName);

        state.Stack.Execute(ClassDiagramCommands.Rename(c, "Named"));
        Assert.Empty(state.Issues);

        state.Stack.Undo();
        Assert.Contains(state.Issues, i => i.Code == ValidationCode.EmptyName);
    }

    [Fact]
    public void Issues_AreRefreshedWhenAProjectIsOpened()
    {
        var state = new AppState();
        state.ImportXmi(Sample("lab02_3.xmi"));
        Assert.Empty(state.Issues);
    }
}

public class LabelEditorTests
{
    [Fact]
    public void Class_IsRenamedInPlace_AndAnUnchangedTextMakesNoCommand()
    {
        var c = new UmlClass(ElementId.New()) { Name = "Old" };
        var edit = LabelEditor.For(c)!;

        Assert.Equal("Old", edit.Text);
        Assert.Null(edit.Commit("Old"));

        var command = edit.Commit("New");
        Assert.NotNull(command);
        command!.Execute();
        Assert.Equal("New", c.Name);
        command.Undo();
        Assert.Equal("Old", c.Name);
    }

    [Fact]
    public void Transition_LabelIsParsed_AndAnUnclosedGuardIsRejected()
    {
        var t = new UmlTransition(ElementId.New(), ElementId.New(), ElementId.New());
        var edit = LabelEditor.For(t)!;

        Assert.Null(edit.Commit("press [ready"));
        var command = edit.Commit("press [ready] / start");
        Assert.NotNull(command);
        command!.Execute();
        Assert.Equal("press", t.Trigger);
        Assert.Equal("ready", t.Guard);
        Assert.Equal("start", t.Effect);

        Assert.Equal("press [ready] / start", LabelEditor.For(t)!.Text);
    }

    [Fact]
    public void ActivityEdge_EditsTheGuard()
    {
        var e = new UmlActivityEdge(ElementId.New(), ElementId.New(), ElementId.New()) { Guard = "[ok]" };
        var edit = LabelEditor.For(e)!;

        Assert.Equal("[ok]", edit.Text);
        edit.Commit("[hiba]")!.Execute();
        Assert.Equal("[hiba]", e.Guard);
    }

    [Fact]
    public void Association_AndDependency_CanBeNamed()
    {
        Assert.NotNull(LabelEditor.For(new UmlAssociation(ElementId.New(), ElementId.New(), ElementId.New())));
        Assert.NotNull(LabelEditor.For(new UmlDependency(ElementId.New(), ElementId.New(), ElementId.New())));
    }

    [Fact]
    public void ElementsWithoutALabel_AreNotEditable()
    {
        Assert.Null(LabelEditor.For(null));
        Assert.Null(LabelEditor.For(new UmlGeneralization(ElementId.New(), ElementId.New(), ElementId.New())));
        Assert.Null(LabelEditor.For(new UmlFinalState(ElementId.New())));
        Assert.Null(LabelEditor.For(new UmlPseudostate(ElementId.New(), PseudostateKind.Initial)));
    }
}

public class ValidationLocalizationTests
{
    private static string LangDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "UmlTool.App", "Assets", "Lang");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Assets/Lang nem található.");
    }

    [Theory]
    [InlineData("en")]
    [InlineData("hu")]
    public void EveryValidationCode_HasATranslation(string language)
    {
        var pack = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(LangDirectory(), language + ".json")))!;

        foreach (var code in Enum.GetValues<ValidationCode>())
            Assert.True(pack.ContainsKey("validation." + code), $"{language}: hiányzik a validation.{code}");
    }

    [Fact]
    public void ShortcutAndMenuKeys_ExistInBothLanguages()
    {
        foreach (var language in new[] { "en", "hu" })
        {
            var pack = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(LangDirectory(), language + ".json")))!;
            foreach (var key in new[] { "menu.file.saveAs", "menu.edit.cut", "menu.edit.copy", "menu.edit.paste", "panel.validation", "validation.none" })
                Assert.True(pack.ContainsKey(key), $"{language}: {key}");
        }
    }
}
