using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Interop.Xmi;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;
using Dto = EclipseUML2Integration;

namespace UmlTool.Tests;

public class RealizationTests
{
    private sealed class Scene
    {
        public UmlModel Model { get; } = new();
        public Diagram Diagram { get; } = new(ElementId.New(), "Számla", DiagramKind.Class);
        public UmlClass Account { get; } = new(ElementId.New()) { Name = "Számla" };
        public UmlInterface Payable { get; } = new(ElementId.New()) { Name = "Fizethető" };
        public UmlClass Other { get; } = new(ElementId.New()) { Name = "Másik" };

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            ClassDiagramCommands.CreateClass(Model, Diagram, Account, new Vector2(0, 0)).Execute();
            ClassDiagramCommands.CreateClass(Model, Diagram, Other, new Vector2(0, 200)).Execute();
            ClassDiagramCommands.CreateElement(Model, Diagram, Payable, new Vector2(300, 0), "x").Execute();
        }

        public UmlRealization Realize(UmlElement client, UmlElement supplier)
        {
            var realization = new UmlRealization(ElementId.New(), client.Id, supplier.Id);
            ClassDiagramCommands.Connect(Model, Diagram, realization).Execute();
            return realization;
        }

        public DiagramNode Node(UmlElement e) => Diagram.Nodes.Single(n => n.ElementId == e.Id);
    }

    // ---- notáció ----

    [Fact]
    public void Notation_DrawsADashedLineWithAHollowTriangleAtTheInterface()
    {
        var s = new Scene();
        var realization = s.Realize(s.Account, s.Payable);
        var surface = new RecordingSurface();

        new ClassNotation().DrawEdge(s.Diagram.Edges.Single(e => e.ElementId == realization.Id), s.Diagram, s.Model, surface, false);

        Assert.Empty(surface.Polylines);              // szaggatott: sok rövid szakasz
        Assert.True(surface.Lines.Count > 3);
        var triangle = Assert.Single(surface.Polygons); // üres háromszög
        Assert.Equal(3, triangle.Points.Length);
        Assert.Equal(NotationStyle.Surface, triangle.Fill);
    }

    // ---- eszköz ----

    [Fact]
    public void EdgeTool_RealizationLeadsFromAClassToAnInterface_Only()
    {
        var state = new AppState();
        var diagram = state.ActiveDiagram!;
        var account = new UmlClass(ElementId.New()) { Name = "Számla" };
        var payable = new UmlInterface(ElementId.New()) { Name = "Fizethető" };
        var other = new UmlClass(ElementId.New()) { Name = "Másik" };
        ClassDiagramCommands.CreateClass(state.Model, diagram, account, new Vector2(0, 0)).Execute();
        ClassDiagramCommands.CreateClass(state.Model, diagram, other, new Vector2(0, 200)).Execute();
        ClassDiagramCommands.CreateElement(state.Model, diagram, payable, new Vector2(300, 0), "x").Execute();
        DiagramNode Node(UmlElement e) => diagram.Nodes.Single(n => n.ElementId == e.Id);

        void Drag(UmlElement from, UmlElement to)
        {
            var edges = state.EdgeTool!;
            edges.Kind = CanvasToolKind.Realization;
            edges.MouseDown(Node(from).Position + Node(from).Size / 2f);
            edges.MouseMove(Node(to).Position + Node(to).Size / 2f);
            edges.MouseUp(Node(to).Position + Node(to).Size / 2f);
        }

        Drag(account, other);    // osztálytól osztályig: nem
        Drag(payable, account);  // interfésztől osztályig: nem
        Drag(payable, payable);  // önmagára: nem
        Assert.Empty(state.Model.Elements.OfType<UmlRealization>());

        Drag(account, payable);
        var realization = Assert.Single(state.Model.Elements.OfType<UmlRealization>());
        Assert.Equal((account.Id, payable.Id), (realization.Client, realization.Supplier));

        Assert.True(CanvasToolKind.Realization.IsRelationship());
        Assert.False(CanvasToolKind.Realization.IsPlacement());
        state.Stack.Undo();
        Assert.Empty(state.Model.Elements.OfType<UmlRealization>());
    }

    // ---- validáció ----

    [Fact]
    public void Validate_FlagsRealizationsThatDoNotLeadFromAClassToAnInterface()
    {
        var s = new Scene();
        var valid = s.Realize(s.Account, s.Payable);
        Assert.DoesNotContain(ModelValidator.Validate(s.Model), i => i.Code == ValidationCode.InvalidRealization);

        // A parancs az eszközön át ilyet nem hoz létre, a modellben (például egy sérült fájlból) mégis lehet.
        var wrong = new UmlRealization(ElementId.New(), s.Account.Id, s.Other.Id);
        s.Model.Add(wrong);

        var issues = ModelValidator.Validate(s.Model).Where(i => i.Code == ValidationCode.InvalidRealization).ToList();
        Assert.Equal(wrong.Id, Assert.Single(issues).ElementId);
        Assert.NotEqual(valid.Id, issues[0].ElementId);
    }

    // ---- mentés és másolás ----

    [Fact]
    public void ProjectStore_RoundTripsRealizations()
    {
        var s = new Scene();
        var realization = s.Realize(s.Account, s.Payable);
        var path = Path.Combine(Path.GetTempPath(), "umltool_real_" + Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            var store = new UmlProjectStore();
            store.Save(new UmlProject { Model = s.Model }, path);
            var loaded = (UmlRealization)store.Load(path).Model.Find(realization.Id)!;

            Assert.Equal((s.Account.Id, s.Payable.Id), (loaded.Client, loaded.Supplier));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Clipboard_CopiesARealizationWithItsBothEnds()
    {
        var s = new Scene();
        s.Realize(s.Account, s.Payable);

        var snapshot = UmlTool.Core.Commands.Clipboard.Copy(s.Model, s.Diagram, new[] { s.Account.Id, s.Payable.Id })!;
        Assert.Equal(1, snapshot.RelationshipCount);

        var result = UmlTool.Core.Commands.Clipboard.Paste(s.Model, s.Diagram, snapshot, new Vector2(40, 40));
        result.Command.Execute();

        Assert.Equal(2, s.Model.Elements.OfType<UmlRealization>().Count());
        var copy = s.Model.Elements.OfType<UmlRealization>().Last();
        Assert.True(result.NewNodeIds.Contains(copy.Client) && result.NewNodeIds.Contains(copy.Supplier));
    }

    // ---- XMI ----

    private static string Temp() => Path.Combine(Path.GetTempPath(), "umltool_real_" + Guid.NewGuid().ToString("N") + ".xmi");

    [Fact]
    public void Xmi_ExportsAnInterfaceRealizationOnTheImplementingClass_AndImportsItBack()
    {
        var s = new Scene();
        var realization = s.Realize(s.Account, s.Payable);
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(s.Model, path);
            var xml = File.ReadAllText(path);
            Assert.Contains("<interfaceRealization", xml);
            Assert.Contains("contract=\"" + s.Payable.Id.Value + "\"", xml);

            var result = XmiToCoreMapper.Map(new Dto.XmiClassDiagramImporter().Import(path));

            Assert.Empty(result.Skipped);
            var back = (UmlRealization)result.Model.Find(realization.Id)!;
            Assert.Equal((s.Account.Id, s.Payable.Id), (back.Client, back.Supplier));
            Assert.Equal(3, result.Diagram.Nodes.Count);
            Assert.Contains(result.Diagram.Edges, e => e.ElementId == realization.Id); // a diagramon is megjelenik
            Assert.Empty(ModelValidator.Validate(result.Model).Where(i => i.Severity == ValidationSeverity.Error));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Xmi_ARealizationToAMissingInterfaceIsSkipped()
    {
        var path = Temp();
        const string xmi = """
            <?xml version="1.0" encoding="UTF-8"?>
            <uml:Model xmi:version="2.1" xmlns:xmi="http://schema.omg.org/spec/XMI/2.1" xmlns:uml="http://www.eclipse.org/uml2/3.0.0/UML" xmi:id="m" name="M">
              <packagedElement xmi:type="uml:Class" xmi:id="c" name="C">
                <interfaceRealization xmi:id="r" client="c" supplier="nincs" contract="nincs"/>
              </packagedElement>
            </uml:Model>
            """;
        try
        {
            File.WriteAllText(path, xmi);
            var result = XmiToCoreMapper.Map(new Dto.XmiClassDiagramImporter().Import(path));

            Assert.Contains("InterfaceRealization", result.Skipped);
            Assert.Empty(result.Model.Elements.OfType<UmlRealization>());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
