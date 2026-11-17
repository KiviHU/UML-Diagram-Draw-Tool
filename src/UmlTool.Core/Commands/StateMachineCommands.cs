using System.Numerics;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.Core.Commands;

public enum TransitionIssue { None, FromFinal, ToInitial, SelfOnPseudostate, NotAVertex }

/// <summary>Az állapotgép-diagram méretei és térbeli szabályai: melyik összetett állapotba/régióba esik egy pont.</summary>
public static class StateMachineGeometry
{
    public const float HeaderHeight = 30f;
    public const float BehaviorRowHeight = 15f;
    public const float BorderSnapDistance = 14f;

    public static readonly Vector2 StateSize = new(120, 56);
    public static readonly Vector2 CompositeSize = new(320, 200);
    public static readonly Vector2 InitialSize = new(16, 16);
    public static readonly Vector2 FinalSize = new(22, 22);
    public static readonly Vector2 ChoiceSize = new(28, 28);
    public static readonly Vector2 JunctionSize = new(12, 12);
    public static readonly Vector2 BarSize = new(80, 8);
    public static readonly Vector2 TerminateSize = new(20, 20);
    public static readonly Vector2 HistorySize = new(26, 26);
    public static readonly Vector2 PointSize = new(14, 14);

    public static Vector2 DefaultSize(UmlElement element) => element switch
    {
        UmlFinalState => FinalSize,
        UmlPseudostate p => p.Kind switch
        {
            PseudostateKind.Initial => InitialSize,
            PseudostateKind.Choice => ChoiceSize,
            PseudostateKind.Junction => JunctionSize,
            PseudostateKind.Fork or PseudostateKind.Join => BarSize,
            PseudostateKind.Terminate => TerminateSize,
            PseudostateKind.ShallowHistory or PseudostateKind.DeepHistory => HistorySize,
            _ => PointSize,
        },
        _ => StateSize,
    };

    /// <summary>Az állapot fejlécének magassága: a név sávja és a belépési/tevékenység/kilépési sorok.</summary>
    public static float HeaderHeightOf(UmlState state)
    {
        var rows = 0;
        if (!string.IsNullOrWhiteSpace(state.Entry)) rows++;
        if (!string.IsNullOrWhiteSpace(state.DoActivity)) rows++;
        if (!string.IsNullOrWhiteSpace(state.Exit)) rows++;
        return HeaderHeight + rows * BehaviorRowHeight;
    }

    public static bool IsComposite(UmlModel model, UmlElement element) =>
        element is UmlState && model.Elements.OfType<UmlRegion>().Any(r => r.OwnerId == element.Id);

    public static IEnumerable<DiagramNode> Descendants(Diagram diagram, ElementId nodeId)
    {
        var seen = new HashSet<ElementId> { nodeId };
        var frontier = new Queue<ElementId>();
        frontier.Enqueue(nodeId);
        while (frontier.Count > 0)
        {
            var parent = frontier.Dequeue();
            foreach (var node in diagram.Nodes)
                if (node.ParentNodeId == parent && seen.Add(node.ElementId))
                {
                    frontier.Enqueue(node.ElementId);
                    yield return node;
                }
        }
    }

    /// <summary>A pontot tartalmazó legbelső összetett állapot csomópontja (a kizártak és leszármazottaik nélkül).</summary>
    public static DiagramNode? ContainerAt(UmlModel model, Diagram diagram, Vector2 point, ISet<ElementId>? excluded = null)
    {
        DiagramNode? best = null;
        var bestArea = float.PositiveInfinity;
        foreach (var node in diagram.Nodes)
        {
            if (excluded?.Contains(node.ElementId) == true) continue;
            if (model.Find(node.ElementId) is not { } element || !IsComposite(model, element)) continue;
            if (point.X < node.Position.X || point.X > node.Position.X + node.Size.X
                || point.Y < node.Position.Y + 8 || point.Y > node.Position.Y + node.Size.Y) continue;

            var area = node.Size.X * node.Size.Y;
            if (area < bestArea) { best = node; bestArea = area; }
        }
        return best;
    }

