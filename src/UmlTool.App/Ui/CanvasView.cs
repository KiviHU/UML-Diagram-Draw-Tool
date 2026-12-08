using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.App.Platform;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Layout;
using UmlTool.Rendering;

namespace UmlTool.App.Ui;

/// <summary>
/// A diagramvászon: rács, élek és dobozok rajzolása a jelölésrajzolóval, valamint az egér- és billentyűbemenet átadása
/// az eszközöknek. A vászon sosem írja közvetlenül a modellt: minden módosítás parancson át megy (húzás közben csak előnézet).
/// </summary>
public sealed class CanvasView
{

    /// <summary>A modellböngészőből a vászonra húzott állapotgép jelzése (a gép azonosítója az AppState.DraggedMachine-ben).</summary>
    public const string MachinePayload = "UML_STATEMACHINE";

    private const string ContextPopup = "canvas_ctx";
    private const float HandleSize = 7f;

    private readonly AppState _state;

    private const int SettleFrames = 6;

    private const int RefitWindowFrames = 40;
    private int _refitFrames;
    private Vector2 _fitSize;

    private bool _arranged;
    private int _settleFrames;
    private bool _panning;
    private bool _leftActive;
    private bool _canvasHovered;
    private CanvasToolKind _leftTool;
    private Vector2 _fragmentStart;
    private Vector2 _fragmentEnd;
    private ElementId? _draggedFrame;
    private (ElementId Call, float Top, float Bottom, float NaturalBottom)? _draggedBar;
    private Vector2 _contextWorld;

    // helyben szerkesztés
    private ElementId? _editing;
    private LabelEdit? _edit;
    private string _editBuffer = "";
    private bool _editFocus;
    private Vector2 _editAnchor;
    private float _editWidth;
    private (Vector2 Min, Vector2 Max) _editorScreenRect;

    public CanvasView(AppState state) => _state = state;

    public void Draw()
    {
        ImGui.Begin(Loc.Id("panel.canvas", "panel_canvas"), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawTabs();

        var diagram = _state.ActiveDiagram;
        if (!ReferenceEquals(diagram, _drawnDiagram))
        {
            // Fülváltáskor a félbehagyott szerkesztés és húzás megszűnik (a kijelölés és a nézet fülenként megmarad).
            _drawnDiagram = diagram;
            EndEdit();
            _leftActive = false;
            _panning = false;
            _arranged = false;
        }
        var origin = ImGui.GetCursorScreenPos();
        var size = ImGui.GetContentRegionAvail();
        if (diagram is null || size.X < 20 || size.Y < 20)
        {
            ImGui.End();
            return;
        }

        ImGui.SetNextItemAllowOverlap(); // a helyben szerkesztő mező a vászon fölött áll, és kapjon egeret
        ImGui.InvisibleButton("##canvas", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        _canvasHovered = hovered;
        AcceptMachineDrop(diagram, origin);

        var viewport = _state.Viewport;
        var list = ImGui.GetWindowDrawList();
        var surface = new ImGuiDrawSurface(list, viewport, origin);

        if (_state.NeedsFit)
        {
            // A dobozokat egyszer méretezzük és rendezzük rácsba. A nézet illesztését néhány képkockán át ismételjük,
            // mert induláskor a dokkolt ablak mérete csak pár képkocka után lesz végleges.
            if (!_arranged)
            {
                NodeFitter.FitSizes(diagram, _state.Model, Notations.For(diagram.Kind), surface);
                DiagramLayouts.For(diagram.Kind).Compute(diagram, _state.Model).ApplyTo(diagram);
                _arranged = true;
                _settleFrames = SettleFrames;
            }
            FitView(diagram, size);
            if (--_settleFrames <= 0)
            {
                _state.NeedsFit = false;
                _arranged = false;
            }
        }

        if (_state.FitViewRequested)
        {
            FitView(diagram, size);
            _state.FitViewRequested = false;
            _refitFrames = RefitWindowFrames;
            _fitSize = size;
        }
        else if (_refitFrames > 0)
        {
            // A dokkolt ablak mérete a megnyitás utáni első képkockákban még változhat: ha a vászon mérete megváltozott, újra illesztünk.
            _refitFrames--;
            if (size != _fitSize)
            {
                FitView(diagram, size);
                _fitSize = size;
            }
        }

        HandleInput(diagram, origin, size, hovered);

        list.PushClipRect(origin, origin + size, true);
        list.AddRectFilled(origin, origin + size, Pack(NotationStyle.Background));
        DrawGrid(list, origin, size, viewport);
        DrawDiagram(diagram, surface, list, origin, viewport);
        if (diagram.Nodes.Count == 0 && !_leftActive)
            list.AddText(origin + new Vector2(16, 16), Pack(NotationStyle.TextMuted),
                Loc.T(diagram.Kind switch
                {
                    DiagramKind.StateMachine => "canvas.hint.state",
                    DiagramKind.Activity => "canvas.hint.activity",
                    DiagramKind.Sequence => "canvas.hint.sequence",
                    DiagramKind.UseCase => "canvas.hint.useCase",
                    _ => "canvas.hint",
                }));
        list.PopClipRect();

        DrawInPlaceEditor(origin);
        DrawContextMenu(diagram, size);
        ImGui.End();
    }

    // ---- fülek ----

    private Diagram? _lastActive;
    private Diagram? _drawnDiagram;
    private bool _closeActiveRequested;

    /// <summary>
    /// A megnyitott diagramok fülsora. A fülre kattintás vált, az X bezár (a diagram a modellben marad). Ha az aktív diagram
    /// kívülről változik (modellböngésző, új diagram), a fület programból választjuk ki: ilyenkor az adott képkockán a
    /// fülek eredményét nem vesszük figyelembe, különben a korábbi fül visszakapcsolna.
    /// </summary>
    private void DrawTabs()
    {
        if (_closeActiveRequested)
        {
            _closeActiveRequested = false;
            if (_state.ActiveDiagram is { } active) _state.CloseDiagram(active);
        }

        var open = _state.OpenDiagrams;
        if (open.Count == 0)
        {
            _lastActive = _state.ActiveDiagram;
            return;
        }

        var requested = !ReferenceEquals(_state.ActiveDiagram, _lastActive) ? _state.ActiveDiagram : null;
        Diagram? toActivate = null;
        Diagram? toClose = null;

        if (ImGui.BeginTabBar("##diagram_tabs", ImGuiTabBarFlags.FittingPolicyScroll))
        {
            foreach (var diagram in open)
            {
                var isOpen = true;
                var flags = ReferenceEquals(diagram, requested) ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                if (ImGui.BeginTabItem(diagram.Name + "###tab_" + diagram.Id.Value, ref isOpen, flags))
                {
                    if (requested is null && !ReferenceEquals(diagram, _state.ActiveDiagram)) toActivate = diagram;
                    ImGui.EndTabItem();
                }
                if (!isOpen) toClose = diagram;
            }
            ImGui.EndTabBar();
        }

        if (toClose is not null) _state.CloseDiagram(toClose);
        else if (toActivate is not null) _state.ActivateDiagram(toActivate);
        _lastActive = _state.ActiveDiagram;
    }

    // ---- bemenet ----

    private void HandleInput(Diagram diagram, Vector2 origin, Vector2 size, bool hovered)
    {
        var io = ImGui.GetIO();
        var viewport = _state.Viewport;
        var local = io.MousePos - origin;
        var world = viewport.ScreenToWorld(local);
        var select = _state.SelectTool;
        var edges = _state.EdgeTool;
        if (select is null || edges is null) return;

        // Görgő: Ctrl = nagyítás a kurzor körül, egyébként görgetés (Shift = vízszintesen).
        if (hovered && io.MouseWheel != 0f)
        {
            if (io.KeyCtrl) viewport.ZoomAt(local, MathF.Pow(1.1f, io.MouseWheel));
            else viewport.Pan(io.KeyShift ? new Vector2(io.MouseWheel * 48f, 0) : new Vector2(0, io.MouseWheel * 48f));
        }

        // Pásztázás: középső gomb vagy Szóköz + húzás.
        var space = ImGui.IsKeyDown(ImGuiKey.Space);
        if (hovered && (ImGui.IsMouseClicked(ImGuiMouseButton.Middle) || (space && ImGui.IsMouseClicked(ImGuiMouseButton.Left))))
            _panning = true;
        if (_panning)
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Middle) || ImGui.IsMouseDown(ImGuiMouseButton.Left)) viewport.Pan(io.MouseDelta);
            else _panning = false;
            return;
        }

