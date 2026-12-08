namespace UmlTool.Core.Model;

/// <summary>Az üzenet fajtája (a tárgy EA03 anyaga szerint).</summary>
public enum MessageKind
{
    /// <summary>Szinkron hívás: a hívó megvárja a választ; a fogadó életvonalán futási specifikáció (aktivációs sáv) indul.</summary>
    Sync,
    /// <summary>Aszinkron hívás vagy jelzés: nincs válaszüzenet, a hívó nem vár.</summary>
    Async,
    /// <summary>Válaszüzenet (szaggatott vonal): lezárja a megfelelő szinkron hívást.</summary>
    Reply,
    /// <summary>Létrehozási üzenet («create», konstruktor): a célélet vonala innen kezdődik.</summary>
    Create,
    /// <summary>Megszüntetési üzenet («destroy», destruktor): a célélet vonala itt véget ér (X jel).</summary>
    Destroy,
}

/// <summary>A kombinált fragmens operátora. A tárgy az alt, opt, loop és par operátorokat tanítja; a többi nem szükséges.</summary>
public enum InteractionOperator
{
    /// <summary>Alternatív ág: if – else if – else; az operandusok őrfeltétele kizárja egymást.</summary>
    Alt,
    /// <summary>Opcionális rész: else ág nélküli if.</summary>
    Opt,
    /// <summary>Ciklus: feltétel szerinti elöltesztelős ismétlés.</summary>
    Loop,
    /// <summary>Párhuzamos részek: az operandusok egyidejűleg futnak.</summary>
    Par,
}

/// <summary>
/// A szekvenciadiagram gyökere (az UML Interaction). A diagram azonosítója megegyezik az interakcióéval (lásd
/// <see cref="Sequences.Of"/>), így egy üres diagramnak is van gazdája. Az életvonalak, az üzenetek és a fragmensek a
/// tulajdonosláncukon át tartoznak hozzá.
/// </summary>
public sealed class UmlInteraction : UmlElement
{
    public UmlInteraction(ElementId id) : base(id) { }
}

/// <summary>
/// Életvonal: egy résztvevő példánya vagy egy aktor. A felirata "név : típus"; a név és a típus is elhagyható (névtelen példány).
/// </summary>
public sealed class UmlLifeline : UmlElement
{
    public UmlLifeline(ElementId id) : base(id) { }

    /// <summary>A típus neve (például az osztálydiagram egy osztálya); a felirat a kettőspont utáni része.</summary>
    public string? TypeName { get; set; }

    /// <summary>Az osztálydiagram azon osztálya, amelyet az életvonal képvisel (opcionális; a hivatkozás nem kötelező).</summary>
    public ElementId? RepresentsId { get; set; }

    /// <summary>Aktor (emberalak): az életvonal feje egy ember, nem téglalap.</summary>
    public bool IsActor { get; set; }
}

/// <summary>
/// Üzenet két életvonal között (visszahurkolhat önmagára: belső hívás). A tulajdonosa az interakció, vagy a kombinált fragmens
/// operandusa, amelyben áll. Az <see cref="Order"/> adja az időrendet: a kisebb korábbi (fentebb áll a diagramon).
/// </summary>
public sealed class UmlMessage : UmlRelationship
{
    public UmlMessage(ElementId id, ElementId source, ElementId target, MessageKind kind = MessageKind.Sync) : base(id)
    {
        Source = source;
        Target = target;
        Kind = kind;
    }

    public ElementId Source { get; }
    public ElementId Target { get; }
    public MessageKind Kind { get; set; }

    /// <summary>
    /// Az idősorrend az interakción belül. Nem kell sűrűnek lennie: egy beszúrt üzenet a két szomszédja közti értéket kapja,
    /// így beszúráskor és törléskor más üzenet sorszáma nem változik (a visszavonás egyetlen elemre korlátozódik).
    /// </summary>
    public double Order { get; set; }

