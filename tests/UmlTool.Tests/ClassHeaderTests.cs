using System.Numerics;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Az osztályfej neve kiemelt: nagyobb betű, vastagítva (kétszer, kis eltolással rajzolva).</summary>
public class ClassHeaderTests
{
    [Theory]
    [InlineData("class")]
    [InlineData("interface")]
    [InlineData("enumeration")]
    [InlineData("package")]
    public void TheHeaderName_IsDrawnBold_AndTheMembersAreNot(string kind)
    {
        var model = new UmlModel();
        UmlElement element = kind switch
        {
            "interface" => new UmlInterface(ElementId.New()) { Name = "Nev" },
            "enumeration" => new UmlEnumeration(ElementId.New()) { Name = "Nev" },
            "package" => new UmlPackage(ElementId.New()) { Name = "Nev" },
            _ => new UmlClass(ElementId.New()) { Name = "Nev" },
        };
        if (element is UmlEnumeration e) e.Literals.Add("ELSO");
        model.Add(element);
        var node = new DiagramNode(element.Id, Vector2.Zero, new Vector2(200, 120));
        var surface = new RecordingSurface();

        new ClassNotation().DrawNode(node, model, surface, selected: false);

        var names = surface.Texts.Where(t => t.Text == "Nev").Select(t => t.Position).ToList();
        Assert.Equal(2, names.Count);
        Assert.Equal(names[0].Y, names[1].Y);
        Assert.Equal(NotationStyle.BoldOffset, names[1].X - names[0].X, 3);
        Assert.True(surface.Texts.Count(t => t.Text == "ELSO") <= 1);
        Assert.True(NotationStyle.ClassNameSize > NotationStyle.NameSize);
    }

    [Fact]
    public void ALongName_StillFitsInTheMeasuredBox()
    {
        var model = new UmlModel();
        var c = new UmlClass(ElementId.New()) { Name = "NagyonHosszuOsztalynevAmiSzelesebbADoboznal" };
        model.Add(c);
        var node = new DiagramNode(c.Id, Vector2.Zero, new Vector2(10, 10));
        var surface = new RecordingSurface();

        var size = new ClassNotation().Measure(node, model, surface);

        var needed = surface.MeasureText(c.Name!, NotationStyle.ClassNameSize).X + NotationStyle.BoldOffset;
        Assert.True(size.X >= needed + 2 * NotationStyle.Padding - 0.01f);
    }
}
