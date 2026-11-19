using System.Numerics;
using System.Xml.Linq;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using Xunit;

namespace UmlTool.Tests;

public class UseCaseXmiTests
{
    private static readonly XNamespace XmiNs = "http://schema.omg.org/spec/XMI/2.1";

    private sealed class Scene
    {
        public UmlModel Model { get; } = new() { Name = "Repülés" };
        public Diagram Diagram { get; } = new(ElementId.New(), "Repülés", DiagramKind.UseCase);
        public UmlSubject Subject { get; }
        public UmlActor Passenger { get; }
        public UmlActor Priority { get; }
        public UmlActor Pilot { get; }
        public UmlUseCase Prep { get; }
        public UmlUseCase CheckIn { get; }
        public UmlUseCase Seat { get; }
        public UmlUseCase Landing { get; }
        public UmlUseCase Emergency { get; }
        public UmlAssociation Association { get; }
        public UmlExtend SeatExtend { get; }
        public UmlExtend EmergencyExtend { get; }
        public UmlInclude Include { get; }
        public UmlGeneralization ActorGeneralization { get; }
        public UmlGeneralization CaseGeneralization { get; }

        public Scene()
        {
            Model.Diagrams.Add(Diagram);
            var subjectCreated = UseCaseCommands.CreateSubject(Model, Diagram, new Vector2(0, 0), "Repülés", new Vector2(400, 520));
            subjectCreated.Command.Execute();
            Subject = subjectCreated.Subject;

            UmlActor Actor(string name, ActorRole role, float y)
            {
                var created = UseCaseCommands.CreateActor(Model, Diagram, new Vector2(-300, y), name, role);
                created.Command.Execute();
                return created.Actor;
            }
            UmlUseCase Case(string name, float y)
            {
                var created = UseCaseCommands.CreateUseCase(Model, Diagram, new Vector2(60, y), name);
                created.Command.Execute();
                return created.UseCase;
            }

            Passenger = Actor("Utas", ActorRole.Primary, 0);
            Priority = Actor("Elsőbbségi utas", ActorRole.None, 150);
            Pilot = Actor("Pilóta", ActorRole.Secondary, 300);
            Prep = Case("Előkészítés", 60);
            CheckIn = Case("Check-in", 140);
            Seat = Case("Helyválasztás", 220);
            Landing = Case("Landolás", 300);
            Emergency = Case("Vészlandolás", 380);
            Assert.All(new[] { Prep, CheckIn, Seat, Landing, Emergency }, u => Assert.Equal(Subject.Id, u.SubjectId));
            UseCaseCommands.SetExtensionPoints(CheckIn, new[] { "helyválasztás" }).Execute();
            UseCaseCommands.SetExtensionPoints(Landing, new[] { "vészhelyzet", "kényszer" }).Execute();

            T Connect<T>(UseCaseConnection kind, UmlElement from, UmlElement to) where T : UmlRelationship
            {
                var created = UseCaseCommands.Connect(Model, Diagram, kind, from.Id, to.Id);
                created.Command.Execute();
                return (T)created.Relationship;
            }

            Association = Connect<UmlAssociation>(UseCaseConnection.Association, Passenger, Prep);
            UseCaseCommands.SetMultiplicity(Association, actorEnd: true, "1")!.Execute();
            UseCaseCommands.SetMultiplicity(Association, actorEnd: false, "0..*")!.Execute();
            Connect<UmlAssociation>(UseCaseConnection.Association, Pilot, Landing);
            ActorGeneralization = Connect<UmlGeneralization>(UseCaseConnection.Generalization, Priority, Passenger);
            CaseGeneralization = Connect<UmlGeneralization>(UseCaseConnection.Generalization, Emergency, Landing);
            Include = Connect<UmlInclude>(UseCaseConnection.Include, Prep, CheckIn);
            SeatExtend = Connect<UmlExtend>(UseCaseConnection.Extend, Seat, CheckIn);
            UseCaseCommands.SetExtensionPoint(SeatExtend, "helyválasztás").Execute();
            UseCaseCommands.SetCondition(SeatExtend, "elsőbbségi utas").Execute();
            EmergencyExtend = Connect<UmlExtend>(UseCaseConnection.Extend, Emergency, Landing);
            UseCaseCommands.SetExtensionPoint(EmergencyExtend, "vészhelyzet").Execute();
        }
    }

    private static string Temp() => Path.Combine(Path.GetTempPath(), "umltool_" + Guid.NewGuid().ToString("N") + ".xmi");

