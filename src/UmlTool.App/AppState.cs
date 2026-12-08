using UmlTool.Core.Commands;
using UmlTool.Core.Validation;
using CoreClipboard = UmlTool.Core.Commands.Clipboard;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;

namespace UmlTool.App;

/// <summary>A megnyitott projekt állapota: modell, visszavonási verem, kijelölés. A UI csak ezt olvassa és parancson át módosítja.</summary>
public sealed class AppState
{
    private readonly UmlProjectStore _store = new();
    private Selection _selection = new();
    private Viewport _viewport = new();

    private readonly RecoveryStore? _recovery;
    private int _revision;
    private int _savedRevision;
    private int _autosavedRevision = -1;
    private DateTime _lastAutosaveUtc = DateTime.MinValue;

    /// <summary>
    /// A helyreállítási tároló nélkül az automatikus mentés és a helyreállítás kikapcsolt (a tesztek így nem érintik a felhasználó
    /// adatmappáját). Az alkalmazás a felhasználói adatmappa tárolóját adja át.
    /// </summary>
    public AppState(RecoveryStore? recovery = null)
    {
        _recovery = recovery;
        ResetToEmpty();
    }

    public UmlModel Model { get; private set; } = new();
    public CommandStack Stack { get; private set; } = new();
    public Diagram? ActiveDiagram { get; private set; }

    /// <summary>Egy megnyitott diagram (fül) állapota: saját nézet, kijelölés és eszközök, így a váltás nem veszít el semmit.</summary>
    private sealed class Tab
    {
        public required Diagram Diagram { get; init; }
        public required Viewport Viewport { get; init; }
        public required Selection Selection { get; init; }
        public required SelectTool SelectTool { get; init; }
        public required EdgeTool EdgeTool { get; init; }
        public CanvasToolKind ActiveTool { get; set; } = CanvasToolKind.Select;
    }

    private readonly List<Tab> _tabs = new();

    /// <summary>A fülekben megnyitott diagramok, megnyitási sorrendben.</summary>
    public IReadOnlyList<Diagram> OpenDiagrams => _tabs.Select(t => t.Diagram).ToList();
    public string? FilePath { get; private set; }

    /// <summary>A modellböngészőből éppen a vászonra húzott állapotgép (az ImGui húzás-hasznosadata csak jelzés).</summary>
    public ElementId? DraggedMachine { get; set; }

    /// <summary>A modellböngészőben rákattintott elem, ha az nincs a diagramon (pl. csomag).</summary>
    public ElementId? FocusedElement { get; set; }

    public Selection Selection => _selection;

    /// <summary>Az utolsó sikertelen fájlművelet szövege; a UI megjeleníti, majd törli.</summary>
    public string? LastError { get; set; }

    /// <summary>A vászon nézetablaka (nagyítás, eltolás); projektenként új.</summary>
    public Viewport Viewport => _viewport;

    /// <summary>Az aktív diagram eszközei; null, ha nincs diagram. Minden projektváltáskor újak készülnek.</summary>
    public SelectTool? SelectTool { get; private set; }
    public EdgeTool? EdgeTool { get; private set; }

    public CanvasToolKind ActiveTool { get; set; } = CanvasToolKind.Select;

    /// <summary>A modell validációs hibái; a modell minden változása (parancs, megnyitás) után frissül.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; private set; } = Array.Empty<ValidationIssue>();

    public void RefreshIssues() => Issues = ModelValidator.Validate(Model);

    // ---- vágólap ----

    /// <summary>A másolt elemek (osztálydiagram-elemek); a beillesztés ebből készít új példányokat.</summary>
    public ClipboardSnapshot? Clipboard { get; private set; }

    private int _pasteCount;

    /// <summary>Csak ugyanolyan fajtájú diagramba lehet beilleszteni, mint ahonnan a másolat származik (osztály vagy aktivitás).</summary>
    public bool CanPaste => Clipboard is not null && ActiveDiagram is { } diagram
        && diagram.Kind is DiagramKind.Class or DiagramKind.Activity && Clipboard.Kind == diagram.Kind;

