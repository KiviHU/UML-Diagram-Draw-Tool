namespace UmlTool.Core.Model;

public enum PseudostateKind
{
    Initial, Choice, Junction, Fork, Join, Terminate,
    ShallowHistory, DeepHistory, EntryPoint, ExitPoint,
}

/// <summary>
/// Az állapotgép gyökere. A tartalmát a régiók adják (OwnerId = az állapotgép). Az állapotgép-diagram azonosítója
/// megegyezik az állapotgépével (lásd <see cref="StateMachines.Of"/>), így egy üres diagramnak is van gazdája.
/// </summary>
public sealed class UmlStateMachine : UmlElement
{
    public UmlStateMachine(ElementId id) : base(id) { }
}

/// <summary>
/// Régió: állapotok és átmenetek tartalmazója. Az állapotgépnek és az összetett állapotnak van régiója;
/// több régió ortogonális (párhuzamos) összetett állapotot ad.
/// </summary>
public sealed class UmlRegion : UmlElement
{
    public UmlRegion(ElementId id) : base(id) { }
}

/// <summary>A régióban álló csúcspontok (állapot, kezdő/végső állapot, pszeudoállapot) közös őse.</summary>
public abstract class UmlVertex : UmlElement
{
    protected UmlVertex(ElementId id) : base(id) { }
}

/// <summary>Állapot belépési (entry), tevékenység (do) és kilépési (exit) viselkedéssel. Összetett, ha van régiója.</summary>
public class UmlState : UmlVertex
{
    public UmlState(ElementId id) : base(id) { }

    public string? Entry { get; set; }
    public string? DoActivity { get; set; }
    public string? Exit { get; set; }
}

/// <summary>Alállapotgépet hivatkozó állapot: a <see cref="SubmachineId"/> egy másik <see cref="UmlStateMachine"/>.</summary>
public sealed class UmlSubmachineState : UmlState
{
    public UmlSubmachineState(ElementId id) : base(id) { }

    public ElementId? SubmachineId { get; set; }
}

public sealed class UmlFinalState : UmlVertex
{
    public UmlFinalState(ElementId id) : base(id) { }
}

/// <summary>
/// Pszeudoállapot. A be- és kilépési pontok (EntryPoint, ExitPoint) tulajdonosa az összetett állapot,
/// amelynek a határán állnak; a többi régióban áll.
/// </summary>
public sealed class UmlPseudostate : UmlVertex
{
    public UmlPseudostate(ElementId id, PseudostateKind kind) : base(id) => Kind = kind;

    public PseudostateKind Kind { get; set; }

    public bool IsConnectionPoint => Kind is PseudostateKind.EntryPoint or PseudostateKind.ExitPoint;
}

/// <summary>Átmenet: eseményindító (trigger), őrfeltétel (guard) és hatás (effect), mindhárom szöveg.</summary>
public sealed class UmlTransition : UmlRelationship
{
    public UmlTransition(ElementId id, ElementId source, ElementId target) : base(id)
    {
        Source = source;
        Target = target;
    }

    public ElementId Source { get; }
    public ElementId Target { get; }
    public string? Trigger { get; set; }
    public string? Guard { get; set; }
    public string? Effect { get; set; }

    public override IEnumerable<ElementId> Ends => new[] { Source, Target };
}

/// <summary>Az állapotgép-fa lekérdezései: melyik régió, állapotgép vagy diagram tartozik egy elemhez.</summary>
public static class StateMachines
{
    /// <summary>Igaz, ha az elem az állapotgép tartalma (törléskor a tulajdonosával együtt megy).</summary>
    public static bool IsStateMachineElement(UmlElement element) =>
        element is UmlRegion or UmlVertex or UmlTransition;

    /// <summary>A diagramhoz tartozó állapotgép (azonos azonosítójú elem); null, ha nincs.</summary>
    public static UmlStateMachine? Of(UmlModel model, Diagram diagram) =>
        diagram.Kind == DiagramKind.StateMachine ? model.Find(diagram.Id) as UmlStateMachine : null;

