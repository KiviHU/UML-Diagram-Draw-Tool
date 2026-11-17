using System.Numerics;
using System.Xml.Linq;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using UmlTool.Interop.Xmi;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;
using XmiClassDiagramImporter = EclipseUML2Integration.XmiClassDiagramImporter;

namespace UmlTool.Tests;

public class NavigabilityTests
{
    private static readonly XNamespace Xmi = "http://schema.omg.org/spec/XMI/2.1";

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static UmlModel ImportLab02() =>
        XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(Sample("lab02_3.xmi"))).Model;

    private static UmlClass Class(UmlModel model, string name) =>
        model.Elements.OfType<UmlClass>().Single(c => c.Name == name);

    private static UmlAssociation Between(UmlModel model, string a, string b)
    {
        var ids = new[] { Class(model, a).Id, Class(model, b).Id };
        return model.Elements.OfType<UmlAssociation>().Single(x => ids.Contains(x.End1) && ids.Contains(x.End2));
    }

    // ---- import ----

    [Fact]
    public void Import_ClassOwnedEndsAreNavigable_AssociationOwnedEndsAreNot()
    {
        var model = ImportLab02();

        // Table.order: Order [*] az osztály attribútuma -> az Order felé navigálható, a Table felé nem
        var tableOrder = Between(model, "Table", "Order");
        Assert.Equal(Class(model, "Order").Id, tableOrder.End1);
        Assert.True(tableOrder.Navigable1);
        Assert.False(tableOrder.Navigable2);

        // Reservation.guest: Guest [*] (kompozíció): a Guest felé navigálható, a Reservation felé nem
        var guestReservation = Between(model, "Guest", "Reservation");
        Assert.Equal(Class(model, "Reservation").Id, guestReservation.End1);
        Assert.False(guestReservation.Navigable1);
        Assert.True(guestReservation.Navigable2);
        Assert.Equal(AggregationKind.Composite, guestReservation.Aggregation);
    }

    [Fact]
    public void Import_ReadsNavigableOwnedEnd()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <uml:Model xmi:version="2.1" xmlns:xmi="http://schema.omg.org/spec/XMI/2.1" xmlns:uml="http://www.eclipse.org/uml2/3.0.0/UML" xmi:id="_m" name="m">
              <packagedElement xmi:type="uml:Class" xmi:id="_a" name="A"/>
              <packagedElement xmi:type="uml:Class" xmi:id="_b" name="B"/>
              <packagedElement xmi:type="uml:Association" xmi:id="_as" memberEnd="_e1 _e2" navigableOwnedEnd="_e2">
                <ownedEnd xmi:id="_e1" type="_a" association="_as"/>
                <ownedEnd xmi:id="_e2" type="_b" association="_as"/>
              </packagedElement>
            </uml:Model>
            """;
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        File.WriteAllText(path, xml);
        try
        {
            var model = XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(path)).Model;
            var association = model.Elements.OfType<UmlAssociation>().Single();

            Assert.False(association.Navigable1);
            Assert.True(association.Navigable2);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- export ----

    [Fact]
    public void Export_ReproducesTheOriginalEndOwnership()
    {
        var root = XmiCoreExporter.Export(ImportLab02()).Root!;
        XElement ClassElement(string name) =>
            root.Elements("packagedElement").Single(e => (string?)e.Attribute("name") == name);

        // a kompozíció a Reservation attribútuma (guest: Guest), mint az eredetiben
        var reservation = ClassElement("Reservation");
        var guestEnd = reservation.Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "guest");
        Assert.Equal("composite", (string?)guestEnd.Attribute("aggregation"));
        Assert.Equal((string?)ClassElement("Guest").Attribute(Xmi + "id"), (string?)guestEnd.Attribute("type"));

        // a Guest-nek nincs Reservation típusú attribútuma
        var reservationId = (string?)reservation.Attribute(Xmi + "id");
        Assert.DoesNotContain(ClassElement("Guest").Elements("ownedAttribute"), a => (string?)a.Attribute("type") == reservationId);

        // Table.order megvan, a másik vég az asszociáció ownedEnd-je
        var orderEnd = ClassElement("Table").Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "order");
        var association = root.Elements("packagedElement")
            .Single(e => (string?)e.Attribute(Xmi + "id") == (string?)orderEnd.Attribute("association"));
        Assert.Equal((string?)ClassElement("Table").Attribute(Xmi + "id"), (string?)association.Element("ownedEnd")!.Attribute("type"));
    }

    private static UmlModel TwoClasses(bool navigable1, bool navigable2, out UmlAssociation association)
    {
        var model = new UmlModel();
        var a = new UmlClass(new ElementId("_a")) { Name = "A" };
        var b = new UmlClass(new ElementId("_b")) { Name = "B" };
        association = new UmlAssociation(new ElementId("_as"), a.Id, b.Id) { Navigable1 = navigable1, Navigable2 = navigable2 };
        model.Add(a);
        model.Add(b);
        model.Add(association);
        return model;
    }

    private static UmlModel RoundTrip(UmlModel model)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiCoreExporter.Save(model, path);
            return XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(path)).Model;
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Navigability_SurvivesExportAndImport(bool navigable1, bool navigable2)
    {
        var model = TwoClasses(navigable1, navigable2, out _);

        var again = RoundTrip(model).Elements.OfType<UmlAssociation>().Single();

        Assert.Equal(navigable1, again.Navigable1);
        Assert.Equal(navigable2, again.Navigable2);
    }

    [Fact]
    public void BothNavigable_WritesAnAttributeInEachClass_NoneNavigable_WritesTwoOwnedEnds()
    {
        var both = XmiCoreExporter.Export(TwoClasses(true, true, out _)).Root!;
        Assert.All(both.Elements("packagedElement").Where(e => (string?)e.Attribute(Xmi + "type") == "uml:Class"),
            c => Assert.Single(c.Elements("ownedAttribute")));
        Assert.Empty(both.Descendants("ownedEnd"));

        var none = XmiCoreExporter.Export(TwoClasses(false, false, out _)).Root!;
        Assert.Empty(none.Descendants("ownedAttribute"));
        Assert.Equal(2, none.Descendants("ownedEnd").Count());
    }

    // ---- .umlproj ----

    [Fact]
    public void Project_SavesNavigability_AndOldFilesDefaultToNavigable()
    {
        var model = TwoClasses(true, false, out _);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = model }, path);
            var json = File.ReadAllText(path);
            Assert.Contains("\"navigable2\": false", json);
            Assert.DoesNotContain("navigable1", json); // az igaz érték nem kerül a fájlba

            var loaded = new UmlProjectStore().Load(path).Model.Elements.OfType<UmlAssociation>().Single();
            Assert.True(loaded.Navigable1);
            Assert.False(loaded.Navigable2);

            // régi fájl: nincs navigable mező -> mindkét irányban navigálható
            File.WriteAllText(path, json.Replace("\"navigable2\": false", "\"role1\": \"x\""));
            var old = new UmlProjectStore().Load(path).Model.Elements.OfType<UmlAssociation>().Single();
            Assert.True(old.Navigable1 && old.Navigable2);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- jelölés ----

    private static (UmlModel Model, Diagram Diagram, DiagramEdge Edge) DrawnAssociation(UmlAssociation association, UmlModel model)
    {
        var diagram = new Diagram(ElementId.New(), "d", DiagramKind.Class);
        diagram.Nodes.Add(new DiagramNode(association.End1, new Vector2(0, 0), new Vector2(160, 100)));
        diagram.Nodes.Add(new DiagramNode(association.End2, new Vector2(400, 0), new Vector2(160, 100)));
        var edge = new DiagramEdge(association.Id, association.End1, association.End2);
        diagram.Edges.Add(edge);
        return (model, diagram, edge);
    }

    private static int ArrowLines(bool navigable1, bool navigable2, AggregationKind aggregation = AggregationKind.None)
    {
        var model = TwoClasses(navigable1, navigable2, out var association);
        association.Aggregation = aggregation;
        var (_, diagram, edge) = DrawnAssociation(association, model);
        var surface = new RecordingSurface();

        new ClassNotation().DrawEdge(edge, diagram, model, surface, selected: false);

        return surface.Lines.Count; // az asszociáció vonala Polyline, ezért minden Line egy nyílszár
    }

    [Fact]
    public void Notation_DrawsAnOpenArrowOnlyForOneWayNavigability()
    {
        Assert.Equal(0, ArrowLines(true, true));
        Assert.Equal(0, ArrowLines(false, false));
        Assert.Equal(2, ArrowLines(false, true));
        Assert.Equal(2, ArrowLines(true, false));
    }

    [Fact]
    public void Notation_NoArrowAtTheDiamondEnd()
    {
        // az End1 oldalán rombusz áll: ott nem rajzolunk nyilat
        Assert.Equal(0, ArrowLines(true, false, AggregationKind.Composite));
        Assert.Equal(2, ArrowLines(false, true, AggregationKind.Composite));
    }

    [Fact]
    public void Notation_ArrowPointsAtTheNavigableEnd()
    {
        var model = TwoClasses(false, true, out var association);
        var (_, diagram, edge) = DrawnAssociation(association, model);
        var surface = new RecordingSurface();

        new ClassNotation().DrawEdge(edge, diagram, model, surface, false);

        // a nyílhegy csúcsa B (End2) bal szélén, (400, 50) áll
        Assert.All(surface.Lines, line => Assert.Equal(new Vector2(400, 50), line.A));
    }

    // ---- parancsok és szintaxis ----

    [Fact]
    public void SetNavigableAndSetRole_AreUndoable()
    {
        var model = TwoClasses(true, true, out var association);
        var stack = new CommandStack();

        stack.Execute(ClassDiagramCommands.SetNavigable(association, firstEnd: false, navigable: false));
        stack.Execute(ClassDiagramCommands.SetRole(association, firstEnd: true, "owner"));
        Assert.False(association.Navigable2);
        Assert.Equal("owner", association.Role1);

        stack.Undo();
        stack.Undo();
        Assert.True(association.Navigable2);
        Assert.Null(association.Role1);
        _ = model;
    }

    [Fact]
    public void SetRole_EmptyBecomesNull()
    {
        TwoClasses(true, true, out var association);
        new CommandStack().Execute(ClassDiagramCommands.SetRole(association, true, ""));
        Assert.Null(association.Role1);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("1", true)]
    [InlineData("*", true)]
    [InlineData("0..1", true)]
    [InlineData("0..*", true)]
    [InlineData("2..5", true)]
    [InlineData("5..2", false)]
    [InlineData("*..3", false)]
    [InlineData("many", false)]
    [InlineData("1..", false)]
    [InlineData("..1", false)]
    [InlineData("1...2", false)]
    [InlineData("99999999999999999999999..99999999999999999999999", false)] // túlcsordulás: nem omolhat össze
    public void Multiplicity_Validation(string text, bool expected) =>
        Assert.Equal(expected, UmlSyntax.IsValidMultiplicity(text));
}