    /// <summary>A kijelölt csomópontok másolása. Hamis, ha nincs másolható elem (például állapotgépen vagy üres kijelölésnél).</summary>
    public bool CopySelection()
    {
        if (ActiveDiagram is null || CoreClipboard.Copy(Model, ActiveDiagram, Selection.Nodes) is not { } snapshot) return false;
        Clipboard = snapshot;
        _pasteCount = 0;
        return true;
    }

    /// <summary>Kivágás: másolás, majd törlés a modellből egyetlen visszavonási lépésben.</summary>
    public bool CutSelection()
    {
        if (!CopySelection() || SelectTool?.DeleteSelected(Model, fromModel: true) is not { } delete) return false;
        Stack.Execute(delete);
        Selection.Prune(ActiveDiagram!);
        return true;
    }

    /// <summary>Beillesztés: minden beillesztés kicsit odébb kerül, hogy a példányok ne takarják egymást. Az új elemek kijelölődnek.</summary>
    public bool Paste()
    {
        if (!CanPaste || Clipboard is null || ActiveDiagram is null) return false;

        var offset = new System.Numerics.Vector2(24, 24) * ++_pasteCount;
        var result = CoreClipboard.Paste(Model, ActiveDiagram, Clipboard, offset, CopyName);
        Stack.Execute(result.Command);
        Selection.SelectNodes(result.NewNodeIds, additive: false);
        return true;
    }

    /// <summary>A másolat egyedi neve: "Név_copy", ütközésnél "Név_copy2", …</summary>
    public string? CopyName(string? name)
    {
        var baseName = (name ?? "") + "_copy";
        var candidate = baseName;
        for (var n = 2; Model.Elements.Any(e => e.Name == candidate); n++) candidate = baseName + n;
        return candidate;
    }

    // ---- mentés ----

    /// <summary>Mentés a megnyitott fájlba (Ctrl+S). Hamis, ha még nincs fájl: ilyenkor a hívó a "Mentés másként" párbeszédet nyitja.</summary>
    public bool SaveToCurrentFile()
    {
        if (FilePath is not { } path) return false;
        Save(path);
        return true;
    }

    /// <summary>Import után igaz: a vászon az első rajzoláskor a tartalomhoz méretezi a dobozokat és kitölti vele a nézetet.</summary>
    public bool NeedsFit { get; set; }

    /// <summary>Igaz, ha a vászon a következő rajzoláskor a nézetet a diagram tartalmához illessze (a dobozokat nem méretezi).</summary>
    public bool FitViewRequested { get; set; }

    /// <summary>Egyedi alapnév új elemhez: "Osztály1", "Osztály2", …</summary>
    public string NewName(string baseName)
    {
        var n = 1;
        while (Model.Elements.Any(e => e.Name == baseName + n)) n++;
        return baseName + n;
    }

    /// <summary>Új, üres diagram a modellben (visszavonható); állapotgép-diagramhoz az állapotgép és az első régiója is létrejön.</summary>
    public void NewDiagram(DiagramKind kind)
    {
        var key = kind switch
        {
            DiagramKind.StateMachine => "diagram.defaultName.stateMachine",
            DiagramKind.Activity => "diagram.defaultName.activity",
            DiagramKind.Sequence => "diagram.defaultName.sequence",
            DiagramKind.UseCase => "diagram.defaultName.useCase",
            _ => "diagram.defaultName.class",
        };
        var baseName = Localization.Loc.T(key);
        var n = 1;
        while (Model.Diagrams.Any(d => d.Name == baseName + " " + n)) n++;

        var diagram = new Diagram(ElementId.New(), baseName + " " + n, kind);
        var commands = new List<ICommand> { new AddDiagramCommand(Model, diagram, Localization.Loc.T("command.newDiagram")) };
        if (kind == DiagramKind.StateMachine)
            commands.Insert(0, StateMachineCommands.CreateMachine(Model, diagram, diagram.Name, Localization.Loc.T("model.stateMachineRegion")).Command);
        else if (kind == DiagramKind.Activity && ActivityCommands.CreateActivity(Model, diagram, diagram.Name) is { } createActivity)
            commands.Insert(0, createActivity);
        else if (kind == DiagramKind.Sequence && SequenceCommands.CreateInteraction(Model, diagram, diagram.Name) is { } createInteraction)
            commands.Insert(0, createInteraction);

        Stack.Execute(new CompositeCommand(Localization.Loc.T("command.newDiagram"), commands));
        ActivateDiagram(diagram);
    }

