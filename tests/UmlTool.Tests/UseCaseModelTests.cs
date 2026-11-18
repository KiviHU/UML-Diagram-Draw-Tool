using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Persistence;
using Xunit;

namespace UmlTool.Tests;

public class UseCaseModelTests
{
    private sealed class Scene
    {
        public UmlModel Model { get; } = new();
        public Diagram Diagram { get; } = new(ElementId.New(), "Repülés", DiagramKind.UseCase);

        public Scene() => Model.Diagrams.Add(Diagram);

        public UmlActor Actor(string name, Vector2 at, ActorRole role = ActorRole.None)
        {
            var (command, actor) = UseCaseCommands.CreateActor(Model, Diagram, at, name, role);
            command.Execute();
            return actor;
        }

        public UmlUseCase UseCase(string name, Vector2 at)
        {
            var (command, useCase) = UseCaseCommands.CreateUseCase(Model, Diagram, at, name);
            command.Execute();
            return useCase;
        }

        public UmlSubject Subject(string name, Vector2 at, Vector2? size = null)
        {
            var (command, subject) = UseCaseCommands.CreateSubject(Model, Diagram, at, name, size);
            command.Execute();
            return subject;
        }

        public UmlRelationship Connect(UseCaseConnection kind, UmlElement from, UmlElement to)
        {
            var (command, relationship) = UseCaseCommands.Connect(Model, Diagram, kind, from.Id, to.Id);
            command.Execute();
            return relationship;
        }

        public DiagramNode Node(UmlElement e) => Diagram.Nodes.Single(n => n.ElementId == e.Id);
    }

    // ---- elemek ----

    [Fact]
    public void CreateCommands_AddElementAndNode_AndUndo()
    {
        var s = new Scene();
        var (actorCommand, actor) = UseCaseCommands.CreateActor(s.Model, s.Diagram, new Vector2(10, 20), "Utas", ActorRole.Primary);
        actorCommand.Execute();
        var useCase = s.UseCase("Check-in", new Vector2(200, 20));

        Assert.Equal(ActorRole.Primary, actor.Role);
        Assert.Equal(UseCaseGeometry.ActorSize, s.Node(actor).Size);
        Assert.Equal(UseCaseGeometry.UseCaseSize, s.Node(useCase).Size);
        Assert.Equal(2, s.Diagram.Nodes.Count);

        actorCommand.Undo();
        Assert.Null(s.Model.Find(actor.Id));
        Assert.Single(s.Diagram.Nodes);
    }

    [Fact]
    public void SubjectIsABackdropNode_AndCapturesTheUseCasesUnderIt()
    {
        var s = new Scene();
        var inside = s.UseCase("Belül", new Vector2(100, 100));
        var outside = s.UseCase("Kívül", new Vector2(900, 100));

        var (command, subject) = UseCaseCommands.CreateSubject(s.Model, s.Diagram, new Vector2(50, 50), "Repülés");
        command.Execute();

        Assert.Equal(UseCaseGeometry.SubjectZOrder, s.Node(subject).ZOrder);
        Assert.Equal(subject.Id, inside.SubjectId);
        Assert.Null(outside.SubjectId);
        Assert.Equal(new[] { inside.Id }, UseCases.MembersOf(s.Model, subject.Id).Select(u => u.Id).ToArray());

        command.Undo();
        Assert.Null(inside.SubjectId);
        Assert.Null(s.Model.Find(subject.Id));
    }

    [Fact]
    public void NewUseCaseUnderASubject_JoinsIt_AndTheSmallestFrameWins()
    {
        var s = new Scene();
        var outer = s.Subject("Külső", new Vector2(0, 0), new Vector2(800, 600));
        var inner = s.Subject("Belső", new Vector2(100, 100), new Vector2(300, 200));

        var deep = s.UseCase("Mély", new Vector2(150, 130));
        var shallow = s.UseCase("Sekély", new Vector2(500, 400));
        var none = s.UseCase("Nincs", new Vector2(1500, 1500));

        Assert.Equal(inner.Id, deep.SubjectId);
        Assert.Equal(outer.Id, shallow.SubjectId);
        Assert.Null(none.SubjectId);
        Assert.Equal(inner.Id, UseCaseCommands.SubjectAt(s.Model, s.Diagram, new Vector2(200, 200)));
        Assert.Null(UseCaseCommands.SubjectAt(s.Model, s.Diagram, new Vector2(-50, -50)));
    }

