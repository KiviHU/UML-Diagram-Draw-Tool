using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

/// <summary>Miért nem vehető fel egy üzenet két életvonal között.</summary>
public enum MessageIssue { None, NotALifeline, CreateToSelf, AlreadyCreated, OperandOutsideInteraction }

/// <summary>A szekvenciadiagram méretei.</summary>
public static class SequenceGeometry
{
    /// <summary>Az életvonal feje (a név : típus téglalap); az életvonal innen lefelé fut.</summary>
    public static readonly Vector2 LifelineSize = new(120, 44);

    /// <summary>Az aktor feje (emberalak és alatta a név).</summary>
    public static readonly Vector2 ActorSize = new(60, 80);

    public const float LifelineTop = 40f;

    public static Vector2 DefaultSize(UmlLifeline lifeline) => lifeline.IsActor ? ActorSize : LifelineSize;
}

/// <summary>
/// A szekvenciadiagram parancsai: életvonal, üzenet, kombinált fragmens és operandus. Mind egy visszavonási lépés.
/// Az üzenet sorrendjét a <see cref="UmlMessage.Order"/> adja; a beszúrás a szomszédok közti értéket használ, így nincs átszámozás.
/// </summary>
public static class SequenceCommands
{
    /// <summary>
    /// Az interakciót a diagram azonosítójával hozza létre (üres diagram is hivatkozhat rá). Meglévőt nem ír felül:
    /// null parancsot ad, ha az interakció már megvan.
    /// </summary>
    public static ICommand? CreateInteraction(UmlModel model, Diagram diagram, string name)
    {
        if (diagram.Kind != DiagramKind.Sequence || model.Find(diagram.Id) is not null) return null;
        return new AddElementCommand(model, new UmlInteraction(diagram.Id) { Name = name }, "Interakció létrehozása");
    }

    /// <summary>Új életvonal a modellbe és a diagramra; a név és a típus elhagyható.</summary>
    public static (ICommand Command, UmlLifeline Lifeline) AddLifeline(UmlModel model, Diagram diagram, UmlInteraction interaction,
        Vector2 position, string? name = null, string? typeName = null, bool isActor = false, ElementId? represents = null)
    {
        var lifeline = new UmlLifeline(ElementId.New())
        {
            Name = name, TypeName = typeName, IsActor = isActor, RepresentsId = represents, OwnerId = interaction.Id,
        };
        var command = new CompositeCommand("Életvonal létrehozása", new ICommand[]
        {
            new AddElementCommand(model, lifeline),
            new AddNodeCommand(diagram, new DiagramNode(lifeline.Id, position, SequenceGeometry.DefaultSize(lifeline))),
        });
        return (command, lifeline);
    }

    /// <summary>Az életvonal felirata: "név : típus", a hiányzó rész elmarad (névtelen példány: ": típus").</summary>
    public static string LifelineLabel(UmlLifeline lifeline)
    {
        var name = lifeline.Name ?? "";
        if (string.IsNullOrEmpty(lifeline.TypeName)) return name;
        return name + " : " + lifeline.TypeName;
    }

    /// <summary>Az üzenet felvehetősége: mindkét vég az interakció életvonala, a létrehozás nem önmagára és nem kétszer megy.</summary>
    public static MessageIssue CheckMessage(UmlModel model, ElementId interaction, ElementId source, ElementId target, MessageKind kind)
    {
        if (model.Find(source) is not UmlLifeline from || model.Find(target) is not UmlLifeline to
            || from.OwnerId != interaction || to.OwnerId != interaction)
            return MessageIssue.NotALifeline;

        if (kind == MessageKind.Create)
        {
            if (source == target) return MessageIssue.CreateToSelf;
            if (Sequences.Messages(model, interaction).Any(m => m.Kind == MessageKind.Create && m.Target == target))
                return MessageIssue.AlreadyCreated;
        }
        return MessageIssue.None;
    }

