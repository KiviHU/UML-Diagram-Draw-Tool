using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Nodes;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;
using Xunit.Abstractions;
using Dto = EclipseUML2Integration;

namespace UmlTool.Tests;

/// <summary>
/// Minőségi tesztek a funkciózárhoz: a visszavonás lefedettsége (minden diagramtípus parancsai pontosan visszaállítják a modellt, és
/// az újra végrehajtás ugyanazt adja) és a teljesítmény 200 elemes diagramokon. A teljesítményhatárok szándékosan bőkezűek (a
/// mérés a lassú CI-gépeken is stabil legyen), a céljuk a nagyságrendi romlás elkapása.
/// </summary>
public class QualityTests
{
    private readonly ITestOutputHelper _output;

    public QualityTests(ITestOutputHelper output) => _output = output;

    // ---- visszavonás ----

    /// <summary>A modell mentett alakja, az elemek sorrendjétől függetlenül (a visszavonás az elemeket a lista végére teheti).</summary>
    private static string Snapshot(UmlModel model)
    {
        var path = Path.Combine(Path.GetTempPath(), "umltool_snap_" + Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = model }, path);
            var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            var elementsKey = root.Select(p => p.Key).Single(k => string.Equals(k, "elements", StringComparison.OrdinalIgnoreCase));
            var elements = root[elementsKey]!.AsArray();
            var sorted = elements.Select(e => e!.DeepClone()).OrderBy(e => (string?)e.AsObject().First(p => string.Equals(p.Key, "id", StringComparison.OrdinalIgnoreCase)).Value, StringComparer.Ordinal).ToList();
            elements.Clear();
            foreach (var e in sorted) elements.Add(e);
            return root.ToJsonString();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static List<(string Name, Action<AppState> Run)> Scenario()
    {
        UmlClass? a = null, b = null;
        UmlInterface? i = null;
        UmlAssociation? association = null;
        UmlActivity? activity = null;
        UmlActivityNode? start = null, action = null;
        UmlInteraction? interaction = null;
        UmlLifeline? caller = null, service = null;
        UmlMessage? m1 = null, m2 = null;
        UmlCombinedFragment? fragment = null;
        UmlSubject? subject = null;
        UmlActor? actor = null;
        UmlUseCase? useCase = null, other = null;
        UmlTransition? transition = null;
        UmlState? state = null;

        static Diagram D(AppState s) => s.ActiveDiagram!;
        static DiagramNode N(AppState s, UmlElement e) => D(s).Nodes.Single(n => n.ElementId == e.Id);

        return new List<(string, Action<AppState>)>
        {
            // ---- osztálydiagram ----
            ("class A", s => { a = new UmlClass(ElementId.New()) { Name = "A" }; s.Stack.Execute(ClassDiagramCommands.CreateElement(s.Model, D(s), a, new Vector2(0, 0), "x")); }),
            ("class B", s => { b = new UmlClass(ElementId.New()) { Name = "B" }; s.Stack.Execute(ClassDiagramCommands.CreateElement(s.Model, D(s), b, new Vector2(300, 0), "x")); }),
            ("interface I", s => { i = new UmlInterface(ElementId.New()) { Name = "I" }; s.Stack.Execute(ClassDiagramCommands.CreateElement(s.Model, D(s), i, new Vector2(0, 250), "x")); }),
            ("property", s => s.Stack.Execute(ClassDiagramCommands.AddProperty(a!, "- x: int")!)),
            ("operation", s => s.Stack.Execute(ClassDiagramCommands.AddOperation(a!, "+ f(): void")!)),
            ("rename", s => s.Stack.Execute(ClassDiagramCommands.Rename(a!, "Alfa"))),
            ("association", s => { association = new UmlAssociation(ElementId.New(), a!.Id, b!.Id); s.Stack.Execute(ClassDiagramCommands.Connect(s.Model, D(s), association)); }),
            ("multiplicity", s => s.Stack.Execute(ClassDiagramCommands.SetMultiplicity(association!, true, "0..*"))),
            ("realization", s => s.Stack.Execute(ClassDiagramCommands.Connect(s.Model, D(s), new UmlRealization(ElementId.New(), a!.Id, i!.Id)))),
            ("move", s => s.Stack.Execute(new MoveNodesCommand(new[] { N(s, b!) }, new Vector2(40, 24)))),
            ("auto layout", s => s.AutoLayout()),
            ("remove from diagram", s => s.Stack.Execute(new RemoveFromDiagramCommand(D(s), new List<ElementId> { b!.Id }, new List<ElementId>()))),
            ("delete from model", s => s.Stack.Execute(new DeleteFromModelCommand(s.Model, i!.Id))),

            // ---- állapotgép ----
            ("new state machine", s => s.NewDiagram(DiagramKind.StateMachine)),
            ("initial", s => s.Stack.Execute(StateMachineCommands.Place(s.Model, D(s), new UmlPseudostate(ElementId.New(), PseudostateKind.Initial), new Vector2(10, 10), null, false, "x")!)),
            ("state", s => { state = new UmlState(ElementId.New()) { Name = "Tétlen" }; s.Stack.Execute(StateMachineCommands.Place(s.Model, D(s), state, new Vector2(150, 10), new Vector2(120, 60), false, "x")!); }),
            ("transition", s =>
            {
                var initial = s.Model.Elements.OfType<UmlPseudostate>().First();
                transition = new UmlTransition(ElementId.New(), initial.Id, state!.Id);
                s.Stack.Execute(StateMachineCommands.Connect(s.Model, D(s), transition));
            }),
            ("transition label", s => s.Stack.Execute(StateMachineCommands.SetTransitionLabel(transition!, "start [kész] / indít"))),

            // ---- aktivitásdiagram ----
            ("new activity", s => { s.NewDiagram(DiagramKind.Activity); activity = Activities.Of(s.Model, D(s)); }),
            ("activity start", s => { var c = ActivityCommands.CreateNode(s.Model, D(s), activity!, ActivityNodeKind.Initial, new Vector2(10, 10)); start = c.Node; s.Stack.Execute(c.Command); }),
            ("activity action", s => { var c = ActivityCommands.CreateNode(s.Model, D(s), activity!, ActivityNodeKind.Action, new Vector2(10, 100), "Lépés"); action = c.Node; s.Stack.Execute(c.Command); }),
            ("activity flow", s => s.Stack.Execute(ActivityCommands.Connect(s.Model, D(s), start!.Id, action!.Id, "igen"))),
            ("guard", s => s.Stack.Execute(ActivityCommands.SetGuard(s.Model.Elements.OfType<UmlActivityEdge>().Single(), "nem"))),
            ("partition", s => s.Stack.Execute(ActivityCommands.CreatePartition(s.Model, D(s), activity!, "Sáv", new Vector2(-50, -50), new Vector2(300, 400)).Command)),

            // ---- szekvenciadiagram ----
            ("new sequence", s => { s.NewDiagram(DiagramKind.Sequence); interaction = Sequences.Of(s.Model, D(s)); }),
            ("lifeline 1", s => { var c = SequenceCommands.AddLifeline(s.Model, D(s), interaction!, new Vector2(0, SequenceGeometry.LifelineTop), "a", "A"); caller = c.Lifeline; s.Stack.Execute(c.Command); }),
            ("lifeline 2", s => { var c = SequenceCommands.AddLifeline(s.Model, D(s), interaction!, new Vector2(300, SequenceGeometry.LifelineTop), "b", "B"); service = c.Lifeline; s.Stack.Execute(c.Command); }),
            ("message", s => { var c = SequenceCommands.AddMessage(s.Model, D(s), interaction!, caller!.Id, service!.Id, MessageKind.Sync, "kér()", 1); m1 = c.Message; s.Stack.Execute(c.Command); }),
            ("reply", s => { var c = SequenceCommands.AddMessage(s.Model, D(s), interaction!, service!.Id, caller!.Id, MessageKind.Reply, "kész", 2); m2 = c.Message; s.Stack.Execute(c.Command); }),
            ("fragment", s => { var w = SequenceCommands.WrapInFragment(s.Model, m1!.Id, m2!.Id, InteractionOperator.Alt, "igen")!.Value; fragment = w.Fragment; s.Stack.Execute(w.Command); }),
            ("operand", s => s.Stack.Execute(SequenceCommands.AddOperand(s.Model, fragment!, "else").Command)),
            ("operand guard", s => s.Stack.Execute(SequenceCommands.SetGuard(Sequences.Operands(s.Model, fragment!.Id)[0], "feltétel"))),
            ("move message", s => s.Stack.Execute(SequenceCommands.MoveMessage(m2!, 5, Sequences.Operands(s.Model, fragment!.Id)[0].Id))),
            ("unwrap", s => s.Stack.Execute(SequenceCommands.UnwrapFragment(s.Model, fragment!))),

            // ---- használati eset ----
            ("new use case diagram", s => s.NewDiagram(DiagramKind.UseCase)),
            ("subject", s => { var c = UseCaseCommands.CreateSubject(s.Model, D(s), new Vector2(0, 0), "Rendszer", new Vector2(400, 300)); subject = c.Subject; s.Stack.Execute(c.Command); }),
            ("actor", s => { var c = UseCaseCommands.CreateActor(s.Model, D(s), new Vector2(-250, 50), "Utas"); actor = c.Actor; s.Stack.Execute(c.Command); }),
            ("use case", s => { var c = UseCaseCommands.CreateUseCase(s.Model, D(s), new Vector2(40, 60), "Eset"); useCase = c.UseCase; s.Stack.Execute(c.Command); }),
            ("use case 2", s => { var c = UseCaseCommands.CreateUseCase(s.Model, D(s), new Vector2(40, 180), "Másik"); other = c.UseCase; s.Stack.Execute(c.Command); }),
            ("uc association", s => s.Stack.Execute(UseCaseCommands.Connect(s.Model, D(s), UseCaseConnection.Association, actor!.Id, useCase!.Id).Command)),
            ("uc include", s => s.Stack.Execute(UseCaseCommands.Connect(s.Model, D(s), UseCaseConnection.Include, useCase!.Id, other!.Id).Command)),
            ("role", s => s.Stack.Execute(UseCaseCommands.SetRole(actor!, ActorRole.Primary))),
            ("extension points", s => s.Stack.Execute(UseCaseCommands.SetExtensionPoints(useCase!, new[] { "pont" }))),
            ("delete subject", s => s.Stack.Execute(new DeleteFromModelCommand(s.Model, subject!.Id))),
        };
    }

