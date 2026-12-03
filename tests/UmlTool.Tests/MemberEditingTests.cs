using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using UmlTool.Interop.Xmi;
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

    [Fact]
    public void ThePropertyEditText_IsOnlyTheNameAndDefault_TheRestHasItsOwnFields()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddProperty(owner, "static # szamlalo: int [0..1] = 5")!.Execute();
        var property = owner.Properties.Single();

        Assert.Equal("szamlalo = 5", UmlSyntax.EditText(property));
        // A négy mező együtt visszaadja az eredeti tagot.
        var back = UmlSyntax.ParseProperty(UmlSyntax.EditText(property), property.Visibility, property.Type, property.Multiplicity).Value!;
        Assert.Equal(("szamlalo", Visibility.Protected, "int", "0..1", "5"),
            (back.Name, back.Visibility, back.Type, back.Multiplicity, back.DefaultValue));
    }

    [Fact]
    public void TheOperationEditText_KeepsAbstractAndParameters_ButNotVisibilityStaticOrReturnType()
    {
        var owner = new UmlClass(ElementId.New());
        ClassDiagramCommands.AddOperation(owner, "static abstract # fut(a: int): void")!.Execute();
        var operation = owner.Operations.Single();

        Assert.Equal("abstract fut(a: int)", UmlSyntax.EditText(operation));
        var back = UmlSyntax.ParseOperation(UmlSyntax.EditText(operation), operation.Visibility, operation.ReturnType).Value!;
        Assert.True(back.IsAbstract);
        Assert.Equal(Visibility.Protected, back.Visibility);
        Assert.Equal("void", back.ReturnType);
    }

    [Fact]
    public void TheTypeAndMultiplicityFields_OverrideTheTypedText()
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddProperty(owner, "nev: int [1]", type: "String", multiplicity: "0..*")!.Execute();
        ClassDiagramCommands.AddProperty(owner, "kor: int [1]", type: " ", multiplicity: "")!.Execute();
        ClassDiagramCommands.AddProperty(owner, "ures")!.Execute();

        Assert.Equal(("String", "0..*"), (owner.Properties[0].Type, owner.Properties[0].Multiplicity));
        Assert.Equal(("int", "1"), (owner.Properties[1].Type, owner.Properties[1].Multiplicity));
        Assert.Equal((null, null), (owner.Properties[2].Type, owner.Properties[2].Multiplicity));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0..1")]
    [InlineData("*")]
    [InlineData("1..*")]
    public void AValidMultiplicity_IsAccepted(string multiplicity) =>
        Assert.True(UmlSyntax.ParseProperty("a", multiplicity: multiplicity).Ok);

    [Theory]
    [InlineData("abc")]
    [InlineData("3..1")]
    [InlineData("*..3")]
    public void AnInvalidMultiplicity_IsRefused_FromTheFieldAndFromTheText(string multiplicity)
    {
        Assert.Equal(SyntaxError.InvalidMultiplicity, UmlSyntax.ParseProperty("a", multiplicity: multiplicity).Error);
        Assert.Equal(SyntaxError.InvalidMultiplicity, UmlSyntax.ParseProperty($"a [{multiplicity}]").Error);
        Assert.Null(ClassDiagramCommands.AddProperty(new UmlClass(ElementId.New()), "a", multiplicity: multiplicity));
    }

    [Fact]
    public void TheReturnTypeField_OverridesTheTypedReturnType_AndMayBeAnyName()
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddOperation(owner, "szamol(x: int): int", returnType: "Szamlalo")!.Execute();
        ClassDiagramCommands.AddOperation(owner, "fut(): void", returnType: "")!.Execute();

        Assert.Equal("Szamlalo", owner.Operations[0].ReturnType);
        Assert.Equal("void", owner.Operations[1].ReturnType);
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

/// <summary>A művelet visszatérési értékének multiplicitása (pl. tömböt adó függvény): szintaxis, mentés, XMI.</summary>
public class ReturnMultiplicityTests
{
    private static UmlClass ClassWith(string text, string? returnType = null, string? returnMultiplicity = null)
    {
        var c = new UmlClass(ElementId.New()) { Name = "A" };
        ClassDiagramCommands.AddOperation(c, text, returnType: returnType, returnMultiplicity: returnMultiplicity)!.Execute();
        return c;
    }