    /// <summary>Az állapotgép, amelyben az elem (régió, állapot, átmenet…) a tulajdonosláncon át áll; null, ha nincs.</summary>
    public static UmlStateMachine? OwningMachine(UmlModel model, UmlElement element)
    {
        var current = element;
        for (var depth = 0; depth < 64 && current is not null; depth++)
        {
            if (current is UmlStateMachine machine) return machine;
            current = current.OwnerId is { } id ? model.Find(id) : null;
        }
        return null;
    }

    /// <summary>
    /// Igaz, ha az <paramref name="inner"/> állapotgép alállapotgépként beilleszthető a <paramref name="host"/>-ba:
    /// nem önmaga, és (közvetve sem) tartalmazza a gazdát, mert a körkörös beágyazásnak nincs értelme.
    /// </summary>
    public static bool CanEmbed(UmlModel model, ElementId host, ElementId inner)
    {
        if (host == inner) return false;
        var seen = new HashSet<ElementId>();
        var pending = new Stack<ElementId>();
        pending.Push(inner);
        while (pending.Count > 0)
        {
            var machine = pending.Pop();
            if (!seen.Add(machine)) continue;
            foreach (var sub in model.Elements.OfType<UmlSubmachineState>())
            {
                if (sub.SubmachineId is not { } referenced || OwningMachine(model, sub)?.Id != machine) continue;
                if (referenced == host) return false;
                pending.Push(referenced);
            }
        }
        return true;
    }

    public static IEnumerable<UmlRegion> RegionsOf(UmlModel model, ElementId owner) =>
        model.Elements.OfType<UmlRegion>().Where(r => r.OwnerId == owner);

    /// <summary>A csúcspontot tartalmazó régió. A be- és kilépési pontoké a tulajdonos állapot régiója.</summary>
    public static UmlRegion? RegionOfVertex(UmlModel model, UmlElement vertex)
    {
        var owner = vertex.OwnerId is { } id ? model.Find(id) : null;
        if (owner is UmlState state) return RegionOfVertex(model, state);
        return owner as UmlRegion;
    }

    /// <summary>A régiólánc a csúcspont régiójától a gyökér felé (a legbelső elöl).</summary>
    public static List<UmlRegion> RegionChain(UmlModel model, UmlElement vertex)
    {
        var chain = new List<UmlRegion>();
        var region = RegionOfVertex(model, vertex);
        while (region is not null && chain.Count < 64)
        {
            chain.Add(region);
            var owner = region.OwnerId is { } id ? model.Find(id) : null;
            region = owner is UmlState state ? RegionOfVertex(model, state) : null;
        }
        return chain;
    }

    /// <summary>
    /// Az átmenetet tartalmazó régió. Alapesetben a két vég legközelebbi közös régiója. Ha az egyik vég egy összetett
    /// állapot be- vagy kilépési pontja, a másik vég pedig az állapot belsejében áll, az átmenet az állapot belső
    /// régiójába tartozik (így írja a Modelio is). Az exportnál számoljuk, így a mozgatás (áthelyezés másik összetett
    /// állapotba) után sem kell az átmenetek tulajdonosát karbantartani.
    /// </summary>
    public static UmlRegion? ContainingRegion(UmlModel model, UmlTransition transition)
    {
        if (model.Find(transition.Source) is not { } source || model.Find(transition.Target) is not { } target) return null;
        var sourceChain = RegionChain(model, source);
        var targetChain = RegionChain(model, target);

        if (InnerRegionOfPoint(source, targetChain, model) is { } inner) return inner;
        if (InnerRegionOfPoint(target, sourceChain, model) is { } inner2) return inner2;

        return sourceChain.FirstOrDefault(targetChain.Contains);
    }

    /// <summary>Ha a pont az állapot be-/kilépési pontja és a másik végpont régiólánca az állapot egyik régióján át megy, az a régió.</summary>
    private static UmlRegion? InnerRegionOfPoint(UmlElement end, List<UmlRegion> otherChain, UmlModel model)
    {
        if (end is not UmlPseudostate { IsConnectionPoint: true, OwnerId: { } state }) return null;
        return otherChain.FirstOrDefault(region => region.OwnerId == state);
    }
}
