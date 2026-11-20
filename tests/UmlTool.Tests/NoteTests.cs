using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Jegyzet és megszorítás: minden diagramtípuson, elemhez köthetően, mentve, az elrendezést és az ellenőrzést nem zavarva.</summary>
public class NoteTests
{
    private sealed class Scene
    {
        public readonly UmlModel Model = new();
        public readonly Diagram Diagram;
        public readonly CommandStack Stack = new();
        public readonly Selection Selection = new();
        public readonly EdgeTool Edges;

        public Scene(DiagramKind kind = DiagramKind.Class)
        {
            Diagram = new Diagram(ElementId.New(), "d", kind);
            Model.Diagrams.Add(Diagram);
            Edges = new EdgeTool(Diagram, Model, Stack, Selection, new Viewport());
        }

        public UmlClass Class(string name, float x, float y)
        {
            var c = new UmlClass(ElementId.New()) { Name = name };
            Model.Add(c);
            Diagram.Nodes.Add(new DiagramNode(c.Id, new Vector2(x, y), new Vector2(160, 100)));
            return c;
        }

        public UmlNote Note(string text, float x, float y, bool constraint = false)
        {
            var n = (UmlNote)CanvasTools.CreateElement(constraint ? CanvasToolKind.AddConstraint : CanvasToolKind.AddNote, text);
            Stack.Execute(ClassDiagramCommands.CreateElement(Model, Diagram, n, new DiagramNode(n.Id, new Vector2(x, y), new Vector2(150, 50)), "n"));
            return n;
        }
    }

    // ---- modell ----

    [Fact]
    public void Constraint_ShowsItsTextInBraces_ANoteDoesNot()
    {
        Assert.Equal("{x > 0}", new UmlNote(ElementId.New()) { Text = "x > 0", IsConstraint = true }.DisplayText);
        Assert.Equal("{már van}", new UmlNote(ElementId.New()) { Text = "{már van}", IsConstraint = true }.DisplayText);
        Assert.Equal("x > 0", new UmlNote(ElementId.New()) { Text = "x > 0" }.DisplayText);
    }

    [Fact]
    public void Tools_CreateNotesAndConstraints_AndAreRelationshipAndPlacementTools()
    {
        Assert.False(((UmlNote)CanvasTools.CreateElement(CanvasToolKind.AddNote, "a")).IsConstraint);
        Assert.True(((UmlNote)CanvasTools.CreateElement(CanvasToolKind.AddConstraint, "a")).IsConstraint);
        Assert.True(CanvasToolKind.AddNote.IsPlacement());
        Assert.True(CanvasToolKind.AddConstraint.IsPlacement());
        Assert.True(CanvasToolKind.NoteLink.IsRelationship());
        Assert.False(CanvasToolKind.NoteLink.IsPlacement());
    }

    [Fact]
    public void SetText_AndSetConstraint_AreUndoable()
    {
        var s = new Scene();
        var note = s.Note("régi", 0, 0);

        s.Stack.Execute(NoteCommands.SetText(note, "új")!);
        s.Stack.Execute(NoteCommands.SetConstraint(note, true));
        Assert.Equal("új", note.Text);
        Assert.True(note.IsConstraint);

        s.Stack.Undo();
        s.Stack.Undo();
        Assert.Equal("régi", note.Text);
        Assert.False(note.IsConstraint);
        Assert.Null(NoteCommands.SetText(note, "régi"));
    }

    // ---- összekötés ----

    [Fact]
    public void Link_JoinsANoteAndAnElement_InEitherOrder_AndRejectsTheRest()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var b = s.Class("B", 300, 0);
        var note = s.Note("jegyzet", 0, 200);
        var other = s.Note("másik", 300, 200);

