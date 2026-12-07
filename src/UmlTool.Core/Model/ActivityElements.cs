namespace UmlTool.Core.Model;

/// <summary>Az aktivitásdiagram csomópontfajtái (a tárgy EA05 anyaga szerint).</summary>
public enum ActivityNodeKind
{
    /// <summary>Akció (aktivitás-lépés).</summary>
    Action,
    /// <summary>Hívás aktivitás: egy másik aktivitásra hivatkozik (hierarchikus dekompozíció).</summary>
    CallActivity,
    /// <summary>Kezdő csomópont: a folyamat kezdete, nincs bejövő éle.</summary>
    Initial,
    /// <summary>Végső csomópont: a teljes folyamat befejezése.</summary>
    ActivityFinal,
    /// <summary>Folyam vége: csak az adott ágat fejezi be, a teljes folyamatot nem.</summary>
    FlowFinal,
    /// <summary>Döntés: legfeljebb egy kimenő él aktiválódik (őrfeltétel szerint).</summary>
    Decision,
    /// <summary>Összevonás: több ágat fog össze.</summary>
    Merge,
    /// <summary>Elágazás (fork): párhuzamos ágak indulnak.</summary>
    Fork,
    /// <summary>Egyesítés (join): megvárja a párhuzamos ágakat.</summary>
    Join,
    /// <summary>Objektumcsomópont (adat, nem vezérlés); a Text a típusa.</summary>
    Object,
    /// <summary>Esemény fogadása akció; a Text az esemény.</summary>
    AcceptEvent,
    /// <summary>Esemény (jelzés) küldése akció; a Text a jelzés.</summary>
    SendSignal,
    /// <summary>Időesemény fogadása akció; a Text az időkifejezés (például "5 perc").</summary>
    AcceptTimeEvent,
    /// <summary>Adattároló («datastore»): tartósan megőrzött adatok.</summary>
    DataStore,
    /// <summary>Központi puffer («centralBuffer»): több forrás és cél közötti átmeneti tároló.</summary>
    CentralBuffer,
    /// <summary>Aktivitásparaméter: az aktivitás bemenő vagy kimenő adata.</summary>
    ActivityParameter,
    /// <summary>Bemeneti pin az akció szélén.</summary>
    InputPin,
    /// <summary>Kimeneti pin az akció szélén.</summary>
    OutputPin,
    /// <summary>Értékpin: állandó bemenő érték; a Text az érték.</summary>
    ValuePin,
    /// <summary>Bemeneti expansion csomópont: a gyűjtemény elemenként kerül feldolgozásra.</summary>
    ExpansionInput,
    /// <summary>Kimeneti expansion csomópont: az elemenkénti eredmények gyűjteménye.</summary>
    ExpansionOutput,
}

/// <summary>
/// Az aktivitás gyökere. A tartalmát a csomópontok, élek és partíciók adják (OwnerId = az aktivitás). Az aktivitásdiagram
/// azonosítója megegyezik az aktivitásáéval (lásd <see cref="Activities.Of"/>), így egy üres diagramnak is van gazdája.
/// </summary>
public sealed class UmlActivity : UmlElement
{
    public UmlActivity(ElementId id) : base(id) { }
}

/// <summary>Az aktivitásdiagram csomópontja; a viselkedést a <see cref="Kind"/> adja.</summary>
public sealed class UmlActivityNode : UmlElement
{
    public UmlActivityNode(ElementId id, ActivityNodeKind kind) : base(id) => Kind = kind;

    public ActivityNodeKind Kind { get; set; }

    /// <summary>Az esemény, jelzés, időkifejezés vagy objektumtípus szövege (a fajtától függően).</summary>
    public string? Text { get; set; }

    /// <summary>Hívás aktivitásnál a hívott aktivitás.</summary>
    public ElementId? CalledActivityId { get; set; }

    /// <summary>A partíció (sáv), amelyben a csomópont áll.</summary>
    public ElementId? PartitionId { get; set; }

