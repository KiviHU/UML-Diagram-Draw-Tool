using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using Xunit;

namespace UmlTool.Tests;

public class ClassDiagramTests
{
    private static (UmlModel Model, Diagram Diagram, CommandStack Stack) NewDiagram()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "Osztálydiagram", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        return (model, diagram, new CommandStack());
    }

    private static UmlClass AddClass(UmlModel model, Diagram diagram, CommandStack stack, string name, Vector2 pos)
    {
        var c = new UmlClass(ElementId.New()) { Name = name };
        stack.Execute(ClassDiagramCommands.CreateClass(model, diagram, c, pos));
        return c;
    }

    [Fact]
    public void CreateClass_IsOneUndoStep()
    {
        var (model, diagram, stack) = NewDiagram();
        var c = AddClass(model, diagram, stack, "Kutya", new Vector2(10, 20));

        Assert.NotNull(model.Find(c.Id));
        Assert.Single(diagram.Nodes);

        stack.Undo();
        Assert.Null(model.Find(c.Id));
        Assert.Empty(diagram.Nodes);

        stack.Redo();
        Assert.NotNull(model.Find(c.Id));
        Assert.Equal(new Vector2(10, 20), diagram.Nodes[0].Position);
    }

    [Fact]
    public void MoveAndResize_Undo()
    {
        var (model, diagram, stack) = NewDiagram();
        AddClass(model, diagram, stack, "A", new Vector2(0, 0));
        var node = diagram.Nodes[0];

        stack.Execute(new MoveNodesCommand(new[] { node }, new Vector2(5, 7)));
        Assert.Equal(new Vector2(5, 7), node.Position);

        stack.Execute(new ResizeNodeCommand(node, new Vector2(1, 1), new Vector2(300, 200)));
        Assert.Equal(new Vector2(300, 200), node.Size);

        stack.Undo();
        Assert.Equal(new Vector2(5, 7), node.Position);
        Assert.Equal(ClassDiagramCommands.DefaultNodeSize, node.Size);

        stack.Undo();
        Assert.Equal(Vector2.Zero, node.Position);
    }

    [Fact]
    public void Connect_RequiresBothEndsOnDiagram()
    {
        var (model, diagram, stack) = NewDiagram();
        var a = AddClass(model, diagram, stack, "A", Vector2.Zero);
        var outside = new UmlClass(ElementId.New()) { Name = "B" };

        var gen = new UmlGeneralization(ElementId.New(), a.Id, outside.Id);
        Assert.Throws<InvalidOperationException>(() => ClassDiagramCommands.Connect(model, diagram, gen));
    }

    [Fact]
    public void DeleteFromModel_RemovesRelationshipsAndRestoresOnUndo()
    {
        var (model, diagram, stack) = NewDiagram();
        var a = AddClass(model, diagram, stack, "A", Vector2.Zero);
        var b = AddClass(model, diagram, stack, "B", new Vector2(200, 0));
        var c = AddClass(model, diagram, stack, "C", new Vector2(400, 0));
        var ab = new UmlGeneralization(ElementId.New(), a.Id, b.Id);
        var bc = new UmlAssociation(ElementId.New(), b.Id, c.Id);
        stack.Execute(ClassDiagramCommands.Connect(model, diagram, ab));
        stack.Execute(ClassDiagramCommands.Connect(model, diagram, bc));

        stack.Execute(new DeleteFromModelCommand(model, b.Id));

        Assert.Null(model.Find(b.Id));
        Assert.Null(model.Find(ab.Id));
        Assert.Null(model.Find(bc.Id));
        Assert.NotNull(model.Find(a.Id));
        Assert.Equal(2, diagram.Nodes.Count);
        Assert.Empty(diagram.Edges);

        stack.Undo();
        Assert.NotNull(model.Find(b.Id));
        Assert.NotNull(model.Find(ab.Id));
        Assert.Equal(new[] { a.Id, b.Id, c.Id }, diagram.Nodes.Select(n => n.ElementId));
        Assert.Equal(new[] { ab.Id, bc.Id }, diagram.Edges.Select(e => e.ElementId));
    }

    [Fact]
    public void RemoveFromDiagram_KeepsElementInModel()
    {
        var (model, diagram, stack) = NewDiagram();
        var a = AddClass(model, diagram, stack, "A", Vector2.Zero);
        var b = AddClass(model, diagram, stack, "B", new Vector2(200, 0));
        stack.Execute(ClassDiagramCommands.Connect(model, diagram, new UmlDependency(ElementId.New(), a.Id, b.Id)));

        stack.Execute(new RemoveFromDiagramCommand(diagram, new[] { a.Id }));

        Assert.NotNull(model.Find(a.Id));
        Assert.Single(diagram.Nodes);
        Assert.Empty(diagram.Edges);

        stack.Undo();
        Assert.Equal(2, diagram.Nodes.Count);
        Assert.Single(diagram.Edges);
    }

    [Fact]
    public void AddProperty_FromText_UndoRemoves()
    {
        var (model, diagram, stack) = NewDiagram();
        var c = AddClass(model, diagram, stack, "Kutya", Vector2.Zero);

        var cmd = ClassDiagramCommands.AddProperty(c, "- nev: String [1] = \"Bodri\"");
        Assert.NotNull(cmd);
        stack.Execute(cmd!);

        var p = Assert.Single(c.Properties);
        Assert.Equal("nev", p.Name);
        Assert.Equal(Visibility.Private, p.Visibility);
        Assert.Equal("String", p.Type);
        Assert.Equal("1", p.Multiplicity);
        Assert.Equal("\"Bodri\"", p.DefaultValue);

        stack.Undo();
        Assert.Empty(c.Properties);
    }

    [Fact]
    public void Rename_Undo()
    {
        var (model, diagram, stack) = NewDiagram();
        var c = AddClass(model, diagram, stack, "Régi", Vector2.Zero);

        stack.Execute(ClassDiagramCommands.Rename(c, "Új"));
        Assert.Equal("Új", c.Name);
        stack.Undo();
        Assert.Equal("Régi", c.Name);
    }

    [Theory]
    [InlineData("+ nev: String")]
    [InlineData("- kor: int [0..1] = 5")]
    [InlineData("# lista: Kutya [0..*]")]
    [InlineData("static ~ db: int = 0")]
    [InlineData("- csakNev")]
    public void Property_FormatParseRoundTrip(string text)
    {
        var first = UmlSyntax.ParseProperty(text);
        Assert.True(first.Ok);
        var formatted = UmlSyntax.Format(first.Value!);
        Assert.Equal(first.Value, UmlSyntax.ParseProperty(formatted).Value);
    }

    [Theory]
    [InlineData("+ ugat(): void")]
    [InlineData("- szamol(a: int, b: int): int")]
    [InlineData("abstract # mozog(irany)")]
    [InlineData("static + peldany(): Kutya")]
    public void Operation_FormatParseRoundTrip(string text)
    {
        var first = UmlSyntax.ParseOperation(text);
        Assert.True(first.Ok);
        var again = UmlSyntax.ParseOperation(UmlSyntax.Format(first.Value!));
        Assert.True(again.Ok);
        Assert.Equal(UmlSyntax.Format(first.Value!), UmlSyntax.Format(again.Value!));
    }

    [Fact]
    public void Operation_ParsesParameters()
    {
        var r = UmlSyntax.ParseOperation("+ szamol(a: int, b): double");
        Assert.True(r.Ok);
        Assert.Equal(Visibility.Public, r.Value!.Visibility);
        Assert.Equal("double", r.Value.ReturnType);
        Assert.Equal(2, r.Value.Parameters.Count);
        Assert.Equal("int", r.Value.Parameters[0].Type);
        Assert.Null(r.Value.Parameters[1].Type);
    }

    [Theory]
    [InlineData("", SyntaxError.EmptyName)]
    [InlineData("+ 1abc: int", SyntaxError.InvalidName)]
    [InlineData("+ nev: int ???", SyntaxError.UnexpectedText)]
    public void Property_Errors(string text, SyntaxError expected)
        => Assert.Equal(expected, UmlSyntax.ParseProperty(text).Error);

    [Theory]
    [InlineData("+ foo bar", SyntaxError.MissingClosingParenthesis)]
    [InlineData("+ foo(a", SyntaxError.MissingClosingParenthesis)]
    [InlineData("+ foo(1x): int", SyntaxError.InvalidParameter)]
    [InlineData("+ foo() int", SyntaxError.UnexpectedText)]
    public void Operation_Errors(string text, SyntaxError expected)
        => Assert.Equal(expected, UmlSyntax.ParseOperation(text).Error);
}
