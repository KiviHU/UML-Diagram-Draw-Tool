using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A tulajdonságpanel tagsora: láthatóság-választó, static jelölő és a meglévő tagok átírása.</summary>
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

    [Fact]
    public void EditingAProperty_ChangesEverythingInOneUndoableStep_AndKeepsTheId()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddProperty(owner, "- nev: string [1] = x")!.Execute();
        var property = owner.Properties.Single();
        var id = property.Id;

        var edit = ClassDiagramCommands.EditProperty(property, "cim: String", Visibility.Protected, isStatic: true)!;
        edit.Execute();

        Assert.Equal(id, property.Id);
        Assert.Equal(("cim", Visibility.Protected, "String", null, null, true),
            (property.Name, property.Visibility, property.Type, property.Multiplicity, property.DefaultValue, property.IsStatic));

        edit.Undo();
        Assert.Equal(("nev", Visibility.Private, "string", "1", "x", false),
            (property.Name, property.Visibility, property.Type, property.Multiplicity, property.DefaultValue, property.IsStatic));
    }

    [Fact]
    public void EditingAnOperation_ReplacesTheParameters_AndUndoRestoresThem()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddOperation(owner, "+ fut(a: int): void")!.Execute();
        var operation = owner.Operations.Single();

        var edit = ClassDiagramCommands.EditOperation(operation, "szamol(x: int, y: int): double", Visibility.Public, isStatic: false)!;
        edit.Execute();
        Assert.Equal("szamol", operation.Name);
        Assert.Equal(2, operation.Parameters.Count);
        Assert.Equal("double", operation.ReturnType);

        edit.Undo();
        Assert.Equal("fut", operation.Name);
        Assert.Equal("a", operation.Parameters.Single().Name);
        Assert.Equal("void", operation.ReturnType);
    }

    [Fact]
    public void ASignInTheEditedText_BeatsTheChosenVisibility()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddProperty(owner, "nev")!.Execute();
        var property = owner.Properties.Single();

        ClassDiagramCommands.EditProperty(property, "# nev", Visibility.Private, isStatic: false)!.Execute();

        Assert.Equal(Visibility.Protected, property.Visibility);
    }

    [Fact]
    public void AnInvalidEdit_IsRefused_AndChangesNothing()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddOperation(owner, "fut()")!.Execute();

        Assert.Null(ClassDiagramCommands.EditOperation(owner.Operations.Single(), "fut(", Visibility.Public, false));
        Assert.Equal("fut", owner.Operations.Single().Name);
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
}