        // Dupla kattintás: töréspont törlése, vagy az elem címkéjének helyben szerkesztése.
        var overEditor = _edit is not null && Inside(io.MousePos, _editorScreenRect);
        var handledDouble = false;
        if (hovered && !overEditor && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !_leftActive
            && _state.ActiveTool == CanvasToolKind.Select)
        {
            if (select.RemoveWaypointAt(world) is { } removeWaypoint)
            {
                _state.Stack.Execute(removeWaypoint);
                handledDouble = true;
            }
            else if (select.ResetCornersAt(world) is { } resetCorners)
            {
                // Dupla kattintás a sarokra vagy a szakaszfogóra: vissza az automatikus útvonalra.
                _state.Stack.Execute(resetCorners);
                handledDouble = true;
            }
            else
            {
                var hit = HitTester.Hit(diagram, world, 1f / viewport.Scale, _state.Selection.Nodes, null, _state.Selection.Edges, select.HitArea);
                if (hit.Kind is HitKind.Node or HitKind.Edge && _state.Model.Find(hit.Id!.Value) is { } target)
                    handledDouble = BeginEdit(diagram, target);
                else if (hit.Kind == HitKind.None && diagram.Kind == DiagramKind.Sequence)
                    handledDouble = TryEditGuardAt(diagram, world);
            }
        }

        // Bal gomb: az aktív eszköz.
        if (hovered && !overEditor && !handledDouble && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _leftTool = _state.ActiveTool;
            if (_leftTool == CanvasToolKind.FragmentOperand)
            {
                AddOperandAt(diagram, world);
            }
            else if (_leftTool.IsPlacement())
            {
                Place(diagram, _leftTool, world);
                _state.ActiveTool = CanvasToolKind.Select;
            }
            else
            {
                _leftActive = true;
                if (_leftTool.FragmentOperatorOf() is not null)
                {
                    _fragmentStart = _fragmentEnd = world;
                }
                else if (_leftTool.IsRelationship())
                {
                    edges.Kind = _leftTool;
                    edges.MouseDown(world);
                }
                else if (diagram.Kind == DiagramKind.Sequence && SequenceView.Of(diagram, _state.Model).BarGripAt(world) is { } bar)
                {
                    _draggedBar = bar;
                    _fragmentStart = _fragmentEnd = world;
                }
                else if (diagram.Kind == DiagramKind.Sequence
                         && SequenceView.Of(diagram, _state.Model).FrameGripAt(world) is { } grip
                         && HitTester.Hit(diagram, world, 1f / viewport.Scale, _state.Selection.Nodes, null, _state.Selection.Edges,
                             select.HitArea).Kind != HitKind.Edge)
                {
                    _draggedFrame = grip.Fragment.Id;
                    _fragmentStart = _fragmentEnd = world;
                }
                else
                {
                    select.MouseDown(world, additive: io.KeyShift || io.KeyCtrl);
                }
            }
        }

        if (_leftActive)
        {
            var down = ImGui.IsMouseDown(ImGuiMouseButton.Left);
            if (_draggedBar is { } draggedBar)
            {
                if (down) _fragmentEnd = world;
                else
                {
                    DropBar(draggedBar, _fragmentStart.Y, world.Y);
                    _draggedBar = null;
                    _leftActive = false;
                }
            }
            else if (_draggedFrame is { } draggedFrame)
            {
                if (down) _fragmentEnd = world;
                else
                {
                    DropFrame(diagram, draggedFrame, _fragmentStart.Y, world.Y);
                    _draggedFrame = null;
                    _leftActive = false;
                }
            }
            else if (_leftTool.FragmentOperatorOf() is { } fragmentOperator)
            {
                if (down) _fragmentEnd = world;
                else
                {
                    WrapDragged(diagram, fragmentOperator, _fragmentStart.Y, world.Y);
                    _leftActive = false;
                }
            }
            else if (_leftTool.IsRelationship())
            {
                if (down) edges.MouseMove(world);
                else { edges.MouseUp(world); _leftActive = false; }
            }
            else
            {
                if (down) select.MouseMove(world);
                else { select.MouseUp(world); _leftActive = false; }
            }
        }

        // Jobb gomb: helyi menü; a kattintott elem kijelölődik.
        if (hovered && !_leftActive && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            _contextWorld = world;
            var hit = HitTester.Hit(diagram, world, 1f / viewport.Scale, _state.Selection.Nodes, hitArea: select.HitArea);
            if (hit.Kind == HitKind.Node && !_state.Selection.IsNodeSelected(hit.Id!.Value)) _state.Selection.SelectNode(hit.Id.Value);
            else if (hit.Kind == HitKind.Edge && !_state.Selection.IsEdgeSelected(hit.Id!.Value)) _state.Selection.SelectEdge(hit.Id.Value);
            else if (hit.Kind == HitKind.None) _state.Selection.Clear();
            ImGui.OpenPopup(ContextPopup);
        }

