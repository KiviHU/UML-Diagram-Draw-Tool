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
        Visibility defaultVisibility = Visibility.Private, bool isStatic = false)
    {
        var parsed = UmlSyntax.ParseProperty(text, defaultVisibility);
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
        Visibility defaultVisibility = Visibility.Public, bool isStatic = false)
    {
        var parsed = UmlSyntax.ParseOperation(text, defaultVisibility);
        if (!parsed.Ok) return null;

        var s = parsed.Value!;
        var operation = new UmlOperation(ElementId.New())
        {
            Name = s.Name, Visibility = s.Visibility, ReturnType = s.ReturnType,
            IsStatic = s.IsStatic || isStatic, IsAbstract = s.IsAbstract, OwnerId = owner.Id,
        };
        operation.Parameters.AddRange(s.Parameters);
        return new InsertItemCommand<UmlOperation>("Művelet felvétele", owner.Operations, operation, index);
    }

    /// <summary>
    /// Meglévő tulajdonság átírása a "név: Típus [1..*] = érték" szövegből. A láthatóságot a <paramref name="visibility"/> adja,
    /// kivéve ha a szöveg maga is jelzi (+, -, #, ~); a tag statikus, ha a jelölőnégyzet be van pipálva vagy a szöveg "static"-kal
    /// kezdődik. Hibás szövegnél null. Egyetlen visszavonási lépés, az elem azonosítója nem változik.
    /// </summary>
    public static ICommand? EditProperty(UmlProperty property, string text, Visibility visibility, bool isStatic)
    {
        var parsed = UmlSyntax.ParseProperty(text, visibility);
        if (!parsed.Ok) return null;

        var s = parsed.Value!;
        var before = (property.Name, property.Visibility, property.Type, property.Multiplicity, property.DefaultValue, property.IsStatic);
        var after = (s.Name, s.Visibility, s.Type, s.Multiplicity, s.DefaultValue, IsStatic: s.IsStatic || isStatic);
        void Apply((string? Name, Visibility Visibility, string? Type, string? Multiplicity, string? DefaultValue, bool IsStatic) v)
        {
            property.Name = v.Name;
            property.Visibility = v.Visibility;
            property.Type = v.Type;
            property.Multiplicity = v.Multiplicity;
            property.DefaultValue = v.DefaultValue;
            property.IsStatic = v.IsStatic;
        }
        return new MemberEditCommand("Tulajdonság szerkesztése", () => Apply(after), () => Apply(before));
    }

    /// <summary>A <see cref="EditProperty"/> párja a műveletekhez: "név(a: int): Típus", a paraméterlistát is átírja.</summary>
    public static ICommand? EditOperation(UmlOperation operation, string text, Visibility visibility, bool isStatic)
    {
        var parsed = UmlSyntax.ParseOperation(text, visibility);
        if (!parsed.Ok) return null;

        var s = parsed.Value!;
        var oldParameters = operation.Parameters.ToList();
        var before = (operation.Name, operation.Visibility, operation.ReturnType, operation.IsStatic, operation.IsAbstract);
        var after = (s.Name, s.Visibility, s.ReturnType, IsStatic: s.IsStatic || isStatic, s.IsAbstract);
        void Apply((string? Name, Visibility Visibility, string? ReturnType, bool IsStatic, bool IsAbstract) v,
            IReadOnlyList<UmlParameter> parameters)
        {
            operation.Name = v.Name;
            operation.Visibility = v.Visibility;
            operation.ReturnType = v.ReturnType;
            operation.IsStatic = v.IsStatic;
            operation.IsAbstract = v.IsAbstract;
            operation.Parameters.Clear();
            operation.Parameters.AddRange(parameters);
        }
        return new MemberEditCommand("Művelet szerkesztése", () => Apply(after, s.Parameters), () => Apply(before, oldParameters));
    }

    private sealed class MemberEditCommand : ICommand
    {
        private readonly Action _apply;
        private readonly Action _revert;

        public MemberEditCommand(string name, Action apply, Action revert)
        {
            Name = name;
            _apply = apply;
            _revert = revert;
        }

        public string Name { get; }
        public void Execute() => _apply();
        public void Undo() => _revert();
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
