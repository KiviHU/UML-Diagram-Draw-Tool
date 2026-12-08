using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>A vászon eszközei. A Select a kijelölés/mozgatás, az Add* új elemet helyez el, a többi kapcsolatot húz.</summary>
public enum CanvasToolKind
{
    Select,
    AddClass, AddInterface, AddEnumeration, AddPackage,
    Association, Aggregation, Composition, Generalization, Dependency,

    // állapotgép-diagram
    AddState, AddCompositeState, AddSubmachineState,
    AddInitial, AddFinal, AddChoice, AddJunction, AddFork, AddJoin, AddTerminate,
    AddShallowHistory, AddDeepHistory, AddEntryPoint, AddExitPoint,
    Transition,

    // aktivitásdiagram (a sorrend számít: az Add* tagok összefüggő tartományt alkotnak)
    AddAction, AddCallActivity, AddActivityInitial, AddActivityFinal, AddFlowFinal, AddDecision, AddMerge,
    AddActivityFork, AddActivityJoin, AddObject, AddAcceptEvent, AddSendSignal, AddAcceptTime, AddPartition,
    ControlFlow,

    // szekvenciadiagram
    AddLifeline, AddActor,
    MessageSync, MessageAsync, MessageReply, MessageCreate, MessageDestroy,

    // használati eset diagram
    AddUseCaseActor, AddUseCase, AddSubject,
    UseCaseAssociation, UseCaseGeneralization, UseCaseInclude, UseCaseExtend,

    // osztálydiagram (a sorrend számít: a korábbi tartományokat nem bontja meg)
    Realization,

    // jegyzet és megszorítás: minden diagramtípuson
    AddNote, AddConstraint, NoteLink,

    // aktivitásdiagram: megszakítható régió és megszakító él
    AddInterruptibleRegion, InterruptingFlow,

    // szekvenciadiagram: kombinált fragmens (a meglévő üzenetek fölött húzva)
    FragmentAlt, FragmentOpt, FragmentLoop, FragmentPar,

    // aktivitásdiagram: további adatcsomópontok (az Add* tagok összefüggő tartomány) és folyamok
    AddDataStore, AddCentralBuffer, AddActivityParameter, AddInputPin, AddOutputPin, AddValuePin,
    AddExpansionInput, AddExpansionOutput,
    ObjectFlow, ExceptionFlow,

    // szekvenciadiagram: új ág (operandus) a kattintott kerethez
    FragmentOperand,
}

public static class CanvasTools
{
    public static bool IsPlacement(this CanvasToolKind kind) =>
        kind is CanvasToolKind.AddClass or CanvasToolKind.AddInterface
             or CanvasToolKind.AddEnumeration or CanvasToolKind.AddPackage
             or CanvasToolKind.AddNote or CanvasToolKind.AddConstraint
             || kind.IsStateElement() || kind.IsActivityElement() || kind.IsSequenceElement() || kind.IsUseCaseElement();

    /// <summary>A fragmens operátora az eszközből; null a nem fragmens-eszközöknél.</summary>
    public static InteractionOperator? FragmentOperatorOf(this CanvasToolKind kind) => kind switch
    {
        CanvasToolKind.FragmentAlt => InteractionOperator.Alt,
        CanvasToolKind.FragmentOpt => InteractionOperator.Opt,
        CanvasToolKind.FragmentLoop => InteractionOperator.Loop,
        CanvasToolKind.FragmentPar => InteractionOperator.Par,
        _ => null,
    };

    /// <summary>A használati eset diagram szereplőjét, használati esetét és rendszerhatárát létrehozó eszközök.</summary>
    public static bool IsUseCaseElement(this CanvasToolKind kind) =>
        kind is >= CanvasToolKind.AddUseCaseActor and <= CanvasToolKind.AddSubject;