    [Fact]
    public void ReassignSubjects_FollowsTheMove_AndUndoes()
    {
        var s = new Scene();
        var left = s.Subject("Bal", new Vector2(0, 0), new Vector2(300, 300));
        var right = s.Subject("Jobb", new Vector2(400, 0), new Vector2(300, 300));
        var useCase = s.UseCase("Eset", new Vector2(40, 100));
        var node = s.Node(useCase);
        Assert.Equal(left.Id, useCase.SubjectId);

        Assert.Null(UseCaseCommands.ReassignSubjects(s.Model, s.Diagram, new[] { node }, new Vector2(5, 0)));

        var delta = new Vector2(400, 0);
        var reassign = UseCaseCommands.ReassignSubjects(s.Model, s.Diagram, new[] { node }, delta);
        Assert.NotNull(reassign);
        new MoveNodesCommand(new[] { node }, delta).Execute();
        reassign!.Execute();
        Assert.Equal(right.Id, useCase.SubjectId);

        // A keret mozgatása magával viszi a benne állókat? Nem: a hozzárendelés a geometriából adódik.
        var leave = UseCaseCommands.ReassignSubjects(s.Model, s.Diagram, new[] { node }, new Vector2(0, 2000));
        leave!.Execute();
        Assert.Null(useCase.SubjectId);
        leave.Undo();
        Assert.Equal(right.Id, useCase.SubjectId);
    }

    // ---- kapcsolatok ----