    /// <summary>
    /// A pontot tartalmazó legkisebb állapot-csomópont, amelybe elemet lehet ejteni: összetett állapot, vagy egyszerű állapot,
    /// amely az ejtéstől összetetté válik (az alállapotgép-állapot nem, mert annak a tartalma a hivatkozott gép).
    /// </summary>
    public static DiagramNode? DropTargetAt(UmlModel model, Diagram diagram, Vector2 point, ISet<ElementId>? excluded = null)
    {
        DiagramNode? best = null;
        var bestArea = float.PositiveInfinity;
        foreach (var node in diagram.Nodes)
        {
            if (excluded?.Contains(node.ElementId) == true) continue;
            if (model.Find(node.ElementId) is not UmlState state || state is UmlSubmachineState) continue;
            if (point.X < node.Position.X || point.X > node.Position.X + node.Size.X
                || point.Y < node.Position.Y + 8 || point.Y > node.Position.Y + node.Size.Y) continue;

            var area = node.Size.X * node.Size.Y;
            if (area < bestArea) { best = node; bestArea = area; }
        }
        return best;
    }

    /// <summary>
    /// Az összetett állapot azon régiója, amelybe a pont esik: a régiók egymás alatt, egyenlő sávokban állnak
    /// a fejléc alatt. A fejlécre vagy a sávok közé eső pont a legközelebbi régióhoz tartozik.
    /// </summary>
    public static UmlRegion? RegionAt(UmlModel model, DiagramNode composite, Vector2 point)
    {
        var regions = StateMachines.RegionsOf(model, composite.ElementId).ToList();
        if (regions.Count == 0) return null;
        if (regions.Count == 1) return regions[0];

        var header = model.Find(composite.ElementId) is UmlState state ? HeaderHeightOf(state) : HeaderHeight;
        var bodyTop = composite.Position.Y + header;
        var bandHeight = Math.Max(1f, (composite.Size.Y - header) / regions.Count);
        var index = (int)Math.Floor((point.Y - bodyTop) / bandHeight);
        return regions[Math.Clamp(index, 0, regions.Count - 1)];
    }

    /// <summary>Az a legközelebbi összetett állapot, amelynek a határához a pont <see cref="BorderSnapDistance"/>-nál közelebb esik.</summary>
    public static (DiagramNode Node, Vector2 OnBorder)? NearestBorder(UmlModel model, Diagram diagram, Vector2 point)
    {
        (DiagramNode, Vector2)? best = null;
        var bestDistance = BorderSnapDistance;
        foreach (var node in diagram.Nodes)
        {
            if (model.Find(node.ElementId) is not { } element || !IsComposite(model, element)) continue;
            var min = node.Position;
            var max = node.Position + node.Size;

            var snapped = new Vector2(Math.Clamp(point.X, min.X, max.X), Math.Clamp(point.Y, min.Y, max.Y));
            // A téglalap belsejében a legközelebbi oldalra vetítünk.
            var toLeft = snapped.X - min.X; var toRight = max.X - snapped.X;
            var toTop = snapped.Y - min.Y; var toBottom = max.Y - snapped.Y;
            var nearest = Math.Min(Math.Min(toLeft, toRight), Math.Min(toTop, toBottom));
            if (nearest == toLeft) snapped.X = min.X;
            else if (nearest == toRight) snapped.X = max.X;
            else if (nearest == toTop) snapped.Y = min.Y;
            else snapped.Y = max.Y;

            var distance = Vector2.Distance(point, snapped);
            if (distance <= bestDistance) { best = (node, snapped); bestDistance = distance; }
        }
        return best;
    }
}

/// <summary>Az állapotgép-diagram szerkesztésének összetett parancsai (egy lépés = egy visszavonás).</summary>
public static class StateMachineCommands
{
    /// <summary>Új állapotgép és alapértelmezett régiója, egyetlen visszavonható lépésben.</summary>
    public static (ICommand Command, UmlStateMachine Machine) CreateMachine(UmlModel model, Diagram diagram, string machineName, string regionName)
    {
        // A diagram azonosítója az állapotgépé: így egy üres diagram is megtalálja a gazdáját.
        var machine = new UmlStateMachine(diagram.Id) { Name = machineName };
        var region = new UmlRegion(ElementId.New()) { Name = regionName, OwnerId = machine.Id };
        var command = new CompositeCommand("Állapotgép létrehozása", new ICommand[]
        {
            new AddElementCommand(model, machine),
            new AddElementCommand(model, region),
        });
        return (command, machine);
    }

    /// <summary>A diagram alapértelmezett régiója (az állapotgép első régiója); null, ha nincs.</summary>
    public static UmlRegion? DefaultRegion(UmlModel model, Diagram diagram) =>
        StateMachines.Of(model, diagram) is { } machine ? StateMachines.RegionsOf(model, machine.Id).FirstOrDefault() : null;

