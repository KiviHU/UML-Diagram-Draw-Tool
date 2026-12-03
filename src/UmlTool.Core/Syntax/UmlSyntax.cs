using System.Text;
using UmlTool.Core.Model;

namespace UmlTool.Core.Syntax;

/// <summary>A Core nem tartalmaz szöveget: a hibát kód jelzi, az App fordítja le.</summary>
public enum SyntaxError
{
    None,
    EmptyName,
    InvalidName,
    MissingClosingParenthesis,
    InvalidParameter,
    UnexpectedText,
    DuplicateName,
    InvalidMultiplicity,
}

public readonly record struct ParseResult<T>(T? Value, SyntaxError Error)
{
    public bool Ok => Error == SyntaxError.None;
}

public sealed record PropertySignature(
    Visibility Visibility, string Name, string? Type, string? Multiplicity, string? DefaultValue, bool IsStatic);

public sealed record OperationSignature(
    Visibility Visibility, string Name, IReadOnlyList<UmlParameter> Parameters, string? ReturnType,
    bool IsStatic, bool IsAbstract, string? ReturnMultiplicity = null);

/// <summary>
/// UML-szintaxis: "+ név: Típus [0..1] = érték" és "+ név(a: int, b): Típus".
/// A statikus tagot a "static ", az absztraktat az "abstract " előtag jelöli.
/// </summary>
public static class UmlSyntax
{
    private static readonly System.Text.RegularExpressions.Regex MultiplicityPattern =
        new(@"^(\d+|\*)(\.\.(\d+|\*))?$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Érvényes multiplicitás-e ("1", "0..1", "1..*", "*"); az alsó határ nem lehet nagyobb a felsőnél. Az üres szöveg érvényes (nincs megadva).</summary>
    public static bool IsValidMultiplicity(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var match = MultiplicityPattern.Match(text.Trim());
        if (!match.Success) return false;

        var parts = text.Trim().Split("..");
        if (parts.Length == 1) return true;
        if (parts[0] == "*") return false; // "*..3" értelmetlen
        if (parts[1] == "*") return true;
        return long.TryParse(parts[0], out var lower) && long.TryParse(parts[1], out var upper) && lower <= upper;
    }

    public static char VisibilityChar(Visibility v) => v switch
    {
        Visibility.Public => '+',
        Visibility.Private => '-',
        Visibility.Protected => '#',
        _ => '~',
    };

    /// <summary>
    /// Tulajdonság a "név: Típus [mult] = érték" szövegből. A <paramref name="type"/> és a <paramref name="multiplicity"/> a szerkesztő
    /// külön választóiból jön: ha meg van adva (nem üres), felülírja a szövegbe írtat. A multiplicitásnak érvényesnek kell lennie.
    /// </summary>
    public static ParseResult<PropertySignature> ParseProperty(string text, Visibility defaultVisibility = Visibility.Private,
        string? type = null, string? multiplicity = null)
    {
        var parsed = ParsePropertyText(text, defaultVisibility);
        if (!parsed.Ok) return parsed;

        var value = parsed.Value!;
        if (!string.IsNullOrWhiteSpace(type)) value = value with { Type = type.Trim() };
        if (!string.IsNullOrWhiteSpace(multiplicity)) value = value with { Multiplicity = multiplicity.Trim() };
        if (!IsValidMultiplicity(value.Multiplicity)) return Fail<PropertySignature>(SyntaxError.InvalidMultiplicity);
        return new(value, SyntaxError.None);
    }

    private static ParseResult<PropertySignature> ParsePropertyText(string text, Visibility defaultVisibility)
    {
        var (visibility, isStatic, _, rest) = ReadPrefix(text.Trim(), defaultVisibility);

        var name = ReadName(ref rest);
        if (name.Length == 0)
            return Fail<PropertySignature>(rest.Length == 0 ? SyntaxError.EmptyName : SyntaxError.InvalidName);

        string? type = null, multiplicity = null, defaultValue = null;
        rest = rest.TrimStart();

        if (rest.StartsWith(':'))
        {
            rest = rest[1..].TrimStart();
            var end = rest.IndexOfAny(new[] { '[', '=' });
            type = (end < 0 ? rest : rest[..end]).Trim();
            rest = end < 0 ? "" : rest[end..];
            if (type.Length == 0) type = null;
            else if (type.Any(char.IsWhiteSpace)) return Fail<PropertySignature>(SyntaxError.UnexpectedText);
        }

        rest = rest.TrimStart();
        if (rest.StartsWith('['))
        {
            var close = rest.IndexOf(']');
            if (close < 0) return Fail<PropertySignature>(SyntaxError.UnexpectedText);
            multiplicity = rest[1..close].Trim();
            rest = rest[(close + 1)..].TrimStart();
        }

        if (rest.StartsWith('='))
        {
            defaultValue = rest[1..].Trim();
            rest = "";
        }

        if (rest.Length > 0) return Fail<PropertySignature>(SyntaxError.UnexpectedText);
        return new(new PropertySignature(visibility, name, type, multiplicity, defaultValue, isStatic), SyntaxError.None);
    }

    /// <summary>
    /// Művelet a "név(a: int, b): Típus [mult]" szövegből; a <paramref name="returnType"/> és a <paramref name="returnMultiplicity"/>
    /// (ha nem üres) felülírja a szövegbe írtat. A "[...]" csak akkor multiplicitás, ha érvényes ("int[]" típus marad).
    /// </summary>
    public static ParseResult<OperationSignature> ParseOperation(string text, Visibility defaultVisibility = Visibility.Public,
        string? returnType = null, string? returnMultiplicity = null)
    {
        var parsed = ParseOperationText(text, defaultVisibility);
        if (!parsed.Ok) return parsed;

        var value = parsed.Value!;
        if (!string.IsNullOrWhiteSpace(returnType)) value = value with { ReturnType = returnType.Trim() };
        if (!string.IsNullOrWhiteSpace(returnMultiplicity)) value = value with { ReturnMultiplicity = returnMultiplicity.Trim() };
        if (!IsValidMultiplicity(value.ReturnMultiplicity)) return Fail<OperationSignature>(SyntaxError.InvalidMultiplicity);
        // Típus nélkül a multiplicitásnak nincs mire vonatkoznia: nem tároljuk.
        if (value.ReturnType is null) value = value with { ReturnMultiplicity = null };
        return new(value, SyntaxError.None);
    }

    private static ParseResult<OperationSignature> ParseOperationText(string text, Visibility defaultVisibility)
    {
        var (visibility, isStatic, isAbstract, rest) = ReadPrefix(text.Trim(), defaultVisibility);

        var name = ReadName(ref rest);
        if (name.Length == 0)
            return Fail<OperationSignature>(rest.Length == 0 ? SyntaxError.EmptyName : SyntaxError.InvalidName);

        rest = rest.TrimStart();
        // A puszta név (vagy "név: Típus") paraméter nélküli művelet: a zárójelet magunk tesszük utána.
        if (rest.Length == 0 || rest.StartsWith(':')) rest = "()" + rest;
        if (!rest.StartsWith('(')) return Fail<OperationSignature>(SyntaxError.MissingClosingParenthesis);

        var close = rest.IndexOf(')');
        if (close < 0) return Fail<OperationSignature>(SyntaxError.MissingClosingParenthesis);

        var parameters = new List<UmlParameter>();
        var inner = rest[1..close];
        if (inner.Trim().Length > 0)
        {
            foreach (var part in inner.Split(','))
            {
                var p = part.Trim();
                var colon = p.IndexOf(':');
                var pName = (colon < 0 ? p : p[..colon]).Trim();
                var pType = colon < 0 ? null : p[(colon + 1)..].Trim();
                if (!IsIdentifier(pName)) return Fail<OperationSignature>(SyntaxError.InvalidParameter);
                parameters.Add(new UmlParameter(pName, string.IsNullOrEmpty(pType) ? null : pType));
            }
        }

        rest = rest[(close + 1)..].Trim();
        string? returnType = null, returnMultiplicity = null;
        if (rest.StartsWith(':'))
        {
            returnType = rest[1..].Trim();
            var open = returnType.LastIndexOf('[');
            if (open >= 0 && returnType.EndsWith(']') && returnType[(open + 1)..^1].Trim() is { Length: > 0 } bracket
                && IsValidMultiplicity(bracket))
            {
                returnMultiplicity = bracket;
                returnType = returnType[..open].Trim();
            }
            if (returnType.Length == 0) returnType = null;
        }
        else if (rest.Length > 0)
        {
            return Fail<OperationSignature>(SyntaxError.UnexpectedText);
        }

        return new(new OperationSignature(visibility, name, parameters, returnType, isStatic, isAbstract, returnMultiplicity), SyntaxError.None);
    }

    public static string Format(PropertySignature p)
    {
        var sb = new StringBuilder();
        if (p.IsStatic) sb.Append("static ");
        sb.Append(VisibilityChar(p.Visibility)).Append(' ').Append(p.Name);
        if (p.Type is not null) sb.Append(": ").Append(p.Type);
        if (p.Multiplicity is not null) sb.Append(" [").Append(p.Multiplicity).Append(']');
        if (p.DefaultValue is not null) sb.Append(" = ").Append(p.DefaultValue);
        return sb.ToString();
    }

    public static string Format(OperationSignature o)
    {
        var sb = new StringBuilder();
        if (o.IsStatic) sb.Append("static ");
        if (o.IsAbstract) sb.Append("abstract ");
        sb.Append(VisibilityChar(o.Visibility)).Append(' ').Append(o.Name).Append('(');
        sb.Append(string.Join(", ", o.Parameters.Select(p => p.Type is null ? p.Name : p.Name + ": " + p.Type)));
        sb.Append(')');
        if (o.ReturnType is not null)
        {
            sb.Append(": ").Append(o.ReturnType);
            if (o.ReturnMultiplicity is not null) sb.Append(" [").Append(o.ReturnMultiplicity).Append(']');
        }
        return sb.ToString();
    }

    public static string Format(UmlProperty p) =>
        Format(new PropertySignature(p.Visibility, p.Name ?? "", p.Type, p.Multiplicity, p.DefaultValue, p.IsStatic));

    public static string Format(UmlOperation o) =>
        Format(new OperationSignature(o.Visibility, o.Name ?? "", o.Parameters, o.ReturnType, o.IsStatic, o.IsAbstract, o.ReturnMultiplicity));

    /// <summary>
    /// A tag kijelzett szövege: a statikus tagot az UML (és a Modelio) aláhúzással jelöli, ezért a "static" szó itt elmarad;
    /// az aláhúzást a megjelenítő adja. A <see cref="Format(UmlProperty)"/> a beírható, visszaolvasható alak.
    /// </summary>
    public static string Display(UmlProperty p) =>
        Format(new PropertySignature(p.Visibility, p.Name ?? "", p.Type, p.Multiplicity, p.DefaultValue, IsStatic: false));

    public static string Display(UmlOperation o) =>
        Format(new OperationSignature(o.Visibility, o.Name ?? "", o.Parameters, o.ReturnType, IsStatic: false, o.IsAbstract, o.ReturnMultiplicity));

    /// <summary>
    /// Enumerációs literál: egyetlen azonosító (betű, számjegy, aláhúzás; számjeggyel nem kezdődhet). Nincs benne láthatóság,
    /// típus vagy static, ezért a szerkesztő sem kínálja ezeket.
    /// </summary>
    public static ParseResult<string> ParseLiteral(string text)
    {
        var rest = text.Trim();
        if (rest.Length == 0) return Fail<string>(SyntaxError.EmptyName);
        if (!IsIdentifier(rest)) return Fail<string>(SyntaxError.InvalidName);
        return new(rest, SyntaxError.None);
    }

    /// <summary>
    /// A tulajdonság szerkeszthető törzse: "név [= érték]". A láthatóságot, a "static"-ot, a típust és a multiplicitást a
    /// szerkesztő külön választói adják; a <see cref="ParseProperty"/> visszaolvassa.
    /// </summary>
    public static string EditText(UmlProperty p) =>
        (p.Name ?? "") + (p.DefaultValue is null ? "" : " = " + p.DefaultValue);

    /// <summary>A művelet szerkeszthető törzse: "[abstract ]név(a: int)", láthatóság, "static" és visszatérési típus nélkül.</summary>
    public static string EditText(UmlOperation o) =>
        (o.IsAbstract ? "abstract " : "")
        + Format(new OperationSignature(o.Visibility, o.Name ?? "", o.Parameters, ReturnType: null, IsStatic: false, IsAbstract: false))[2..];

    private static (Visibility, bool, bool, string) ReadPrefix(string s, Visibility fallback)
    {
        var isStatic = false;
        var isAbstract = false;
        while (true)
        {
            if (s.StartsWith("static ", StringComparison.Ordinal)) { isStatic = true; s = s[7..].TrimStart(); }
            else if (s.StartsWith("abstract ", StringComparison.Ordinal)) { isAbstract = true; s = s[9..].TrimStart(); }
            else break;
        }

        var visibility = fallback;
        if (s.Length > 0)
        {
            Visibility? v = s[0] switch
            {
                '+' => Visibility.Public,
                '-' => Visibility.Private,
                '#' => Visibility.Protected,
                '~' => Visibility.Package,
                _ => null,
            };
            if (v is not null) { visibility = v.Value; s = s[1..].TrimStart(); }
        }
        return (visibility, isStatic, isAbstract, s);
    }

    private static string ReadName(ref string rest)
    {
        var i = 0;
        while (i < rest.Length && (char.IsLetterOrDigit(rest[i]) || rest[i] == '_')) i++;
        var name = rest[..i];
        rest = rest[i..];
        return name.Length > 0 && !char.IsDigit(name[0]) ? name : "";
    }

    private static bool IsIdentifier(string s) =>
        s.Length > 0 && !char.IsDigit(s[0]) && s.All(c => char.IsLetterOrDigit(c) || c == '_');

    private static ParseResult<T> Fail<T>(SyntaxError e) => new(default, e);
}