    public bool IsFinal => Kind is ActivityNodeKind.ActivityFinal or ActivityNodeKind.FlowFinal;
    public bool IsAction => Kind is ActivityNodeKind.Action or ActivityNodeKind.CallActivity
        or ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal or ActivityNodeKind.AcceptTimeEvent;
    /// <summary>Az akció szélére tapadó kis csomópont (pin vagy expansion csomópont).</summary>
    public bool IsPin => Kind is ActivityNodeKind.InputPin or ActivityNodeKind.OutputPin or ActivityNodeKind.ValuePin
        or ActivityNodeKind.ExpansionInput or ActivityNodeKind.ExpansionOutput;
    /// <summary>Adatot hordozó csomópont: a hozzá futó él objektumfolyam.</summary>
    public bool IsData => IsPin || Kind is ActivityNodeKind.Object or ActivityNodeKind.DataStore
        or ActivityNodeKind.CentralBuffer or ActivityNodeKind.ActivityParameter;
    public bool IsControl => Kind is ActivityNodeKind.Initial or ActivityNodeKind.ActivityFinal or ActivityNodeKind.FlowFinal
        or ActivityNodeKind.Decision or ActivityNodeKind.Merge or ActivityNodeKind.Fork or ActivityNodeKind.Join;
}

/// <summary>Partíció (swimlane): a felelősség szerinti sáv, például egy szereplő vagy rendszer.</summary>
public sealed class UmlPartition : UmlElement
{
    public UmlPartition(ElementId id) : base(id) { }
}

/// <summary>
/// Megszakítható régió (interruptible activity region): szaggatott keret az aktivitás egy része körül. Ha a
/// <see cref="UmlActivityEdge.IsInterrupting"/> élen a vezérlés elhagyja, a régióban futó összes tevékenység megszakad.
/// A régióhoz tartozást a csomópontok helye adja (a középpontjuk a kereten belül van).
/// </summary>
public sealed class UmlInterruptibleRegion : UmlElement
{
    public UmlInterruptibleRegion(ElementId id) : base(id) { }
}

/// <summary>Vezérlési vagy objektumfolyam két csomópont között, opcionális őrfeltétellel és súllyal.</summary>
public sealed class UmlActivityEdge : UmlRelationship
{
    public UmlActivityEdge(ElementId id, ElementId source, ElementId target) : base(id)
    {
        Source = source;
        Target = target;
    }

    public ElementId Source { get; }
    public ElementId Target { get; }

    /// <summary>Őrfeltétel: csak akkor lehet az él aktív, ha igaz.</summary>
    public string? Guard { get; set; }

    /// <summary>Az objektumfolyam súlya (hány objektum halad át egyszerre).</summary>
    public string? Weight { get; set; }

    /// <summary>Objektumfolyam (adatátadás) igaz; vezérlési folyam hamis.</summary>
    public bool IsObjectFlow { get; set; }

    /// <summary>
    /// Megszakító él (villám jelzéssel): a régióból kilépve megszakítja a régióban folyó tevékenységeket. A forrása a régióban
    /// álló csomópont vagy maga a régió.
    /// </summary>
    public bool IsInterrupting { get; set; }

    /// <summary>Kivételkezelő él: a forrás akcióban fellépő kivételt a cél akció kezeli.</summary>
    public bool IsExceptionHandler { get; set; }

    public override IEnumerable<ElementId> Ends => new[] { Source, Target };
}

/// <summary>Az aktivitásmodell lekérdezései: melyik aktivitás, melyik élek tartoznak egy csomóponthoz.</summary>
public static class Activities
{
    public static bool IsActivityElement(UmlElement element) =>
        element is UmlActivityNode or UmlActivityEdge or UmlPartition or UmlInterruptibleRegion;

    /// <summary>A diagramhoz tartozó aktivitás (azonos azonosítójú elem); null, ha nincs.</summary>
    public static UmlActivity? Of(UmlModel model, Diagram diagram) =>
        diagram.Kind == DiagramKind.Activity ? model.Find(diagram.Id) as UmlActivity : null;

    /// <summary>Az aktivitás, amelynek az elem a tulajdonosláncon át a tartalma; null, ha nincs.</summary>
    public static UmlActivity? OwningActivity(UmlModel model, UmlElement element)
    {
        var current = element;
        for (var depth = 0; depth < 64 && current is not null; depth++)
        {
            if (current is UmlActivity activity) return activity;
            current = current.OwnerId is { } id ? model.Find(id) : null;
        }
        return null;
    }

    public static IEnumerable<UmlActivityEdge> Incoming(UmlModel model, ElementId node) =>
        model.Elements.OfType<UmlActivityEdge>().Where(e => e.Target == node);

    public static IEnumerable<UmlActivityEdge> Outgoing(UmlModel model, ElementId node) =>
        model.Elements.OfType<UmlActivityEdge>().Where(e => e.Source == node);

    public static IEnumerable<UmlPartition> PartitionsOf(UmlModel model, ElementId activity) =>
        model.Elements.OfType<UmlPartition>().Where(p => p.OwnerId == activity);
}
