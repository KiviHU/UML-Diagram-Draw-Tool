namespace UmlTool.Core.Model;

public enum Visibility { Public, Private, Protected, Package }

public enum AggregationKind { None, Shared, Composite }

/// <summary>Elemek közötti kapcsolat. A végpontok ElementId-k, sosem objektumreferenciák.</summary>
public abstract class UmlRelationship : UmlElement
{
    protected UmlRelationship(ElementId id) : base(id) { }

    /// <summary>A kapcsolat által hivatkozott elemek (törléskor ezek alapján találjuk meg).</summary>
    public abstract IEnumerable<ElementId> Ends { get; }
}

public sealed class UmlPackage : UmlElement
{
    public UmlPackage(ElementId id) : base(id) { }
}

public sealed class UmlProperty : UmlElement
{
    public UmlProperty(ElementId id) : base(id) { }

    public Visibility Visibility { get; set; } = Visibility.Private;
    public string? Type { get; set; }
    public string? Multiplicity { get; set; }
    public string? DefaultValue { get; set; }
    public bool IsStatic { get; set; }
}

public sealed class UmlParameter
{
    public UmlParameter(string name, string? type)
    {
        Name = name;
        Type = type;
    }

    public string Name { get; }
    public string? Type { get; }
}

public sealed class UmlOperation : UmlElement
{
    public UmlOperation(ElementId id) : base(id) { }

    public Visibility Visibility { get; set; } = Visibility.Public;
    public string? ReturnType { get; set; }

    /// <summary>A visszatérési érték multiplicitása (pl. "*" vagy "0..1", ha a művelet tömböt/listát ad); típus nélkül értelmetlen.</summary>
    public string? ReturnMultiplicity { get; set; }
    public List<UmlParameter> Parameters { get; } = new();
    public bool IsStatic { get; set; }
    public bool IsAbstract { get; set; }
}

/// <summary>Osztály és interfész közös őse: tulajdonságok és műveletek sorrendben.</summary>
public abstract class UmlClassifier : UmlElement
{
    protected UmlClassifier(ElementId id) : base(id) { }

    public bool IsAbstract { get; set; }
    public List<UmlProperty> Properties { get; } = new();
    public List<UmlOperation> Operations { get; } = new();
}

public sealed class UmlClass : UmlClassifier
{
    public UmlClass(ElementId id) : base(id) { }
}

public sealed class UmlInterface : UmlClassifier
{
    public UmlInterface(ElementId id) : base(id) { }
}

public sealed class UmlEnumeration : UmlElement
{
    public UmlEnumeration(ElementId id) : base(id) { }

    public List<string> Literals { get; } = new();
}

public sealed class UmlAssociation : UmlRelationship
{
    public UmlAssociation(ElementId id, ElementId end1, ElementId end2) : base(id)
    {
        End1 = end1;
        End2 = end2;
    }

    public ElementId End1 { get; }
    public ElementId End2 { get; }
    public string? Role1 { get; set; }
    public string? Role2 { get; set; }
    public string? Multiplicity1 { get; set; }
    public string? Multiplicity2 { get; set; }
    /// <summary>Az aggregáció rombusza az End1 oldalán áll.</summary>
    public AggregationKind Aggregation { get; set; }

    /// <summary>
    /// Az End1 felé navigálható-e a kapcsolat (az End1 típusú vég az End2 osztály attribútuma). Az új kapcsolat mindkét
    /// irányban navigálható; ha csak az egyik vég az, a jelölés nyílhegy a navigálható végen.
    /// </summary>
    public bool Navigable1 { get; set; } = true;

    /// <summary>Az End2 felé navigálható-e a kapcsolat.</summary>
    public bool Navigable2 { get; set; } = true;

    public override IEnumerable<ElementId> Ends => new[] { End1, End2 };
}

public sealed class UmlGeneralization : UmlRelationship
{
    public UmlGeneralization(ElementId id, ElementId specific, ElementId general) : base(id)
    {
        Specific = specific;
        General = general;
    }

    public ElementId Specific { get; }
    public ElementId General { get; }

    public override IEnumerable<ElementId> Ends => new[] { Specific, General };
}

/// <summary>
/// Interfész megvalósítása (interface realization): az osztály (Client) teljesíti az interfész (Supplier) szerződését. A diagramon
/// szaggatott vonal üres háromszöggel az interfész végén.
/// </summary>
public sealed class UmlRealization : UmlRelationship
{
    public UmlRealization(ElementId id, ElementId client, ElementId supplier) : base(id)
    {
        Client = client;
        Supplier = supplier;
    }

    /// <summary>A megvalósító osztály.</summary>
    public ElementId Client { get; }

    /// <summary>A megvalósított interfész.</summary>
    public ElementId Supplier { get; }

    public override IEnumerable<ElementId> Ends => new[] { Client, Supplier };
}

public sealed class UmlDependency : UmlRelationship
{
    public UmlDependency(ElementId id, ElementId client, ElementId supplier) : base(id)
    {
        Client = client;
        Supplier = supplier;
    }

    public ElementId Client { get; }
    public ElementId Supplier { get; }

    public override IEnumerable<ElementId> Ends => new[] { Client, Supplier };
}
