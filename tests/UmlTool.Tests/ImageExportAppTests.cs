using System.Numerics;
using System.Xml.Linq;
using UmlTool.App;
using UmlTool.App.Platform.FileDialogs;
using UmlTool.App.Ui;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using Xunit;

namespace UmlTool.Tests;

public sealed class ImageExportAppTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "umltool_img_" + Guid.NewGuid().ToString("N"));

    public ImageExportAppTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); }
        catch (IOException) { /* a tesztmappa takarítása nem lényeges */ }
    }

    private static AppState StateWithAClass()
    {
        var state = new AppState();
        var element = new UmlClass(ElementId.New()) { Name = "Kutya" };
        state.Stack.Execute(ClassDiagramCommands.CreateElement(state.Model, state.ActiveDiagram!, element, new Vector2(20, 20), "x"));
        return state;
    }

    // ---- az AppState exportja ----

    [Fact]
    public void ExportImage_WritesAPngByDefault_AndAnSvgForTheSvgExtension()
    {
        var state = StateWithAClass();
        var png = Path.Combine(_directory, "kep.png");
        var svg = Path.Combine(_directory, "kep.SVG");

        state.ExportImage(png);
        state.ExportImage(svg);

        Assert.Null(state.LastError);
        var bytes = File.ReadAllBytes(png);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes.Take(4).ToArray());
        var document = XDocument.Parse(File.ReadAllText(svg));
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Contains(document.Descendants(ns + "text"), t => t.Value == "Kutya");
        Assert.False(File.Exists(png + ".tmp")); // az ideiglenes fájl nem marad
        Assert.False(File.ReadAllBytes(svg).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF })); // BOM nélkül
    }

    [Fact]
    public void ExportImage_OfAnEmptyDiagramReportsAnError_AndWritesNothing()
    {
        var state = new AppState();
        var path = Path.Combine(_directory, "ures.png");

        state.ExportImage(path);

        Assert.NotNull(state.LastError);
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void ExportImage_ToAnUnwritableFolderReportsAnError()
    {
        var state = StateWithAClass();

        state.ExportImage(Path.Combine(_directory, "nincs", "ilyen", "kep.png"));

        Assert.NotNull(state.LastError);
    }

    [Fact]
    public void ExportImage_UsesTheActiveTab()
    {
        var state = StateWithAClass();
        state.NewDiagram(DiagramKind.UseCase);
        UseCaseCommands.CreateActor(state.Model, state.ActiveDiagram!, Vector2.Zero, "Utas", ActorRole.Primary).Command.Execute();
        var path = Path.Combine(_directory, "usecase.svg");

        state.ExportImage(path);

        var texts = XDocument.Parse(File.ReadAllText(path)).Descendants().Where(e => e.Name.LocalName == "text").Select(t => t.Value).ToList();
        Assert.Contains("Utas", texts);
        Assert.Contains("«primary»", texts);
        Assert.DoesNotContain("Kutya", texts);
    }

    // ---- a fájlválasztó ----

    private static FileDialogContext Context(string? suggested = null) =>
        new(null, "Modell", null, _ => false, "C:\\fallback", suggested);

    [Fact]
    public void Dialog_ExportImage_OffersPngAndSvg_WithTheDiagramNameAsTheDefault()
    {
        var request = FileDialogRequestFactory.Create(PromptKind.ExportImage, "t", Context("Repülés: terv?"), key => key);

        Assert.True(request.IsSave);
        Assert.Equal(".png", request.DefaultExtension);
        Assert.Equal("Repülés_ terv_.png", request.DefaultFileName); // a tiltott karakterek cserélve
        Assert.Equal(new[] { "*.png" }, request.Filters[0].Patterns);
        Assert.Equal(new[] { "*.svg" }, request.Filters[1].Patterns);
    }

    [Fact]
    public void Dialog_ExportImage_FallsBackToTheModelNameAndAddsTheExtension()
    {
        Assert.Equal("Modell.png", FileDialogRequestFactory.DefaultFileName(PromptKind.ExportImage, Context()));
        Assert.Equal("diagram.png", FileDialogRequestFactory.DefaultFileName(PromptKind.ExportImage,
            new FileDialogContext(null, null, null, _ => false, "x")));

        Assert.Equal("kep.png", FileDialogRequestFactory.EnsureExtension(PromptKind.ExportImage, "kep"));
        Assert.Equal("kep.svg", FileDialogRequestFactory.EnsureExtension(PromptKind.ExportImage, "kep.svg"));
    }
}