    /// <summary>
    /// Új üzenet a megadott sorszámmal (lásd <see cref="Sequences.OrderAfter"/> és <see cref="Sequences.NextOrder"/>), opcionálisan
    /// egy kombinált fragmens operandusában. Érvénytelen üzenetre <see cref="InvalidOperationException"/>-t dob (a hívó előbb a
    /// <see cref="CheckMessage"/>-et használja).
    /// </summary>
    public static (ICommand Command, UmlMessage Message) AddMessage(UmlModel model, Diagram diagram, UmlInteraction interaction,
        ElementId source, ElementId target, MessageKind kind, string? name, double order, ElementId? operand = null)
    {
        var issue = CheckMessage(model, interaction.Id, source, target, kind);
        if (issue != MessageIssue.None) throw new InvalidOperationException($"Az üzenet nem vehető fel: {issue}.");

        if (operand is { } operandId
            && (model.Find(operandId) is not UmlOperand found || Sequences.OwningInteraction(model, found)?.Id != interaction.Id))
            throw new InvalidOperationException($"Az üzenet nem vehető fel: {MessageIssue.OperandOutsideInteraction}.");

        var message = new UmlMessage(ElementId.New(), source, target, kind)
        {
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Order = order,
            OwnerId = operand ?? interaction.Id,
        };
        var command = new CompositeCommand("Üzenet felvétele", new ICommand[]
        {
            new AddElementCommand(model, message),
            new AddEdgeCommand(diagram, new DiagramEdge(message.Id, source, target)),
        });
        return (command, message);
    }

    /// <summary>
    /// Szinkron hívás a hozzá tartozó válasszal együtt (mint a Modelióban): a hívó megvárja, amíg a művelet befejeződik, ezért a
    /// hívás után közvetlenül a szaggatott visszatérési nyíl is felkerül a fogadótól a hívó felé. A kettő közti sáv a fogadó
    /// életvonalán a művelet végrehajtását jelzi; a válasz később lejjebb húzható, ha a művelet tovább tart. Egyetlen lépés.
    /// </summary>
    public static (ICommand Command, UmlMessage Call, UmlMessage Reply) AddSyncCall(UmlModel model, Diagram diagram,
        UmlInteraction interaction, ElementId source, ElementId target, string? name, double order, ElementId? operand = null)
    {
        var (callCommand, call) = AddMessage(model, diagram, interaction, source, target, MessageKind.Sync, name, order, operand);

        // A válasz a hívás után, a hívást követő első üzenet előtt áll.
        double? next = Sequences.Messages(model, interaction.Id).Select(m => (double?)m.Order)
            .Concat(model.Elements.OfType<UmlCombinedFragment>()
                .Where(f => Sequences.OwningInteraction(model, f)?.Id == interaction.Id && !Sequences.MessagesWithin(model, f).Any())
                .Select(f => f.EmptyOrder))
            .Where(o => o > order).Min();
        var replyOrder = next is null ? order + 1 : (order + next.Value) / 2.0;
        var (replyCommand, reply) = AddMessage(model, diagram, interaction, target, source, MessageKind.Reply, null, replyOrder, operand);

        return (new CompositeCommand("Szinkron hívás válasszal", new[] { callCommand, replyCommand }), call, reply);
    }

    /// <summary>
    /// A szinkron hívás válaszának azonosítója (a sávot záró üzenet); null, ha az üzenet nem szinkron hívás vagy nincs válasza.
    /// Ennek törlése a hívással együtt jár, hogy ne maradjon árván a visszatérési nyíl.
    /// </summary>
    public static ElementId? ReplyOf(UmlModel model, ElementId interaction, ElementId call) =>
        model.Find(call) is UmlMessage { Kind: MessageKind.Sync }
            ? Sequences.Activations(model, interaction).Where(a => a.StartMessage == call).Select(a => a.EndMessage).FirstOrDefault()
            : null;

    /// <summary>
    /// Az üzenet új helye az időrendben: a megadott üzenet után (null: az elejére), az adott tárolóban. Null, ha a hely nem
    /// változtat semmit, vagy a sorrend megsértené a hívás–válasz párt (a válasz nem előzheti meg a hívását).
    /// </summary>
    public static ICommand? MoveMessageAfter(UmlModel model, ElementId interaction, UmlMessage message, ElementId? after, ElementId container)
    {
        if (after == message.Id) return null;

        var order = Sequences.OrderAfter(model, interaction, after);
        var pair = Sequences.Activations(model, interaction);

        // A válasz csak a hívása után, a hívás csak a válasza előtt állhat.
        foreach (var activation in pair)
        {
            if (activation.EndMessage == message.Id && order <= activation.Start) return null;
            if (activation.StartMessage == message.Id && activation.EndMessage is not null && order >= activation.End) return null;
        }

        if (Math.Abs(order - message.Order) < 1e-9 && message.OwnerId == container) return null;
        return MoveMessage(message, order, container);
    }