    /// <summary>A használati eset diagram kapcsolat-eszközei.</summary>
    public static bool IsUseCaseConnectionTool(this CanvasToolKind kind) =>
        kind is >= CanvasToolKind.UseCaseAssociation and <= CanvasToolKind.UseCaseExtend;

    /// <summary>A kapcsolat fajtája a használati eset diagram eszközéből; null a többi eszköznél.</summary>
    public static UseCaseConnection? UseCaseConnectionOf(this CanvasToolKind kind) => kind switch
    {
        CanvasToolKind.UseCaseAssociation => UseCaseConnection.Association,
        CanvasToolKind.UseCaseGeneralization => UseCaseConnection.Generalization,
        CanvasToolKind.UseCaseInclude => UseCaseConnection.Include,
        CanvasToolKind.UseCaseExtend => UseCaseConnection.Extend,
        _ => null,
    };

    /// <summary>A szekvenciadiagram életvonalát vagy aktorát létrehozó eszközök.</summary>
    public static bool IsSequenceElement(this CanvasToolKind kind) =>
        kind is CanvasToolKind.AddLifeline or CanvasToolKind.AddActor;

    /// <summary>A szekvenciadiagram üzenetet húzó eszközei (életvonaltól életvonalig).</summary>
    public static bool IsMessageTool(this CanvasToolKind kind) =>
        kind is >= CanvasToolKind.MessageSync and <= CanvasToolKind.MessageDestroy;

    /// <summary>Az üzenet fajtája az eszközből; null a nem üzenet-eszközöknél.</summary>
    public static MessageKind? MessageKindOf(this CanvasToolKind kind) => kind switch
    {
        CanvasToolKind.MessageSync => MessageKind.Sync,
        CanvasToolKind.MessageAsync => MessageKind.Async,
        CanvasToolKind.MessageReply => MessageKind.Reply,
        CanvasToolKind.MessageCreate => MessageKind.Create,
        CanvasToolKind.MessageDestroy => MessageKind.Destroy,
        _ => null,
    };

    /// <summary>Az aktivitásdiagram csomópontjait és sávját létrehozó eszközök.</summary>
    public static bool IsActivityElement(this CanvasToolKind kind) =>
        kind is >= CanvasToolKind.AddAction and <= CanvasToolKind.AddPartition or CanvasToolKind.AddInterruptibleRegion
            or >= CanvasToolKind.AddDataStore and <= CanvasToolKind.AddExpansionOutput;

    /// <summary>Az aktivitás-csomópont fajtája az eszközből; null a partíciónál és a nem aktivitás-eszközöknél.</summary>
    public static ActivityNodeKind? ActivityKindOf(this CanvasToolKind kind) => kind switch
    {
        CanvasToolKind.AddAction => ActivityNodeKind.Action,
        CanvasToolKind.AddCallActivity => ActivityNodeKind.CallActivity,
        CanvasToolKind.AddActivityInitial => ActivityNodeKind.Initial,
        CanvasToolKind.AddActivityFinal => ActivityNodeKind.ActivityFinal,
        CanvasToolKind.AddFlowFinal => ActivityNodeKind.FlowFinal,
        CanvasToolKind.AddDecision => ActivityNodeKind.Decision,
        CanvasToolKind.AddMerge => ActivityNodeKind.Merge,
        CanvasToolKind.AddActivityFork => ActivityNodeKind.Fork,
        CanvasToolKind.AddActivityJoin => ActivityNodeKind.Join,
        CanvasToolKind.AddObject => ActivityNodeKind.Object,
        CanvasToolKind.AddAcceptEvent => ActivityNodeKind.AcceptEvent,
        CanvasToolKind.AddSendSignal => ActivityNodeKind.SendSignal,
        CanvasToolKind.AddAcceptTime => ActivityNodeKind.AcceptTimeEvent,
        CanvasToolKind.AddDataStore => ActivityNodeKind.DataStore,
        CanvasToolKind.AddCentralBuffer => ActivityNodeKind.CentralBuffer,
        CanvasToolKind.AddActivityParameter => ActivityNodeKind.ActivityParameter,
        CanvasToolKind.AddInputPin => ActivityNodeKind.InputPin,
        CanvasToolKind.AddOutputPin => ActivityNodeKind.OutputPin,
        CanvasToolKind.AddValuePin => ActivityNodeKind.ValuePin,
        CanvasToolKind.AddExpansionInput => ActivityNodeKind.ExpansionInput,
        CanvasToolKind.AddExpansionOutput => ActivityNodeKind.ExpansionOutput,
        _ => null,
    };

