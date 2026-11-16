namespace UmlTool.Core.Model;

/// <summary>
/// Elemazonosító. Az XMI-ből érkező elemek megtartják az eredeti xmi:id értéket,
/// így az export veszteségmentes. Az elemek egymásra mindig ElementId-val hivatkoznak.
/// </summary>
public readonly record struct ElementId(string Value)
{
    public static ElementId New() => new("_" + Guid.NewGuid().ToString("N"));
    public override string ToString() => Value;
}