    /// <summary>
    /// Az üzenet áthúzása a megadott sorszámra és tárolóba. A válasza alá húzott szinkron hívás a választ is magával viszi;
    /// a válasz nem kerülhet a hívása elé. A <paramref name="next"/> az új hely alatti következő elem sorszáma. Null, ha nincs
    /// teendő.
    /// </summary>
    public static ICommand? MoveMessageTo(UmlModel model, ElementId interaction, UmlMessage message, double order, double? next,
        ElementId container)
    {
        // Ugyanabban a résben, ugyanabban a tárolóban nem történik semmi.
        var others = Sequences.Messages(model, interaction).Where(m => m.Id != message.Id).Select(m => m.Order).ToList();
        if (message.OwnerId == container && !others.Any(o => (o - order) * (o - message.Order) < 0)
            && !model.Elements.OfType<UmlCombinedFragment>().Any(f => f.EmptyOrder is { } e && (e - order) * (e - message.Order) < 0))
            return null;

        UmlMessage? reply = null;
        foreach (var activation in Sequences.Activations(model, interaction))
        {
            if (activation.EndMessage == message.Id && order <= activation.Start) return null;
            if (activation.StartMessage == message.Id && activation.EndMessage is { } end && order >= activation.End)
                reply = model.Find(end) as UmlMessage;
        }

        var move = MoveMessage(model, message, order, container);
        if (reply is null) return move;

        var replyOrder = next is { } n && n > order ? (order + n) / 2.0 : order + 1;
        return new CompositeCommand("Üzenet áthelyezése", new[] { move, MoveMessage(model, reply, replyOrder, container) });
    }

    /// <summary>
    /// A keret áthúzása a tartalmával együtt a megadott idővonal-sorba (a beszúrás helyének tárolójába). Null, ha a sor a
    /// kereten belül van, a hely nem változik, vagy egy válasz a hívása elé kerülne.
    /// </summary>
    public static ICommand? MoveFragment(UmlModel model, SequenceTimeline timeline, UmlCombinedFragment fragment, int row)
    {
        if (timeline.FrameOf(fragment.Id) is not { } frame) return null;
        row = Math.Clamp(row, 0, timeline.Count);
        if (row >= frame.FirstRow && row <= frame.LastRow + 1) return null;

        double? Key(TimelineRow r) => r.Kind switch
        {
            TimelineRowKind.Message => r.Message!.Order,
            TimelineRowKind.FrameHeader when !Sequences.MessagesWithin(model, r.Fragment!).Any() => r.Fragment!.EmptyOrder,
            _ => null,
        };
        bool Own(TimelineRow r) => r.Index >= frame.FirstRow && r.Index <= frame.LastRow;

        var before = timeline.Rows.Where(r => r.Index < row && !Own(r)).Select(Key).LastOrDefault(k => k is not null);
        var next = timeline.Rows.Where(r => r.Index >= row && !Own(r)).Select(Key).FirstOrDefault(k => k is not null);

        // A keret sorszámot hordozó elemei (üzenetek és üres keretek) a sorrendjüket megtartva kerülnek az új résbe.
        var items = timeline.Rows.Where(Own).Where(r => Key(r) is not null || r.Kind == TimelineRowKind.FrameHeader
            && !Sequences.MessagesWithin(model, r.Fragment!).Any()).ToList();
        var low = before ?? (next ?? 1) - (items.Count + 1);
        var high = next ?? low + items.Count + 1;
        var orders = items.Select((_, i) => low + (high - low) * (i + 1) / (items.Count + 1)).ToList();

        var moved = new Dictionary<ElementId, double>();
        var commands = new List<ICommand>();
        for (var i = 0; i < items.Count; i++)
        {
            var order = orders[i];
            if (items[i].Message is { } message)
            {
                moved[message.Id] = order;
                commands.Add(new SetValueCommand<double>("Sorszám", message.Order, order, v => message.Order = v));
            }
            else
            {
                var empty = items[i].Fragment!;
                commands.Add(new SetValueCommand<double?>("Keret helye", empty.EmptyOrder, order, v => empty.EmptyOrder = v));
            }
        }

        double OrderOf(ElementId id) => moved.TryGetValue(id, out var o) ? o : ((UmlMessage)model.Find(id)!).Order;
        if (Sequences.Activations(model, timeline.InteractionId)
            .Any(a => a.EndMessage is { } end && OrderOf(end) <= OrderOf(a.StartMessage)))
            return null;

        var container = timeline.InsertionPoint(row).Container;
        commands.Add(new SetValueCommand<ElementId?>("Tároló", fragment.OwnerId, container, v => fragment.OwnerId = v));
        return new CompositeCommand("Fragmens áthelyezése", commands);
    }