    [Fact]
    public void UndoRedo_EveryCommandKindRestoresTheModelExactly()
    {
        var state = new AppState();
        var steps = Scenario();

        var snapshots = new List<string> { Snapshot(state.Model) };
        foreach (var (name, run) in steps)
        {
            run(state);
            snapshots.Add(Snapshot(state.Model));
            Assert.True(state.Stack.CanUndo, name + ": nem lett visszavonható lépés");
        }
        Assert.Equal(steps.Count + 1, snapshots.Count);

        // Visszafelé: minden lépés pontosan egy visszavonás, és minden visszavonás a megelőző állapotot adja.
        for (var step = steps.Count - 1; step >= 0; step--)
        {
            Assert.True(state.Stack.CanUndo, steps[step].Name + ": hiányzik a visszavonási lépés");
            state.Stack.Undo();
            Assert.True(snapshots[step] == Snapshot(state.Model), "A visszavonás nem állította vissza a modellt: " + steps[step].Name);
        }
        Assert.False(state.Stack.CanUndo); // nem maradt több lépés, mint ahány műveletet végeztünk

        // Előre: az újra végrehajtás ugyanazt az állapotot adja, mint az eredeti végrehajtás.
        for (var step = 0; step < steps.Count; step++)
        {
            Assert.True(state.Stack.CanRedo, steps[step].Name + ": hiányzik az újra végrehajtási lépés");
            state.Stack.Redo();
            Assert.True(snapshots[step + 1] == Snapshot(state.Model), "Az újra végrehajtás eltér: " + steps[step].Name);
        }
        Assert.False(state.Stack.CanRedo);
    }