    /// <summary>
    /// Diagram megnyitása vagy a már nyitott fülére váltás. Minden fülnek saját nézete, kijelölése és eszköze van, ezek váltáskor
    /// megmaradnak; új fül nézete a tartalomhoz illeszkedik. Null: nincs aktív diagram.
    /// </summary>
    public void ActivateDiagram(Diagram? diagram)
    {
        // A kilépő fül eszközválasztását megőrizzük.
        if (ActiveDiagram is not null && _tabs.FirstOrDefault(t => t.Diagram == ActiveDiagram) is { } leaving)
            leaving.ActiveTool = ActiveTool;

        ActiveDiagram = diagram;
        FocusedElement = null;
        NeedsFit = false;

        if (diagram is null)
        {
            _selection = new Selection();
            _viewport = new Viewport { DpiScale = 1f };
            SelectTool = null;
            EdgeTool = null;
            ActiveTool = CanvasToolKind.Select;
            FitViewRequested = false;
            return;
        }

        var tab = _tabs.FirstOrDefault(t => t.Diagram == diagram);
        var isNew = tab is null;
        if (tab is null)
        {
            tab = CreateTab(diagram);
            _tabs.Add(tab);
        }

        _selection = tab.Selection;
        _viewport = tab.Viewport;
        SelectTool = tab.SelectTool;
        EdgeTool = tab.EdgeTool;
        ActiveTool = tab.ActiveTool;
        FitViewRequested = isNew && diagram.Nodes.Count > 0;
    }

    private Tab CreateTab(Diagram diagram)
    {
        var selection = new Selection();
        selection.Changed += () => { if (ReferenceEquals(_selection, selection)) FocusedElement = null; };
        var viewport = new Viewport { DpiScale = 1f }; // az ImGui koordinátái logikai pontok, a HiDPI-t a backend kezeli

        var notation = Notations.For(diagram.Kind);
        diagram.PortStyleOf = node => notation.PortStyleOf(node, Model);
        var select = new SelectTool(diagram, Stack, selection, viewport)
        {
            Sizing = node => notation.SizingOf(node, Model),
            HitArea = (node, point) => notation.HitsNode(node, diagram, Model, point),
            RouteOf = edge => notation.RouteOf(edge, diagram, Model),
            AllowWaypoints = notation.AllowsWaypoints,
        };
        if (diagram.Kind == DiagramKind.Sequence)
        {
            select.MoveEdgeTo = (edge, world) => MoveMessageTo(diagram, edge, world);
            select.RelatedEdges = ids => RepliesOf(diagram, ids);
        }
        if (diagram.Kind == DiagramKind.StateMachine)
            select.AfterMove = (roots, delta) => StateMachineCommands.ReparentOnMove(Model, diagram, roots, delta,
                Localization.Loc.T("model.stateMachineRegion"));
        else if (diagram.Kind == DiagramKind.Activity)
        {
            select.AfterMove = (roots, delta) =>
            {
                var commands = new[]
                {
                    ActivityCommands.ReassignPartitions(Model, diagram, roots, delta),
                    ActivityCommands.AttachPins(Model, diagram, roots, delta),
                }.OfType<ICommand>().ToArray();
                return commands.Length == 0 ? null : new CompositeCommand("Mozgatás", commands);
            };
            select.AfterResize = (node, position, size) => ActivityCommands.FollowResize(Model, diagram, node, position, size);
        }
        else if (diagram.Kind == DiagramKind.UseCase)
            select.AfterMove = (roots, delta) => UseCaseCommands.ReassignSubjects(Model, diagram, roots, delta);

        var edges = new EdgeTool(diagram, Model, Stack, selection, viewport)
        {
            HitArea = (node, point) => notation.HitsNode(node, diagram, Model, point),
            RouteOf = edge => notation.RouteOf(edge, diagram, Model),
            MessageFactory = diagram.Kind == DiagramKind.Sequence ? (kind, source, target, world) => CreateMessage(diagram, kind, source, target, world) : null,
        };
        return new Tab { Diagram = diagram, Viewport = viewport, Selection = selection, SelectTool = select, EdgeTool = edges };
    }

