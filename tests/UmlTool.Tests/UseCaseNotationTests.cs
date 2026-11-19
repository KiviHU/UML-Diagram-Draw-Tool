using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Layout;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

public class UseCaseNotationTests
{
    private readonly UseCaseNotation _notation = new();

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
        public DiagramEdge Edge(UmlRelationship r) => Diagram.Edges.Single(e => e.ElementId == r.Id);
    }

    // ---- méretezés és találat ----

    [Fact]
    public void Measure_UseCaseGrowsWithNameAndExtensionPoints_ActorKeepsItsHeight()
    {
        var s = new Scene();
        var shortCase = s.UseCase("A", Vector2.Zero);
        var longCase = s.UseCase("Egy nagyon hosszú használati eset neve", Vector2.Zero);
        var withPoints = s.UseCase("A", Vector2.Zero);
        UseCaseCommands.SetExtensionPoints(withPoints, new[] { "vészhelyzet", "kényszer" }).Execute();
        var actor = s.Actor("Egy hosszú nevű szereplő", Vector2.Zero, ActorRole.Primary);
        var surface = new RecordingSurface();

        Assert.True(_notation.Measure(s.Node(longCase), s.Model, surface).X > _notation.Measure(s.Node(shortCase), s.Model, surface).X);
        Assert.True(_notation.Measure(s.Node(withPoints), s.Model, surface).Y > _notation.Measure(s.Node(shortCase), s.Model, surface).Y);
        Assert.True(_notation.Measure(s.Node(shortCase), s.Model, surface).X >= UseCaseGeometry.UseCaseSize.X);

        var actorSize = _notation.Measure(s.Node(actor), s.Model, surface);
        Assert.Equal(UseCaseGeometry.ActorSize.Y, actorSize.Y);
        Assert.True(actorSize.X > UseCaseGeometry.ActorSize.X);
        Assert.False(_notation.SizingOf(s.Node(actor), s.Model).Resizable);
        Assert.True(_notation.SizingOf(s.Node(longCase), s.Model).Resizable);
    }

    [Fact]
    public void HitsNode_UseCaseOnlyInsideTheEllipse_SubjectOnlyOnHeaderAndBorder()
    {
        var s = new Scene();
        var subject = s.Subject("Rendszer", new Vector2(0, 0), new Vector2(400, 300));
        var useCase = s.UseCase("Eset", new Vector2(100, 100));
        var caseNode = s.Node(useCase);
        var frame = s.Node(subject);

        Assert.True(_notation.HitsNode(caseNode, s.Model, caseNode.Position + caseNode.Size / 2f));
        Assert.False(_notation.HitsNode(caseNode, s.Model, caseNode.Position + new Vector2(3, 3))); // a doboz sarka az ellipszisen kívül
        Assert.False(_notation.HitsNode(caseNode, s.Model, new Vector2(900, 900)));

        Assert.True(_notation.HitsNode(frame, s.Model, new Vector2(200, 10)));    // fejléc
        Assert.True(_notation.HitsNode(frame, s.Model, new Vector2(3, 150)));     // bal szegély
        Assert.False(_notation.HitsNode(frame, s.Model, new Vector2(200, 200)));  // belső terület
    }

    [Fact]
    public void ShapeExit_LiesOnTheEllipse_ForUseCasesOnly()
    {
        var s = new Scene();
        var useCase = s.UseCase("Eset", new Vector2(0, 0));
        var actor = s.Actor("Szereplő", new Vector2(300, 0));
        var node = s.Node(useCase);
        var center = node.Position + node.Size / 2f;

        var right = UseCaseNotation.ShapeExit(node, s.Model, center + new Vector2(500, 0))!.Value;
        Assert.Equal(node.Position.X + node.Size.X, right.X, 3);
        Assert.Equal(center.Y, right.Y, 3);

        var diagonal = UseCaseNotation.ShapeExit(node, s.Model, center + new Vector2(100, 100))!.Value - center;
        var half = node.Size / 2f;
        Assert.Equal(1f, diagonal.X * diagonal.X / (half.X * half.X) + diagonal.Y * diagonal.Y / (half.Y * half.Y), 3);

        Assert.Null(UseCaseNotation.ShapeExit(s.Node(actor), s.Model, new Vector2(0, 0)));
    }

    // ---- csomópontok ----

    [Fact]
    public void DrawNode_ActorShowsNameAndStereotype()
    {
        var s = new Scene();
        var primary = s.Actor("Utas", Vector2.Zero, ActorRole.Primary);
        var secondary = s.Actor("Pilóta", new Vector2(200, 0), ActorRole.Secondary);
        var plain = s.Actor("Postás", new Vector2(400, 0));

        var surface = new RecordingSurface();
        _notation.DrawNode(s.Node(primary), s.Model, surface, false);
        _notation.DrawNode(s.Node(secondary), s.Model, surface, false);
        _notation.DrawNode(s.Node(plain), s.Model, surface, false);

        Assert.True(surface.HasText("Utas"));
        Assert.True(surface.HasText("«primary»"));
        Assert.True(surface.HasText("«secondary»"));
        Assert.Equal(2, surface.Texts.Count(t => t.Text.StartsWith('«'))); // a szerep nélkülinek nincs
        Assert.Equal(12, surface.Lines.Count); // három emberalak, egyenként négy vonallal (a fej ellipszis)
        Assert.Equal(0, surface.Clips);
    }

    [Fact]
    public void DrawNode_UseCaseShowsNameAndExtensionPointCompartment()
    {
        var s = new Scene();
        var plain = s.UseCase("Check-in", Vector2.Zero);
        var withPoints = s.UseCase("Landolás", new Vector2(300, 0));
        UseCaseCommands.SetExtensionPoints(withPoints, new[] { "vészhelyzet" }).Execute();
        s.Node(withPoints).Size = _notation.Measure(s.Node(withPoints), s.Model, new RecordingSurface());

        var plainSurface = new RecordingSurface();
        _notation.DrawNode(s.Node(plain), s.Model, plainSurface, false);
        Assert.True(plainSurface.HasText("Check-in"));
        Assert.False(plainSurface.HasText("extension points"));
        Assert.Empty(plainSurface.Lines);

        var pointSurface = new RecordingSurface();
        _notation.DrawNode(s.Node(withPoints), s.Model, pointSurface, false);
        Assert.True(pointSurface.HasText("Landolás"));
        Assert.True(pointSurface.HasText("extension points"));
        Assert.True(pointSurface.HasText("vészhelyzet"));
        Assert.Single(pointSurface.Lines); // a nevet elválasztó vonal
        Assert.Equal(0, pointSurface.Clips);
    }

    [Fact]
    public void DrawNode_SubjectDrawsTheFrameWithItsName()
    {
        var s = new Scene();
        var subject = s.Subject("Repülés", Vector2.Zero);
        var surface = new RecordingSurface();

        _notation.DrawNode(s.Node(subject), s.Model, surface, false);

        Assert.True(surface.HasText("Repülés"));
        Assert.Single(surface.Rects);
        Assert.Equal(0, surface.Clips);
    }

    // ---- élek ----

    [Fact]
    public void DrawEdge_IncludeIsDashedWithStereotypeAndOpenArrow()
    {
        var s = new Scene();
        var a = s.UseCase("Előkészítés", new Vector2(0, 0));
        var b = s.UseCase("Check-in", new Vector2(0, 250));
        var include = s.Connect(UseCaseConnection.Include, a, b);
        var surface = new RecordingSurface();

        _notation.DrawEdge(s.Edge(include), s.Diagram, s.Model, surface, false);

        Assert.True(surface.HasText("«include»"));
        Assert.Empty(surface.Polylines);          // szaggatott: sok rövid szakasz
        Assert.True(surface.Lines.Count > 5);
        Assert.Empty(surface.Polygons);           // nyitott nyílhegy
    }

    [Fact]
    public void DrawEdge_ExtendShowsPointAndCondition()
    {
        var s = new Scene();
        var baseCase = s.UseCase("Landolás", new Vector2(0, 0));
        var extension = s.UseCase("Vészlandolás", new Vector2(0, 250));
        var extend = (UmlExtend)s.Connect(UseCaseConnection.Extend, extension, baseCase);
        UseCaseCommands.SetExtensionPoint(extend, "vészhelyzet").Execute();
        UseCaseCommands.SetCondition(extend, "tűz van").Execute();
        var surface = new RecordingSurface();

        _notation.DrawEdge(s.Edge(extend), s.Diagram, s.Model, surface, false);

        Assert.True(surface.HasText("«extend»"));
        Assert.True(surface.HasText("vészhelyzet [tűz van]"));
        Assert.Equal("«extend»\nvészhelyzet [tűz van]", UseCaseNotation.ExtendLabel(extend));
        Assert.Equal("«extend»", UseCaseNotation.ExtendLabel(new UmlExtend(ElementId.New(), ElementId.New(), ElementId.New())));
    }

    [Fact]
    public void DrawEdge_GeneralizationHasAHollowTriangle_AssociationIsPlain()
    {
        var s = new Scene();
        var general = s.Actor("Utas", Vector2.Zero);
        var special = s.Actor("Elsőbbségi utas", new Vector2(0, 250));
        var useCase = s.UseCase("Check-in", new Vector2(300, 0));
        var generalization = s.Connect(UseCaseConnection.Generalization, special, general);
        var association = s.Connect(UseCaseConnection.Association, general, useCase);

        var inheritance = new RecordingSurface();
        _notation.DrawEdge(s.Edge(generalization), s.Diagram, s.Model, inheritance, false);
        Assert.Single(inheritance.Polygons);
        Assert.Equal(3, inheritance.Polygons[0].Points.Length);
        Assert.Single(inheritance.Polylines);

        var plain = new RecordingSurface();
        _notation.DrawEdge(s.Edge(association), s.Diagram, s.Model, plain, false);
        Assert.Empty(plain.Polygons);
        Assert.Single(plain.Polylines);
        Assert.Empty(plain.Texts); // az alapértelmezett 1..1 nem jelenik meg
    }

    [Fact]
    public void DrawEdge_AssociationMultiplicityStaysAtTheRightEnd_WhateverTheDirection()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", new Vector2(0, 0));
        var useCase = s.UseCase("Check-in", new Vector2(500, 0));
        // Az eset felől húzva: a diagram éle az esettől a szereplő felé fut, az asszociáció első vége mégis a szereplő.
        var association = (UmlAssociation)s.Connect(UseCaseConnection.Association, useCase, actor);
        UseCaseCommands.SetMultiplicity(association, actorEnd: true, "0..1")!.Execute();
        UseCaseCommands.SetMultiplicity(association, actorEnd: false, "1..*")!.Execute();
        var surface = new RecordingSurface();

        _notation.DrawEdge(s.Edge(association), s.Diagram, s.Model, surface, false);

        var actorLabel = surface.Texts.Single(t => t.Text == "0..1");
        var caseLabel = surface.Texts.Single(t => t.Text == "1..*");
        Assert.True(actorLabel.Position.X < caseLabel.Position.X); // a szereplő a bal oldalon áll
    }

    [Fact]
    public void DrawEdge_EndsLieOnTheEllipse()
    {
        var s = new Scene();
        var actor = s.Actor("Utas", new Vector2(0, 0));
        var useCase = s.UseCase("Check-in", new Vector2(400, 0));
        var association = s.Connect(UseCaseConnection.Association, actor, useCase);
        var surface = new RecordingSurface();

        _notation.DrawEdge(s.Edge(association), s.Diagram, s.Model, surface, false);

        var node = s.Node(useCase);
        var half = node.Size / 2f;
        var end = surface.Polylines[0][^1] - (node.Position + half);
        Assert.Equal(1f, end.X * end.X / (half.X * half.X) + end.Y * end.Y / (half.Y * half.Y), 2);
    }

    // ---- eszközök ----

    private static (AppState State, Diagram Diagram) NewUseCase()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.UseCase);
        return (state, state.ActiveDiagram!);
    }

    private static void Drag(AppState state, CanvasToolKind tool, DiagramNode from, DiagramNode to)
    {
        var edges = state.EdgeTool!;
        edges.Kind = tool;
        edges.MouseDown(from.Position + from.Size / 2f);
        edges.MouseMove(to.Position + to.Size / 2f);
        edges.MouseUp(to.Position + to.Size / 2f);
    }

    [Fact]
    public void NewUseCaseDiagram_WiresTheToolsAndHasNoRootElement()
    {
        var (state, diagram) = NewUseCase();

        Assert.Equal(DiagramKind.UseCase, diagram.Kind);
        Assert.Empty(state.Model.Elements);
        Assert.NotNull(state.SelectTool!.AfterMove);
        Assert.True(state.SelectTool.AllowWaypoints);
        Assert.IsType<UseCaseNotation>(state.EdgeTool is null ? null : new UseCaseNotation());
    }

    [Fact]
    public void ConnectionTools_DrawTheRightRelationships_AndReportIssues()
    {
        var (state, diagram) = NewUseCase();
        var model = state.Model;
        var actor = UseCaseCommands.CreateActor(model, diagram, new Vector2(0, 0), "Utas");
        actor.Command.Execute();
        var checkIn = UseCaseCommands.CreateUseCase(model, diagram, new Vector2(300, 0), "Check-in");
        checkIn.Command.Execute();
        var seat = UseCaseCommands.CreateUseCase(model, diagram, new Vector2(300, 200), "Helyválasztás");
        seat.Command.Execute();
        DiagramNode Node(UmlElement e) => diagram.Nodes.Single(n => n.ElementId == e.Id);

        Drag(state, CanvasToolKind.UseCaseAssociation, Node(checkIn.UseCase), Node(actor.Actor)); // az eset felől
        var association = Assert.Single(model.Elements.OfType<UmlAssociation>());
        Assert.Equal(actor.Actor.Id, association.End1);

        Drag(state, CanvasToolKind.UseCaseExtend, Node(seat.UseCase), Node(checkIn.UseCase));
        Assert.Single(model.Elements.OfType<UmlExtend>());
        Drag(state, CanvasToolKind.UseCaseInclude, Node(checkIn.UseCase), Node(seat.UseCase));
        Assert.Single(model.Elements.OfType<UmlInclude>());
        Assert.Equal(UseCaseConnectionIssue.None, state.EdgeTool!.LastUseCaseIssue);
        Assert.Equal(3, diagram.Edges.Count);

        // Szereplő és használati eset között nincs include; az elutasítás oka megmarad, és nem születik él.
        Drag(state, CanvasToolKind.UseCaseInclude, Node(actor.Actor), Node(checkIn.UseCase));
        Assert.Equal(UseCaseConnectionIssue.WrongEnds, state.EdgeTool.LastUseCaseIssue);
        Assert.Equal(3, diagram.Edges.Count);

        // Duplikátum sem.
        Drag(state, CanvasToolKind.UseCaseExtend, Node(seat.UseCase), Node(checkIn.UseCase));
        Assert.Equal(UseCaseConnectionIssue.Duplicate, state.EdgeTool.LastUseCaseIssue);
        Assert.Single(model.Elements.OfType<UmlExtend>());

        state.Stack.Undo();
        Assert.Equal(2, diagram.Edges.Count);
    }

    [Fact]
    public void MovingAUseCaseIntoASubjectFrame_ReassignsItInOneUndoStep()
    {
        var (state, diagram) = NewUseCase();
        var model = state.Model;
        var frame = UseCaseCommands.CreateSubject(model, diagram, new Vector2(0, 0), "Repülés", new Vector2(300, 300));
        frame.Command.Execute();
        var useCase = UseCaseCommands.CreateUseCase(model, diagram, new Vector2(600, 100), "Eset");
        useCase.Command.Execute();
        Assert.Null(useCase.UseCase.SubjectId);

        var node = diagram.Nodes.Single(n => n.ElementId == useCase.UseCase.Id);
        var extra = state.SelectTool!.AfterMove!.Invoke(new[] { node }, new Vector2(-500, 0));
        Assert.NotNull(extra);
        new MoveNodesCommand(new[] { node }, new Vector2(-500, 0)).Execute();
        extra!.Execute();

        Assert.Equal(frame.Subject.Id, useCase.UseCase.SubjectId);
    }

    [Fact]
    public void ToolKinds_AreClassified()
    {
        Assert.True(CanvasToolKind.AddUseCase.IsPlacement());
        Assert.True(CanvasToolKind.AddSubject.IsUseCaseElement());
        Assert.False(CanvasToolKind.AddLifeline.IsUseCaseElement());
        Assert.True(CanvasToolKind.UseCaseInclude.IsRelationship());
        Assert.True(CanvasToolKind.UseCaseExtend.IsUseCaseConnectionTool());
        Assert.False(CanvasToolKind.UseCaseExtend.IsPlacement());
        Assert.Equal(UseCaseConnection.Generalization, CanvasToolKind.UseCaseGeneralization.UseCaseConnectionOf());
        Assert.Null(CanvasToolKind.Association.UseCaseConnectionOf());
    }

    // ---- elrendezés ----

    [Fact]
    public void Layout_PutsUseCasesIntoTheirFrames_ActorsLeftAndRight_WithoutOverlap()
    {
        var s = new Scene();
        var frame = s.Subject("Repülés", new Vector2(500, 500), new Vector2(100, 100));
        var cases = Enumerable.Range(0, 5).Select(i => s.UseCase("Eset" + i, new Vector2(i * 20, i * 5))).ToList();
        foreach (var useCase in cases) useCase.SubjectId = frame.Id;
        var passenger = s.Actor("Utas", new Vector2(900, 900), ActorRole.Primary);
        var pilot = s.Actor("Pilóta", new Vector2(-900, -900), ActorRole.Secondary);
        var loose = s.UseCase("Kívül", new Vector2(2000, 2000));
        s.Connect(UseCaseConnection.Association, passenger, cases[0]);

        DiagramLayouts.For(DiagramKind.UseCase).Compute(s.Diagram, s.Model).ApplyTo(s.Diagram);

        var frameNode = s.Node(frame);
        foreach (var useCase in cases)
        {
            var node = s.Node(useCase);
            Assert.True(node.Position.X >= frameNode.Position.X && node.Position.X + node.Size.X <= frameNode.Position.X + frameNode.Size.X);
            Assert.True(node.Position.Y >= frameNode.Position.Y + UseCaseGeometry.SubjectHeader
                        && node.Position.Y + node.Size.Y <= frameNode.Position.Y + frameNode.Size.Y);
        }

        var allCases = cases.Select(s.Node).ToList();
        for (var i = 0; i < allCases.Count; i++)
            for (var j = i + 1; j < allCases.Count; j++)
                Assert.False(Overlap(allCases[i], allCases[j]), $"{i} és {j} fedi egymást");

        Assert.True(s.Node(passenger).Position.X + s.Node(passenger).Size.X <= frameNode.Position.X); // az elsődleges balra
        Assert.True(s.Node(pilot).Position.X >= frameNode.Position.X + frameNode.Size.X);              // a másodlagos jobbra
        Assert.True(s.Node(loose).Position.X >= frameNode.Position.X + frameNode.Size.X);             // a keret nélküli a keret mellett
    }

    [Fact]
    public void Layout_ActorSideFollowsTheRelatedUseCases_ThenTheRole()
    {
        var s = new Scene();
        var frame = s.Subject("Rendszer", Vector2.Zero);
        var first = s.UseCase("Első", new Vector2(0, 0));
        var second = s.UseCase("Második", new Vector2(0, 100));
        var third = s.UseCase("Harmadik", new Vector2(0, 200));
        foreach (var useCase in new[] { first, second, third }) useCase.SubjectId = frame.Id;
        s.Connect(UseCaseConnection.Include, first, second);
        s.Connect(UseCaseConnection.Include, second, third);

        var nearFirst = s.Actor("Elsődleges", new Vector2(900, 0), ActorRole.Primary);
        var secondaryNearFirst = s.Actor("Másodlagos bal", new Vector2(900, 100), ActorRole.Secondary);
        var primaryNearLast = s.Actor("Elsődleges jobb", new Vector2(-900, 0), ActorRole.Primary);
        var unconnected = s.Actor("Kapcsolat nélkül", new Vector2(0, 900), ActorRole.Secondary);
        s.Connect(UseCaseConnection.Association, nearFirst, first);
        s.Connect(UseCaseConnection.Association, secondaryNearFirst, first);
        s.Connect(UseCaseConnection.Association, primaryNearLast, third);

        DiagramLayouts.For(DiagramKind.UseCase).Compute(s.Diagram, s.Model).ApplyTo(s.Diagram);

        var frameNode = s.Node(frame);
        var middle = frameNode.Position.X + frameNode.Size.X / 2f;
        float CenterX(UmlElement e) => s.Node(e).Position.X + s.Node(e).Size.X / 2f;

        Assert.True(CenterX(nearFirst) < middle);
        Assert.True(CenterX(secondaryNearFirst) < middle);   // a kapcsolat dönt, nem a szerep
        Assert.True(CenterX(primaryNearLast) > middle);
        Assert.True(CenterX(unconnected) > middle);          // kapcsolat nélkül a szerep dönt
    }

    [Fact]
    public void Layout_IsStableWhenRunTwice_AndEmptyDiagramsAreFine()
    {
        var s = new Scene();
        var frame = s.Subject("Repülés", Vector2.Zero);
        for (var i = 0; i < 4; i++) s.UseCase("Eset" + i, new Vector2(i * 30, i * 10)).SubjectId = frame.Id;
        s.Actor("Utas", new Vector2(-300, 0));

        var layout = DiagramLayouts.For(DiagramKind.UseCase);
        layout.Compute(s.Diagram, s.Model).ApplyTo(s.Diagram);
        var first = s.Diagram.Nodes.Select(n => (n.ElementId, n.Position, n.Size)).ToList();
        layout.Compute(s.Diagram, s.Model).ApplyTo(s.Diagram);
        var second = s.Diagram.Nodes.Select(n => (n.ElementId, n.Position, n.Size)).ToList();

        Assert.Equal(first, second);
        Assert.Empty(layout.Compute(new Diagram(ElementId.New(), "üres", DiagramKind.UseCase), new UmlModel()).Positions);
    }

    private static bool Overlap(DiagramNode a, DiagramNode b) =>
        a.Position.X < b.Position.X + b.Size.X && b.Position.X < a.Position.X + a.Size.X
        && a.Position.Y < b.Position.Y + b.Size.Y && b.Position.Y < a.Position.Y + a.Size.Y;
}