    /// <summary>Az állapotgép-diagram csúcspontjait létrehozó eszközök.</summary>
    public static bool IsStateElement(this CanvasToolKind kind) =>
        kind is >= CanvasToolKind.AddState and <= CanvasToolKind.AddExitPoint;

    public static bool IsRelationship(this CanvasToolKind kind) =>
        kind is CanvasToolKind.Association or CanvasToolKind.Aggregation or CanvasToolKind.Composition
             or CanvasToolKind.Generalization or CanvasToolKind.Dependency or CanvasToolKind.Transition or CanvasToolKind.Realization
             or CanvasToolKind.ControlFlow or CanvasToolKind.InterruptingFlow or CanvasToolKind.NoteLink
             or CanvasToolKind.ObjectFlow or CanvasToolKind.ExceptionFlow || kind.IsMessageTool() || kind.IsUseCaseConnectionTool();

    /// <summary>Az új modellelem az eszköz fajtája szerint. Az elnevezés a hívó dolga (a Core nem tartalmaz szöveget).</summary>
    public static UmlElement CreateElement(CanvasToolKind kind, string name)
    {
        var id = ElementId.New();
        return kind switch
        {
            CanvasToolKind.AddClass => new UmlClass(id) { Name = name },
            CanvasToolKind.AddInterface => new UmlInterface(id) { Name = name },
            CanvasToolKind.AddEnumeration => new UmlEnumeration(id) { Name = name },
            CanvasToolKind.AddPackage => new UmlPackage(id) { Name = name },
            CanvasToolKind.AddNote => new UmlNote(id) { Text = name },
            CanvasToolKind.AddConstraint => new UmlNote(id) { Text = name, IsConstraint = true },
            CanvasToolKind.AddState or CanvasToolKind.AddCompositeState => new UmlState(id) { Name = name },
            CanvasToolKind.AddSubmachineState => new UmlSubmachineState(id) { Name = name },
            CanvasToolKind.AddFinal => new UmlFinalState(id) { Name = name },
            CanvasToolKind.AddInitial => new UmlPseudostate(id, PseudostateKind.Initial) { Name = name },
            CanvasToolKind.AddChoice => new UmlPseudostate(id, PseudostateKind.Choice) { Name = name },
            CanvasToolKind.AddJunction => new UmlPseudostate(id, PseudostateKind.Junction) { Name = name },
            CanvasToolKind.AddFork => new UmlPseudostate(id, PseudostateKind.Fork) { Name = name },
            CanvasToolKind.AddJoin => new UmlPseudostate(id, PseudostateKind.Join) { Name = name },
            CanvasToolKind.AddTerminate => new UmlPseudostate(id, PseudostateKind.Terminate) { Name = name },
            CanvasToolKind.AddShallowHistory => new UmlPseudostate(id, PseudostateKind.ShallowHistory) { Name = name },
            CanvasToolKind.AddDeepHistory => new UmlPseudostate(id, PseudostateKind.DeepHistory) { Name = name },
            CanvasToolKind.AddEntryPoint => new UmlPseudostate(id, PseudostateKind.EntryPoint) { Name = name },
            CanvasToolKind.AddExitPoint => new UmlPseudostate(id, PseudostateKind.ExitPoint) { Name = name },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>
    /// Az újonnan rajzolt asszociáció a célvég felé navigálható, ezért a célvégén nyílhegy áll: papíron és a
    /// Modelióban is így derül ki egyértelműen, hogy honnan hová kötöttük. Az iránytalan változat a
    /// tulajdonságoknál a két végpont navigálhatóságának bekapcsolásával állítható vissza.
    /// </summary>
    private static UmlAssociation Directed(UmlAssociation association)
    {
        association.Navigable1 = false;
        association.Navigable2 = true;
        return association;
    }

    /// <summary>
    /// Kapcsolat a forrás és a cél elem között. Az aggregáció és kompozíció rombusza a forrás ("egész") oldalán áll,
    /// az általánosításnál a forrás a leszármazott, a függőségnél a kliens.
    /// </summary>
    public static UmlRelationship CreateRelationship(CanvasToolKind kind, ElementId source, ElementId target)
    {
        var id = ElementId.New();
        return kind switch
        {
            CanvasToolKind.Association => Directed(new UmlAssociation(id, source, target)),
            CanvasToolKind.Aggregation => Directed(new UmlAssociation(id, source, target) { Aggregation = AggregationKind.Shared }),
            CanvasToolKind.Composition => Directed(new UmlAssociation(id, source, target) { Aggregation = AggregationKind.Composite }),
            CanvasToolKind.Generalization => new UmlGeneralization(id, source, target),
            CanvasToolKind.Dependency => new UmlDependency(id, source, target),
            CanvasToolKind.Realization => new UmlRealization(id, source, target),
            CanvasToolKind.Transition => new UmlTransition(id, source, target),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}

/// <summary>
/// Kapcsolatrajzoló eszköz: nyomás a forrás elemen, húzás, felengedés a célelemen. Húzás közben csak előnézeti vonal
/// van (<see cref="PreviewLine"/>), a modell a felengedéskor egyetlen parancsban változik.
/// </summary>
public sealed class EdgeTool
{
    private readonly Diagram _diagram;
    private readonly UmlModel _model;
    private readonly CommandStack _stack;
    private readonly Selection _selection;
    private readonly Viewport _viewport;
    private ElementId? _source;
    private Vector2 _current;
    private EdgeAnchor? _sourceAnchor;
    private EdgeAnchor? _targetAnchor;

    /// <summary>A rögzítési pontra ragadás távolsága képernyőpixelben.</summary>
    public const float PortSnapPixels = 14f;

    public EdgeTool(Diagram diagram, UmlModel model, CommandStack stack, Selection selection, Viewport viewport)
    {
        _diagram = diagram;
        _model = model;
        _stack = stack;
        _selection = selection;
        _viewport = viewport;
    }

    public CanvasToolKind Kind { get; set; } = CanvasToolKind.Association;

    /// <summary>A csomópont találati területe (a jelölésrajzolótól); alapértelmezés a befoglaló téglalap.</summary>
    public Func<DiagramNode, Vector2, bool>? HitArea { get; set; }

    /// <summary>Az él vonala, ha a jelölés számolja (szekvenciadiagram); null: az általános vonal.</summary>
    public Func<DiagramEdge, List<Vector2>?>? RouteOf { get; set; }

    /// <summary>
    /// Üzenet felvétele a szekvenciadiagramon: a hívó (az AppState) a fajtából, a két életvonalból és a felengedés helyéből
    /// (a sor adja a beszúrási pontot) készít parancsot, és az új üzenet azonosítóját. Null: nem vehető fel.
    /// </summary>
    public Func<CanvasToolKind, ElementId, ElementId, Vector2, (ICommand Command, ElementId EdgeId)?>? MessageFactory { get; set; }
    public bool IsDragging => _source is not null;

    /// <summary>A húzott kapcsolat forráselemének azonosítója; null, ha nincs húzás.</summary>
    public ElementId? Source => _source;

    /// <summary>Az utolsó elutasított átmenet oka (a vászon üzenetet adhat róla); None, ha az utolsó sikerült.</summary>
    public TransitionIssue LastIssue { get; private set; }

    /// <summary>Az utolsó elutasított aktivitásél oka; None, ha az utolsó sikerült.</summary>
    public ActivityEdgeIssue LastActivityIssue { get; private set; }

    /// <summary>Az utolsó elutasított használati eset-kapcsolat oka; None, ha az utolsó sikerült.</summary>
    public UseCaseConnectionIssue LastUseCaseIssue { get; private set; }

    /// <summary>Az előnézeti vonal: a forrás doboz határától az egérig. Null, ha nincs húzás.</summary>
    public (Vector2 From, Vector2 To)? PreviewLine
    {
        get
        {
            if (_source is not { } id) return null;
            var node = _diagram.Nodes.FirstOrDefault(n => n.ElementId == id);
            if (node is null) return null;
            var from = _sourceAnchor is { } anchor ? EdgeRouter.PointOn(node, anchor) : EdgeGeometry.BoxExit(node, _current);
            return (from, _current);
        }
    }

    /// <summary>A csomópont, amelyre a felengedéskor a kapcsolat csatlakozna (a vászon kiemelheti).</summary>
    public ElementId? Target { get; private set; }

    /// <summary>A kiválasztott rögzítési pont a forrás dobozán (derékszögű diagramon); null: automatikus.</summary>
    public EdgeAnchor? SourceAnchor => _sourceAnchor;

    /// <summary>A célnál a kurzorhoz ragadt rögzítési pont (derékszögű diagramon); null: automatikus.</summary>
    public EdgeAnchor? TargetAnchor => _targetAnchor;

    /// <summary>A kurzor alatti doboz rögzítési pontja, ha elég közel van hozzá; csak derékszögű diagramon.</summary>
    private EdgeAnchor? PortAt(ElementId? nodeId, Vector2 world)
    {
        if (nodeId is not { } id || !EdgeGeometry.IsOrthogonal(_diagram)) return null;
        var node = _diagram.Nodes.FirstOrDefault(n => n.ElementId == id);
        return node is null ? null : EdgeRouter.NearestPort(node, world, PortSnapPixels / _viewport.Scale, _diagram.IsCenterOnly(node));
    }

    public void MouseDown(Vector2 world)
    {
        Cancel();
        var hit = NodeAt(world);
        if (hit is null) return;
        _source = hit;
        _current = world;
        _sourceAnchor = PortAt(hit, world);
        _selection.SelectNode(hit.Value);
    }

    public void MouseMove(Vector2 world)
    {
        if (_source is null) return;
        _current = world;
        Target = NodeAt(world);
        _targetAnchor = PortAt(Target, world);
    }

    /// <summary>Felengedés: igaz, ha létrejött a kapcsolat.</summary>
    public bool MouseUp(Vector2 world)
    {
        if (_source is not { } source) return false;
        MouseMove(world);
        var target = Target;
        var sourceAnchor = _sourceAnchor;
        var targetAnchor = _targetAnchor;
        Cancel();

        // Az asszociáció és az átmenet visszahurkolhat az elemre, a többi kapcsolat önmagára nem értelmes.
        if (target is null
            || (target == source && Kind is not (CanvasToolKind.Association or CanvasToolKind.Transition or CanvasToolKind.ControlFlow)
                && !Kind.IsMessageTool() && !Kind.IsUseCaseConnectionTool()))
            return false;

        // A jegyzet és bármely más elem összekötése (a jegyzetek egymással nem köthetők).
        if (Kind == CanvasToolKind.NoteLink)
        {
            if (NoteCommands.Link(_model, _diagram, source, target.Value) is not { } linked) return false;
            _stack.Execute(linked.Command);
            _selection.SelectEdge(linked.Link.Id);
            return true;
        }

        // Az interfész megvalósítása osztálytól interfész felé húzható.
        if (Kind == CanvasToolKind.Realization
            && !(_model.Find(source) is UmlClass && _model.Find(target.Value) is UmlInterface))
            return false;

        if (Kind.IsMessageTool())
        {
            // A szekvenciadiagramon a felengedés magassága dönti el, hová kerül az üzenet az időrendben.
            if (MessageFactory?.Invoke(Kind, source, target.Value, world) is not { } created) return false;
            _stack.Execute(created.Command);
            _selection.SelectEdge(created.EdgeId);
            return true;
        }

        if (Kind.UseCaseConnectionOf() is { } connection)
        {
            LastUseCaseIssue = UseCaseCommands.CheckConnection(_model, connection, source, target.Value);
            if (LastUseCaseIssue != UseCaseConnectionIssue.None) return false;
            var created = UseCaseCommands.Connect(_model, _diagram, connection, source, target.Value);
            _stack.Execute(created.Command);
            _selection.SelectEdge(created.Relationship.Id);
            return true;
        }

        if (Kind == CanvasToolKind.InterruptingFlow)
        {
            LastActivityIssue = ActivityCommands.CheckInterruptingEdge(_model, _diagram, source, target.Value);
            if (LastActivityIssue != ActivityEdgeIssue.None) return false;
            _stack.Execute(ActivityCommands.ConnectInterrupting(_model, _diagram, source, target.Value));
            _selection.SelectEdge(_diagram.Edges[^1].ElementId);
            return true;
        }

        if (Kind is CanvasToolKind.ObjectFlow or CanvasToolKind.ExceptionFlow)
        {
            var exception = Kind == CanvasToolKind.ExceptionFlow;
            LastActivityIssue = exception
                ? ActivityCommands.CheckExceptionHandler(_model, source, target.Value)
                : ActivityCommands.CheckObjectFlow(_model, source, target.Value);
            if (LastActivityIssue != ActivityEdgeIssue.None) return false;
            _stack.Execute(exception
                ? ActivityCommands.ConnectExceptionHandler(_model, _diagram, source, target.Value)
                : ActivityCommands.ConnectObjectFlow(_model, _diagram, source, target.Value));
            _selection.SelectEdge(_diagram.Edges[^1].ElementId);
            return true;
        }

        if (Kind == CanvasToolKind.ControlFlow)
        {
            LastActivityIssue = ActivityCommands.CheckEdge(_model, source, target.Value);
            if (LastActivityIssue != ActivityEdgeIssue.None) return false;
            _stack.Execute(ActivityCommands.Connect(_model, _diagram, source, target.Value));
            _selection.SelectEdge(_diagram.Edges[^1].ElementId);
            return true;
        }

        var relationship = CanvasTools.CreateRelationship(Kind, source, target.Value);
        if (relationship is UmlTransition transition)
        {
            LastIssue = StateMachineCommands.CheckTransition(_model, source, target.Value);
            if (LastIssue != TransitionIssue.None) return false;
            _stack.Execute(StateMachineCommands.Connect(_model, _diagram, transition));
        }
        else
        {
            _stack.Execute(ClassDiagramCommands.Connect(_model, _diagram, relationship, sourceAnchor, targetAnchor));
        }
        _selection.SelectEdge(relationship.Id);
        return true;
    }

    public void Cancel()
    {
        _source = null;
        Target = null;
        _sourceAnchor = null;
        _targetAnchor = null;
    }

    private ElementId? NodeAt(Vector2 world)
    {
        // Kapcsolat húzásakor csak a csomópontok számítanak célnak: egy másik élre (például egy meglévő üzenet végére) felengedve
        // is a csomóponton kell landolni, ezért az éleket nem vizsgáljuk.
        foreach (var node in HitTester.TopToBottom(_diagram))
            if (HitArea?.Invoke(node, world) ?? HitTester.Contains(node, world)) return node.ElementId;
        return null;
    }
}