    /// <summary>
    /// Csúcspont elhelyezése a megadott pozíción. A tulajdonos a pont alatti összetett állapot régiója (különben az
    /// állapotgép alapértelmezett régiója); a be- és kilépési pont az összetett állapot határára simul.
    /// Az összetett állapothoz (<paramref name="composite"/>) régió is jön. Null, ha a diagramnak nincs állapotgépe.
    /// </summary>
    public static ICommand? Place(UmlModel model, Diagram diagram, UmlVertex vertex, Vector2 position, Vector2? size = null,
        bool composite = false, string name = "Elem létrehozása")
    {
        var nodeSize = size ?? (composite ? StateMachineGeometry.CompositeSize : StateMachineGeometry.DefaultSize(vertex));
        var center = position + nodeSize / 2f;

        ElementId? parent = null;
        ElementId? owner = null;

        if (vertex is UmlPseudostate { IsConnectionPoint: true }
            && StateMachineGeometry.NearestBorder(model, diagram, center) is { } border)
        {
            parent = border.Node.ElementId;
            owner = border.Node.ElementId;
            position = border.OnBorder - nodeSize / 2f;
        }
        else if (StateMachineGeometry.ContainerAt(model, diagram, center) is { } container)
        {
            parent = container.ElementId;
            owner = StateMachineGeometry.RegionAt(model, container, center)?.Id;
        }
        owner ??= DefaultRegion(model, diagram)?.Id;
        if (owner is null) return null;

        vertex.OwnerId = owner;
        var node = new DiagramNode(vertex.Id, position, nodeSize)
        {
            ParentNodeId = parent,
            ZOrder = NextZOrder(diagram),
        };

        var commands = new List<ICommand> { new AddElementCommand(model, vertex) };
        if (composite)
            commands.Add(new AddElementCommand(model, new UmlRegion(ElementId.New()) { Name = "Region", OwnerId = vertex.Id }));
        commands.Add(new AddNodeCommand(diagram, node));
        return new CompositeCommand(name, commands);
    }

    /// <summary>
    /// Egy állapotgép beillesztése másikba: a gazda diagramon alállapotgép-állapot jön létre, amely a beillesztett gépre
    /// hivatkozik (az állapot neve a gép neve). A gazda a "nagy" összetett állapotgép marad. Null, ha a beillesztés nem
    /// lehetséges (önmaga vagy körkörös beágyazás, nincs gazdagép).
    /// </summary>
    public static (ICommand Command, UmlSubmachineState State)? PlaceSubmachine(UmlModel model, Diagram diagram, UmlStateMachine inner,
        Vector2 position, Vector2? size = null, string name = "Alállapotgép beillesztése")
    {
        if (StateMachines.Of(model, diagram) is not { } host || !StateMachines.CanEmbed(model, host.Id, inner.Id)) return null;

        var state = new UmlSubmachineState(ElementId.New()) { Name = inner.Name, SubmachineId = inner.Id };
        return Place(model, diagram, state, position, size, composite: false, name) is { } command ? (command, state) : null;
    }

    /// <summary>A kialakítható átmenet kérdése: az irány és a végpontok szabályai (a Core csak kódot ad vissza).</summary>
    public static TransitionIssue CheckTransition(UmlModel model, ElementId source, ElementId target)
    {
        if (model.Find(source) is not UmlVertex from || model.Find(target) is not UmlVertex to) return TransitionIssue.NotAVertex;
        if (from is UmlFinalState or UmlPseudostate { Kind: PseudostateKind.Terminate }) return TransitionIssue.FromFinal;
        if (to is UmlPseudostate { Kind: PseudostateKind.Initial }) return TransitionIssue.ToInitial;
        if (source == target && from is not UmlState) return TransitionIssue.SelfOnPseudostate;
        return TransitionIssue.None;
    }

    /// <summary>Átmenet felvétele; a tulajdonosa a két vég legközelebbi közös régiója. A végpontoknak a diagramon kell lenniük.</summary>
    public static ICommand Connect(UmlModel model, Diagram diagram, UmlTransition transition)
    {
        transition.OwnerId = StateMachines.ContainingRegion(model, transition)?.Id;
        return ClassDiagramCommands.Connect(model, diagram, transition);
    }

    /// <summary>Új régió az összetett állapotban; egyszerű állapotból összetett lesz, a csomópont pedig akkorára nő, hogy elférjen benne.</summary>
    public static ICommand AddRegion(UmlModel model, Diagram diagram, UmlState state, string regionName)
    {
        var commands = new List<ICommand>
        {
            new AddElementCommand(model, new UmlRegion(ElementId.New()) { Name = regionName, OwnerId = state.Id }, "Régió felvétele"),
        };
        var node = diagram.Nodes.FirstOrDefault(n => n.ElementId == state.Id);
        if (node is not null)
        {
            var size = Vector2.Max(node.Size, StateMachineGeometry.CompositeSize);
            if (size != node.Size) commands.Add(new ResizeNodeCommand(node, node.Position, size));
        }
        return new CompositeCommand("Régió felvétele", commands);
    }

