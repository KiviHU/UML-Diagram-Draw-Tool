using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A tulajdonságpanel tagsora: a static jelölő és a szerkesztésre áttöltött tag szövege.</summary>
public class MemberEditingTests
{
    [Fact]
    public void TheStaticCheckbox_MakesANewMemberStatic_WithoutTypingTheWord()
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddProperty(owner, "szamlalo: int", isStatic: true)!.Execute();
        ClassDiagramCommands.AddOperation(owner, "peldany(): A", isStatic: true)!.Execute();
        ClassDiagramCommands.AddProperty(owner, "nev: string")!.Execute();

        Assert.True(owner.Properties[0].IsStatic);
        Assert.True(owner.Operations.Single().IsStatic);
        Assert.False(owner.Properties[1].IsStatic);
    }

    [Theory]
    [InlineData("- nev: String [0..1] = 0")]
    [InlineData("static # szamlalo: int")]
    public void TheEditText_HasNoVisibilityOrStatic_AndParsesBackToTheSameProperty(string source)
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddProperty(owner, source)!.Execute();
        var property = owner.Properties.Single();

        var text = UmlSyntax.EditText(property);

        Assert.DoesNotContain("static", text);
        Assert.DoesNotContain(text[0], "+-#~");
        var back = UmlSyntax.ParseProperty(text, property.Visibility).Value!;
        Assert.Equal(UmlSyntax.Display(property), UmlSyntax.Display(new UmlProperty(ElementId.New())
        {
            Name = back.Name, Visibility = back.Visibility, Type = back.Type, Multiplicity = back.Multiplicity, DefaultValue = back.DefaultValue,
        }));
    }

    [Fact]
    public void TheOperationEditText_KeepsAbstract_ButNotVisibilityOrStatic()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddOperation(owner, "static abstract # fut(a: int): void")!.Execute();
        var operation = owner.Operations.Single();

        Assert.Equal("abstract fut(a: int): void", UmlSyntax.EditText(operation));
        var back = UmlSyntax.ParseOperation(UmlSyntax.EditText(operation), operation.Visibility).Value!;
        Assert.True(back.IsAbstract);
        Assert.Equal(Visibility.Protected, back.Visibility);
    }

    [Fact]
    public void AnEditedMember_GoesBackToItsOldSlot_WithTheNewValues()
    {
        var owner = new UmlClass(ElementId.New());
        foreach (var text in new[] { "a: int", "b: int", "c: int" }) ClassDiagramCommands.AddProperty(owner, text)!.Execute();
        var middle = owner.Properties[1];
        var slot = owner.Properties.IndexOf(middle);
        var visibility = middle.Visibility;
        var text2 = UmlSyntax.EditText(middle);
        new RemoveItemCommand<UmlProperty>("rm", owner.Properties, middle).Execute();

        ClassDiagramCommands.AddProperty(owner, text2.Replace("b", "bb"), slot, Visibility.Public, isStatic: true)!.Execute();

        Assert.Equal(new[] { "a", "bb", "c" }, owner.Properties.Select(p => p.Name));
        Assert.True(owner.Properties[1].IsStatic);
        Assert.Equal(Visibility.Public, owner.Properties[1].Visibility);
    }
}

/// <summary>Enumeráció literáljai: csak név adható meg, a nevek egyediek.</summary>
public class LiteralEditingTests
{
    [Theory]
    [InlineData("RED", "RED")]
    [InlineData("  green_2  ", "green_2")]
    public void ALiteral_IsAPlainIdentifier(string text, string expected)
    {
        var parsed = UmlSyntax.ParseLiteral(text);

        Assert.True(parsed.Ok);
        Assert.Equal(expected, parsed.Value);
    }

    [Theory]
    [InlineData("", SyntaxError.EmptyName)]
    [InlineData("   ", SyntaxError.EmptyName)]
    [InlineData("1ST", SyntaxError.InvalidName)]
    [InlineData("two words", SyntaxError.InvalidName)]
    [InlineData("+ RED", SyntaxError.InvalidName)]
    [InlineData("RED: int", SyntaxError.InvalidName)]
    [InlineData("static RED", SyntaxError.InvalidName)]
    public void ALiteral_HasNoVisibilityTypeOrStatic(string text, SyntaxError error)
    {
        Assert.Equal(error, UmlSyntax.ParseLiteral(text).Error);
    }

    [Fact]
    public void AddingLiterals_KeepsTheOrder_AndRefusesDuplicates()
    {
        var owner = new UmlEnumeration(ElementId.New());

        ClassDiagramCommands.AddLiteral(owner, "A")!.Execute();
        ClassDiagramCommands.AddLiteral(owner, "C")!.Execute();
        ClassDiagramCommands.AddLiteral(owner, "B", 1)!.Execute();

        Assert.Equal(new[] { "A", "B", "C" }, owner.Literals);
        Assert.Null(ClassDiagramCommands.AddLiteral(owner, "B"));
        Assert.Null(ClassDiagramCommands.AddLiteral(owner, "not valid"));
    }

    [Fact]
    public void AnAddedLiteral_CanBeUndone()
    {
        var owner = new UmlEnumeration(ElementId.New());
        var add = ClassDiagramCommands.AddLiteral(owner, "A")!;

        add.Execute();
        add.Undo();

        Assert.Empty(owner.Literals);
    }
}
