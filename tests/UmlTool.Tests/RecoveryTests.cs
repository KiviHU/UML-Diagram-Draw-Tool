using System.Numerics;
using UmlTool.App;
using UmlTool.App.Localization;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Persistence;
using Xunit;

namespace UmlTool.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "umltool_recovery_" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime T0 = new(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        try { if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true); }
        catch (IOException) { /* a tesztmappa takarítása nem lényeges */ }
    }

    private RecoveryStore Store() => new(_directory);

    private static UmlModel SampleModel()
    {
        var model = new UmlModel { Name = "Minta" };
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        ClassDiagramCommands.CreateClass(model, diagram, new UmlClass(ElementId.New()) { Name = "Kutya" }, new Vector2(10, 10)).Execute();
        return model;
    }

    private static void Edit(AppState state)
    {
        var diagram = state.ActiveDiagram!;
        var element = new UmlClass(ElementId.New()) { Name = state.NewName("Osztály") };
        state.Stack.Execute(ClassDiagramCommands.CreateElement(state.Model, diagram, element, new Vector2(20, 20), "x"));
    }

    // ---- tároló ----

    [Fact]
    public void Store_WritesAndReadsBackTheModelAndItsInfo()
    {
        var store = Store();
        Assert.Null(store.TryRead());

        Assert.True(store.Write(SampleModel(), @"C:\munka\terv.umlproj", T0));

        var info = store.TryRead()!;
        Assert.Equal(@"C:\munka\terv.umlproj", info.OriginalPath);
        Assert.Equal(T0, info.SavedAtUtc);
        Assert.Equal("Minta", info.Name);
        var project = store.Load();
        Assert.Single(project.Model.Elements.OfType<UmlClass>(), c => c.Name == "Kutya");
    }

    [Fact]
    public void Store_Clear_RemovesEverything_AndIsSafeWhenEmpty()
    {
        var store = Store();
        store.Clear(); // nincs mit törölni
        store.Write(SampleModel(), null, T0);
        Assert.NotNull(store.TryRead());

        store.Clear();

        Assert.Null(store.TryRead());
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public void Store_CorruptInfoFile_StillOffersTheProject()
    {
        var store = Store();
        store.Write(SampleModel(), @"C:\x.umlproj", T0);
        File.WriteAllText(Path.Combine(_directory, "recovery.json"), "{ nem json");

        var info = store.TryRead();

        Assert.NotNull(info);
        Assert.Null(info!.OriginalPath);
        Assert.NotNull(store.Load());
    }

    [Fact]
    public void Store_WriteFailureIsReportedNotThrown()
    {
        // A "mappa" egy fájl: a létrehozás meghiúsul.
        var blocker = Path.Combine(Path.GetTempPath(), "umltool_blocker_" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        try
        {
            Assert.False(new RecoveryStore(Path.Combine(blocker, "sub")).Write(SampleModel(), null, T0));
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public void Store_ANewWriteReplacesTheOldOne()
    {
        var store = Store();
        store.Write(SampleModel(), "a", T0);
        var second = SampleModel();
        second.Name = "Második";
        store.Write(second, "b", T0.AddMinutes(1));

        var info = store.TryRead()!;
        Assert.Equal(("b", "Második"), (info.OriginalPath, info.Name));
    }

    // ---- módosítottság ----

    [Fact]
    public void IsDirty_FollowsEditsSavesAndOpens()
    {
        var state = new AppState();
        Assert.False(state.IsDirty);

        Edit(state);
        Assert.True(state.IsDirty);

        var path = Path.Combine(_directory, "terv.umlproj");
        Directory.CreateDirectory(_directory);
        state.Save(path);
        Assert.False(state.IsDirty);

        state.Stack.Undo();
        Assert.True(state.IsDirty); // a visszavonás is változtatás a mentetthez képest
        state.Stack.Redo();
        Assert.True(state.IsDirty);

        state.Open(path);
        Assert.False(state.IsDirty);

        state.NewProject();
        Assert.False(state.IsDirty);
    }

    [Fact]
    public void IsDirty_AFailedSaveKeepsTheProjectDirty()
    {
        var state = new AppState();
        Edit(state);

        state.Save(Path.Combine(_directory, "nincs", "ilyen", "mappa", "terv.umlproj"));

        Assert.True(state.IsDirty);
        Assert.NotNull(state.LastError);
    }

    [Fact]
    public void ImportedProjectsAreDirty_BecauseTheyHaveNoFileYet()
    {
        var path = Path.Combine(Path.GetTempPath(), "umltool_import_" + Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiExport(SampleModel(), path);
            var state = new AppState();

            state.ImportXmi(path);

            Assert.Null(state.LastError);
            Assert.True(state.IsDirty);
            Assert.Null(state.FilePath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void XmiExport(UmlModel model, string path) => UmlTool.Interop.Xmi.XmiCoreExporter.Save(model, path);

    // ---- automatikus mentés ----

    [Fact]
    public void Autosave_WritesOnlyDirtyChangedStateAfterTheInterval()
    {
        var store = Store();
        var state = new AppState(store);

        Assert.False(state.TryAutosave(T0, enabled: true, 30)); // nincs változás

        Edit(state);
        Assert.True(state.TryAutosave(T0, enabled: true, 30)); // az első módosítás után azonnal
        Assert.NotNull(store.TryRead());

        Assert.False(state.TryAutosave(T0.AddSeconds(40), enabled: true, 30)); // ugyanaz az állapot: nincs újabb mentés
        Edit(state);
        Assert.False(state.TryAutosave(T0.AddSeconds(10), enabled: true, 30));   // az időköz még nem telt el
        Assert.True(state.TryAutosave(T0.AddSeconds(31), enabled: true, 30));
    }

    [Fact]
    public void Autosave_RespectsTheSwitch_TheMinimumInterval_AndMissingStore()
    {
        var store = Store();
        var state = new AppState(store);
        Edit(state);

        Assert.False(state.TryAutosave(T0, enabled: false, 30));
        Assert.Null(store.TryRead());

        // A túl kicsi időköz 5 másodpercre emelkedik.
        Assert.True(state.TryAutosave(T0, enabled: true, 1));
        Edit(state);
        Assert.False(state.TryAutosave(T0.AddSeconds(2), enabled: true, 1));
        Assert.True(state.TryAutosave(T0.AddSeconds(6), enabled: true, 1));

        var withoutStore = new AppState();
        Edit(withoutStore);
        Assert.False(withoutStore.TryAutosave(T0, enabled: true, 30));
    }

    [Fact]
    public void Autosave_RemembersTheOriginalFile_AndSavingClearsTheRecovery()
    {
        var store = Store();
        var state = new AppState(store);
        var path = Path.Combine(_directory, "terv.umlproj");
        Directory.CreateDirectory(_directory);
        state.Save(path);
        Edit(state);

        state.TryAutosave(T0, enabled: true, 30);
        Assert.Equal(path, store.TryRead()!.OriginalPath);

        state.Save(path); // a sikeres mentés után nincs szükség helyreállításra
        Assert.Null(store.TryRead());
    }

    [Fact]
    public void Autosave_FailedWritesAreNotRetriedEveryFrame()
    {
        var blocker = Path.Combine(Path.GetTempPath(), "umltool_blocker_" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        try
        {
            var state = new AppState(new RecoveryStore(Path.Combine(blocker, "sub")));
            Edit(state);

            Assert.False(state.TryAutosave(T0, enabled: true, 30));
            Assert.False(state.TryAutosave(T0.AddSeconds(1), enabled: true, 30)); // az időköz a sikertelen kísérletre is számít
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    // ---- helyreállítás ----

    [Fact]
    public void Restore_ReopensTheAutosavedWork_AsDirtyWithTheOriginalPath()
    {
        var store = Store();
        var crashed = new AppState(store);
        var path = Path.Combine(_directory, "terv.umlproj");
        Directory.CreateDirectory(_directory);
        crashed.Save(path);
        Edit(crashed);
        Edit(crashed);
        crashed.TryAutosave(T0, enabled: true, 30);
        var elementCount = crashed.Model.Elements.Count;
        // "Összeomlás": a munkamenet véget ér a helyreállítási mentés törlése nélkül.

        var next = new AppState(store) { RecoveryHold = store.TryRead() is not null };
        Assert.NotNull(next.PendingRecovery);
        Assert.False(next.IsDirty);

        Assert.True(next.RestoreRecovery());

        Assert.Equal(elementCount, next.Model.Elements.Count);
        Assert.Equal(path, next.FilePath);
        Assert.True(next.IsDirty); // a visszaállított munka még nincs elmentve
        Assert.False(next.RecoveryHold);
        Assert.NotNull(next.ActiveDiagram);
    }

    [Fact]
    public void Hold_ProtectsAnUndecidedRecovery_FromAutosaveOpenAndNew()
    {
        var store = Store();
        store.Write(SampleModel(), @"C:\x.umlproj", T0);
        var before = File.GetLastWriteTimeUtc(store.ProjectPath);

        var state = new AppState(store) { RecoveryHold = true };
        Edit(state);
        Assert.False(state.TryAutosave(T0.AddMinutes(5), enabled: true, 30)); // nem írja felül

        var path = Path.Combine(_directory, "terv.umlproj");
        state.Save(path);
        state.Open(path);
        state.NewProject();

        Assert.NotNull(store.TryRead());
        Assert.Equal(before, File.GetLastWriteTimeUtc(store.ProjectPath));
    }

    [Fact]
    public void Discard_ClearsTheRecoveryAndReleasesTheHold()
    {
        var store = Store();
        store.Write(SampleModel(), null, T0);
        var state = new AppState(store) { RecoveryHold = true };

        state.DiscardRecovery();

        Assert.Null(store.TryRead());
        Assert.False(state.RecoveryHold);
        Edit(state);
        Assert.True(state.TryAutosave(T0, enabled: true, 30)); // a tartás feloldva: újra ment
    }

    [Fact]
    public void Restore_OfACorruptRecovery_ReportsAnErrorAndDropsIt()
    {
        var store = Store();
        Directory.CreateDirectory(_directory);
        File.WriteAllText(store.ProjectPath, "{ ez nem projekt");
        var state = new AppState(store) { RecoveryHold = true };

        Assert.False(state.RestoreRecovery());

        Assert.NotNull(state.LastError);
        Assert.Null(store.TryRead()); // a sérült mentést nem kínáljuk fel újra
        Assert.False(state.RecoveryHold);
    }

    [Fact]
    public void NewProject_ClearsTheRecovery_WhenNothingIsHeld()
    {
        var store = Store();
        var state = new AppState(store);
        Edit(state);
        state.TryAutosave(T0, enabled: true, 30);
        Assert.NotNull(store.TryRead());

        state.NewProject();

        Assert.Null(store.TryRead());
    }

    // ---- beállítások ----

    [Fact]
    public void Settings_HaveSafeDefaults()
    {
        var settings = new UserSettings();

        Assert.True(settings.AutosaveEnabled);
        Assert.Equal(30, settings.AutosaveIntervalSeconds);
        Assert.InRange(settings.AutosaveIntervalSeconds, UserSettings.MinAutosaveSeconds, UserSettings.MaxAutosaveSeconds);
        Assert.EndsWith("recovery", UserSettings.RecoveryDirectory);
    }
}
