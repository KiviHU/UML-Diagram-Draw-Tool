using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A puszta névvel (zárójel nélkül) beírt művelet paraméter nélküli műveletként, "()"-lel jelenik meg.</summary>
public class OperationParenthesisTests
{
    [Theory]
    [InlineData("Foo", "+ Foo()")]
    [InlineData("  Foo  ", "+ Foo()")]
    [InlineData("- Foo", "- Foo()")]
    [InlineData("Foo: int", "+ Foo(): int")]
    [InlineData("Foo : int", "+ Foo(): int")]
    [InlineData("Foo()", "+ Foo()")]
    [InlineData("Foo(a: int)", "+ Foo(a: int)")]
    public void AnOperation_IsShownWithParentheses(string typed, string shown)
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddOperation(owner, typed)!.Execute();

        Assert.Equal(shown, UmlSyntax.Format(owner.Operations.Single()));
    }

    [Theory]
    [InlineData("Foo(")]
    [InlineData("Foo)")]
    [InlineData("Foo int")]
    public void ABrokenParameterList_IsStillRejected(string typed)
    {
        Assert.False(UmlSyntax.ParseOperation(typed).Ok);
    }

    [Fact]
    public void Attributes_AreNotGivenParentheses()
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddProperty(owner, "Foo")!.Execute();

        Assert.Equal("- Foo", UmlSyntax.Format(owner.Properties.Single()));
    }
}