    /// <summary>
    /// Új üzenet a szekvenciadiagramon: a felengedés magassága adja a sort, a sor a tárolót (az interakciót vagy egy fragmens
    /// operandusát) és az időrendi helyet. Null, ha az üzenet nem vehető fel (nem életvonal, kétszeri létrehozás stb.).
    /// </summary>
    private (ICommand Command, ElementId EdgeId)? CreateMessage(Diagram diagram, CanvasToolKind tool, ElementId source, ElementId target,
        System.Numerics.Vector2 world)
    {
        if (Sequences.Of(Model, diagram) is not { } interaction || tool.MessageKindOf() is not { } kind) return null;
        if (SequenceCommands.CheckMessage(Model, interaction.Id, source, target, kind) != MessageIssue.None) return null;

        var view = SequenceView.Of(diagram, Model);
        var row = view.RowAtY(world.Y);
        var (container, _) = view.Timeline.InsertionPoint(row);
        var (order, _) = view.Timeline.OrderAt(Model, row);
        var name = kind is MessageKind.Sync or MessageKind.Async ? Localization.Loc.T("new.message") : null;

        var operand = container == interaction.Id ? null : (ElementId?)container;

        // A szinkron hívás a választ is magával hozza (a hívó megvárja a végrehajtást); a többi üzenet egyedül áll.
        if (kind == MessageKind.Sync)
        {
            var (syncCommand, call, _) = SequenceCommands.AddSyncCall(Model, diagram, interaction, source, target, name, order, operand);
            return (syncCommand, call.Id);
        }

        var (command, message) = SequenceCommands.AddMessage(Model, diagram, interaction, source, target, kind, name, order, operand);
        return (command, message.Id);
    }

    /// <summary>
    /// Az üzenet áthúzása másik sorba a szekvenciadiagramon: az egér magassága adja az új időrendi helyet (és a tárolót, ha
    /// fragmensbe vagy onnan ki húzzuk). Null, ha nem változik semmi vagy a hívás–válasz sorrend sérülne.
    /// </summary>
    private ICommand? MoveMessageTo(Diagram diagram, DiagramEdge edge, System.Numerics.Vector2 world)
    {
        if (Sequences.Of(Model, diagram) is not { } interaction || Model.Find(edge.ElementId) is not UmlMessage message) return null;

        var view = SequenceView.Of(diagram, Model);
        if (view.PinnedBarOf(message.Id) is { } pinned) return MovePinnedReply(diagram, pinned.Call, world.Y);
        return ReorderMessage(view, interaction, message, world.Y);
    }

    private ICommand? ReorderMessage(SequenceView view, UmlInteraction interaction, UmlMessage message, float y)
    {
        var row = view.RowAtY(y);
        var (container, _) = view.Timeline.InsertionPoint(row);
        var (order, next) = view.Timeline.OrderAt(Model, row, message.Id);
        return SequenceCommands.MoveMessageTo(Model, interaction.Id, message, order, next, container);
    }

    /// <summary>
    /// A rögzített válasz és a sáv aljának együttes húzása. Ha a hely más sorrendet jelent, a válasz átkerül oda; egyébként a sáv
    /// (és vele a válasz) hosszabb vagy rövidebb lesz. Üzenet fölé nem csúszhat: köztes helyen legfeljebb fél sort mozdul.
    /// </summary>
    public ICommand? MovePinnedReply(Diagram diagram, ElementId callId, float y)
    {
        var view = SequenceView.Of(diagram, Model);
        if (Sequences.Of(Model, diagram) is not { } interaction || Model.Find(callId) is not UmlMessage call
            || view.BarOf(callId) is not { Reply: { } replyId } bar || Model.Find(replyId) is not UmlMessage reply) return null;

        if (ReorderMessage(view, interaction, reply, y) is { } reorder)
            return new CompositeCommand(reorder.Name, new[] { reorder, SequenceCommands.SetBarOffset(call, 0f) });

        const float half = SequenceView.RowGap / 2f - 4f;
        var offset = Math.Max(y - bar.NaturalBottom, -half);
        if (view.Timeline.Rows.Skip(view.Timeline.RowOf(replyId) + 1).Any(r => r.Message is not null)) offset = Math.Min(offset, half);
        if (MathF.Abs(offset) < 8f) offset = 0f;
        return offset == call.BarOffset ? null : SequenceCommands.SetBarOffset(call, offset);
    }