    /// <summary>A hívás által nyitott futási specifikáció alsó végének kézi eltolása a magától adódó helyhez képest.</summary>
    public float BarOffset { get; set; }

    /// <summary>A hívás válasza a futási sáv aljához van rögzítve: együtt mozognak.</summary>
    public bool ReplyPinned { get; set; }

    public override IEnumerable<ElementId> Ends => new[] { Source, Target };
}

/// <summary>
/// Kombinált fragmens: operátor (alt, opt, loop, par) és operandusok. A tartalmát az operandusok adják; a kerete a
/// bennük álló üzenetek időtartományára és életvonalaira illeszkedik (a diagramon ez a jelölésből adódik).
/// </summary>
public sealed class UmlCombinedFragment : UmlElement
{
    public UmlCombinedFragment(ElementId id, InteractionOperator op) : base(id) => Operator = op;

    public InteractionOperator Operator { get; set; }

    /// <summary>
    /// Az üres keret helye az időrendben (az üzenetek sorszámával összevethető). Üzenetet tartalmazó keretnél nem számít;
    /// null: a végére kerül.
    /// </summary>
    public double? EmptyOrder { get; set; }
}

/// <summary>A kombinált fragmens egy része: őrfeltétel ("[feltétel]") és a tartalma. A sorrendet a <see cref="Position"/> adja.</summary>
public sealed class UmlOperand : UmlElement
{
    public UmlOperand(ElementId id) : base(id) { }

    /// <summary>Az őrfeltétel szövege szögletes zárójel nélkül; üres, ha nincs. Az alt utolsó ága gyakran "else".</summary>
    public string? Guard { get; set; }

    /// <summary>Az operandus sorszáma a fragmensen belül (fentről lefelé, illetve par esetén egymás alatt).</summary>
    public int Position { get; set; }
}

/// <summary>Egy futási specifikáció (aktivációs sáv): az életvonal és az időtartomány (az üzenetek <see cref="UmlMessage.Order"/>-e).</summary>
public readonly record struct Activation(ElementId Lifeline, double Start, double End, ElementId StartMessage, ElementId? EndMessage);

/// <summary>Az életvonal élettartama: mikor jön létre (create üzenet) és mikor szűnik meg (destroy üzenet); null = a diagram teljes ideje.</summary>
public readonly record struct LifelineSpan(double? CreatedAt, double? DestroyedAt);

/// <summary>A szekvencia-modell lekérdezései: melyik interakció, az üzenetek időrendben, a fragmensek tartalma, aktivációk, élettartam.</summary>
public static class Sequences
{
    public static bool IsSequenceElement(UmlElement element) =>
        element is UmlInteraction or UmlLifeline or UmlMessage or UmlCombinedFragment or UmlOperand;

    /// <summary>A diagramhoz tartozó interakció (azonos azonosítójú elem); null, ha nincs.</summary>
    public static UmlInteraction? Of(UmlModel model, Diagram diagram) =>
        diagram.Kind == DiagramKind.Sequence ? model.Find(diagram.Id) as UmlInteraction : null;

    /// <summary>Az interakció, amelynek az elem a tulajdonosláncon át a tartalma; null, ha nincs.</summary>
    public static UmlInteraction? OwningInteraction(UmlModel model, UmlElement element)
    {
        var current = element;
        for (var depth = 0; depth < 64 && current is not null; depth++)
        {
            if (current is UmlInteraction interaction) return interaction;
            current = current.OwnerId is { } id ? model.Find(id) : null;
        }
        return null;
    }

    public static IEnumerable<UmlLifeline> Lifelines(UmlModel model, ElementId interaction) =>
        model.Elements.OfType<UmlLifeline>().Where(l => l.OwnerId == interaction);

    /// <summary>Az interakció összes üzenete időrendben (a fragmensekben állók is).</summary>
    public static List<UmlMessage> Messages(UmlModel model, ElementId interaction) =>
        model.Elements.OfType<UmlMessage>()
            .Where(m => OwningInteraction(model, m)?.Id == interaction)
            .OrderBy(m => m.Order)
            .ToList();