    /// <summary>Mint a <see cref="MoveMessage(UmlMessage,double,ElementId)"/>, de a kiürülő keret a helyén marad.</summary>
    private static ICommand MoveMessage(UmlModel model, UmlMessage message, double order, ElementId container)
    {
        var commands = new List<ICommand> { MoveMessage(message, order, container) };
        if (message.OwnerId != container && message.OwnerId is { } owner && model.Find(owner) is UmlOperand { OwnerId: { } fragmentId }
            && model.Find(fragmentId) is UmlCombinedFragment fragment
            && Sequences.MessagesWithin(model, fragment).All(m => m.Id == message.Id))
            commands.Add(new SetValueCommand<double?>("Keret helye", fragment.EmptyOrder, message.Order, v => fragment.EmptyOrder = v));
        return new CompositeCommand("Üzenet áthelyezése", commands);
    }

    /// <summary>Az üzenet áthelyezése: új időpont és (opcionálisan) új tároló (az interakció vagy egy operandus).</summary>
    public static ICommand MoveMessage(UmlMessage message, double order, ElementId container) =>
        new CompositeCommand("Üzenet áthelyezése", new ICommand[]
        {
            new SetValueCommand<double>("Sorszám", message.Order, order, v => message.Order = v),
            new SetValueCommand<ElementId?>("Tároló", message.OwnerId, container, v => message.OwnerId = v),
        });

    /// <summary>A hívás sávjának kézi hosszabbítása vagy rövidítése (0: a magától adódó hossz).</summary>
    public static ICommand SetBarOffset(UmlMessage call, float offset) =>
        new SetValueCommand<float>("Futási sáv hossza", call.BarOffset, offset, v => call.BarOffset = v);

    public static ICommand SetReplyPinned(UmlMessage call, bool pinned) =>
        new SetValueCommand<bool>("Válasz rögzítése", call.ReplyPinned, pinned, v => call.ReplyPinned = v);

    public static ICommand SetMessageName(UmlMessage message, string? name)
    {
        var value = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        return new SetValueCommand<string?>("Üzenet neve", message.Name, value, v => message.Name = v);
    }

    public static ICommand SetMessageKind(UmlMessage message, MessageKind kind) =>
        new SetValueCommand<MessageKind>("Üzenet fajtája", message.Kind, kind, v => message.Kind = v);

    public static ICommand SetLifelineType(UmlLifeline lifeline, string? typeName)
    {
        var value = string.IsNullOrWhiteSpace(typeName) ? null : typeName.Trim();
        return new SetValueCommand<string?>("Típus", lifeline.TypeName, value, v => lifeline.TypeName = v);
    }

    /// <summary>
    /// Az életvonal felirata "név : típus" alakban: a szöveget az első kettőspontnál bontja névre és típusra (mindkettő elhagyható).
    /// Egyetlen visszavonási lépés; null, ha a szöveg nem változtat semmit.
    /// </summary>
    public static ICommand? SetLifelineLabel(UmlLifeline lifeline, string? text)
    {
        var value = text ?? "";
        var colon = value.IndexOf(':');
        var name = (colon < 0 ? value : value[..colon]).Trim();
        var type = colon < 0 ? null : value[(colon + 1)..].Trim();
        var newName = name.Length == 0 ? null : name;
        var newType = string.IsNullOrEmpty(type) ? null : type;
        if (newName == lifeline.Name && newType == lifeline.TypeName) return null;

        return new CompositeCommand("Életvonal felirata", new ICommand[]
        {
            new SetValueCommand<string?>("Név", lifeline.Name, newName, v => lifeline.Name = v),
            new SetValueCommand<string?>("Típus", lifeline.TypeName, newType, v => lifeline.TypeName = v),
        });
    }