    // ---- teljesítmény ----

    private static (UmlModel Model, Diagram Diagram) BigClassDiagram(int classes)
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "nagy", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        var all = new List<UmlClass>();
        for (var n = 0; n < classes; n++)
        {
            var c = new UmlClass(ElementId.New()) { Name = "Osztály" + n };
            ClassDiagramCommands.AddProperty(c, "- mező" + n + ": int")!.Execute();
            ClassDiagramCommands.AddOperation(c, "+ művelet" + n + "(x: int): String")!.Execute();
            ClassDiagramCommands.CreateClass(model, diagram, c, new Vector2(n % 20 * 220, n / 20 * 160)).Execute();
            all.Add(c);
        }
        for (var n = 1; n < classes; n++)
        {
            var relationship = n % 3 == 0
                ? (UmlRelationship)new UmlGeneralization(ElementId.New(), all[n].Id, all[n / 3].Id)
                : new UmlAssociation(ElementId.New(), all[n].Id, all[(n * 7) % n].Id) { Multiplicity1 = "1", Multiplicity2 = "0..*" };
            ClassDiagramCommands.Connect(model, diagram, relationship).Execute();
        }
        return (model, diagram);
    }

    private static long Time(Action action)
    {
        action(); // bemelegítés (JIT)
        var watch = Stopwatch.StartNew();
        action();
        return watch.ElapsedMilliseconds;
    }

    [Fact]
    public void Performance_200ClassDiagram_PaintsValidatesAndHitTestsQuickly()
    {
        var (model, diagram) = BigClassDiagram(200);
        var notation = new ClassNotation();
        var surface = new RecordingSurface();

        var paint = Time(() => DiagramPainter.Paint(diagram, model, notation, surface));
        var validate = Time(() => ModelValidator.Validate(model));
        var hits = Time(() =>
        {
            for (var n = 0; n < 200; n++) HitTester.Hit(diagram, new Vector2(n * 20f, n * 7f), 1f);
        });

        _output.WriteLine($"200 osztály: rajzolás {paint} ms, validáció {validate} ms, 200 találatvizsgálat {hits} ms");
        Assert.True(paint < 1500, $"A rajzolás {paint} ms.");
        Assert.True(validate < 1500, $"A validáció {validate} ms.");
        Assert.True(hits < 1500, $"A találatvizsgálat {hits} ms.");
    }

    [Fact]
    public void Performance_200ClassDiagram_LayoutAndExportsStayWithinBounds()
    {
        var (model, diagram) = BigClassDiagram(200);
        var notation = new ClassNotation();

        var layout = Time(() => new LayeredLayout().Compute(diagram, model));
        var svg = Time(() => DiagramExporter.ToSvg(diagram, model, notation, TestFont.Get()));
        var png = Time(() => DiagramExporter.ToPng(diagram, model, notation, TestFont.Get(), 1f));
        var xmi = Time(() =>
        {
            var path = Path.Combine(Path.GetTempPath(), "umltool_perf_" + Guid.NewGuid().ToString("N") + ".xmi");
            try
            {
                XmiCoreExporter.Save(model, path);
                XmiToCoreMapper.Map(new Dto.XmiClassDiagramImporter().Import(path));
            }
            finally
            {
                File.Delete(path);
            }
        });

        _output.WriteLine($"200 osztály: elrendezés {layout} ms, SVG {svg} ms, PNG {png} ms, XMI körút {xmi} ms");
        Assert.True(layout < 8000, $"Az elrendezés {layout} ms.");
        Assert.True(svg < 4000, $"Az SVG export {svg} ms.");
        Assert.True(png < 8000, $"A PNG export {png} ms.");
        Assert.True(xmi < 4000, $"Az XMI export és import {xmi} ms.");
    }

    [Fact]
    public void Performance_200MessageSequence_BuildsTheViewAndPaintsQuickly()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "hosszú", DiagramKind.Sequence);
        model.Diagrams.Add(diagram);
        SequenceCommands.CreateInteraction(model, diagram, "hosszú")!.Execute();
        var interaction = (UmlInteraction)model.Find(diagram.Id)!;

        var lifelines = new List<UmlLifeline>();
        for (var n = 0; n < 6; n++)
        {
            var created = SequenceCommands.AddLifeline(model, diagram, interaction, new Vector2(n * 200, SequenceGeometry.LifelineTop), "l" + n, "T" + n);
            created.Command.Execute();
            lifelines.Add(created.Lifeline);
        }
        for (var n = 0; n < 200; n++)
        {
            var kind = n % 2 == 0 ? MessageKind.Sync : MessageKind.Reply;
            var from = lifelines[n % 5];
            var to = lifelines[n % 5 + 1];
            SequenceCommands.AddMessage(model, diagram, interaction, kind == MessageKind.Sync ? from.Id : to.Id,
                kind == MessageKind.Sync ? to.Id : from.Id, kind, "m" + n, n + 1).Command.Execute();
        }

        var notation = new SequenceNotation();
        // Minden mérés új Diagram-példányt kap, így a nézet gyorsítótára nem segít: a tényleges építést mérjük.
        Diagram Copy()
        {
            var copy = new Diagram(diagram.Id, "x", DiagramKind.Sequence);
            copy.Nodes.AddRange(diagram.Nodes);
            copy.Edges.AddRange(diagram.Edges);
            return copy;
        }
        var build = Time(() => SequenceView.Of(Copy(), model));
        var paint = Time(() => DiagramPainter.Paint(diagram, model, notation, new RecordingSurface()));
        var validate = Time(() => ModelValidator.Validate(model));

        _output.WriteLine($"200 üzenet: nézet építése {build} ms, rajzolás {paint} ms, validáció {validate} ms");
        Assert.True(build < 2000, $"A nézet építése {build} ms.");
        Assert.True(paint < 4000, $"A rajzolás {paint} ms.");
        Assert.True(validate < 2000, $"A validáció {validate} ms.");
    }
}