    /// <summary>A fragmens operandusai sorrendben.</summary>
    public static List<UmlOperand> Operands(UmlModel model, ElementId fragment) =>
        model.Elements.OfType<UmlOperand>().Where(o => o.OwnerId == fragment).OrderBy(o => o.Position).ToList();

    /// <summary>A tárolóban (interakció vagy operandus) közvetlenül álló üzenetek és fragmensek.</summary>
    public static IEnumerable<UmlElement> ChildrenOf(UmlModel model, ElementId container) =>
        model.Elements.Where(e => e.OwnerId == container && e is UmlMessage or UmlCombinedFragment);

    /// <summary>
    /// A tároló gyermekei időrendben: az üzenetek a sorszámukkal, a fragmensek a bennük álló legkorábbi üzenet sorszámával
    /// rendeződnek (az üres fragmens a végére kerül). Az XMI-export és a rajzolás is ebben a sorrendben járja be a szerkezetet.
    /// </summary>
    public static List<UmlElement> OrderedChildren(UmlModel model, ElementId container)
    {
        var keyed = new List<(double Key, UmlElement Element)>();
        foreach (var child in ChildrenOf(model, container))
        {
            if (child is UmlMessage message)
            {
                keyed.Add((message.Order, message));
                continue;
            }
            var orders = MessagesWithin(model, child).Select(m => m.Order).ToList();
            keyed.Add((orders.Count == 0 ? (child as UmlCombinedFragment)?.EmptyOrder ?? double.MaxValue : orders.Min(), child));
        }
        return keyed.OrderBy(k => k.Key).Select(k => k.Element).ToList();
    }

    /// <summary>Az elem és minden leszármazottja (operandusok, fragmensek, üzenetek) a tulajdonosláncon át.</summary>
    public static IEnumerable<UmlMessage> MessagesWithin(UmlModel model, UmlElement root)
    {
        var all = model.Elements.OfType<UmlMessage>().ToList();
        return all.Where(m => IsWithin(model, m, root.Id));
    }

    private static bool IsWithin(UmlModel model, UmlElement element, ElementId ancestor)
    {
        var current = element;
        for (var depth = 0; depth < 64 && current is not null; depth++)
        {
            if (current.Id == ancestor) return true;
            current = current.OwnerId is { } id ? model.Find(id) : null;
        }
        return false;
    }

    /// <summary>
    /// A fragmens időtartománya: a benne álló (beágyazottakat is beleértve) üzenetek legkisebb és legnagyobb sorszáma.
    /// Null, ha a fragmens üres.
    /// </summary>
    public static (double First, double Last)? Extent(UmlModel model, UmlElement element)
    {
        if (element is UmlMessage message) return (message.Order, message.Order);

        var orders = MessagesWithin(model, element).Select(m => m.Order).ToList();
        return orders.Count == 0 ? null : (orders.Min(), orders.Max());
    }

    /// <summary>
    /// Olyan sorszám, amely közvetlenül az <paramref name="after"/> üzenet után áll, a rákövetkező üzenet előtt. Null
    /// <paramref name="after"/>: az interakció elejére (az első üzenet elé). Az interakció végére a <see cref="NextOrder"/> ad.
    /// </summary>
    public static double OrderAfter(UmlModel model, ElementId interaction, ElementId? after)
    {
        var messages = Messages(model, interaction);
        if (after is null) return messages.Count == 0 ? 1 : messages[0].Order - 1;

        var index = messages.FindIndex(m => m.Id == after);
        if (index < 0) return NextOrder(model, interaction);
        return index == messages.Count - 1 ? messages[index].Order + 1 : (messages[index].Order + messages[index + 1].Order) / 2.0;
    }

    /// <summary>A következő, az eddigieknél nagyobb sorszám (az interakció végére).</summary>
    public static double NextOrder(UmlModel model, ElementId interaction)
    {
        var messages = Messages(model, interaction);
        return messages.Count == 0 ? 1 : messages[^1].Order + 1;
    }