    // ---- tulajdonságok ----

    public static ICommand SetEntry(UmlState state, string? text) =>
        new SetValueCommand<string?>("Belépési viselkedés", state.Entry, Blank(text), v => state.Entry = v);

    public static ICommand SetDoActivity(UmlState state, string? text) =>
        new SetValueCommand<string?>("Tevékenység", state.DoActivity, Blank(text), v => state.DoActivity = v);

    public static ICommand SetExit(UmlState state, string? text) =>
        new SetValueCommand<string?>("Kilépési viselkedés", state.Exit, Blank(text), v => state.Exit = v);

    public static ICommand SetSubmachine(UmlSubmachineState state, ElementId? machine) =>
        new SetValueCommand<ElementId?>("Alállapotgép", state.SubmachineId, machine, v => state.SubmachineId = v);

    /// <summary>Az átmenet címkéje a "trigger [guard] / effect" szövegből; hibás szövegnél null.</summary>
    public static ICommand? SetTransitionLabel(UmlTransition transition, string? text)
    {
        if (StateSyntax.TryParseTransition(text, out var label) != TransitionLabelError.None) return null;
        return new CompositeCommand("Átmenet címkéje", new ICommand[]
        {
            new SetValueCommand<string?>("Trigger", transition.Trigger, label.Trigger, v => transition.Trigger = v),
            new SetValueCommand<string?>("Guard", transition.Guard, label.Guard, v => transition.Guard = v),
            new SetValueCommand<string?>("Effect", transition.Effect, label.Effect, v => transition.Effect = v),
        });
    }

    // ---- mozgatás közbeni átsorolás ----

    private const float DropPadding = 16f;

    /// <summary>
    /// Mozgatás után az elemek új tartalmazója. Ha egy csúcspont egy összetett állapotba (vagy onnan ki) került, a
    /// csomópont szülője és a modellelem tulajdonosa is vált. Ha egy <i>egyszerű</i> állapotra ejtettük, az az ejtéstől
    /// összetetté válik: kap egy régiót, akkorára nő, hogy az elejtett elem elférjen benne (a fejléc alatt), és az elem
    /// bekerül. Null, ha nincs változás. A <paramref name="moved"/> a kijelölt gyökérelemek (a leszármazottak velük együtt
    /// mozognak), a <paramref name="delta"/> az eltolás.
    /// </summary>
    public static ICommand? ReparentOnMove(UmlModel model, Diagram diagram, IEnumerable<DiagramNode> moved, Vector2 delta,
        string regionName = "Region")
    {
        if (StateMachines.Of(model, diagram) is null) return null;

        var commands = new List<ICommand>();
        var nextZ = NextZOrder(diagram);
        var converted = new Dictionary<ElementId, UmlRegion>();   // az ejtéstől összetetté váló állapot -> új régiója
        var requiredSize = new Dictionary<ElementId, Vector2>();   // az ilyen állapotok eddig szükséges mérete
        var resizes = new Dictionary<ElementId, ICommand>();

        foreach (var root in moved)
        {
            // A határon álló be- és kilépési pont a tulajdonos állapottal marad.
            if (model.Find(root.ElementId) is not UmlVertex vertex) continue;
            if (vertex is UmlPseudostate { IsConnectionPoint: true }) continue;

            var family = StateMachineGeometry.Descendants(diagram, root.ElementId).ToList();
            var excluded = new HashSet<ElementId>(family.Select(n => n.ElementId)) { root.ElementId };
            var center = root.Position + delta + root.Size / 2f;
            var target = StateMachineGeometry.DropTargetAt(model, diagram, center, excluded);

            ElementId? newOwner;
            var becomesComposite = false;
            if (target is null)
            {
                newOwner = DefaultRegion(model, diagram)?.Id;
            }
            else if (converted.TryGetValue(target.ElementId, out var region))
            {
                newOwner = region.Id;
                becomesComposite = true;
            }
            else if (StateMachineGeometry.IsComposite(model, model.Find(target.ElementId)!))
            {
                newOwner = StateMachineGeometry.RegionAt(model, target, center)?.Id;
            }
            else
            {
                var state = (UmlState)model.Find(target.ElementId)!;
                region = new UmlRegion(ElementId.New()) { Name = regionName, OwnerId = state.Id };
                converted[target.ElementId] = region;
                commands.Add(new AddElementCommand(model, region, "Régió felvétele"));
                newOwner = region.Id;
                becomesComposite = true;
            }

            var newParent = target?.ElementId;
            if (newOwner is null) continue;
            if (newParent == root.ParentNodeId && newOwner == vertex.OwnerId) continue;

            if (becomesComposite && target is not null)
            {
                // Az elem a fejléc alá kerül, az állapot pedig akkorára nő, hogy elférjen benne.
                var header = StateMachineGeometry.HeaderHeightOf((UmlState)model.Find(target.ElementId)!);
                var wanted = root.Position + delta;
                var inside = Vector2.Max(wanted, target.Position + new Vector2(DropPadding, header + DropPadding));
                var needed = inside + root.Size + new Vector2(DropPadding) - target.Position;
                requiredSize[target.ElementId] = Vector2.Max(
                    requiredSize.GetValueOrDefault(target.ElementId, Vector2.Max(target.Size, StateMachineGeometry.CompositeSize)),
                    needed);

                // A Move parancs a kezdőállapotból számol, ezért az eltolás és a korrekció együtt adja a végső helyet.
                if (inside != wanted)
                    commands.Add(new MoveNodesCommand(family.Prepend(root), delta + (inside - wanted), "Áthelyezés"));
                resizes[target.ElementId] = new ResizeNodeCommand(target, target.Position, requiredSize[target.ElementId]);
            }

            commands.Add(new ReparentCommand(diagram, root, vertex, newParent, newOwner.Value, nextZ));
            nextZ += 1 + family.Count;
        }

        commands.AddRange(resizes.Values);
        return commands.Count == 0 ? null : new CompositeCommand("Áthelyezés", commands);
    }