        HandleKeys(diagram, size, io, select, edges);
    }

    private void HandleKeys(Diagram diagram, Vector2 size, ImGuiIOPtr io, SelectTool select, EdgeTool edges)
    {
        if (!ImGui.IsWindowFocused() || io.WantTextInput) return;

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            select.Cancel();
            edges.Cancel();
            _draggedFrame = null;
            _draggedBar = null;
            _leftActive = false;
            _state.ActiveTool = CanvasToolKind.Select;
        }

        // A Del valóban töröl (a modellből is, így a böngészőből is eltűnik); a Shift+Del csak a diagramról veszi le.
        if (ImGui.IsKeyPressed(ImGuiKey.Delete)) DeleteSelection(diagram, fromModel: !io.KeyShift);

        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Key0)) FitView(diagram, size);
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.W)) _closeActiveRequested = true; // a következő képkockán záródik
        if (io.KeyCtrl && !io.KeyShift && ImGui.IsKeyPressed(ImGuiKey.A))
            _state.Selection.SelectNodes(diagram.Nodes.Select(n => n.ElementId), additive: false);

        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C)) _state.CopySelection();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.X)) _state.CutSelection();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V)) _state.Paste();

        if (ImGui.IsKeyPressed(ImGuiKey.F2) && _state.CurrentElement() is { } current) BeginEdit(diagram, current);
    }

    // ---- helyben szerkesztés ----

    private static bool Inside(Vector2 point, (Vector2 Min, Vector2 Max) rect) =>
        point.X >= rect.Min.X && point.X <= rect.Max.X && point.Y >= rect.Min.Y && point.Y <= rect.Max.Y;

    /// <summary>Megkezdi a címke helyben szerkesztését. Hamis, ha az elemnek nincs szerkeszthető címkéje.</summary>
    private bool BeginEdit(Diagram diagram, UmlElement element)
    {
        if (LabelEditor.For(element) is not { } edit) return false;

        // A mező a csomópont tetején áll, az élnél a vonal közepén.
        var node = diagram.Nodes.FirstOrDefault(n => n.ElementId == element.Id);
        if (node is not null && diagram.Kind == DiagramKind.Sequence)
        {
            // Az életvonal feje a levezetett helyén áll (a csomópont Y értéke nem számít).
            _editAnchor = SequenceView.Of(diagram, _state.Model).HeaderRect(node).Min + new Vector2(2, 2);
            _editWidth = Math.Max(node.Size.X - 4, 140f / Math.Max(_state.Viewport.Zoom, 0.1f));
        }
        else if (node is not null)
        {
            _editAnchor = node.Position + new Vector2(2, 2);
            _editWidth = Math.Max(node.Size.X - 4, 140f / Math.Max(_state.Viewport.Zoom, 0.1f));
        }
        else if (diagram.Edges.FirstOrDefault(e => e.ElementId == element.Id) is { } edge
                 && (Notations.For(diagram.Kind).RouteOf(edge, diagram, _state.Model) ?? EdgeGeometry.Route(edge, diagram)) is { Count: >= 2 } route)
        {
            _editAnchor = (route[0] + route[^1]) / 2f - new Vector2(60, 10);
            _editWidth = 160f / Math.Max(_state.Viewport.Zoom, 0.1f);
        }
        else
        {
            return false;
        }

        _editing = element.Id;
        _edit = edit;
        _editBuffer = edit.Text;
        _editFocus = true;
        return true;
    }

    /// <summary>
    /// A kombinált fragmens operandusának őrfeltétele helyben szerkesztve: a mező az operandus fejlécénél áll. A parancs a
    /// megerősítéskor fut (egy visszavonási lépés).
    /// </summary>
    private void BeginGuardEdit(Diagram diagram, FrameSpan frame, OperandSpan span)
    {
        var view = SequenceView.Of(diagram, _state.Model);
        var (min, max) = view.FrameRect(frame);
        var first = frame.Operands.Count > 0 && ReferenceEquals(frame.Operands[0], span);
        var tabWidth = 60f;
        _editAnchor = first
            ? new Vector2(min.X + tabWidth, min.Y + 2f)
            : new Vector2(min.X + 6f, view.RowTop(span.FirstRow) + SequenceView.FrameTopInset + 2f);
        _editWidth = Math.Max(160f, Math.Min(max.X - _editAnchor.X, 260f));

        var operand = span.Operand;
        _editing = operand.Id;
        _edit = new LabelEdit(operand.Guard ?? "", text => text.Trim() == (operand.Guard ?? "") ? null : SequenceCommands.SetGuard(operand, text));
        _editBuffer = operand.Guard ?? "";
        _editFocus = true;
    }

    /// <summary>Dupla kattintás egy fragmenskereten: a kattintás alatti operandus őrfeltételének szerkesztése.</summary>
    private bool TryEditGuardAt(Diagram diagram, Vector2 world)
    {
        var view = SequenceView.Of(diagram, _state.Model);
        if (view.FrameAt(world) is not { } frame || view.OperandAt(frame, world.Y) is not { } span) return false;
        BeginGuardEdit(diagram, frame, span);
        return true;
    }

    private void EndEdit()
    {
        _editing = null;
        _edit = null;
    }

    /// <summary>
    /// A szerkesztőmező a vászon fölött: Enter vagy a mező elhagyása megerősít (egyetlen visszavonható parancs),
    /// az Esc eldob. Érvénytelen szövegnél (például záratlan őrfeltétel) nem változik semmi.
    /// </summary>
    private void DrawInPlaceEditor(Vector2 origin)
    {
        if (_edit is null) return;

        var viewport = _state.Viewport;
        var topLeft = origin + viewport.WorldToScreen(_editAnchor);
        var width = Math.Max(_editWidth * viewport.Zoom, 120f);
        var multiline = _edit.Multiline;
        var height = multiline ? ImGui.GetTextLineHeight() * 5f + 2 * ImGui.GetStyle().FramePadding.Y : ImGui.GetFrameHeight();
        _editorScreenRect = (topLeft, topLeft + new Vector2(width, height));

        ImGui.SetCursorScreenPos(topLeft);
        ImGui.SetNextItemWidth(width);
        if (_editFocus)
        {
            ImGui.SetKeyboardFocusHere();
            _editFocus = false;
        }

        var entered = multiline
            ? ImGui.InputTextMultiline("###inplace_edit", ref _editBuffer, 2048, new Vector2(width, height),
                ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CtrlEnterForNewLine)
            : ImGui.InputText("###inplace_edit", ref _editBuffer, 512,
                ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        var deactivated = ImGui.IsItemDeactivated();

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            EndEdit();
        }
        else if (entered || deactivated)
        {
            if (_edit.Commit(_editBuffer) is { } command) _state.Stack.Execute(command);
            EndEdit();
        }
    }

    private void DeleteSelection(Diagram diagram, bool fromModel)
    {
        if (_state.SelectTool?.DeleteSelected(_state.Model, fromModel) is not { } command) return;
        _state.Stack.Execute(command);
        _state.Selection.Prune(diagram);
    }

    private void FitView(Diagram diagram, Vector2 size)
    {
        if (Notations.For(diagram.Kind).ContentBounds(diagram, _state.Model) is { } bounds) _state.Viewport.Fit(bounds.Min, bounds.Max, size);
    }

    /// <summary>Új elem a kattintás helyén: elem és csomópont egyetlen parancsban, a tartalomhoz mért mérettel.</summary>
    private void Place(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        if (kind.IsStateElement())
        {
            PlaceState(diagram, kind, world);
            return;
        }
        if (kind.IsActivityElement())
        {
            PlaceActivityElement(diagram, kind, world);
            return;
        }
        if (kind.IsSequenceElement())
        {
            PlaceLifeline(diagram, kind, world);
            return;
        }
        if (kind.IsUseCaseElement())
        {
            PlaceUseCaseElement(diagram, kind, world);
            return;
        }

        var baseName = Loc.T("new." + kind.ToString().Substring(3).ToLowerInvariant());
        var element = CanvasTools.CreateElement(kind, _state.NewName(baseName));

        var node = new DiagramNode(element.Id, Viewport.SnapToGrid(world), SelectTool.MinNodeSize);
        var measuring = new UmlModel();
        measuring.Add(element);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        node.Size = Vector2.Max(Notations.For(diagram.Kind).Measure(node, measuring, surface), SelectTool.MinNodeSize);

        _state.Stack.Execute(UmlTool.Core.Commands.ClassDiagramCommands.CreateElement(
            _state.Model, diagram, element, node, Loc.T("command.create")));
        _state.Selection.SelectNode(element.Id);
    }

    /// <summary>
    /// Szereplő, használati eset vagy rendszerhatár a kattintás helyén. A használati eset a tartalmához mért méretet kapja, és a
    /// pont alatti rendszerhatárba kerül; a rendszerhatár a mögötte álló használati eseteket magába foglalja.
    /// </summary>
    private void PlaceUseCaseElement(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        var position = Viewport.SnapToGrid(world);
        var name = _state.NewName(Loc.T("new." + kind.ToString().Substring(3).ToLowerInvariant()));

        switch (kind)
        {
            case CanvasToolKind.AddSubject:
                var frame = UseCaseCommands.CreateSubject(_state.Model, diagram, position, name);
                _state.Stack.Execute(frame.Command);
                _state.Selection.SelectNode(frame.Subject.Id);
                break;

            case CanvasToolKind.AddUseCaseActor:
                var created = UseCaseCommands.CreateActor(_state.Model, diagram, position, name);
                _state.Stack.Execute(created.Command);
                // A szereplő szélessége a nevéhez igazodik.
                var probe = new UmlActor(created.Actor.Id) { Name = name };
                var measuring = new UmlModel();
                measuring.Add(probe);
                var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
                diagram.Nodes.First(n => n.ElementId == created.Actor.Id).Size = Notations.For(diagram.Kind).Measure(
                    new DiagramNode(probe.Id, position, UseCaseGeometry.ActorSize), measuring, surface);
                _state.Selection.SelectNode(created.Actor.Id);
                break;

            default:
                var size = MeasureUseCase(diagram, name);
                var useCase = UseCaseCommands.CreateUseCase(_state.Model, diagram, position, name, size);
                _state.Stack.Execute(useCase.Command);
                _state.Selection.SelectNode(useCase.UseCase.Id);
                break;
        }
    }

    private Vector2 MeasureUseCase(Diagram diagram, string name)
    {
        var probe = new UmlUseCase(ElementId.New()) { Name = name };
        var measuring = new UmlModel();
        measuring.Add(probe);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        return Notations.For(diagram.Kind).Measure(new DiagramNode(probe.Id, Vector2.Zero, UseCaseGeometry.UseCaseSize), measuring, surface);
    }

    /// <summary>
    /// Életvonal vagy aktor a kattintás helyén: a feje a felirathoz mért szélességet kapja, a függőleges helye rögzített
    /// (a fejek egy sorban állnak, a létrehozott életvonalé a létrehozás magasságában).
    /// </summary>
    private void PlaceLifeline(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        if (Sequences.Of(_state.Model, diagram) is not { } interaction) return;

        var isActor = kind == CanvasToolKind.AddActor;
        var name = _state.NewName(Loc.T(isActor ? "new.actor" : "new.lifeline"));
        var position = new Vector2(Viewport.SnapToGrid(world).X, SequenceGeometry.LifelineTop);

        var probe = new UmlLifeline(ElementId.New()) { Name = name, IsActor = isActor };
        var measuring = new UmlModel();
        measuring.Add(probe);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        var size = Notations.For(diagram.Kind).Measure(new DiagramNode(probe.Id, position, SequenceGeometry.DefaultSize(probe)), measuring, surface);

        var (command, lifeline) = SequenceCommands.AddLifeline(_state.Model, diagram, interaction, position, name, null, isActor);
        _state.Stack.Execute(command);
        diagram.Nodes.First(n => n.ElementId == lifeline.Id).Size = size;
        _state.Selection.SelectNode(lifeline.Id);
    }

    /// <summary>
    /// Aktivitás-csomópont vagy partíció a kattintás helyén: az akciók és események a feliratukhoz mért méretet kapják, a
    /// többi az alapméretét. A csomópont a pont alatti partícióba kerül.
    /// </summary>
    private void PlaceActivityElement(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        if (Activities.Of(_state.Model, diagram) is not { } activity) return;
        var position = Viewport.SnapToGrid(world);
        var key = "new." + kind.ToString().Substring(3).ToLowerInvariant();

        if (kind == CanvasToolKind.AddPartition)
        {
            var lane = ActivityCommands.CreatePartition(_state.Model, diagram, activity, _state.NewName(Loc.T(key)), position);
            _state.Stack.Execute(lane.Command);
            _state.Selection.SelectNode(lane.Partition.Id);
            return;
        }

        if (kind == CanvasToolKind.AddInterruptibleRegion)
        {
            var frame = ActivityCommands.CreateRegion(_state.Model, diagram, activity, "", position);
            _state.Stack.Execute(frame.Command);
            _state.Selection.SelectNode(frame.Region.Id);
            return;
        }

        var nodeKind = kind.ActivityKindOf()!.Value;
        var named = nodeKind is ActivityNodeKind.Action or ActivityNodeKind.CallActivity or ActivityNodeKind.Object
            or ActivityNodeKind.DataStore or ActivityNodeKind.CentralBuffer or ActivityNodeKind.ActivityParameter;
        var texted = nodeKind is ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal or ActivityNodeKind.AcceptTimeEvent
            or ActivityNodeKind.ValuePin;
        var name = named ? _state.NewName(Loc.T(key)) : null;
        var text = texted ? Loc.T(key) : null;

        // A méretet a felirathoz mérjük egy ideiglenes csomóponttal.
        var probe = new UmlActivityNode(ElementId.New(), nodeKind) { Name = name, Text = text };
        var measuring = new UmlModel();
        measuring.Add(probe);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        var size = Notations.For(diagram.Kind).Measure(
            new DiagramNode(probe.Id, Vector2.Zero, ActivityGeometry.DefaultSize(nodeKind)), measuring, surface);

        var created = ActivityCommands.CreateNode(_state.Model, diagram, activity, nodeKind, position, name, text, size);
        _state.Stack.Execute(created.Command);
        _state.Selection.SelectNode(created.Node.Id);
    }

    /// <summary>
    /// A modellböngészőből idehúzott állapotgép beillesztése: a felengedés helyén alállapotgép-állapot jön létre, amely a
    /// húzott gépre hivatkozik. Önmagába vagy körkörösen nem lehet beilleszteni.
    /// </summary>
    private void AcceptMachineDrop(Diagram diagram, Vector2 origin)
    {
        if (!ImGui.BeginDragDropTarget()) return;

        var payload = ImGui.AcceptDragDropPayload(MachinePayload);
        if (!payload.IsNull && diagram.Kind == DiagramKind.StateMachine
            && _state.DraggedMachine is { } id && _state.Model.Find(id) is UmlStateMachine machine)
        {
            PlaceSubmachine(diagram, machine, _state.Viewport.ScreenToWorld(ImGui.GetIO().MousePos - origin));
            _state.DraggedMachine = null;
        }
        ImGui.EndDragDropTarget();
    }

    private void PlaceSubmachine(Diagram diagram, UmlStateMachine machine, Vector2 world)
    {
        // A méretet a tartalomhoz mérjük (a gép neve), ahogy az egyszerű állapotnál.
        var probeState = new UmlSubmachineState(ElementId.New()) { Name = machine.Name, SubmachineId = machine.Id };
        var measuring = new UmlModel();
        measuring.Add(probeState);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        var probe = new DiagramNode(probeState.Id, Vector2.Zero, StateMachineGeometry.StateSize);
        var size = Vector2.Max(Notations.For(diagram.Kind).Measure(probe, measuring, surface), SelectTool.MinNodeSize);

        if (StateMachineCommands.PlaceSubmachine(_state.Model, diagram, machine, Viewport.SnapToGrid(world), size,
                Loc.T("command.insertMachine")) is not { } result) return;
        _state.Stack.Execute(result.Command);
        _state.Selection.SelectNode(result.State.Id);
    }

    /// <summary>
    /// Állapotgép-elem a kattintás helyén: az állapot a tartalmához mért méretet kapja, az összetett állapot és a
    /// pszeudoállapotok az alapméretüket. A tulajdonos régiót és a szülő csomópontot a parancs adja a pont alatti összetett állapotból.
    /// </summary>
    private void PlaceState(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        var named = kind is CanvasToolKind.AddState or CanvasToolKind.AddCompositeState or CanvasToolKind.AddSubmachineState
                         or CanvasToolKind.AddEntryPoint or CanvasToolKind.AddExitPoint;
        var name = named ? _state.NewName(Loc.T("new." + kind.ToString().Substring(3).ToLowerInvariant())) : "";
        var element = (UmlVertex)CanvasTools.CreateElement(kind, name);
        if (!named) element.Name = null;

        var composite = kind == CanvasToolKind.AddCompositeState;
        Vector2? size = null;
        if (element is UmlState && !composite)
        {
            var measuring = new UmlModel();
            measuring.Add(element);
            var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
            var probe = new DiagramNode(element.Id, Vector2.Zero, StateMachineGeometry.StateSize);
            size = Vector2.Max(Notations.For(diagram.Kind).Measure(probe, measuring, surface), SelectTool.MinNodeSize);
        }

        var command = StateMachineCommands.Place(_state.Model, diagram, element, Viewport.SnapToGrid(world), size, composite,
            Loc.T("command.create"));
        if (command is null) return;
        _state.Stack.Execute(command);
        _state.Selection.SelectNode(element.Id);
    }

    private void DrawContextMenu(Diagram diagram, Vector2 size)
    {
        if (!ImGui.BeginPopup(ContextPopup)) return;

        var contextTools = ToolPalette.ElementToolsOf(diagram.Kind);
        foreach (var kind in contextTools)
        {
            if (ImGui.MenuItem(Loc.Id("tool." + kind.ToString().ToLowerInvariant(), "ctx_" + kind)))
                Place(diagram, kind, _contextWorld);
        }

        if (diagram.Kind == DiagramKind.StateMachine)
        {
            // Kattintással is beilleszthető egy másik állapotgép (ugyanaz, mint a böngészőből húzni).
            var candidates = _state.Model.Elements.OfType<UmlStateMachine>()
                .Where(m => StateMachines.CanEmbed(_state.Model, diagram.Id, m.Id)).ToList();
            if (ImGui.BeginMenu(Loc.Id("canvas.insertMachine", "ctx_insert_machine"), candidates.Count > 0))
            {
                foreach (var machine in candidates)
                    if (ImGui.MenuItem((machine.Name ?? "?") + "###ctx_machine_" + machine.Id.Value))
                        PlaceSubmachine(diagram, machine, _contextWorld);
                ImGui.EndMenu();
            }
        }

        if (diagram.Kind == DiagramKind.Sequence) DrawSequenceMenu(diagram);

        ImGui.Separator();
        var hasSelection = !_state.Selection.IsEmpty;
        if (ImGui.MenuItem(Loc.Id("menu.edit.cut", "ctx_cut"), "Ctrl+X", false, hasSelection)) _state.CutSelection();
        if (ImGui.MenuItem(Loc.Id("menu.edit.copy", "ctx_copy"), "Ctrl+C", false, hasSelection)) _state.CopySelection();
        if (ImGui.MenuItem(Loc.Id("menu.edit.paste", "ctx_paste"), "Ctrl+V", false, _state.CanPaste)) _state.Paste();
        ImGui.Separator();
        if (ImGui.MenuItem(Loc.Id("canvas.delete.model", "ctx_del_model"), "Del", false, hasSelection))
            DeleteSelection(diagram, fromModel: true);
        if (ImGui.MenuItem(Loc.Id("canvas.delete.diagram", "ctx_del_diagram"), "Shift+Del", false, hasSelection))
            DeleteSelection(diagram, fromModel: false);

        ImGui.Separator();
        if (ImGui.MenuItem(Loc.Id("canvas.fit", "ctx_fit"), "Ctrl+0")) FitView(diagram, size);
        ImGui.EndPopup();
    }

    /// <summary>Az operandus-eszköz: a kattintott keretben a kattintás magasságában új ág kezdődik.</summary>
    private void AddOperandAt(Diagram diagram, Vector2 world)
    {
        if (diagram.Kind != DiagramKind.Sequence) return;
        var view = SequenceView.Of(diagram, _state.Model);
        if (view.FrameAt(world) is not { } frame || view.OperandAt(frame, world.Y) is not { } span) return; // kereten kívül aktív marad

        var added = SequenceCommands.SplitOperand(_state.Model, frame.Fragment, span.Operand,
            view.ChildrenBelow(span.Operand.Id, world.Y), frame.Fragment.Operator == InteractionOperator.Alt ? "else" : null);
        _state.Stack.Execute(added.Command);
        _state.ActiveTool = CanvasToolKind.Select;
    }

    /// <summary>A sáv aljának elengedése; a magától adódó hely közelében visszaugrik oda.</summary>
    private void DropBar((ElementId Call, float Top, float Bottom, float NaturalBottom) bar, float fromY, float toY)
    {
        if (_state.Model.Find(bar.Call) is not UmlMessage call || MathF.Abs(toY - fromY) < 3f) return;
        var bottom = Math.Max(bar.Top + 10f, bar.Bottom + toY - fromY);
        if (call.ReplyPinned && _state.ActiveDiagram is { } diagram && SequenceView.Of(diagram, _state.Model).BarOf(call.Id)?.Reply is not null)
        {
            if (_state.MovePinnedReply(diagram, call.Id, bottom) is { } together) _state.Stack.Execute(together);
            return;
        }
        var offset = MathF.Abs(bottom - bar.NaturalBottom) < 8f ? 0f : bottom - bar.NaturalBottom;
        if (offset != call.BarOffset) _state.Stack.Execute(SequenceCommands.SetBarOffset(call, offset));
    }

    /// <summary>A megfogott keret elengedése: a tartalmával az elengedés sorába kerül.</summary>
    private void DropFrame(Diagram diagram, ElementId fragmentId, float fromY, float toY)
    {
        if (_state.Model.Find(fragmentId) is not UmlCombinedFragment fragment || MathF.Abs(toY - fromY) < 6f) return;
        var view = SequenceView.Of(diagram, _state.Model);
        if (SequenceCommands.MoveFragment(_state.Model, view.Timeline, fragment, view.RowAtY(toY)) is { } command)
            _state.Stack.Execute(command);
    }

    /// <summary>A fragmens-eszköz felengedése: a húzott magasságtartomány üzenetei keretbe kerülnek.</summary>
    private void WrapDragged(Diagram diagram, InteractionOperator op, float fromY, float toY)
    {
        if (diagram.Kind != DiagramKind.Sequence) return;
        var view = SequenceView.Of(diagram, _state.Model);
        var messages = view.MessagesBetween(fromY, toY);
        var guard = op == InteractionOperator.Par ? null : Loc.T("seq.guard.default");
        // Üres helyen húzva üres keret kerül le, amelybe utána rajzolhatók az üzenetek.
        var row = view.RowAtY(Math.Min(fromY, toY));
        var wrap = messages.Count > 0
            ? SequenceCommands.WrapMessages(_state.Model, messages, op, guard)
            : SequenceCommands.AddEmptyFragment(_state.Model,
                view.Timeline.InsertionPoint(row).Container, op, guard, view.Timeline.OrderAt(_state.Model, row).Order);
        if (wrap is null) return;

        _state.Stack.Execute(wrap.Value.Command);
        _state.ActiveTool = CanvasToolKind.Select;
    }

    /// <summary>
    /// A szekvenciadiagram helyi menüje: a kijelölt üzenetek becsomagolása kombinált fragmensbe, és a kattintás alatti
    /// fragmens módosítása (operátor, új operandus, őrfeltétel, megszüntetés).
    /// </summary>
    private void DrawSequenceMenu(Diagram diagram)
    {
        var model = _state.Model;
        var view = SequenceView.Of(diagram, model);
        var operators = Enum.GetValues<InteractionOperator>();

        var selected = _state.Selection.Edges.Select(id => model.Find(id)).OfType<UmlMessage>().OrderBy(m => m.Order).ToList();
        ImGui.Separator();
        if (ImGui.BeginMenu(Loc.Id("seq.wrap", "ctx_seq_wrap"), selected.Count > 0))
        {
            foreach (var op in operators)
            {
                var wrap = SequenceCommands.WrapInFragment(model, selected[0].Id, selected[^1].Id, op,
                    op == InteractionOperator.Par ? null : Loc.T("seq.guard.default"));
                if (ImGui.MenuItem(Loc.Id("seq.op." + op.ToString().ToLowerInvariant(), "ctx_seq_wrap_" + op), "", false, wrap is not null))
                    _state.Stack.Execute(wrap!.Value.Command);
            }
            ImGui.EndMenu();
        }

        // A hívás vagy a válasza kijelölve: a válasz a sáv aljához rögzíthető.
        if (selected.Count == 1 && view.BarOf(selected[0].Id) is { Reply: not null } bar && model.Find(bar.Call) is UmlMessage call
            && ImGui.MenuItem(Loc.Id("seq.pinReply", "ctx_seq_pin"), "", call.ReplyPinned))
            _state.Stack.Execute(SequenceCommands.SetReplyPinned(call, !call.ReplyPinned));

        if (view.FrameAt(_contextWorld) is not { } frame) return;
        var fragment = frame.Fragment;

        if (ImGui.BeginMenu(Loc.Id("seq.operator", "ctx_seq_operator")))
        {
            foreach (var op in operators)
                if (ImGui.MenuItem(Loc.Id("seq.op." + op.ToString().ToLowerInvariant(), "ctx_seq_op_" + op), "", fragment.Operator == op))
                    _state.Stack.Execute(SequenceCommands.SetOperator(fragment, op));
            ImGui.EndMenu();
        }
        if (ImGui.MenuItem(Loc.Id("seq.addOperand", "ctx_seq_add_operand")))
            _state.Stack.Execute(SequenceCommands.AddOperand(model, fragment,
                fragment.Operator == InteractionOperator.Alt ? "else" : null).Command);
        if (view.OperandAt(frame, _contextWorld.Y) is { } span && ImGui.MenuItem(Loc.Id("seq.editGuard", "ctx_seq_edit_guard")))
            BeginGuardEdit(diagram, frame, span);
        if (ImGui.MenuItem(Loc.Id("seq.unwrap", "ctx_seq_unwrap")))
            _state.Stack.Execute(SequenceCommands.UnwrapFragment(model, fragment));
    }

    // ---- rajzolás ----

    private void DrawDiagram(Diagram diagram, ImGuiDrawSurface surface, ImDrawListPtr list, Vector2 origin, Viewport viewport)
    {
        var select = _state.SelectTool!;
        var edges = _state.EdgeTool!;
        var model = _state.Model;
        var selection = _state.Selection;
        var notation = Notations.For(diagram.Kind);

        // Húzás közben a modell nem változik: az előnézeti helyű és méretű másolatokat rajzoljuk.
        var preview = new Diagram(diagram.Id, diagram.Name, diagram.Kind);
        foreach (var node in diagram.Nodes)
        {
            var (position, nodeSize) = select.PreviewOf(node);
            preview.Nodes.Add(new DiagramNode(node.ElementId, position, nodeSize)
            {
                ZOrder = node.ZOrder, ParentNodeId = node.ParentNodeId,
            });
        }
        // Töréspont húzása közben a modell nem változik: az él előnézeti töréspontokkal rajzolódik.
        foreach (var edge in diagram.Edges)
        {
            var previewPoints = select.PreviewWaypoints(edge);
            var previewRoute = select.PreviewRoute(edge);
            var previewCorners = select.PreviewCorners(edge);
            if (previewPoints is null && previewRoute is null && previewCorners is null)
            {
                preview.Edges.Add(edge);
                continue;
            }
            var copy = new DiagramEdge(edge.ElementId, edge.SourceNodeId, edge.TargetNodeId)
            {
                SourceAnchor = previewRoute?.Source ?? (previewRoute is null ? edge.SourceAnchor : null),
                TargetAnchor = previewRoute?.Target ?? (previewRoute is null ? edge.TargetAnchor : null),
                Bend = previewRoute is { } route ? route.Bend : edge.Bend,
            };
            copy.Waypoints.AddRange(previewPoints ?? edge.Waypoints);
            // A rögzítési pont húzása közben a sarkok elvesznek (az új végekhez nem illenek); sarokhúzáskor az előnézeti sarkok élnek.
            if (previewRoute is null) copy.Corners.AddRange(previewCorners ?? edge.Corners);
            preview.Edges.Add(copy);
        }

        // A rajzolási sorrendet (háttér, élek, csomópontok) a DiagramPainter adja: az export is ugyanezt használja.
        DiagramPainter.Paint(preview, model, notation, surface, selection.IsNodeSelected, selection.IsEdgeSelected);

        // Átméretezési fogópontok: csak pontosan egy kijelölt csomópontnál.
        if (selection.Nodes.Count == 1 && select.State is SelectState.Idle or SelectState.Resize or SelectState.Pressed)
        {
            var selected = preview.Nodes.FirstOrDefault(n => selection.IsNodeSelected(n.ElementId));
            if (selected is not null && notation.SizingOf(selected, model).Resizable) DrawHandles(list, origin, viewport, selected);
        }

        // Töréspont-fogópontok: csak pontosan egy kijelölt élnél (négyzet a töréspontnál, kis kör a szakasz felezőjén).
        if (notation.AllowsWaypoints && selection.Edges.Count == 1 && selection.Nodes.Count == 0
            && select.State is SelectState.Idle or SelectState.Pressed or SelectState.DragWaypoint)
        {
            var selectedEdge = preview.Edges.FirstOrDefault(e => selection.IsEdgeSelected(e.ElementId));
            if (selectedEdge is not null) DrawWaypointHandles(list, origin, viewport, selectedEdge, preview);
        }

        // Derékszögű diagramon (osztálydiagram) a kijelölt él végpont- és törésfogói, illetve a rögzítési pontok.
        if (EdgeGeometry.IsOrthogonal(diagram))
            DrawRoutingAids(diagram, preview, select, edges, list, origin, viewport);

        // Kapcsolatrajzolás előnézete és a célelem kiemelése.
        if (diagram.Kind == DiagramKind.Sequence && _state.ActiveTool.IsMessageTool()
            && edges.PreviewLine is { } messageLine && edges.Source is { } messageSource)
        {
            // Az üzenet vízszintes: az egér magasságában indul a forrás életvonaláról.
            var sourceX = SequenceView.Of(diagram, model).LifelineX(messageSource);
            surface.Line(new Vector2(sourceX, messageLine.To.Y), messageLine.To, NotationStyle.Accent, 2f);
        }
        else if (edges.PreviewLine is { } line)
        {
            surface.Line(line.From, line.To, NotationStyle.Accent, 2f);
            if (edges.Target is { } target && preview.Nodes.FirstOrDefault(n => n.ElementId == target) is { } targetNode)
                surface.Rect(targetNode.Position, targetNode.Position + targetNode.Size, NotationStyle.Accent, new Color(0, 0, 0, 0), 3f);
        }

        // Üzenet áthúzása közben a cél sora vezetővonallal jelenik meg.
        if (select.EdgeDragY is { } guideY && notation.ContentBounds(diagram, model) is { } guideBounds)
            surface.Line(new Vector2(guideBounds.Min.X - 20f, guideY), new Vector2(guideBounds.Max.X + 20f, guideY), NotationStyle.Accent, 1.5f);

        // Fragmens-eszköz húzása: a keretbe kerülő magasságtartomány sávja.
        if (_leftActive && _leftTool.FragmentOperatorOf() is not null
            && notation.ContentBounds(diagram, model) is { } fragmentBounds)
            surface.Rect(new Vector2(fragmentBounds.Min.X - 20f, Math.Min(_fragmentStart.Y, _fragmentEnd.Y)),
                new Vector2(fragmentBounds.Max.X + 20f, Math.Max(_fragmentStart.Y, _fragmentEnd.Y)),
                NotationStyle.Accent, NotationStyle.AccentFill, 1f);

        // Keret áthúzása közben a cél sora vezetővonallal jelenik meg.
        if (_draggedFrame is not null && _leftActive && notation.ContentBounds(diagram, model) is { } dragBounds)
            surface.Line(new Vector2(dragBounds.Min.X - 20f, _fragmentEnd.Y), new Vector2(dragBounds.Max.X + 20f, _fragmentEnd.Y),
                NotationStyle.Accent, 1.5f);

        // A sáv aljának húzása közben vonal mutatja az új véget.
        if (_draggedBar is { } shownBar && _leftActive && notation.ContentBounds(diagram, model) is { } barBounds)
        {
            var y = Math.Max(shownBar.Top + 10f, shownBar.Bottom + _fragmentEnd.Y - _fragmentStart.Y);
            surface.Line(new Vector2(barBounds.Min.X - 20f, y), new Vector2(barBounds.Max.X + 20f, y), NotationStyle.Accent, 1.5f);
        }

        // Keretes kijelölés.
        if (select.RubberBand is { } band)
            surface.Rect(band.Min, band.Max, NotationStyle.Accent, NotationStyle.AccentFill, 1f);
    }

    /// <summary>
    /// A rögzítési pontok kínálata és a kijelölt él fogói. A pontok akkor jelennek meg, ha kapcsolatot rajzolunk (a
    /// kurzor alatti és a forrás dobozon) vagy a kijelölt él végét húzzuk; a legközelebbi pont kiemelve mutatja, hová ragad.
    /// </summary>
    private void DrawRoutingAids(Diagram diagram, Diagram preview, SelectTool select, EdgeTool edges,
        ImDrawListPtr list, Vector2 origin, Viewport viewport)
    {
        var selection = _state.Selection;
        var snap = EdgeTool.PortSnapPixels / viewport.Scale;
        var world = viewport.ScreenToWorld(ImGui.GetIO().MousePos - origin);

        // Kapcsolat rajzolása közben: a forrás doboza és a kurzor alatti doboz pontjai.
        if (_state.ActiveTool.IsRelationship())
        {
            if (edges.IsDragging && edges.Source is { } sourceId
                && preview.Nodes.FirstOrDefault(n => n.ElementId == sourceId) is { } sourceNode)
                DrawPorts(list, origin, viewport, sourceNode, edges.SourceAnchor, preview.IsCenterOnly(sourceNode));

            var under = _canvasHovered || edges.IsDragging
                ? HitTester.TopToBottom(preview).FirstOrDefault(n => HitTester.Contains(n, world))
                : null;
            if (under is not null && !(edges.IsDragging && under.ElementId == edges.Source))
                DrawPorts(list, origin, viewport, under,
                    edges.IsDragging ? edges.TargetAnchor : EdgeRouter.NearestPort(under, world, snap, preview.IsCenterOnly(under)),
                    preview.IsCenterOnly(under));
        }

        if (selection.Edges.Count != 1 || selection.Nodes.Count != 0) return;
        var edge = preview.Edges.FirstOrDefault(e => selection.IsEdgeSelected(e.ElementId));
        if (edge is null) return;

        // Végpont húzása közben a doboz pontjai látszanak, és a legközelebbi kiemelve.
        if (select.State == SelectState.DragEdgeEnd)
        {
            var dragged = select.PreviewRoute(edge);
            var original = diagram.Edges.First(e => e.ElementId == edge.ElementId);
            var movedSource = dragged?.Source != original.SourceAnchor;
            var nodeId = movedSource ? edge.SourceNodeId : edge.TargetNodeId;
            if (preview.Nodes.FirstOrDefault(n => n.ElementId == nodeId) is { } node)
                DrawPorts(list, origin, viewport, node, movedSource ? dragged?.Source : dragged?.Target, preview.IsCenterOnly(node));
        }

        if (select.State is not (SelectState.Idle or SelectState.Pressed or SelectState.DragEdgeEnd
            or SelectState.DragCorner or SelectState.DragSegment)) return;

        var route = EdgeGeometry.Route(edge, preview);
        if (route.Count < 2) return;
        foreach (var end in new[] { route[0], route[^1] })
        {
            var center = origin + viewport.WorldToScreen(end);
            list.AddCircleFilled(center, HandleSize * 0.75f, Pack(NotationStyle.Accent));
            list.AddCircle(center, HandleSize * 0.75f, Pack(NotationStyle.HandleFill), 12, 1.2f);
        }

        // A szakaszok felezőpontján kis kör (húzásra a szakasz eltolódik, a végsők mellett kitérő keletkezik), a mozgatható sarkokon négyzet.
        foreach (var k in EdgeBends.HandleSegments(route))
        {
            var center = origin + viewport.WorldToScreen((route[k] + route[k + 1]) / 2f);
            list.AddCircleFilled(center, HandleSize / 2f, Pack(NotationStyle.HandleFill));
            list.AddCircle(center, HandleSize / 2f, Pack(NotationStyle.Accent), 12, 1.2f);
        }
        var half = new Vector2(HandleSize / 2f);
        foreach (var k in EdgeBends.MovableCorners(route))
        {
            var center = origin + viewport.WorldToScreen(route[k]);
            list.AddRectFilled(center - half, center + half, Pack(NotationStyle.Accent));
            list.AddRect(center - half, center + half, Pack(NotationStyle.HandleFill), 0f, ImDrawFlags.None, 1.2f);
        }
    }

    private static void DrawPorts(ImDrawListPtr list, Vector2 origin, Viewport viewport, DiagramNode node, EdgeAnchor? highlight, bool centerOnly)
    {
        foreach (var port in EdgeRouter.Ports(centerOnly))
        {
            var center = origin + viewport.WorldToScreen(EdgeRouter.PointOn(node, port));
            if (highlight is { } chosen && chosen == port)
            {
                list.AddCircleFilled(center, HandleSize * 0.8f, Pack(NotationStyle.Accent));
                list.AddCircle(center, HandleSize * 0.8f, Pack(NotationStyle.HandleFill), 12, 1.5f);
            }
            else
            {
                list.AddCircleFilled(center, HandleSize * 0.45f, Pack(NotationStyle.HandleFill));
                list.AddCircle(center, HandleSize * 0.45f, Pack(NotationStyle.Accent), 10, 1.2f);
            }
        }
    }

    private static void DrawWaypointHandles(ImDrawListPtr list, Vector2 origin, Viewport viewport, DiagramEdge edge, Diagram diagram)
    {
        var route = EdgeGeometry.Route(edge, diagram);
        var half = new Vector2(HandleSize / 2f);

        for (var segment = 0; segment + 1 < route.Count; segment++)
        {
            var middle = origin + viewport.WorldToScreen((route[segment] + route[segment + 1]) / 2f);
            list.AddCircleFilled(middle, HandleSize / 2f, Pack(NotationStyle.HandleFill));
            list.AddCircle(middle, HandleSize / 2f, Pack(NotationStyle.Accent), 12, 1.2f);
        }
        foreach (var point in edge.Waypoints)
        {
            var center = origin + viewport.WorldToScreen(point);
            list.AddRectFilled(center - half, center + half, Pack(NotationStyle.Accent));
        }
    }

    private static void DrawHandles(ImDrawListPtr list, Vector2 origin, Viewport viewport, DiagramNode node)
    {
        foreach (var handle in Enum.GetValues<ResizeHandle>())
        {
            if (handle == ResizeHandle.None) continue;
            var center = origin + viewport.WorldToScreen(HitTester.HandlePosition(node, handle));
            var half = new Vector2(HandleSize / 2f);
            list.AddRectFilled(center - half, center + half, Pack(NotationStyle.HandleFill));
            list.AddRect(center - half, center + half, Pack(NotationStyle.Accent), 0f, ImDrawFlags.None, 1.5f);
        }
    }

    private static void DrawGrid(ImDrawListPtr list, Vector2 origin, Vector2 size, Viewport viewport)
    {
        var step = NotationStyle.GridStep;
        var screenStep = step * viewport.Zoom;
        if (screenStep < 5f) { step *= 8; screenStep *= 8; } // kicsinyítve csak a nagy rács marad
        if (screenStep < 5f) return;

        var topLeft = viewport.ScreenToWorld(Vector2.Zero);
        var bottomRight = viewport.ScreenToWorld(size);
        var firstX = MathF.Floor(topLeft.X / step);
        var firstY = MathF.Floor(topLeft.Y / step);
        var major = 8; // minden 8. vonal vastagabb (64 egység)

        for (var i = firstX; i * step <= bottomRight.X; i++)
        {
            var x = origin.X + viewport.WorldToScreen(new Vector2(i * step, 0)).X;
            var color = i % major == 0 ? NotationStyle.GridMajor : NotationStyle.GridMinor;
            list.AddLine(new Vector2(x, origin.Y), new Vector2(x, origin.Y + size.Y), Pack(color));
        }
        for (var j = firstY; j * step <= bottomRight.Y; j++)
        {
            var y = origin.Y + viewport.WorldToScreen(new Vector2(0, j * step)).Y;
            var color = j % major == 0 ? NotationStyle.GridMajor : NotationStyle.GridMinor;
            list.AddLine(new Vector2(origin.X, y), new Vector2(origin.X + size.X, y), Pack(color));
        }
    }

    private static uint Pack(Color c) => ((uint)c.A << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;
}
