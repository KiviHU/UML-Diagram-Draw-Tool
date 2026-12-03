using System.Text;
using System.Xml.Linq;
using XmiClassDiagramImporter = EclipseUML2Integration.XmiClassDiagramImporter;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
using UmlTool.Persistence;
using Xunit;

namespace UmlTool.Tests;

public class XmiExportTests
{
    private static readonly XNamespace Xmi = "http://schema.omg.org/spec/XMI/2.1";
    private static readonly XNamespace Uml = "http://www.eclipse.org/uml2/3.0.0/UML";

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static UmlModel ImportFile(string path) =>
        XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(path)).Model;

    private static UmlModel RoundTrip(UmlModel model)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiCoreExporter.Save(model, path);
            return ImportFile(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A modell összehasonlítható leírása: elemek, tagok, kapcsolatok (azonosítóval, névvel, részletekkel).</summary>
    private static List<string> Describe(UmlModel model)
    {
        var lines = new List<string> { $"model|{model.Id}|{model.Name}" };
        foreach (var element in model.Elements.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            var head = $"{element.GetType().Name}|{element.Id}|{element.Name}|{element.OwnerId}";
            switch (element)
            {
                case UmlClassifier c:
                    lines.Add($"{head}|abstract={c.IsAbstract}");
                    lines.AddRange(c.Properties.Select(p =>
                        $"  prop|{p.Id}|{p.Name}|{p.Visibility}|{p.Type}|{p.Multiplicity}|{p.DefaultValue}|static={p.IsStatic}"));
                    lines.AddRange(c.Operations.Select(o =>
                        $"  op|{o.Id}|{o.Name}|{o.Visibility}|ret={o.ReturnType}|retmult={o.ReturnMultiplicity}|static={o.IsStatic}|abstract={o.IsAbstract}|"
                        + string.Join(",", o.Parameters.Select(p => $"{p.Name}:{p.Type}"))));
                    break;
                case UmlEnumeration e:
                    lines.Add($"{head}|{string.Join(",", e.Literals)}");
                    break;
                case UmlAssociation a:
                    lines.Add($"{head}|{a.End1}|{a.End2}|{a.Role1}|{a.Role2}|{a.Multiplicity1}|{a.Multiplicity2}|{a.Aggregation}|nav={a.Navigable1}/{a.Navigable2}");
                    break;
                case UmlGeneralization g:
                    lines.Add($"{head}|{g.Specific}|{g.General}");
                    break;
                case UmlDependency d:
                    lines.Add($"{head}|{d.Client}|{d.Supplier}");
                    break;
                default:
                    lines.Add(head);
                    break;
            }
        }
        return lines;
    }

    // ---- körútak ----

    [Fact]
    public void Lab02_ImportExportImport_IsIdentical()
    {
        var original = ImportFile(Sample("lab02_3.xmi"));

        var again = RoundTrip(original);

        Assert.Equal(Describe(original), Describe(again));
    }

    [Fact]
    public void Lab02_Export_KeepsOriginalXmiIds()
    {
        var model = ImportFile(Sample("lab02_3.xmi"));
        var xml = XmiCoreExporter.ToXml(model);

        foreach (var id in new[] { "_Sa0ItLdBEfGxWbnUAPLcOg", "_Sa0IvLdBEfGxWbnUAPLcOg", "_Sa0IurdBEfGxWbnUAPLcOg",
                                    "_Sa0I0LdBEfGxWbnUAPLcOg", "_Sa0I_LdBEfGxWbnUAPLcOg", "_Sa0IsLdBEfGxWbnUAPLcOg" })
            Assert.Contains($"xmi:id=\"{id}\"", xml);
    }

    [Fact]
    public void Export_IsDeterministic()
    {
        var model = ImportFile(Sample("lab02_3.xmi"));
        Assert.Equal(XmiCoreExporter.ToXml(model), XmiCoreExporter.ToXml(model));
    }

    [Fact]
    public void Export_UsesTheObjingDialect()
    {
        var document = XmiCoreExporter.Export(ImportFile(Sample("lab02_3.xmi")));
        var root = document.Root!;

        Assert.Equal(Uml + "Model", root.Name);
        Assert.Equal("2.1", (string?)root.Attribute(Xmi + "version"));
        Assert.Equal("lab02_3", (string?)root.Attribute("name"));
        Assert.Equal("Objing", (string?)root.Element("eAnnotations")!.Attribute("source"));

        var types = root.Elements("packagedElement").Select(e => (string?)e.Attribute(Xmi + "type")).ToList();
        Assert.Equal(6, types.Count(t => t == "uml:Class"));
        Assert.Equal(5, types.Count(t => t is "uml:Association" or "uml:Dependency")); // 4 asszociáció + 1 függőség
        Assert.Contains("uml:Enumeration", types);
    }

    [Fact]
    public void Export_HasNoDoctype_AndNoBom()
    {
        var model = ImportFile(Sample("lab02_3.xmi"));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiCoreExporter.Save(model, path);

            Assert.False(File.Exists(path + ".tmp"));
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

            var text = Encoding.UTF8.GetString(bytes);
            Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<!DOCTYPE", text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- szerkezet: az Objing módja ----

    private static (UmlModel Model, UmlClass Table, UmlClass Order, UmlAssociation Association) TableOrder()
    {
        var model = new UmlModel { Name = "m" };
        var table = new UmlClass(new ElementId("_table")) { Name = "Table" };
        var order = new UmlClass(new ElementId("_order")) { Name = "Order" };
        // End1 = Order (az attribútum típusa), End2 = Table (az attribútum tulajdonosa), mint az importnál.
        var association = new UmlAssociation(new ElementId("_assoc"), order.Id, table.Id)
        {
            Role1 = "order", Role2 = "owner", Multiplicity1 = "0..*", Multiplicity2 = "1",
            Aggregation = AggregationKind.Composite,
            Navigable2 = false, // az End2 típusú vég az asszociáció ownedEnd-je
        };
        foreach (var e in new UmlElement[] { table, order, association }) model.Add(e);
        return (model, table, order, association);
    }

    [Fact]
    public void Association_EndsFollowObjingShape()
    {
        var (model, _, _, _) = TableOrder();
        var root = XmiCoreExporter.Export(model).Root!;

        var tableElement = root.Elements("packagedElement").Single(e => (string?)e.Attribute("name") == "Table");
        var endOne = tableElement.Element("ownedAttribute")!;
        Assert.Equal("order", (string?)endOne.Attribute("name"));
        Assert.Equal("_order", (string?)endOne.Attribute("type"));
        Assert.Equal("_assoc", (string?)endOne.Attribute("association"));
        Assert.Null(endOne.Attribute("aggregation"));
        Assert.Equal("*", (string?)endOne.Element("upperValue")!.Attribute("value"));

        var association = root.Elements("packagedElement").Single(e => (string?)e.Attribute(Xmi + "type") == "uml:Association");
        var endTwo = association.Element("ownedEnd")!;
        Assert.Equal("_table", (string?)endTwo.Attribute("type"));
        Assert.Equal("composite", (string?)endTwo.Attribute("aggregation"));
        Assert.Equal((string?)association.Attribute("memberEnd"),
            (string?)endOne.Attribute(Xmi + "id") + " " + (string?)endTwo.Attribute(Xmi + "id"));
    }

    [Fact]
    public void Generalization_IsFirstChildOfSpecific_DependencyAddsClientDependency()
    {
        var model = new UmlModel();
        var a = new UmlClass(new ElementId("_a")) { Name = "A" };
        var b = new UmlClass(new ElementId("_b")) { Name = "B" };
        model.Add(a);
        model.Add(b);
        model.Add(new UmlGeneralization(new ElementId("_gen"), a.Id, b.Id));
        model.Add(new UmlDependency(new ElementId("_dep1"), a.Id, b.Id));
        model.Add(new UmlDependency(new ElementId("_dep2"), a.Id, b.Id));
        var root = XmiCoreExporter.Export(model).Root!;

        var aElement = root.Elements("packagedElement").Single(e => (string?)e.Attribute("name") == "A");
        Assert.Equal("generalization", aElement.Elements().First().Name.LocalName);
        Assert.Equal("_b", (string?)aElement.Element("generalization")!.Attribute("general"));
        Assert.Equal("_dep1 _dep2", (string?)aElement.Attribute("clientDependency"));
    }

    // ---- teljes funkciókör ----

    private static UmlModel FullFeatureModel()
    {
        var model = new UmlModel { Name = "full", Id = new ElementId("_model") };

        var package = new UmlPackage(new ElementId("_pkg")) { Name = "shop" };
        var status = new UmlEnumeration(new ElementId("_status")) { Name = "Status", OwnerId = package.Id };
        status.Literals.AddRange(new[] { "ACTIVE", "INACTIVE" });

        var account = new UmlClass(new ElementId("_account")) { Name = "Account", OwnerId = package.Id, IsAbstract = true };
        var payer = new UmlInterface(new ElementId("_payer")) { Name = "IPayer", OwnerId = package.Id };
        var saving = new UmlClass(new ElementId("_saving")) { Name = "SavingAccount", OwnerId = package.Id };

        foreach (var command in new[]
        {
            ClassDiagramCommands.AddProperty(account, "- balance: int [1] = 0"),
            ClassDiagramCommands.AddProperty(account, "static + count: Integer"),
            ClassDiagramCommands.AddProperty(account, "# state: Status"),
            ClassDiagramCommands.AddProperty(account, "~ created: EDate [0..1]"),
            ClassDiagramCommands.AddProperty(account, "+ tags: List<String> [0..*]"),
            ClassDiagramCommands.AddOperation(account, "+ deposit(amount: double, note: String): void"),
            ClassDiagramCommands.AddOperation(account, "abstract # fee(): EDouble"),
            ClassDiagramCommands.AddOperation(account, "static + open(owner: Account): Account"),
            ClassDiagramCommands.AddOperation(payer, "+ pay(a: Account)"),
        })
            command!.Execute();

        foreach (var e in new UmlElement[] { package, status, account, payer, saving }) model.Add(e);

        model.Add(new UmlGeneralization(new ElementId("_gen"), saving.Id, account.Id) { OwnerId = saving.Id });
        model.Add(new UmlDependency(new ElementId("_dep"), account.Id, payer.Id) { Name = "uses", OwnerId = package.Id });
        model.Add(new UmlAssociation(new ElementId("_assoc"), saving.Id, account.Id)
        {
            Role1 = "savings", Role2 = "main", Multiplicity1 = "1..*", Multiplicity2 = "0..1",
            Aggregation = AggregationKind.Shared, Name = "links", OwnerId = package.Id,
        });
        return model;
    }

    [Fact]
    public void FullFeatureModel_SurvivesExportAndImport()
    {
        var original = FullFeatureModel();

        var again = RoundTrip(original);

        Assert.Equal(Describe(original), Describe(again));
    }

    [Fact]
    public void Types_AreResolvedToReferencesHrefsOrLocalPrimitives()
    {
        var root = XmiCoreExporter.Export(FullFeatureModel()).Root!;
        var account = root.Descendants("packagedElement").Single(e => (string?)e.Attribute("name") == "Account");

        string TypeOf(string attribute) => attribute;
        var state = account.Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "state");
        Assert.Equal("_status", (string?)state.Attribute("type")); // modellbeli felsorolás: azonosító

        var count = account.Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "count");
        Assert.EndsWith("UMLPrimitiveTypes.library.uml#Integer", (string?)count.Element("type")!.Attribute("href"));

        var created = account.Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "created");
        Assert.EndsWith("EcorePrimitiveTypes.library.uml#EDate", (string?)created.Element("type")!.Attribute("href"));

        // az ismeretlen típus ("int", "List<String>") helyi PrimitiveType, a hivatkozás nem lóg
        var balance = account.Elements("ownedAttribute").Single(a => (string?)a.Attribute("name") == "balance");
        var localId = (string?)balance.Attribute("type");
        Assert.NotNull(root.Elements("packagedElement").SingleOrDefault(e =>
            (string?)e.Attribute(Xmi + "id") == localId && (string?)e.Attribute(Xmi + "type") == "uml:PrimitiveType"));
        _ = TypeOf("");
    }

    [Fact]
    public void AllIdsAreUnique_AndAllReferencesResolve()
    {
        var root = XmiCoreExporter.Export(FullFeatureModel()).Root!;

        var ids = root.DescendantsAndSelf().Select(e => (string?)e.Attribute(Xmi + "id")).Where(i => i is not null).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());

        var known = ids.ToHashSet();
        foreach (var attribute in new[] { "type", "general", "supplier", "client", "association" })
            foreach (var value in root.Descendants().Select(e => (string?)e.Attribute(attribute)).Where(v => v is not null))
                Assert.Contains(value!, known);
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("0..1", "0..1")]
    [InlineData("0..*", "0..*")]
    [InlineData("1..*", "1..*")]
    [InlineData("2..5", "2..5")]
    [InlineData("*", "0..*")] // a "*" jelentése 0..*, ezért normalizálódik
    public void Multiplicity_RoundTrips(string written, string expected)
    {
        var model = new UmlModel();
        var c = new UmlClass(new ElementId("_c")) { Name = "C" };
        c.Properties.Add(new UmlProperty(new ElementId("_p")) { Name = "p", Type = "String", Multiplicity = written });
        model.Add(c);

        var again = RoundTrip(model);

        Assert.Equal(expected, ((UmlClass)again.Find(new ElementId("_c"))!).Properties.Single().Multiplicity);
    }

    [Fact]
    public void InvalidMultiplicity_IsNotWritten()
    {
        var model = new UmlModel();
        var c = new UmlClass(new ElementId("_c")) { Name = "C" };
        c.Properties.Add(new UmlProperty(new ElementId("_p")) { Name = "p", Type = "String", Multiplicity = "many" });
        model.Add(c);

        var xml = XmiCoreExporter.ToXml(model);

        Assert.DoesNotContain("upperValue", xml);
        Assert.Null(((UmlClass)RoundTrip(model).Find(new ElementId("_c"))!).Properties.Single().Multiplicity);
    }

    [Fact]
    public void SpecialCharactersInNames_AreEscaped()
    {
        var model = new UmlModel { Name = "a & b < c" };
        model.Add(new UmlClass(new ElementId("_c")) { Name = "Ő \"quoted\" <tag> & űrlap" });

        var again = RoundTrip(model);

        Assert.Equal("a & b < c", again.Name);
        Assert.Equal("Ő \"quoted\" <tag> & űrlap", again.Find(new ElementId("_c"))!.Name);
    }

    [Fact]
    public void EmptyModel_ExportsAndImports()
    {
        var again = RoundTrip(new UmlModel { Name = "empty" });
        Assert.Equal("empty", again.Name);
        Assert.Empty(again.Elements);
    }

    [Fact]
    public void ModelId_SurvivesProjectSaveAndLoad()
    {
        var model = ImportFile(Sample("lab02_3.xmi"));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = model }, path);
            var loaded = new UmlProjectStore().Load(path);

            Assert.Equal(model.Id, loaded.Model.Id);
            Assert.Equal(XmiCoreExporter.ToXml(model), XmiCoreExporter.ToXml(loaded.Model));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
