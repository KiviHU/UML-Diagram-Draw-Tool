using System.Text.Json;
using UmlTool.App.Localization;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Az új tagok alapértelmezett láthatósága beállítható; a beírt jel mindig erősebb a beállításnál.</summary>
public class DefaultVisibilityTests
{
    [Fact]
    public void FactoryDefaults_ArePrivateForAttributes_AndPublicForOperations()
    {
        var settings = new UserSettings();

        Assert.Equal(Visibility.Private, settings.DefaultPropertyVisibility);
        Assert.Equal(Visibility.Public, settings.DefaultOperationVisibility);
        Assert.Equal(Visibility.Private, UmlSyntax.ParseProperty("nev: string").Value!.Visibility);
        Assert.Equal(Visibility.Public, UmlSyntax.ParseOperation("fut()").Value!.Visibility);
    }

    [Theory]
    [InlineData(Visibility.Public)]
    [InlineData(Visibility.Protected)]
    [InlineData(Visibility.Package)]
    public void AMemberWithoutASign_GetsTheChosenVisibility(Visibility chosen)
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddProperty(owner, "nev: string", defaultVisibility: chosen)!.Execute();
        ClassDiagramCommands.AddOperation(owner, "fut()", defaultVisibility: chosen)!.Execute();

        Assert.Equal(chosen, owner.Properties.Single().Visibility);
        Assert.Equal(chosen, owner.Operations.Single().Visibility);
    }

    [Theory]
    [InlineData("+ nev", Visibility.Public)]
    [InlineData("- nev", Visibility.Private)]
    [InlineData("# nev", Visibility.Protected)]
    [InlineData("~ nev", Visibility.Package)]
    public void ATypedSign_BeatsTheSetting(string text, Visibility expected)
    {
        var owner = new UmlClass(ElementId.New());

        ClassDiagramCommands.AddProperty(owner, text, defaultVisibility: Visibility.Public)!.Execute();

        Assert.Equal(expected, owner.Properties.Single().Visibility);
    }

    [Fact]
    public void TheSetting_IsStoredByName_AndSurvivesARoundTrip()
    {
        var json = JsonSerializer.Serialize(new UserSettings { DefaultPropertyVisibility = Visibility.Public });

        Assert.Contains("\"DefaultPropertyVisibility\":\"Public\"", json);
        Assert.Equal(Visibility.Public, JsonSerializer.Deserialize<UserSettings>(json)!.DefaultPropertyVisibility);
        // Régi beállításfájl a kulcs nélkül: a gyári érték marad.
        Assert.Equal(Visibility.Private, JsonSerializer.Deserialize<UserSettings>("{}")!.DefaultPropertyVisibility);
    }
}