        var first = NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id);
        Assert.NotNull(first);
        s.Stack.Execute(first!.Value.Command);
        Assert.Equal(note.Id, first.Value.Link.Note);
        Assert.Equal(a.Id, first.Value.Link.Annotated);

        Assert.NotNull(NoteCommands.Link(s.Model, s.Diagram, b.Id, note.Id));    // fordított sorrend is jó
        Assert.Null(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id));       // már össze van kötve
        Assert.Null(NoteCommands.Link(s.Model, s.Diagram, note.Id, other.Id));   // jegyzet–jegyzet
        Assert.Null(NoteCommands.Link(s.Model, s.Diagram, a.Id, b.Id));          // egyik sem jegyzet
    }

    [Fact]
    public void DrawingWithTheLinkTool_ConnectsTheNote_AndUndoRemovesIt()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var note = s.Note("jegyzet", 400, 0);
        s.Edges.Kind = CanvasToolKind.NoteLink;

        s.Edges.MouseDown(new Vector2(450, 20));          // a jegyzeten
        s.Edges.MouseMove(new Vector2(80, 50));
        Assert.True(s.Edges.MouseUp(new Vector2(80, 50))); // az osztályon

        var link = s.Model.Elements.OfType<UmlNoteLink>().Single();
        Assert.Equal(note.Id, link.Note);
        Assert.Equal(a.Id, link.Annotated);
        Assert.Single(s.Diagram.Edges);

        s.Stack.Undo();
        Assert.Empty(s.Diagram.Edges);
        Assert.Empty(s.Model.Elements.OfType<UmlNoteLink>());
    }

    [Fact]
    public void LinkTool_DoesNotConnectTwoNotesOrAnElementToItself()
    {
        var s = new Scene();
        var first = s.Note("egy", 0, 0);
        s.Note("kettő", 400, 0);
        s.Edges.Kind = CanvasToolKind.NoteLink;

        s.Edges.MouseDown(new Vector2(20, 20));
        Assert.False(s.Edges.MouseUp(new Vector2(450, 20)));
        s.Edges.MouseDown(new Vector2(20, 20));
        Assert.False(s.Edges.MouseUp(new Vector2(30, 30)));
        Assert.Empty(s.Diagram.Edges);
        Assert.NotNull(first);
    }

    [Fact]
    public void DeletingTheAnnotatedElement_RemovesTheLink_ButKeepsTheNote()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var note = s.Note("jegyzet", 400, 0);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);

        s.Stack.Execute(new DeleteFromModelCommand(s.Model, a.Id));

        Assert.Empty(s.Model.Elements.OfType<UmlNoteLink>());
        Assert.NotNull(s.Model.Find(note.Id));
    }

    // ---- rajz ----

    [Theory]
    [InlineData(DiagramKind.Class)]
    [InlineData(DiagramKind.Activity)]
    [InlineData(DiagramKind.StateMachine)]
    [InlineData(DiagramKind.UseCase)]
    [InlineData(DiagramKind.Sequence)]
    public void EveryDiagramKind_DrawsTheNote_AndTheLinkAsADashedLine(DiagramKind kind)
    {
        var s = new Scene(kind);
        var a = s.Class("A", 0, 0);
        var note = s.Note("Egy jegyzet", 400, 0);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);
        INotationRenderer inner = kind switch
        {
            DiagramKind.Activity => new ActivityNotation(),
            DiagramKind.StateMachine => new StateNotation(),
            DiagramKind.UseCase => new UseCaseNotation(),
            DiagramKind.Sequence => new SequenceNotation(),
            _ => new ClassNotation(),
        };
        var notation = new NoteAwareNotation(inner);
        var surface = new RecordingSurface();

        // Az osztály (UmlClass) a nem osztálydiagramon a belső jelölésrajzolónak ismeretlen: itt csak a jegyzet és a vonal számít.
        notation.DrawNode(s.Diagram.Nodes.First(n => n.ElementId == note.Id), s.Model, surface, selected: false);
        notation.DrawEdge(s.Diagram.Edges.Single(), s.Diagram, s.Model, surface, selected: false);

        Assert.True(surface.HasText("Egy jegyzet"));
        Assert.Single(surface.Polygons);                 // a behajtott sarkú téglalap
        Assert.True(surface.Lines.Count > 3);            // a szaggatott vonal rövid szakaszokból áll
    }

    [Fact]
    public void Measure_WrapsLongTextToTheWidth_AndGrowsTheHeight()
    {
        var s = new Scene();
        var shortNote = s.Note("rövid", 0, 0);
        var longNote = s.Note("Egy tárgypéldányhoz egyszerre legfeljebb egy aktív hirdetés tartozhat, ez pedig hosszú.", 0, 200);
        var notation = new NoteAwareNotation(new ClassNotation());
        var surface = new RecordingSurface();

        var small = notation.Measure(s.Diagram.Nodes.First(n => n.ElementId == shortNote.Id), s.Model, surface);
        var big = notation.Measure(s.Diagram.Nodes.First(n => n.ElementId == longNote.Id), s.Model, surface);

        Assert.True(big.Y > small.Y);
        Assert.Equal(small.X, big.X);                    // a szélesség marad, a magasság nő
        Assert.True(small.X >= NoteRenderer.MinWidth);
    }

    [Fact]
    public void Wrap_KeepsLineBreaks_AndBreaksAVeryLongWord()
    {
        var surface = new RecordingSurface();

        var lines = NoteRenderer.Wrap(surface, "első\nmásodik", 500);
        var broken = NoteRenderer.Wrap(surface, new string('x', 200), 100);

        Assert.Equal(new[] { "első", "második" }, lines);
        Assert.True(broken.Count > 1);
        Assert.Equal(200, broken.Sum(l => l.Length));
    }

    [Fact]
    public void NonNotes_AreLeftToTheInnerNotation()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        INotationRenderer inner = new ClassNotation();
        var wrapped = new NoteAwareNotation(inner);
        var node = s.Diagram.Nodes.First(n => n.ElementId == a.Id);
        var surface = new RecordingSurface();

        Assert.Equal(inner.Measure(node, s.Model, surface), wrapped.Measure(node, s.Model, surface));
        Assert.Equal(inner.SizingOf(node, s.Model), wrapped.SizingOf(node, s.Model));
        Assert.Equal(inner.AllowsWaypoints, wrapped.AllowsWaypoints);
        Assert.Equal(DiagramKind.Class, wrapped.Kind);
    }

    [Fact]
    public void ContentBounds_IncludeNotes_EvenOnTheSequenceDiagram()
    {
        var s = new Scene(DiagramKind.Sequence);
        s.Note("jegyzet", 900, 700);
        var notation = new NoteAwareNotation(new SequenceNotation());

        var bounds = notation.ContentBounds(s.Diagram, s.Model);

        Assert.NotNull(bounds);
        Assert.True(bounds!.Value.Max.X >= 1050 && bounds.Value.Max.Y >= 750);
    }

    [Fact]
    public void LinkEdge_IsHitTestable_AndSelectable()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var note = s.Note("jegyzet", 400, 0);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);
        var route = EdgeGeometry.Route(s.Diagram.Edges.Single(), s.Diagram);
        var middle = (route[0] + route[^1]) / 2f;

        var hit = HitTester.Hit(s.Diagram, middle, 1f);

        Assert.Equal(HitKind.Edge, hit.Kind);
    }

    // ---- mentés ----

    [Fact]
    public void NotesAndLinks_SurviveSaveAndLoad()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var note = s.Note("Több soros\njegyzet", 400, 0);
        var constraint = s.Note("x > 0", 400, 200, constraint: true);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.Model }, path);
            var loaded = new UmlProjectStore().Load(path);

            var loadedNote = (UmlNote)loaded.Model.Find(note.Id)!;
            Assert.Equal("Több soros\njegyzet", loadedNote.Text);
            Assert.False(loadedNote.IsConstraint);
            Assert.True(((UmlNote)loaded.Model.Find(constraint.Id)!).IsConstraint);
            var link = loaded.Model.Elements.OfType<UmlNoteLink>().Single();
            Assert.Equal(note.Id, link.Note);
            Assert.Equal(a.Id, link.Annotated);
            Assert.Equal(3, loaded.Diagrams.Single().Nodes.Count);
            Assert.Single(loaded.Diagrams.Single().Edges);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- elrendezés és ellenőrzés ----

    [Fact]
    public void Validation_IgnoresNotes()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var note = s.Note("", 400, 0);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);

        Assert.DoesNotContain(ModelValidator.Validate(s.Model), i => i.ElementId == note.Id);
    }

    [Fact]
    public void Layout_MovesTheNoteWithItsElement_KeepingTheRelativePosition()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var b = s.Class("B", 0, 400);
        s.Model.Add(new UmlGeneralization(ElementId.New(), b.Id, a.Id));
        s.Diagram.Edges.Add(new DiagramEdge(s.Model.Elements.OfType<UmlGeneralization>().Single().Id, b.Id, a.Id));
        var note = s.Note("jegyzet", 200, 30);                         // az A-tól (200, 30) távolságra
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);

        var result = DiagramLayouts.For(DiagramKind.Class).Compute(s.Diagram, s.Model);

        var aAfter = result.Positions[a.Id];
        Assert.Equal(aAfter + new Vector2(200, 30), result.Positions[note.Id]);
    }

    [Fact]
    public void Layout_DoesNotLetTheNoteDistortTheOtherNodes()
    {
        var s = new Scene();
        var a = s.Class("A", 0, 0);
        var b = s.Class("B", 0, 400);
        s.Model.Add(new UmlGeneralization(ElementId.New(), b.Id, a.Id));
        s.Diagram.Edges.Add(new DiagramEdge(s.Model.Elements.OfType<UmlGeneralization>().Single().Id, b.Id, a.Id));
        var without = DiagramLayouts.For(DiagramKind.Class).Compute(s.Diagram, s.Model);

        var note = s.Note("jegyzet", 500, 500);
        s.Stack.Execute(NoteCommands.Link(s.Model, s.Diagram, note.Id, a.Id)!.Value.Command);
        var with = DiagramLayouts.For(DiagramKind.Class).Compute(s.Diagram, s.Model);

        Assert.Equal(without.Positions[a.Id], with.Positions[a.Id]);
        Assert.Equal(without.Positions[b.Id], with.Positions[b.Id]);
    }

    [Theory]
    [InlineData(DiagramKind.Class)]
    [InlineData(DiagramKind.Activity)]
    [InlineData(DiagramKind.StateMachine)]
    [InlineData(DiagramKind.UseCase)]
    [InlineData(DiagramKind.Sequence)]
    public void Layout_NeverFails_WhenADiagramHasANote(DiagramKind kind)
    {
        var s = new Scene(kind);
        s.Note("magányos jegyzet", 100, 100);

        var result = DiagramLayouts.For(kind).Compute(s.Diagram, s.Model);

        Assert.NotNull(result);
    }
}
