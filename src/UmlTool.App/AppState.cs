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

    public AppState() => NewProject();

    public UmlModel Model { get; private set; } = new();
    public CommandStack Stack { get; private set; } = new();
    public Diagram? ActiveDiagram { get; private set; }
    public string? FilePath { get; private set; }

    /// <summary>A modellböngészőből éppen a vászonra húzott állapotgép (az ImGui húzás-hasznosadata csak jelzés).</summary>
    public ElementId? DraggedMachine { get; set; }

    /// <summary>A modellböngészőben rákattintott elem, ha az nincs a diagramon (pl. csomag).</summary>
    public ElementId? FocusedElement { get; set; }

    public Selection Selection
    {
        get => _selection;
        private set
        {
            _selection = value;
            _selection.Changed += () => FocusedElement = null;
        }
    }

    /// <summary>Az utolsó sikertelen fájlművelet szövege; a UI megjeleníti, majd törli.</summary>
    public string? LastError { get; set; }

    /// <summary>A vászon nézetablaka (nagyítás, eltolás); projektenként új.</summary>
    public Viewport Viewport { get; private set; } = new();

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

        Stack.Execute(new CompositeCommand(Localization.Loc.T("command.newDiagram"), commands));
        ActivateDiagram(diagram);
    }

    /// <summary>Másik diagram megnyitása a vásznon (a modellböngészőből); az eszközök és a nézet újak.</summary>
    public void ActivateDiagram(Diagram? diagram)
    {
        ActiveDiagram = diagram;
        Selection = new Selection();
        FocusedElement = null;
        Viewport = new Viewport { DpiScale = 1f };
        ActiveTool = CanvasToolKind.Select;
        NeedsFit = false;
        FitViewRequested = diagram is { Nodes.Count: > 0 };

        if (diagram is null)
        {
            SelectTool = null;
            EdgeTool = null;
            return;
        }

        var notation = Notations.For(diagram.Kind);
        SelectTool = new SelectTool(diagram, Stack, Selection, Viewport)
        {
            Sizing = node => notation.SizingOf(node, Model),
            HitArea = (node, point) => notation.HitsNode(node, Model, point),
        };
        if (diagram.Kind == DiagramKind.StateMachine)
            SelectTool.AfterMove = (roots, delta) => StateMachineCommands.ReparentOnMove(Model, diagram, roots, delta,
                Localization.Loc.T("model.stateMachineRegion"));
        else if (diagram.Kind == DiagramKind.Activity)
            SelectTool.AfterMove = (roots, delta) => ActivityCommands.ReassignPartitions(Model, diagram, roots, delta);
        EdgeTool = new EdgeTool(diagram, Model, Stack, Selection, Viewport)
        {
            HitArea = (node, point) => notation.HitsNode(node, Model, point),
        };
    }

    public void NewProject()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), Localization.Loc.T("diagram.defaultName"), DiagramKind.Class);
        model.Diagrams.Add(diagram);
        Replace(model, diagram, null);
    }

    public void ImportXmi(string path)
    {
        Run(() =>
        {
            var result = XmiFileKind.Detect(path) switch
            {
                XmiDiagramKind.StateMachine => XmiStateMachineMapper.Map(new EclipseUML2Integration.XmiStateMachineDiagramImporter().Import(path)),
                XmiDiagramKind.Activity => XmiActivityMapper.Map(new EclipseUML2Integration.XmiActivityDiagramImporter().Import(path)),
                _ => XmiToCoreMapper.Map(new EclipseUML2Integration.XmiClassDiagramImporter().Import(path)),
            };
            Replace(result.Model, result.Diagram, null);
            NeedsFit = true;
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
        });
    }

    /// <summary>XMI export (Eclipse UML2 / Modelio nyelvjárás); a modell nem változik, a hiba a LastError-ban jelenik meg.</summary>
    public void ExportXmi(string path) => Run(() => XmiCoreExporter.Save(Model, path));

    public void Save(string path)
    {
        Run(() =>
        {
            _store.Save(new UmlProject { Model = Model }, path);
            FilePath = path;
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

    private void Replace(UmlModel model, Diagram? diagram, string? path)
    {
        Model = model;
        FilePath = path;
        Stack = new CommandStack();
        // Visszavonás után a megnyitott diagram eltűnhet (például egy új diagram létrehozásának visszavonása).
        Stack.ModelChanged += RefreshIssues;
        Stack.ModelChanged += () =>
        {
            if (ActiveDiagram is not null && !Model.Diagrams.Contains(ActiveDiagram)) ActivateDiagram(Model.Diagrams.FirstOrDefault());
        };
        ActivateDiagram(diagram); // az ImGui koordinátái logikai pontok, a HiDPI-t a backend kezeli (DpiScale = 1)
        RefreshIssues();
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