    [Fact]
    public void CheckConnection_Matrix()
    {
        var s = new Scene();
        var a1 = s.Actor("A1", Vector2.Zero);
        var a2 = s.Actor("A2", new Vector2(0, 150));
        var u1 = s.UseCase("U1", new Vector2(200, 0));
        var u2 = s.UseCase("U2", new Vector2(200, 100));
        var subject = s.Subject("S", new Vector2(500, 500));

        UseCaseConnectionIssue Check(UseCaseConnection kind, UmlElement from, UmlElement to) =>
            UseCaseCommands.CheckConnection(s.Model, kind, from.Id, to.Id);

        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Association, a1, u1));
        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Association, u1, a1)); // bármelyik irányban
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, Check(UseCaseConnection.Association, a1, a2));
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, Check(UseCaseConnection.Association, u1, u2));

        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Generalization, a1, a2));
        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Generalization, u1, u2));
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, Check(UseCaseConnection.Generalization, a1, u1));

        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Include, u1, u2));
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, Check(UseCaseConnection.Include, a1, u1));
        Assert.Equal(UseCaseConnectionIssue.None, Check(UseCaseConnection.Extend, u2, u1));
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, Check(UseCaseConnection.Extend, u1, a1));

        Assert.Equal(UseCaseConnectionIssue.Self, Check(UseCaseConnection.Include, u1, u1));
        Assert.Equal(UseCaseConnectionIssue.NotAUseCaseElement, Check(UseCaseConnection.Association, a1, subject));
        Assert.Equal(UseCaseConnectionIssue.NotAUseCaseElement,
            UseCaseCommands.CheckConnection(s.Model, UseCaseConnection.Include, u1.Id, ElementId.New()));
    }

    [Fact]
    public void Connect_NormalizesAssociationEndsAndKeepsTheDrawnDirection()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", Vector2.Zero);
        var useCase = s.UseCase("Check-in", new Vector2(200, 0));

        var association = (UmlAssociation)s.Connect(UseCaseConnection.Association, useCase, actor); // az eset felől húzva

        Assert.Equal(actor.Id, association.End1);
        Assert.Equal(useCase.Id, association.End2);
        var edge = s.Diagram.Edges.Single();
        Assert.Equal((useCase.Id, actor.Id), (edge.SourceNodeId, edge.TargetNodeId)); // a diagramon a húzás iránya
        Assert.Null(association.Multiplicity1); // alapértelmezett 1..1: nincs tárolt érték
        Assert.Equal("1..1", UseCases.DefaultMultiplicity);
    }

    [Fact]
    public void Connect_CreatesTheRightRelationshipPerKind_AndUndoes()
    {
        var s = new Scene();
        var general = s.Actor("Utas", Vector2.Zero);
        var special = s.Actor("Elsőbbségi utas", new Vector2(0, 150));
        var prep = s.UseCase("Előkészítés", new Vector2(200, 0));
        var checkIn = s.UseCase("Check-in", new Vector2(200, 100));
        var seat = s.UseCase("Helyválasztás", new Vector2(200, 200));

        var inheritance = (UmlGeneralization)s.Connect(UseCaseConnection.Generalization, special, general);
        var include = (UmlInclude)s.Connect(UseCaseConnection.Include, prep, checkIn);
        var extendCommand = UseCaseCommands.Connect(s.Model, s.Diagram, UseCaseConnection.Extend, seat.Id, checkIn.Id);
        extendCommand.Command.Execute();
        var extend = (UmlExtend)extendCommand.Relationship;

        Assert.Equal((special.Id, general.Id), (inheritance.Specific, inheritance.General));
        Assert.Equal((prep.Id, checkIn.Id), (include.Including, include.Included));
        Assert.Equal((seat.Id, checkIn.Id), (extend.Extension, extend.Base));
        Assert.Equal(3, s.Diagram.Edges.Count);

        extendCommand.Command.Undo();
        Assert.Null(s.Model.Find(extend.Id));
        Assert.Equal(2, s.Diagram.Edges.Count);
    }

    [Fact]
    public void Connect_RejectsDuplicatesAndInvalidConnections()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", Vector2.Zero);
        var u1 = s.UseCase("U1", new Vector2(200, 0));
        var u2 = s.UseCase("U2", new Vector2(200, 100));
        s.Connect(UseCaseConnection.Association, actor, u1);
        s.Connect(UseCaseConnection.Include, u1, u2);

        Assert.Equal(UseCaseConnectionIssue.Duplicate, UseCaseCommands.CheckConnection(s.Model, UseCaseConnection.Association, u1.Id, actor.Id));
        Assert.Equal(UseCaseConnectionIssue.Duplicate, UseCaseCommands.CheckConnection(s.Model, UseCaseConnection.Include, u1.Id, u2.Id));
        // A fordított include nem duplikátum (de kört alkot, amit a validáció jelez).
        Assert.Equal(UseCaseConnectionIssue.None, UseCaseCommands.CheckConnection(s.Model, UseCaseConnection.Include, u2.Id, u1.Id));
        Assert.Throws<InvalidOperationException>(() => UseCaseCommands.Connect(s.Model, s.Diagram, UseCaseConnection.Include, actor.Id, u1.Id));
    }

    // ---- tulajdonságok ----

    [Fact]
    public void SetCommands_ChangeAndRestore()
    {
        var s = new Scene();
        var actor = s.Actor("Pilóta", Vector2.Zero);
        var useCase = s.UseCase("Landolás", new Vector2(200, 0));
        var other = s.UseCase("Vészlandolás", new Vector2(200, 100));
        var extend = (UmlExtend)s.Connect(UseCaseConnection.Extend, other, useCase);
        var association = (UmlAssociation)s.Connect(UseCaseConnection.Association, actor, useCase);

        var role = UseCaseCommands.SetRole(actor, ActorRole.Secondary);
        role.Execute();
        Assert.Equal(ActorRole.Secondary, actor.Role);
        role.Undo();
        Assert.Equal(ActorRole.None, actor.Role);

        var points = UseCaseCommands.SetExtensionPoints(useCase, new[] { " vészhelyzet ", "", "vészhelyzet", "kényszer" });
        points.Execute();
        Assert.Equal(new[] { "vészhelyzet", "kényszer" }, useCase.ExtensionPoints.ToArray());
        points.Undo();
        Assert.Empty(useCase.ExtensionPoints);

        UseCaseCommands.SetExtensionPoint(extend, " vészhelyzet ").Execute();
        UseCaseCommands.SetCondition(extend, "kevés az üzemanyag").Execute();
        Assert.Equal(("vészhelyzet", "kevés az üzemanyag"), (extend.ExtensionPoint, extend.Condition));

        var multiplicity = UseCaseCommands.SetMultiplicity(association, actorEnd: true, "0..1");
        multiplicity!.Execute();
        Assert.Equal("0..1", association.Multiplicity1);
        Assert.Null(UseCaseCommands.SetMultiplicity(association, actorEnd: false, "érvénytelen"));
        UseCaseCommands.SetMultiplicity(association, actorEnd: true, "  ")!.Execute(); // az üres az alapértelmezést állítja vissza
        Assert.Null(association.Multiplicity1);
    }

    [Fact]
    public void IncludedBy_FollowsTheChainOfIncludes_AndSurvivesCycles()
    {
        var s = new Scene();
        var a = s.UseCase("A", new Vector2(0, 0));
        var b = s.UseCase("B", new Vector2(0, 100));
        var c = s.UseCase("C", new Vector2(0, 200));
        s.Connect(UseCaseConnection.Include, a, b);
        s.Connect(UseCaseConnection.Include, b, c);

        Assert.Equal(new[] { b.Id, c.Id }.OrderBy(i => i.Value), UseCases.IncludedBy(s.Model, a.Id).OrderBy(i => i.Value));
        Assert.Empty(UseCases.IncludedBy(s.Model, c.Id));

        s.Connect(UseCaseConnection.Include, c, a); // kör
        Assert.Contains(a.Id, UseCases.IncludedBy(s.Model, a.Id));
    }

    // ---- törlés ----

    [Fact]
    public void DeleteActor_RemovesItsRelationshipsAndEdges()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", Vector2.Zero);
        var useCase = s.UseCase("Check-in", new Vector2(200, 0));
        s.Connect(UseCaseConnection.Association, actor, useCase);

        var delete = new DeleteFromModelCommand(s.Model, actor.Id);
        delete.Execute();
        Assert.Empty(s.Model.Elements.OfType<UmlAssociation>());
        Assert.Empty(s.Diagram.Edges);

        delete.Undo();
        Assert.Single(s.Model.Elements.OfType<UmlAssociation>());
        Assert.Single(s.Diagram.Edges);
    }

    [Fact]
    public void DeleteSubject_KeepsTheUseCases_AndReleasesThemFromTheFrame()
    {
        var s = new Scene();
        var subject = s.Subject("Repülés", new Vector2(0, 0));
        var useCase = s.UseCase("Check-in", new Vector2(50, 50));
        Assert.Equal(subject.Id, useCase.SubjectId);

        var delete = new DeleteFromModelCommand(s.Model, subject.Id);
        delete.Execute();
        Assert.NotNull(s.Model.Find(useCase.Id));
        Assert.Null(useCase.SubjectId);
        Assert.Null(s.Model.Find(subject.Id));
        Assert.DoesNotContain(ModelValidator.Validate(s.Model), i => i.Code == ValidationCode.DanglingSubject);

        delete.Undo();
        Assert.Equal(subject.Id, useCase.SubjectId);
        Assert.NotNull(s.Model.Find(subject.Id));
    }

    // ---- validáció ----

    private static List<ValidationCode> Codes(Scene s) => ModelValidator.Validate(s.Model).Select(i => i.Code).ToList();

    [Fact]
    public void Validate_CleanDiagramHasNoUseCaseIssues()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", Vector2.Zero);
        var checkIn = s.UseCase("Check-in", new Vector2(200, 0));
        var seat = s.UseCase("Helyválasztás", new Vector2(200, 100));
        s.Connect(UseCaseConnection.Association, actor, checkIn);
        var extend = (UmlExtend)s.Connect(UseCaseConnection.Extend, seat, checkIn);
        UseCaseCommands.SetExtensionPoints(checkIn, new[] { "helyválasztás" }).Execute();
        UseCaseCommands.SetExtensionPoint(extend, "helyválasztás").Execute();

        Assert.Empty(Codes(s));
    }

    [Fact]
    public void Validate_IsolatedElementsEmptyNamesAndUnknownExtensionPoints()
    {
        var s = new Scene();
        var actor = s.Actor("Egyedül", Vector2.Zero);
        var useCase = s.UseCase("Magányos", new Vector2(200, 0));
        s.UseCase("", new Vector2(200, 100));
        var checkIn = s.UseCase("Check-in", new Vector2(400, 0));
        var seat = s.UseCase("Hely", new Vector2(400, 100));
        var extend = (UmlExtend)s.Connect(UseCaseConnection.Extend, seat, checkIn);
        UseCaseCommands.SetExtensionPoint(extend, "nincs ilyen").Execute();

        var issues = ModelValidator.Validate(s.Model);

        Assert.Contains(issues, i => i.Code == ValidationCode.IsolatedActor && i.ElementId == actor.Id);
        Assert.Contains(issues, i => i.Code == ValidationCode.IsolatedUseCase && i.ElementId == useCase.Id);
        Assert.Contains(issues, i => i.Code == ValidationCode.EmptyName);
        Assert.Contains(issues, i => i.Code == ValidationCode.UnknownExtensionPoint && i.ElementId == extend.Id);
    }

    [Fact]
    public void Validate_IncludeCycleMixedGeneralizationAndDanglingSubject()
    {
        var s = new Scene();
        var a = s.UseCase("A", new Vector2(0, 0));
        var b = s.UseCase("B", new Vector2(0, 100));
        var actor = s.Actor("Utas", new Vector2(300, 0));
        s.Connect(UseCaseConnection.Include, a, b);
        s.Connect(UseCaseConnection.Include, b, a);
        // A vegyes általánosítás a parancson át nem húzható, ezért közvetlenül a modellbe tesszük.
        s.Model.Add(new UmlGeneralization(ElementId.New(), actor.Id, a.Id));
        a.SubjectId = ElementId.New();

        var codes = Codes(s);

        Assert.Equal(2, codes.Count(c => c == ValidationCode.IncludeCycle));
        Assert.Contains(ValidationCode.MixedGeneralization, codes);
        Assert.Contains(ValidationCode.DanglingSubject, codes);
    }

    // ---- mentés ----

    [Fact]
    public void ProjectStore_RoundTripsAUseCaseDiagram()
    {
        var s = new Scene();
        var subject = s.Subject("Repülés", new Vector2(50, 50));
        var passenger = s.Actor("Utas", new Vector2(-200, 100), ActorRole.Primary);
        var priority = s.Actor("Elsőbbségi utas", new Vector2(-200, 300));
        var pilot = s.Actor("Pilóta", new Vector2(600, 100), ActorRole.Secondary);
        var prep = s.UseCase("Előkészítés", new Vector2(100, 100));
        var checkIn = s.UseCase("Check-in", new Vector2(100, 200));
        var seat = s.UseCase("Helyválasztás", new Vector2(100, 300));
        UseCaseCommands.SetExtensionPoints(checkIn, new[] { "helyválasztás" }).Execute();
        var association = (UmlAssociation)s.Connect(UseCaseConnection.Association, passenger, prep);
        UseCaseCommands.SetMultiplicity(association, actorEnd: false, "1..*")!.Execute();
        s.Connect(UseCaseConnection.Association, pilot, prep);
        s.Connect(UseCaseConnection.Generalization, priority, passenger);
        s.Connect(UseCaseConnection.Include, prep, checkIn);
        var extend = (UmlExtend)s.Connect(UseCaseConnection.Extend, seat, checkIn);
        UseCaseCommands.SetExtensionPoint(extend, "helyválasztás").Execute();
        UseCaseCommands.SetCondition(extend, "elsőbbségi utas").Execute();

        var path = Path.Combine(Path.GetTempPath(), "umltool_" + Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            var store = new UmlProjectStore();
            store.Save(new UmlProject { Model = s.Model }, path);
            var loaded = store.Load(path).Model;

            var diagram = Assert.Single(loaded.Diagrams);
            Assert.Equal(DiagramKind.UseCase, diagram.Kind);
            Assert.Equal(7, diagram.Nodes.Count);
            Assert.Equal(5, diagram.Edges.Count);

            Assert.Equal(ActorRole.Primary, ((UmlActor)loaded.Find(passenger.Id)!).Role);
            Assert.Equal(ActorRole.Secondary, ((UmlActor)loaded.Find(pilot.Id)!).Role);
            Assert.Equal(ActorRole.None, ((UmlActor)loaded.Find(priority.Id)!).Role);

            var loadedCheckIn = (UmlUseCase)loaded.Find(checkIn.Id)!;
            Assert.Equal(subject.Id, loadedCheckIn.SubjectId);
            Assert.Equal(new[] { "helyválasztás" }, loadedCheckIn.ExtensionPoints.ToArray());

            var loadedExtend = (UmlExtend)loaded.Find(extend.Id)!;
            Assert.Equal((seat.Id, checkIn.Id, "helyválasztás", "elsőbbségi utas"),
                (loadedExtend.Extension, loadedExtend.Base, loadedExtend.ExtensionPoint, loadedExtend.Condition));
            var loadedInclude = loaded.Elements.OfType<UmlInclude>().Single();
            Assert.Equal((prep.Id, checkIn.Id), (loadedInclude.Including, loadedInclude.Included));
            Assert.Equal("1..*", ((UmlAssociation)loaded.Find(association.Id)!).Multiplicity2);
            Assert.Equal(UseCaseGeometry.SubjectZOrder, diagram.Nodes.Single(n => n.ElementId == subject.Id).ZOrder);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
