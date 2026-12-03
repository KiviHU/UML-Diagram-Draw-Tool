using System.Numerics;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.Core.Commands;

/// <summary>
/// Az osztálydiagram-szerkesztő által használt, összetett parancsok gyára. Az eszközök ezeket hívják,
/// a visszavonás így egy lépés marad (pl. osztály létrehozása = elem + csomópont).
/// </summary>
public static class ClassDiagramCommands
{
    public static readonly Vector2 DefaultNodeSize = new(160, 80);

    /// <summary>Új elem a modellbe és egyben a diagramra. Az elem azonosítója a visszaadott elemen olvasható.</summary>
    public static ICommand CreateElement(UmlModel model, Diagram diagram, UmlElement element, Vector2 position, string name)
        => new CompositeCommand(name, new ICommand[]
        {
            new AddElementCommand(model, element),
            new AddNodeCommand(diagram, new DiagramNode(element.Id, position, DefaultNodeSize)),
        });

    /// <summary>Mint az előző, de a hívó adja a csomópontot (például a tartalomhoz mért mérettel).</summary>
    public static ICommand CreateElement(UmlModel model, Diagram diagram, UmlElement element, DiagramNode node, string name)
        => new CompositeCommand(name, new ICommand[]
        {
            new AddElementCommand(model, element),
            new AddNodeCommand(diagram, node),
        });

    public static ICommand CreateClass(UmlModel model, Diagram diagram, UmlClass created, Vector2 position)
        => CreateElement(model, diagram, created, position, "Osztály létrehozása");

    /// <summary>Kapcsolat felvétele két, már a diagramon lévő elem között.</summary>
    public static ICommand Connect(UmlModel model, Diagram diagram, UmlRelationship relationship,
        EdgeAnchor? sourceAnchor = null, EdgeAnchor? targetAnchor = null)
    {
        var ends = relationship.Ends.ToList();
        foreach (var end in ends)
            if (!diagram.Nodes.Any(n => n.ElementId == end))
                throw new InvalidOperationException("A kapcsolat végpontja nincs a diagramon.");

        return new CompositeCommand("Kapcsolat rajzolása", new ICommand[]
        {
            new AddElementCommand(model, relationship),
            new AddEdgeCommand(diagram, new DiagramEdge(relationship.Id, ends[0], ends[1])
            {
                SourceAnchor = sourceAnchor, TargetAnchor = targetAnchor,
            }),
        });
    }

    /// <summary>Tulajdonság felvétele a "+ név: Típus [1..*] = érték" szövegből; hibás szövegnél null.</summary>
    public static ICommand? AddProperty(UmlClassifier owner, string text, int? index = null,
        Visibility defaultVisibility = Visibility.Private, bool isStatic = false, string? type = null, string? multiplicity = null)
    {
        var parsed = UmlSyntax.ParseProperty(text, defaultVisibility, type, multiplicity);
        if (!parsed.Ok) return null;

        var s = parsed.Value!;
        var property = new UmlProperty(ElementId.New())
        {
            Name = s.Name, Visibility = s.Visibility, Type = s.Type,
            Multiplicity = s.Multiplicity, DefaultValue = s.DefaultValue, IsStatic = s.IsStatic || isStatic,
            OwnerId = owner.Id,
        };
        return new InsertItemCommand<UmlProperty>("Tulajdonság felvétele", owner.Properties, property, index);
    }

    /// <summary>Művelet felvétele a "+ név(a: int): Típus" szövegből; hibás szövegnél null.</summary>
    public static ICommand? AddOperation(UmlClassifier owner, string text, int? index = null,
        Visibility defaultVisibility = Visibility.Public, bool isStatic = false, string? returnType = null,
        string? returnMultiplicity = null)
    {
        var parsed = UmlSyntax.ParseOperation(text, defaultVisibility, returnType, returnMultiplicity);
        if (!parsed.Ok) return null;

        var s = parsed.Value!;
        var operation = new UmlOperation(ElementId.New())
        {
            Name = s.Name, Visibility = s.Visibility, ReturnType = s.ReturnType, ReturnMultiplicity = s.ReturnMultiplicity,
            IsStatic = s.IsStatic || isStatic, IsAbstract = s.IsAbstract, OwnerId = owner.Id,
        };
        operation.Parameters.AddRange(s.Parameters);
        return new InsertItemCommand<UmlOperation>("Művelet felvétele", owner.Operations, operation, index);
    }

    /// <summary>
    /// Literál felvétele egy enumerációba (a megadott helyre, alapból a végére). Hibás vagy már létező névnél null: egy
    /// enumeráción belül a literálok nevei egyediek.
    /// </summary>
    public static ICommand? AddLiteral(UmlEnumeration owner, string text, int? index = null)
    {
        var parsed = UmlSyntax.ParseLiteral(text);
        if (!parsed.Ok || owner.Literals.Contains(parsed.Value!)) return null;
        return new InsertItemCommand<string>("Literál felvétele", owner.Literals, parsed.Value!, index);
    }

    public static ICommand Rename(UmlElement element, string newName)
        => new SetValueCommand<string?>("Átnevezés", element.Name, newName, v => element.Name = v);

    public static ICommand SetAbstract(UmlClassifier element, bool value)
        => new SetValueCommand<bool>("Absztrakt jelölés", element.IsAbstract, value, v => element.IsAbstract = v);

    public static ICommand SetMultiplicity(UmlAssociation association, bool firstEnd, string? value)
        => firstEnd
            ? new SetValueCommand<string?>("Multiplicitás", association.Multiplicity1, value, v => association.Multiplicity1 = v)
            : new SetValueCommand<string?>("Multiplicitás", association.Multiplicity2, value, v => association.Multiplicity2 = v);

    public static ICommand SetRole(UmlAssociation association, bool firstEnd, string? value)
    {
        var normalized = string.IsNullOrEmpty(value) ? null : value;
        return firstEnd
            ? new SetValueCommand<string?>("Szerepnév", association.Role1, normalized, v => association.Role1 = v)
            : new SetValueCommand<string?>("Szerepnév", association.Role2, normalized, v => association.Role2 = v);
    }

    public static ICommand SetNavigable(UmlAssociation association, bool firstEnd, bool navigable)
        => firstEnd
            ? new SetValueCommand<bool>("Navigálhatóság", association.Navigable1, navigable, v => association.Navigable1 = v)
            : new SetValueCommand<bool>("Navigálhatóság", association.Navigable2, navigable, v => association.Navigable2 = v);

    public static ICommand SetAggregation(UmlAssociation association, AggregationKind kind)
        => new SetValueCommand<AggregationKind>("Aggregáció", association.Aggregation, kind, v => association.Aggregation = v);
}
