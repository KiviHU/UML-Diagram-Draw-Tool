namespace UmlTool.Core.Model;

/// <summary>A szereplő szerepe: a tárgy EA06 anyaga szerint elsődleges (primary) vagy másodlagos (secondary), sztereotípiával jelölve.</summary>
public enum ActorRole { None, Primary, Secondary }

/// <summary>
/// Szereplő (aktor): egy szerepkör (ember, gép, folyamat), amely a rendszerrel kapcsolatba lép. A sztereotípia (elsődleges vagy
/// másodlagos) a <see cref="Role"/>-ban áll.
/// </summary>
public sealed class UmlActor : UmlElement
{
    public UmlActor(ElementId id) : base(id) { }

    public ActorRole Role { get; set; }
}

/// <summary>
/// Használati eset: a rendszer egy funkciója. A <see cref="SubjectId"/> a rendszerhatár, amelyen belül áll (opcionális). A
/// kiterjesztési pontok neve az extend kapcsolat célja lehet (lásd <see cref="UmlExtend.ExtensionPoint"/>).
/// </summary>
public sealed class UmlUseCase : UmlElement
{
    public UmlUseCase(ElementId id) : base(id) { }

    /// <summary>A rendszerhatár (<see cref="UmlSubject"/>), amelyben a használati eset áll; null, ha nincs rendszerhatár körülötte.</summary>
    public ElementId? SubjectId { get; set; }

    public List<string> ExtensionPoints { get; } = new();
}

/// <summary>
/// Rendszerhatár (subject): a vizsgált rendszer kerete, amely a használati eseteket tartalmazza. A Modelio ezt nem támogatja,
/// nálunk kötelező elem.
/// </summary>
public sealed class UmlSubject : UmlElement
{
    public UmlSubject(ElementId id) : base(id) { }
}

/// <summary>
/// Tartalmazás («include»): a <see cref="Including"/> használati eset mindig tartalmazza az <see cref="Included"/> részfunkciót.
/// A nyíl a tartalmazótól a tartalmazott felé mutat; a tartalmazó asszociációi a tartalmazottra is vonatkoznak.
/// </summary>
public sealed class UmlInclude : UmlRelationship
{
    public UmlInclude(ElementId id, ElementId including, ElementId included) : base(id)
    {
        Including = including;
        Included = included;
    }

    public ElementId Including { get; }
    public ElementId Included { get; }

    public override IEnumerable<ElementId> Ends => new[] { Including, Included };
}

/// <summary>
/// Kiterjesztés («extend»): az <see cref="Extension"/> használati eset bizonyos feltétellel kiegészíti a <see cref="Base"/>
/// használati esetet. A nyíl a kiterjesztéstől az alap felé mutat. Az <see cref="ExtensionPoint"/> az alap egy megnevezett
/// kiterjesztési pontja, ahol a kiegészítés bekapcsolódik; a <see cref="Condition"/> a feltétel.
/// </summary>
public sealed class UmlExtend : UmlRelationship
{
    public UmlExtend(ElementId id, ElementId extension, ElementId @base) : base(id)
    {
        Extension = extension;
        Base = @base;
    }

    public ElementId Extension { get; }
    public ElementId Base { get; }

    public string? ExtensionPoint { get; set; }
    public string? Condition { get; set; }

    public override IEnumerable<ElementId> Ends => new[] { Extension, Base };
}

/// <summary>A használati eset modell lekérdezései.</summary>
public static class UseCases
{
    /// <summary>Az asszociáció végein alapértelmezetten érvényes multiplicitás (a tárgy szerint 1..1, ha nincs megadva).</summary>
    public const string DefaultMultiplicity = "1..1";

    public static bool IsUseCaseElement(UmlElement element) =>
        element is UmlActor or UmlUseCase or UmlSubject or UmlInclude or UmlExtend;

    /// <summary>A rendszerhatárban álló használati esetek.</summary>
    public static IEnumerable<UmlUseCase> MembersOf(UmlModel model, ElementId subject) =>
        model.Elements.OfType<UmlUseCase>().Where(u => u.SubjectId == subject);

    /// <summary>Az elem összes kapcsolata (asszociáció, általánosítás, include, extend), bármelyik végén.</summary>
    public static IEnumerable<UmlRelationship> RelationshipsOf(UmlModel model, ElementId element) =>
        model.Elements.OfType<UmlRelationship>().Where(r => r is UmlAssociation or UmlGeneralization or UmlInclude or UmlExtend
                                                           && r.Ends.Contains(element));

    /// <summary>
    /// A használati eset által (közvetve is) tartalmazott részfunkciók az include láncán át. A körkörös tartalmazás nem végtelen
    /// ciklus: minden eset legfeljebb egyszer szerepel (és a ciklus tagjai önmagukat is tartalmazzák).
    /// </summary>
    public static HashSet<ElementId> IncludedBy(UmlModel model, ElementId useCase)
    {
        var result = new HashSet<ElementId>();
        var stack = new Stack<ElementId>();
        stack.Push(useCase);
        var includes = model.Elements.OfType<UmlInclude>().ToList();

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            foreach (var include in includes.Where(i => i.Including == current))
                if (result.Add(include.Included)) stack.Push(include.Included);
        }
        return result;
    }
}
