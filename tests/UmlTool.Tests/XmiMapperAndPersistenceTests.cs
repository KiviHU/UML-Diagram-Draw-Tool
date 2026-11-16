using XmiClassDiagramImporter = EclipseUML2Integration.XmiClassDiagramImporter;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
using UmlTool.Persistence;
using Xunit;

namespace UmlTool.Tests;

public class XmiMapperAndPersistenceTests
{
    private static string Sample(string name) =>
        Path.Combine(AppContext.BaseDirectory, "samples", name);

    private static XmiMappingResult MapLab02() =>
        XmiToCoreMapper.Map(new XmiClassDiagramImporter().Import(Sample("lab02_3.xmi")));

    private static UmlClass Class(UmlModel model, string name) =>
        model.Elements.OfType<UmlClass>().Single(c => c.Name == name);

    [Fact]
    public void Lab02_MapsClassesWithMembers()
    {
        var model = MapLab02().Model;

        Assert.Equal("lab02_3", model.Name);
        Assert.Equal(
            new[] { "Guest", "Item", "LoyalGuest", "Order", "Reservation", "Table" },
            model.Elements.OfType<UmlClass>().Select(c => c.Name!).OrderBy(n => n));
        Assert.Single(model.Elements.OfType<UmlEnumeration>());

        var table = Class(model, "Table");
        // Az "order" az asszociáció vége, nem tulajdonság.
        Assert.Equal(new[] { "chairs", "id" }, table.Properties.Select(p => p.Name));
        Assert.Equal("Integer", table.Properties[0].Type);
    }

    [Fact]
    public void Lab02_KeepsOriginalXmiIds()
    {
        var model = MapLab02().Model;
        Assert.NotNull(model.Find(new ElementId("_Sa0ItLdBEfGxWbnUAPLcOg")));
        Assert.Equal("Table", model.Find(new ElementId("_Sa0ItLdBEfGxWbnUAPLcOg"))!.Name);
    }

    [Fact]
    public void Lab02_ReturnParameterBecomesReturnType()
    {
        var calc = Class(MapLab02().Model, "Order").Operations.Single(o => o.Name == "calcPrice");
        Assert.Equal("EDouble", calc.ReturnType);
        Assert.Empty(calc.Parameters);
    }

    [Fact]
    public void Lab02_MapsRelationships()
    {
        var model = MapLab02().Model;
        var loyal = Class(model, "LoyalGuest");
        var guest = Class(model, "Guest");

        var generalization = Assert.Single(model.Elements.OfType<UmlGeneralization>());
        Assert.Equal(loyal.Id, generalization.Specific);
        Assert.Equal(guest.Id, generalization.General);

        var dependency = Assert.Single(model.Elements.OfType<UmlDependency>());
        Assert.Equal(Class(model, "Item").Id, dependency.Client);

        Assert.True(model.Elements.OfType<UmlAssociation>().Count() >= 3);
    }

    [Fact]
    public void Lab02_CompositeDiamondIsOnReservationSide()
    {
        var model = MapLab02().Model;
        var reservation = Class(model, "Reservation");
        var association = model.Elements.OfType<UmlAssociation>()
            .Single(a => a.Aggregation == AggregationKind.Composite);

        Assert.Equal(reservation.Id, association.End1);
        Assert.Equal(Class(model, "Guest").Id, association.End2);
    }

    [Fact]
    public void Lab02_DiagramShowsEveryNodeAndEdgeConsistently()
    {
        var result = MapLab02();
        var nodeIds = result.Diagram.Nodes.Select(n => n.ElementId).ToHashSet();

        Assert.Equal(7, result.Diagram.Nodes.Count); // 6 osztály + 1 felsorolás
        Assert.NotEmpty(result.Diagram.Edges);
        Assert.All(result.Diagram.Edges, e =>
        {
            Assert.Contains(e.SourceNodeId, nodeIds);
            Assert.Contains(e.TargetNodeId, nodeIds);
        });
        Assert.Contains(result.Diagram, result.Model.Diagrams);
        // Nincs két csomópont ugyanazon a helyen.
        Assert.Equal(result.Diagram.Nodes.Count, result.Diagram.Nodes.Select(n => n.Position).Distinct().Count());
    }

    [Fact]
    public void Project_SaveLoad_RoundTrip()
    {
        var original = MapLab02();
        var store = new UmlProjectStore();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");

        try
        {
            store.Save(new UmlProject { Model = original.Model }, path);
            Assert.False(File.Exists(path + ".tmp"));

            var loaded = store.Load(path);

            Assert.Equal(original.Model.Name, loaded.Model.Name);
            Assert.Equal(original.Model.Elements.Count, loaded.Model.Elements.Count);

            foreach (var element in original.Model.Elements)
            {
                var copy = loaded.Model.Find(element.Id);
                Assert.NotNull(copy);
                Assert.Equal(element.GetType(), copy!.GetType());
                Assert.Equal(element.Name, copy.Name);
            }

            var table = Class(loaded.Model, "Table");
            Assert.Equal(Class(original.Model, "Table").Properties.Select(p => p.Name), table.Properties.Select(p => p.Name));

            var diagram = Assert.Single(loaded.Diagrams);
            Assert.Equal(original.Diagram.Nodes.Count, diagram.Nodes.Count);
            Assert.Equal(original.Diagram.Edges.Count, diagram.Edges.Count);
            Assert.Equal(original.Diagram.Nodes[2].Position, diagram.Nodes[2].Position);
            Assert.Equal(original.Diagram.Nodes[2].Size, diagram.Nodes[2].Size);

            // Mentés–betöltés–mentés: a második fájl bájtra egyezik az elsővel.
            var path2 = path + "2";
            store.Save(loaded, path2);
            Assert.Equal(File.ReadAllText(path), File.ReadAllText(path2));
            File.Delete(path2);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_RejectsNewerFormat()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        File.WriteAllText(path, "{ \"formatVersion\": 99, \"elements\": [], \"diagrams\": [] }");
        try
        {
            Assert.Throws<InvalidDataException>(() => new UmlProjectStore().Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_RejectsBrokenJson()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        File.WriteAllText(path, "{ nem json");
        try
        {
            Assert.Throws<InvalidDataException>(() => new UmlProjectStore().Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