    public static ICommand SetLifelineActor(UmlLifeline lifeline, bool isActor) =>
        new SetValueCommand<bool>("Aktor", lifeline.IsActor, isActor, v => lifeline.IsActor = v);

    public static ICommand SetGuard(UmlOperand operand, string? guard)
    {
        var value = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim();
        return new SetValueCommand<string?>("Őrfeltétel", operand.Guard, value, v => operand.Guard = v);
    }

    public static ICommand SetOperator(UmlCombinedFragment fragment, InteractionOperator op) =>
        new SetValueCommand<InteractionOperator>("Operátor", fragment.Operator, op, v => fragment.Operator = v);

    /// <summary>
    /// Az <paramref name="first"/> és a <paramref name="last"/> üzenet közti (a határokat is beleértve) szakasz becsomagolása egy új
    /// kombinált fragmensbe, amelynek egyetlen operandusa (a megadott őrfeltétellel) a szakasz tartalmát kapja. Az üzenetek ugyanabban a
    /// tárolóban álljanak (az interakcióban vagy ugyanabban az operandusban), és a szakaszba eső beágyazott fragmensek teljesen
    /// beleessenek. Null, ha a szakasz nem csomagolható be (más tároló, vagy egy fragmens félig belelóg).
    /// </summary>
    public static (ICommand Command, UmlCombinedFragment Fragment)? WrapInFragment(UmlModel model, ElementId first, ElementId last,
        InteractionOperator op, string? guard = null)
    {
        if (model.Find(first) is not UmlMessage a || model.Find(last) is not UmlMessage b) return null;
        if (a.OwnerId is not { } container || a.OwnerId != b.OwnerId) return null;

        return WrapRange(model, container, Math.Min(a.Order, b.Order), Math.Max(a.Order, b.Order), op, guard);
    }

    /// <summary>
    /// Tetszőleges üzenetek becsomagolása (a fragmens-eszköz húzása): a fragmens a legszűkebb olyan tárolóba (interakció vagy
    /// operandus) kerül, amely mindegyiket tartalmazza; a csak részben érintett beágyazott fragmens egészben kerül bele.
    /// Null, ha nincs üzenet.
    /// </summary>
    public static (ICommand Command, UmlCombinedFragment Fragment)? WrapMessages(UmlModel model, IReadOnlyList<ElementId> messages,
        InteractionOperator op, string? guard = null)
    {
        // Egy elem tárolói belülről kifelé; a fragmens maga nem tároló (csak az operandusai és az interakció).
        List<(ElementId Container, UmlElement Child)> Chain(UmlElement element)
        {
            var chain = new List<(ElementId, UmlElement)>();
            while (element.OwnerId is { } owner && model.Find(owner) is { } parent)
            {
                if (parent is not UmlCombinedFragment) chain.Add((owner, element));
                if (parent is UmlInteraction) break;
                element = parent;
            }
            return chain;
        }

        var chains = messages.Select(model.Find).OfType<UmlMessage>().Select(Chain).ToList();
        if (chains.Count == 0) return null;

        foreach (var (container, _) in chains[0])
        {
            if (!chains.All(chain => chain.Any(step => step.Container == container))) continue;
            var extents = chains.Select(chain => Sequences.Extent(model, chain.First(step => step.Container == container).Child))
                .Where(extent => extent is not null).Select(extent => extent!.Value).ToList();
            if (extents.Count == 0) return null;
            return WrapRange(model, container, extents.Min(e => e.First), extents.Max(e => e.Last), op, guard);
        }
        return null;
    }

    /// <summary>
    /// Üres fragmens (egy üres operandussal) a tároló végén: a Modelióhoz hasonlóan a keret előbb is letehető, az üzenetek
    /// utána rajzolhatók bele.
    /// </summary>
    public static (ICommand Command, UmlCombinedFragment Fragment) AddEmptyFragment(UmlModel model, ElementId container,
        InteractionOperator op, string? guard = null, double? order = null)
    {
        var fragment = new UmlCombinedFragment(ElementId.New(), op) { OwnerId = container, EmptyOrder = order };
        var operand = new UmlOperand(ElementId.New())
        {
            OwnerId = fragment.Id, Position = 0, Guard = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim(),
        };
        return (new CompositeCommand("Kombinált fragmens",
            new ICommand[] { new AddElementCommand(model, fragment), new AddElementCommand(model, operand) }), fragment);
    }