    private static XmiMappingResult RoundTrip(UmlModel model)
    {
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(model, path);
            Assert.Equal(XmiDiagramKind.UseCase, XmiFileKind.Detect(path));
            return XmiUseCaseMapper.Map(new Dto.XmiUseCaseDiagramImporter().Import(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- export ----

    [Fact]
    public void Export_WritesActorsUseCasesSubjectAndRelationships()
    {
        var s = new Scene();
        var xml = XmiCoreExporter.ToXml(s.Model);
        var document = XDocument.Parse(xml);

        foreach (var type in new[] { "uml:Actor", "uml:UseCase", "uml:Component", "uml:Association", "uml:Constraint" })
            Assert.Contains("\"" + type + "\"", xml);

        var ids = document.Descendants().Select(e => (string?)e.Attribute(XmiNs + "id")).Where(id => id is not null).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count()); // minden xmi:id egyedi

        Element(document, s.CheckIn.Id).Elements("extensionPoint").Single(); // a Check-in egy pontja
        Assert.Equal(2, Element(document, s.Landing.Id).Elements("extensionPoint").Count());
        Assert.Equal(s.Subject.Id.Value, (string?)Element(document, s.Prep.Id).Attribute("subject"));

        var include = Element(document, s.Prep.Id).Elements("include").Single();
        Assert.Equal(s.CheckIn.Id.Value, (string?)include.Attribute("addition"));
        Assert.Equal(s.Include.Id.Value, (string?)include.Attribute(XmiNs + "id"));

        var extend = Element(document, s.Seat.Id).Elements("extend").Single();
        Assert.Equal(s.CheckIn.Id.Value, (string?)extend.Attribute("extendedCase"));
        var point = Element(document, s.CheckIn.Id).Elements("extensionPoint").Single();
        Assert.Equal((string?)point.Attribute(XmiNs + "id"), (string?)extend.Attribute("extensionLocation"));
        Assert.Equal("elsőbbségi utas", (string?)extend.Descendants("specification").Single().Attribute("value"));

        Assert.Equal(s.Passenger.Id.Value, (string?)Element(document, s.Priority.Id).Element("generalization")!.Attribute("general"));
        Assert.Equal(s.Landing.Id.Value, (string?)Element(document, s.Emergency.Id).Element("generalization")!.Attribute("general"));
    }

    private static XElement Element(XDocument document, ElementId id) =>
        document.Descendants().Single(e => (string?)e.Attribute(XmiNs + "id") == id.Value);

    [Fact]
    public void Export_RoleAndSubjectTravelInUmlToolAnnotations()
    {
        var s = new Scene();
        var document = XDocument.Parse(XmiCoreExporter.ToXml(s.Model));

        string? Role(UmlActor actor) => Element(document, actor.Id).Elements("eAnnotations")
            .Where(a => (string?)a.Attribute("source") == "UmlTool").SelectMany(a => a.Elements("details"))
            .Where(d => (string?)d.Attribute("key") == "role").Select(d => (string?)d.Attribute("value")).SingleOrDefault();

        Assert.Equal("primary", Role(s.Passenger));
        Assert.Equal("secondary", Role(s.Pilot));
        Assert.Null(Role(s.Priority));
        Assert.Equal("uml:Component", (string?)Element(document, s.Subject.Id).Attribute(XmiNs + "type"));
    }

    [Fact]
    public void Export_UseCaseAssociationEndsAreOwnedByTheAssociation()
    {
        var s = new Scene();
        var document = XDocument.Parse(XmiCoreExporter.ToXml(s.Model));

        var association = Element(document, s.Association.Id);
        Assert.Equal(2, association.Elements("ownedEnd").Count()); // a használati eset kapcsolat nem navigálható: nincs attribútum az osztályban
        Assert.Empty(Element(document, s.Passenger.Id).Elements("ownedAttribute"));
        Assert.Equal(2, association.Descendants("upperValue").Count());
    }

    // ---- körút ----

    [Fact]
    public void RoundTrip_KeepsElementsRolesSubjectsAndExtensionPoints()
    {
        var s = new Scene();
        var result = RoundTrip(s.Model);

        Assert.Empty(result.Skipped);
        Assert.Equal(DiagramKind.UseCase, result.Diagram.Kind);
        Assert.Equal(s.Model.Id, result.Model.Id);

        foreach (var actor in new[] { s.Passenger, s.Priority, s.Pilot })
        {
            var back = (UmlActor)result.Model.Find(actor.Id)!;
            Assert.Equal((actor.Name, actor.Role), (back.Name, back.Role));
        }
        foreach (var useCase in new[] { s.Prep, s.CheckIn, s.Seat, s.Landing, s.Emergency })
        {
            var back = (UmlUseCase)result.Model.Find(useCase.Id)!;
            Assert.Equal(useCase.Name, back.Name);
            Assert.Equal(useCase.SubjectId, back.SubjectId);
            Assert.Equal(useCase.ExtensionPoints, back.ExtensionPoints);
        }
        Assert.Equal("Repülés", ((UmlSubject)result.Model.Find(s.Subject.Id)!).Name);
        Assert.Equal(s.Model.Elements.Count, result.Model.Elements.Count);
    }

    [Fact]
    public void RoundTrip_KeepsRelationshipsMultiplicitiesAndExtendDetails()
    {
        var s = new Scene();
        var result = RoundTrip(s.Model);

        var association = (UmlAssociation)result.Model.Find(s.Association.Id)!;
        Assert.Equal((s.Passenger.Id, s.Prep.Id), (association.End1, association.End2)); // normalizált: az első vég a szereplő
        Assert.Equal(("1", "0..*"), (association.Multiplicity1, association.Multiplicity2));

        var include = (UmlInclude)result.Model.Find(s.Include.Id)!;
        Assert.Equal((s.Prep.Id, s.CheckIn.Id), (include.Including, include.Included));

        var seat = (UmlExtend)result.Model.Find(s.SeatExtend.Id)!;
        Assert.Equal((s.Seat.Id, s.CheckIn.Id, "helyválasztás", "elsőbbségi utas"), (seat.Extension, seat.Base, seat.ExtensionPoint, seat.Condition));
        var emergency = (UmlExtend)result.Model.Find(s.EmergencyExtend.Id)!;
        Assert.Equal(("vészhelyzet", null), (emergency.ExtensionPoint, emergency.Condition));

        var actors = (UmlGeneralization)result.Model.Find(s.ActorGeneralization.Id)!;
        Assert.Equal((s.Priority.Id, s.Passenger.Id), (actors.Specific, actors.General));
        var cases = (UmlGeneralization)result.Model.Find(s.CaseGeneralization.Id)!;
        Assert.Equal((s.Emergency.Id, s.Landing.Id), (cases.Specific, cases.General));

        Assert.Equal(7, result.Diagram.Edges.Count); // 2 asszociáció, 2 általánosítás, 1 include, 2 extend
        Assert.Equal(9, result.Diagram.Nodes.Count); // 1 rendszerhatár, 3 szereplő, 5 használati eset
        var errors = ModelValidator.Validate(result.Model).Where(i => i.Severity == ValidationSeverity.Error).ToList();
        Assert.Empty(errors);
    }

    [Fact]
    public void RoundTrip_ThenLayout_PutsTheUseCasesInsideTheirFrame()
    {
        var s = new Scene();
        var result = RoundTrip(s.Model);

        DiagramLayouts.For(DiagramKind.UseCase).Compute(result.Diagram, result.Model).ApplyTo(result.Diagram);

        var frame = result.Diagram.Nodes.Single(n => n.ElementId == s.Subject.Id);
        foreach (var useCase in new[] { s.Prep, s.CheckIn, s.Seat, s.Landing, s.Emergency })
        {
            var node = result.Diagram.Nodes.Single(n => n.ElementId == useCase.Id);
            Assert.True(node.Position.X >= frame.Position.X && node.Position.X + node.Size.X <= frame.Position.X + frame.Size.X);
        }
    }

    // ---- nem támogatott, hiányos és fájltípus ----

    private static Dto.UmlUseCaseDiagram Dto2()
    {
        var diagram = new Dto.UmlUseCaseDiagram { Id = "m1", Name = "d" };
        diagram.Actors.Add(new Dto.UmlActorElement { Id = "a1", Name = "Utas" });
        diagram.UseCases.Add(new Dto.UmlUseCaseElement { Id = "u1", Name = "Check-in" });
        diagram.UseCases.Add(new Dto.UmlUseCaseElement { Id = "u2", Name = "Hely" });
        return diagram;
    }

    [Fact]
    public void Mapper_SkipsMixedGeneralizationsDanglingIncludesAndAssociationsWithoutAnActor()
    {
        var dto = Dto2();
        dto.Actors[0].Generalizations.Add(new Dto.UmlGeneralization { Id = "g1", Metaclass = "Generalization", GeneralId = "u1" }); // szereplő → eset
        dto.UseCases[0].Includes.Add(new Dto.UmlIncludeElement { Id = "i1", AdditionId = "nincs" });
        dto.UseCases[1].Extends.Add(new Dto.UmlExtendElement { Id = "e1", ExtendedCaseId = "nincs" });

        var association = new Dto.UmlAssociation { Id = "as1", MemberEndIds = new List<string> { "x1", "x2" } };
        association.OwnedEnds.Add(new Dto.UmlProperty { Id = "x1", Type = new Dto.UmlTypeReference { Id = "u1" } });
        association.OwnedEnds.Add(new Dto.UmlProperty { Id = "x2", Type = new Dto.UmlTypeReference { Id = "u2" } }); // két használati eset
        dto.Associations.Add(association);

        var result = XmiUseCaseMapper.Map(dto);

        Assert.Equal(new[] { "Generalization", "Include", "Extend", "Association" }.OrderBy(x => x), result.Skipped.OrderBy(x => x));
        Assert.Empty(result.Model.Elements.OfType<UmlRelationship>());
        Assert.Empty(result.Diagram.Edges);
        Assert.Equal(3, result.Diagram.Nodes.Count);
    }

    [Fact]
    public void Mapper_ExtendKeepsTheExtensionPointNameWhenItIsNotAnExtensionPointOfTheBase()
    {
        var dto = Dto2();
        dto.UseCases[1].Extends.Add(new Dto.UmlExtendElement
        {
            Id = "e1", ExtendedCaseId = "u1", ExtensionLocationId = null, ExtensionPointName = "saját pont", Condition = "ha kell",
        });

        var result = XmiUseCaseMapper.Map(dto);

        var extend = Assert.Single(result.Model.Elements.OfType<UmlExtend>());
        Assert.Equal(("saját pont", "ha kell"), (extend.ExtensionPoint, extend.Condition));
        Assert.Empty(result.Skipped);
    }

    [Fact]
    public void Importer_ReadsASubjectByAnnotationAndTheActorRole_AndRejectsFilesWithoutUseCaseElements()
    {
        const string xmi = """
            <?xml version="1.0" encoding="UTF-8"?>
            <uml:Model xmi:version="2.1" xmlns:xmi="http://schema.omg.org/spec/XMI/2.1" xmlns:uml="http://www.eclipse.org/uml2/3.0.0/UML" xmi:id="m" name="M">
              <packagedElement xmi:type="uml:Component" xmi:id="sys" name="Rendszer">
                <eAnnotations xmi:id="sys_a" source="UmlTool"><details xmi:id="sys_d" key="kind" value="subject"/></eAnnotations>
              </packagedElement>
              <packagedElement xmi:type="uml:Class" xmi:id="plain" name="Nem rendszerhatár"/>
              <packagedElement xmi:type="uml:Actor" xmi:id="a" name="Utas">
                <eAnnotations xmi:id="a_a" source="UmlTool"><details xmi:id="a_d" key="role" value="secondary"/></eAnnotations>
              </packagedElement>
              <packagedElement xmi:type="uml:UseCase" xmi:id="u" name="Eset" subject="sys"/>
            </uml:Model>
            """;
        var path = Temp();
        try
        {
            File.WriteAllText(path, xmi);
            var dto = new Dto.XmiUseCaseDiagramImporter().Import(path);

            Assert.Equal("secondary", dto.Actors.Single().Role);
            Assert.Equal("sys", Assert.Single(dto.Subjects).Id); // a sima osztály nem rendszerhatár
            Assert.Equal("sys", dto.UseCases.Single().SubjectId);

            var empty = "<?xml version=\"1.0\"?><uml:Model xmi:version=\"2.1\" xmlns:xmi=\"http://schema.omg.org/spec/XMI/2.1\" "
                        + "xmlns:uml=\"http://www.eclipse.org/uml2/3.0.0/UML\" xmi:id=\"m\"><packagedElement xmi:type=\"uml:Package\" xmi:id=\"p\"/></uml:Model>";
            File.WriteAllText(path, empty);
            Assert.Throws<InvalidDataException>(() => new Dto.XmiUseCaseDiagramImporter().Import(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FileKind_UseCaseFilesAreDetected_AssociationsAloneStillMeanAClassDiagram()
    {
        var s = new Scene();
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(s.Model, path);
            Assert.Equal(XmiDiagramKind.UseCase, XmiFileKind.Detect(path)); // van benne uml:Association is

            s.Model.Add(new UmlClass(ElementId.New()) { Name = "C" });
            XmiCoreExporter.Save(s.Model, path);
            Assert.Equal(XmiDiagramKind.Class, XmiFileKind.Detect(path));

            var onlyAssociation = new UmlModel();
            var a = new UmlClass(ElementId.New()) { Name = "A" };
            var b = new UmlClass(ElementId.New()) { Name = "B" };
            onlyAssociation.Add(a);
            onlyAssociation.Add(b);
            onlyAssociation.Add(new UmlAssociation(ElementId.New(), a.Id, b.Id));
            XmiCoreExporter.Save(onlyAssociation, path);
            Assert.Equal(XmiDiagramKind.Class, XmiFileKind.Detect(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AppState_ImportXmi_OpensAUseCaseFile()
    {
        var s = new Scene();
        var path = Temp();
        try
        {
            XmiCoreExporter.Save(s.Model, path);
            var state = new UmlTool.App.AppState();
            state.ImportXmi(path);

            Assert.Null(state.LastError);
            Assert.Equal(DiagramKind.UseCase, state.ActiveDiagram!.Kind);
            Assert.Equal(9, state.ActiveDiagram.Nodes.Count);
            Assert.True(state.NeedsFit);
            Assert.NotNull(state.SelectTool!.AfterMove);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