    /// <summary>
    /// Az életvonal élettartama: a hozzá érkező létrehozási üzenet sorszáma és a megszüntetési üzenet sorszáma.
    /// Több létrehozás vagy megszüntetés esetén az első számít (a többit a validáció jelzi).
    /// </summary>
    public static LifelineSpan SpanOf(UmlModel model, ElementId interaction, ElementId lifeline)
    {
        var messages = Messages(model, interaction).Where(m => m.Target == lifeline).ToList();
        double? created = messages.Where(m => m.Kind == MessageKind.Create).Select(m => (double?)m.Order).FirstOrDefault();
        double? destroyed = messages.Where(m => m.Kind == MessageKind.Destroy).Select(m => (double?)m.Order).FirstOrDefault();
        return new LifelineSpan(created, destroyed);
    }

    /// <summary>
    /// A futási specifikációk (aktivációs sávok). Egy szinkron hívás a fogadó életvonalán sávot nyit, amelyet az első, az
    /// ellenkező irányú, még párosítatlan válasz zár (a beágyazott hívásokat verem párosítja). A válasz nélküli hívás sávja az
    /// interakció végéig tart. Az aszinkron hívás nem nyit sávot.
    /// </summary>
    public static List<Activation> Activations(UmlModel model, ElementId interaction)
    {
        var messages = Messages(model, interaction);
        var lastOrder = messages.Count == 0 ? 0 : messages[^1].Order;
        var result = new List<Activation>();
        var open = new List<UmlMessage>(); // a még le nem zárt szinkron hívások

        foreach (var message in messages)
        {
            switch (message.Kind)
            {
                case MessageKind.Sync:
                case MessageKind.Create:
                    open.Add(message);
                    break;

                case MessageKind.Reply:
                    // A legutóbbi nyitott hívás, amelyre ez a válasz megy (a hívás célja a válasz forrása, a hívó a válasz célja).
                    var call = open.LastOrDefault(c => c.Target == message.Source && c.Source == message.Target);
                    if (call is null)
                    {
                        // Az alt másik ágának válasza ugyanarra a hívásra: a sáv az utolsó ág válaszáig tart.
                        var index = result.FindLastIndex(a => a.Lifeline == message.Source && a.EndMessage is { } id
                            && model.Find(a.StartMessage) is UmlMessage start && start.Source == message.Target
                            && model.Find(id) is UmlMessage first && InOtherBranch(model, first, message));
                        if (index >= 0) result[index] = result[index] with { End = message.Order };
                        break;
                    }
                    open.Remove(call);
                    result.Add(new Activation(call.Target, call.Order, message.Order, call.Id, message.Id));
                    break;
            }
        }

        foreach (var call in open.Where(c => c.Kind == MessageKind.Sync))
            result.Add(new Activation(call.Target, call.Order, lastOrder, call.Id, null));

        return result.OrderBy(a => a.Start).ToList();
    }

    /// <summary>Igaz, ha a két elem ugyanannak az alt keretnek két különböző ágában (operandusában) áll.</summary>
    private static bool InOtherBranch(UmlModel model, UmlElement first, UmlElement second)
    {
        Dictionary<ElementId, ElementId> Branches(UmlElement element)
        {
            var branches = new Dictionary<ElementId, ElementId>();
            for (var depth = 0; depth < 64 && element.OwnerId is { } id && model.Find(id) is { } owner; depth++)
            {
                if (owner is UmlOperand { OwnerId: { } fragment } && model.Find(fragment) is UmlCombinedFragment { Operator: InteractionOperator.Alt })
                    branches[fragment] = owner.Id;
                element = owner;
            }
            return branches;
        }

        var other = Branches(second);
        return Branches(first).Any(b => other.TryGetValue(b.Key, out var operand) && operand != b.Value);
    }
}