    private static int NextZOrder(Diagram diagram) =>
        diagram.Nodes.Count == 0 ? 0 : diagram.Nodes.Max(n => n.ZOrder) + 1;

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>
/// Egy csomópont és leszármazottai új tartalmazóba kerülnek: a szülő csomópont és a modellelem tulajdonosa is vált,
/// a Z-sorrend pedig úgy áll be, hogy a gyerekek mindig a szülőjük fölött rajzolódjanak.
/// </summary>
public sealed class ReparentCommand : ICommand
{
    private readonly UmlElement _element;
    private readonly DiagramNode _node;
    private readonly ElementId? _oldParent, _newParent;
    private readonly ElementId? _oldOwner;
    private readonly ElementId _newOwner;
    private readonly List<(DiagramNode Node, int OldZ, int NewZ)> _z = new();

    public ReparentCommand(Diagram diagram, DiagramNode node, UmlElement element, ElementId? newParent, ElementId newOwner, int baseZ)
    {
        _node = node;
        _element = element;
        _oldParent = node.ParentNodeId;
        _newParent = newParent;
        _oldOwner = element.OwnerId;
        _newOwner = newOwner;
        Name = "Áthelyezés";

        // A gyökér és a leszármazottai a mélységük szerint kapnak egymás fölé növekvő Z-t.
        _z.Add((node, node.ZOrder, baseZ));
        var depth = new Dictionary<ElementId, int> { [node.ElementId] = 0 };
        foreach (var descendant in StateMachineGeometry.Descendants(diagram, node.ElementId))
        {
            depth[descendant.ElementId] = depth.GetValueOrDefault(descendant.ParentNodeId ?? node.ElementId) + 1;
            _z.Add((descendant, descendant.ZOrder, baseZ + depth[descendant.ElementId]));
        }
    }

    public string Name { get; }

    public void Execute()
    {
        _node.ParentNodeId = _newParent;
        _element.OwnerId = _newOwner;
        foreach (var (node, _, z) in _z) node.ZOrder = z;
    }

    public void Undo()
    {
        _node.ParentNodeId = _oldParent;
        _element.OwnerId = _oldOwner;
        foreach (var (node, z, _) in _z) node.ZOrder = z;
    }
}

/// <summary>Új diagram felvétele a modellbe (visszavonható). Állapotgép-diagramhoz az állapotgép is létrejön.</summary>
public sealed class AddDiagramCommand : ICommand
{
    private readonly UmlModel _model;
    private readonly Diagram _diagram;

    public AddDiagramCommand(UmlModel model, Diagram diagram, string name = "Diagram létrehozása")
    {
        _model = model;
        _diagram = diagram;
        Name = name;
    }

    public string Name { get; }
    public void Execute() => _model.Diagrams.Add(_diagram);
    public void Undo() => _model.Diagrams.Remove(_diagram);
}