    private static (ICommand Command, UmlCombinedFragment Fragment)? WrapRange(UmlModel model, ElementId container, double lo, double hi,
        InteractionOperator op, string? guard)
    {
        var inside = new List<UmlElement>();
        foreach (var child in Sequences.ChildrenOf(model, container))
        {
            if (Sequences.Extent(model, child) is not { } extent) continue;
            if (extent.Last < lo || extent.First > hi) continue;                 // a szakaszon kívül
            if (extent.First < lo || extent.Last > hi) return null;              // félig belelóg
            inside.Add(child);
        }
        if (inside.Count == 0) return null;

        var fragment = new UmlCombinedFragment(ElementId.New(), op) { OwnerId = container };
        var operand = new UmlOperand(ElementId.New())
        {
            OwnerId = fragment.Id, Position = 0, Guard = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim(),
        };

        var commands = new List<ICommand> { new AddElementCommand(model, fragment), new AddElementCommand(model, operand) };
        foreach (var child in inside)
            commands.Add(new SetValueCommand<ElementId?>("Tároló", child.OwnerId, operand.Id, v => child.OwnerId = v));
        return (new CompositeCommand("Kombinált fragmens", commands), fragment);
    }

    /// <summary>
    /// Új ág közvetlenül az <paramref name="after"/> operandus után; a <paramref name="moved"/> elemek (az operandus kattintás
    /// alatti üzenetei és fragmensei) az új ágba kerülnek. Egyetlen visszavonási lépés.
    /// </summary>
    public static (ICommand Command, UmlOperand Operand) SplitOperand(UmlModel model, UmlCombinedFragment fragment, UmlOperand after,
        IReadOnlyList<UmlElement> moved, string? guard = null)
    {
        var operand = new UmlOperand(ElementId.New())
        {
            OwnerId = fragment.Id, Position = after.Position + 1, Guard = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim(),
        };
        var commands = new List<ICommand>();
        foreach (var later in Sequences.Operands(model, fragment.Id).Where(o => o.Position > after.Position))
            commands.Add(new SetValueCommand<int>("Operandus", later.Position, later.Position + 1, v => later.Position = v));
        commands.Add(new AddElementCommand(model, operand));
        foreach (var child in moved)
            commands.Add(new SetValueCommand<ElementId?>("Tároló", child.OwnerId, operand.Id, v => child.OwnerId = v));
        return (new CompositeCommand("Operandus felvétele", commands), operand);
    }

    /// <summary>Új, üres operandus a fragmens végén (alt: újabb ág, par: újabb párhuzamos rész).</summary>
    public static (ICommand Command, UmlOperand Operand) AddOperand(UmlModel model, UmlCombinedFragment fragment, string? guard = null)
    {
        var position = Sequences.Operands(model, fragment.Id).Select(o => o.Position + 1).DefaultIfEmpty(0).Max();
        var operand = new UmlOperand(ElementId.New())
        {
            OwnerId = fragment.Id, Position = position, Guard = string.IsNullOrWhiteSpace(guard) ? null : guard.Trim(),
        };
        return (new AddElementCommand(model, operand, "Operandus felvétele"), operand);
    }

    /// <summary>
    /// A fragmens megszüntetése: a tartalma (üzenetek és beágyazott fragmensek) a fragmens tárolójába kerül, a fragmens és az
    /// operandusai törlődnek. Egyetlen visszavonási lépés.
    /// </summary>
    public static ICommand UnwrapFragment(UmlModel model, UmlCombinedFragment fragment)
    {
        var commands = new List<ICommand>();
        foreach (var operand in Sequences.Operands(model, fragment.Id))
            foreach (var child in Sequences.ChildrenOf(model, operand.Id).ToList())
                commands.Add(new SetValueCommand<ElementId?>("Tároló", child.OwnerId, fragment.OwnerId, v => child.OwnerId = v));
        commands.Add(new DeleteFromModelCommand(model, fragment.Id, "Fragmens törlése"));
        return new CompositeCommand("Fragmens megszüntetése", commands);
    }
}