    /// <summary>A szinkron hívással együtt törlendő válaszok (a hívás törlése nem hagyhat árva visszatérési nyilat).</summary>
    private IEnumerable<ElementId> RepliesOf(Diagram diagram, IReadOnlyCollection<ElementId> selectedEdges)
    {
        if (Sequences.Of(Model, diagram) is not { } interaction) yield break;
        foreach (var id in selectedEdges)
            if (SequenceCommands.ReplyOf(Model, interaction.Id, id) is { } reply)
                yield return reply;
    }

    /// <summary>
    /// A diagram fülének bezárása (a diagram a modellben marad). Ha az aktív fület zárjuk, a szomszédos fül lép be,
    /// és ha ez volt az utolsó, nincs aktív diagram.
    /// </summary>
    public void CloseDiagram(Diagram diagram)
    {
        var index = _tabs.FindIndex(t => t.Diagram == diagram);
        if (index < 0) return;

        var wasActive = diagram == ActiveDiagram;
        _tabs.RemoveAt(index);
        if (!wasActive) return;

        ActiveDiagram = null; // a kilépő fül már nincs a listában
        ActivateDiagram(_tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)].Diagram);
    }

    public void NewProject()
    {
        ResetToEmpty();
        ClearRecovery();
    }

    private void ResetToEmpty()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), Localization.Loc.T("diagram.defaultName"), DiagramKind.Class);
        model.Diagrams.Add(diagram);
        Replace(model, diagram, null);
    }

    // ---- módosítottság, automatikus mentés és helyreállítás ----

    /// <summary>Igaz, ha a modell a legutóbbi mentés (vagy megnyitás) óta változott. Az importált projekt már megnyitáskor módosított (még nincs fájlja).</summary>
    public bool IsDirty => _revision != _savedRevision;

    /// <summary>
    /// Amíg igaz, a helyreállítási tároló érintetlen marad: az indításkor felkínált helyreállításról a felhasználó még nem döntött,
    /// ezért sem az automatikus mentés, sem egy megnyitás nem írhatja felül vagy törölheti.
    /// </summary>
    public bool RecoveryHold { get; set; }

    /// <summary>Az előző munkamenet helyreállítási mentésének adatai; null, ha nincs.</summary>
    public RecoveryInfo? PendingRecovery => _recovery?.TryRead();

    /// <summary>
    /// Automatikus mentés, ha érdemes: be van kapcsolva, a modell módosított és az utolsó mentés óta változott, és eltelt az időköz.
    /// Igaz, ha mentett. Az időt a hívó adja (tesztelhető), az időköz legalább 5 másodperc.
    /// </summary>
    public bool TryAutosave(DateTime nowUtc, bool enabled, int intervalSeconds)
    {
        if (_recovery is null || RecoveryHold || !enabled || !IsDirty || _revision == _autosavedRevision) return false;
        if ((nowUtc - _lastAutosaveUtc).TotalSeconds < Math.Max(5, intervalSeconds)) return false;

        var saved = _recovery.Write(Model, FilePath, nowUtc);
        _lastAutosaveUtc = nowUtc; // a sikertelen kísérlet után sem próbálkozunk minden képkockán
        if (saved) _autosavedRevision = _revision;
        return saved;
    }

    /// <summary>A helyreállítási mentés betöltése: a projekt módosítottként nyílik meg, az eredeti fájlnévvel (ha volt), így a Ctrl+S oda ment. Igaz, ha sikerült.</summary>
    public bool RestoreRecovery()
    {
        var loaded = false;
        if (_recovery?.TryRead() is { } info)
        {
            Run(() =>
            {
                var project = _recovery.Load();
                Replace(project.Model, project.Diagrams.FirstOrDefault(), info.OriginalPath);
                _savedRevision = -1;
                loaded = true;
            });
        }

        RecoveryHold = false;
        if (!loaded) _recovery?.Clear(); // a sérült mentést nem kínáljuk fel újra
        return loaded;
    }

    /// <summary>A helyreállítási mentés elvetése (a felhasználó döntött, vagy szándékos kilépés).</summary>
    public void DiscardRecovery()
    {
        RecoveryHold = false;
        _recovery?.Clear();
    }

    private void ClearRecovery()
    {
        if (!RecoveryHold) _recovery?.Clear();
    }

    public void ImportXmi(string path)
    {
        Run(() =>
        {
            var result = XmiFileKind.Detect(path) switch
            {
                XmiDiagramKind.StateMachine => XmiStateMachineMapper.Map(new EclipseUML2Integration.XmiStateMachineDiagramImporter().Import(path)),
                XmiDiagramKind.Activity => XmiActivityMapper.Map(new EclipseUML2Integration.XmiActivityDiagramImporter().Import(path)),
                XmiDiagramKind.Sequence => XmiSequenceMapper.Map(new EclipseUML2Integration.XmiSequenceDiagramImporter().Import(path)),
                XmiDiagramKind.UseCase => XmiUseCaseMapper.Map(new EclipseUML2Integration.XmiUseCaseDiagramImporter().Import(path)),
                _ => XmiToCoreMapper.Map(new EclipseUML2Integration.XmiClassDiagramImporter().Import(path)),
            };
            Replace(result.Model, result.Diagram, null);
            NeedsFit = true;
            _savedRevision = -1; // az importált projektnek még nincs fájlja: mentetlen
            ClearRecovery();
        });
    }

    /// <summary>Kiterjesztés szerint: .xmi/.uml importál, minden más projektfájlként nyílik meg.</summary>
    public void OpenFromPath(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".xmi" or ".uml") ImportXmi(path);
        else Open(path);
    }

    public void Open(string path)
    {
        Run(() =>
        {
            var project = _store.Load(path);
            Replace(project.Model, project.Diagrams.FirstOrDefault(), path);
            ClearRecovery();
        });
    }

    /// <summary>XMI export (Eclipse UML2 / Modelio nyelvjárás); a modell nem változik, a hiba a LastError-ban jelenik meg.</summary>
    public void ExportXmi(string path) => Run(() => XmiCoreExporter.Save(Model, path));

    /// <summary>
    /// Az aktív diagram képként: .svg kiterjesztésnél vektoros SVG, egyébként PNG (kétszeres nagyítással, élesebben). A rajz
    /// ugyanaz, mint a vásznon, kijelölés nélkül. Üres diagramnál a hiba a LastError-ban jelenik meg. Atomi írás.
    /// </summary>
    public void ExportImage(string path, Theme? theme = null) => Run(() =>
    {
        var diagram = ActiveDiagram;
        if (diagram is null || diagram.Nodes.Count == 0) throw new InvalidDataException(Localization.Loc.T("export.emptyDiagram"));

        var notation = Notations.For(diagram.Kind);
        var font = AppFont.Get();
        var temp = path + ".tmp";
        if (string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase))
            File.WriteAllText(temp, DiagramExporter.ToSvg(diagram, Model, notation, font, theme), new System.Text.UTF8Encoding(false));
        else
            File.WriteAllBytes(temp, DiagramExporter.ToPng(diagram, Model, notation, font, DiagramExporter.DefaultPngScale, theme));
        File.Move(temp, path, overwrite: true);
    });

    public void Save(string path)
    {
        Run(() =>
        {
            _store.Save(new UmlProject { Model = Model }, path);
            FilePath = path;
            _savedRevision = _revision;
            ClearRecovery();
        });
    }

    /// <summary>
    /// Automatikus elrendezés az aktív diagramon: egyetlen visszavonható parancs. A dobozok méretét nem változtatja,
    /// a nézetet pedig a tartalomhoz illeszti. Üres diagramnál nem csinál semmit.
    /// </summary>
    public void AutoLayout()
    {
        if (ActiveDiagram is not { Nodes.Count: > 0 } diagram) return;

        var result = DiagramLayouts.For(diagram.Kind).Compute(diagram, Model);
        Stack.Execute(new ApplyLayoutCommand(diagram, result.Positions, result.Waypoints, Localization.Loc.T("command.autoLayout"), result.Sizes));
        FitViewRequested = true;
    }

    /// <summary>A kijelölésből vagy a böngészőből következő elem, ha pontosan egy van.</summary>
    public UmlElement? CurrentElement()
    {
        if (Selection.Nodes.Count + Selection.Edges.Count == 1)
        {
            var id = Selection.Nodes.Concat(Selection.Edges).First();
            return Model.Find(id);
        }
        return FocusedElement is { } focused ? Model.Find(focused) : null;
    }

    /// <summary>
    /// Törölhető-e az elem a modellből a böngészőből. A diagramok gyökerei (aktivitás, állapotgép, interakció) és a régiók nem:
    /// nélkülük a diagram nem szerkeszthető tovább.
    /// </summary>
    public bool CanDeleteFromModel(UmlElement element) =>
        element is not UmlRegion && Model.Find(element.Id) is not null && Model.Diagrams.All(d => d.Id != element.Id);

    /// <summary>
    /// Az elem törlése a modellből (minden diagramról is lekerül, a kapcsolataival együtt), egy visszavonási lépésben. Ez az
    /// egyetlen út egy olyan elemhez, amely már egyik diagramon sincs rajta. Hamis, ha az elem nem törölhető.
    /// </summary>
    public bool DeleteFromModel(ElementId id)
    {
        if (Model.Find(id) is not { } element || !CanDeleteFromModel(element)) return false;

        var commands = new List<ICommand> { new DeleteFromModelCommand(Model, id) };
        // A szinkron hívással a válasza is megy, ahogy a vászonról törölve.
        foreach (var diagram in Model.Diagrams.Where(d => d.Kind == DiagramKind.Sequence))
            commands.AddRange(RepliesOf(diagram, new[] { id }).ToList().Select(reply => new DeleteFromModelCommand(Model, reply)));
        Stack.Execute(commands.Count == 1 ? commands[0] : new CompositeCommand(commands[0].Name, commands.ToArray()));

        foreach (var tab in _tabs) tab.Selection.Prune(tab.Diagram);
        if (FocusedElement is { } focused && Model.Find(focused) is null) FocusedElement = null;
        return true;
    }

    private void Replace(UmlModel model, Diagram? diagram, string? path)
    {
        Model = model;
        FilePath = path;
        Stack = new CommandStack();
        // Visszavonás után a megnyitott diagram eltűnhet (például egy új diagram létrehozásának visszavonása).
        Stack.ModelChanged += RefreshIssues;
        Stack.ModelChanged += PruneTabs;
        _revision = 0;
        _savedRevision = 0;
        _autosavedRevision = -1;
        Stack.ModelChanged += () => _revision++;
        _tabs.Clear();
        ActiveDiagram = null;
        ActivateDiagram(diagram);
        RefreshIssues();
    }

    /// <summary>Visszavonás után eltűnt diagramok füleinek bezárása; ha az aktív tűnt el, a következő nyitott (vagy a modell első) diagram lép be.</summary>
    private void PruneTabs()
    {
        var removedActive = ActiveDiagram is not null && !Model.Diagrams.Contains(ActiveDiagram);
        var index = removedActive ? _tabs.FindIndex(t => t.Diagram == ActiveDiagram) : -1;
        _tabs.RemoveAll(t => !Model.Diagrams.Contains(t.Diagram));
        if (!removedActive) return;

        ActiveDiagram = null;
        ActivateDiagram(_tabs.Count > 0 ? _tabs[Math.Clamp(index, 0, _tabs.Count - 1)].Diagram : Model.Diagrams.FirstOrDefault());
    }

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or System.Xml.XmlException or ArgumentException or NotSupportedException)
        {
            LastError = ex.Message;
        }
    }
}