    [Fact]
    public void TheReturnMultiplicityField_IsStoredAndShownAfterTheType()
    {
        var op = ClassWith("lista()", "Item", "0..*").Operations.Single();

        Assert.Equal("Item", op.ReturnType);
        Assert.Equal("0..*", op.ReturnMultiplicity);
        Assert.Equal("+ lista(): Item [0..*]", UmlSyntax.Display(op));
    }

    [Fact]
    public void ABracketInTheTypedReturnType_IsAMultiplicityOnlyWhenItIsValid()
    {
        var typed = ClassWith("lista(): Item [1..*]").Operations.Single();
        var array = ClassWith("bajtok(): byte[]").Operations.Single();

        Assert.Equal(("Item", "1..*"), (typed.ReturnType, typed.ReturnMultiplicity));
        Assert.Equal(("byte[]", null), (array.ReturnType, array.ReturnMultiplicity));
    }

    [Fact]
    public void TheField_OverridesTheTypedText_AndAnInvalidOneIsRefused()
    {
        var op = ClassWith("lista(): Item [1]", returnMultiplicity: "*").Operations.Single();

        Assert.Equal("*", op.ReturnMultiplicity);
        Assert.Equal(SyntaxError.InvalidMultiplicity, UmlSyntax.ParseOperation("f(): int", returnMultiplicity: "abc").Error);
        Assert.Null(ClassDiagramCommands.AddOperation(new UmlClass(ElementId.New()), "f(): int", returnMultiplicity: "3..1"));
    }

    [Fact]
    public void AMultiplicityWithoutAReturnType_IsNotKept()
    {
        var op = ClassWith("fut()", returnMultiplicity: "*").Operations.Single();

        Assert.Null(op.ReturnType);
        Assert.Null(op.ReturnMultiplicity);
    }

    [Fact]
    public void TheEditText_LeavesTheReturnMultiplicityToItsOwnField()
    {
        var op = ClassWith("lista(x: int): Item [*]").Operations.Single();

        Assert.Equal("lista(x: int)", UmlSyntax.EditText(op));
    }

    [Fact]
    public void TheMultiplicity_SurvivesTheProjectFile()
    {
        var model = new UmlModel();
        var c = ClassWith("lista(): Item", returnMultiplicity: "0..*");
        model.Add(c);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".uml.json");
        try
        {
            var store = new UmlTool.Persistence.UmlProjectStore();
            store.Save(new UmlTool.Persistence.UmlProject { Model = model }, path);
            var loaded = store.Load(path).Model.Elements.OfType<UmlClass>().Single();

            Assert.Equal("0..*", loaded.Operations.Single().ReturnMultiplicity);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheMultiplicity_SurvivesTheXmiRoundTrip()
    {
        var model = new UmlModel();
        model.Add(ClassWith("lista(): Item", returnMultiplicity: "0..*"));
        model.Add(ClassWith("egy(): Item", returnMultiplicity: "0..1"));

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xmi");
        try
        {
            XmiCoreExporter.Save(model, path);
            var back = XmiToCoreMapper.Map(new EclipseUML2Integration.XmiClassDiagramImporter().Import(path)).Model;
            var ops = back.Elements.OfType<UmlClass>().SelectMany(c => c.Operations).ToList();

            Assert.Equal(new[] { "0..*", "0..1" }, ops.Select(o => o.ReturnMultiplicity));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheCommonImportedOne_IsNotShown_ButAnArrayIs()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "samples", "lab02_3.xmi");
        var model = XmiToCoreMapper.Map(new EclipseUML2Integration.XmiClassDiagramImporter().Import(path)).Model;
        var ops = model.Elements.OfType<UmlClass>().SelectMany(c => c.Operations).ToDictionary(o => o.Name!, o => o);

        Assert.Null(ops["calcPrice"].ReturnMultiplicity);
        Assert.Equal("0..*", ops["vatGenerator"].ReturnMultiplicity);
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
