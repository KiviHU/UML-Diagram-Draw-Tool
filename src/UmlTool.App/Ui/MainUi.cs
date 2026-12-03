using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.App.Platform.FileDialogs;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;
using UmlTool.Persistence;

namespace UmlTool.App.Ui;

/// <summary>
/// A főablak felülete: menü, modellböngésző, vászon, tulajdonságpanel és állapotsor. A panelek dokkolhatók:
/// egymáshoz és az ablakkerethez tapadnak, fülekbe rendezhetők, és a fülek áthúzhatók egyik panelből a másikba.
/// Az alapelrendezés (modellböngésző balra, vászon középen, tulajdonságok alul) csak akkor készül el, ha még nincs
/// mentett elrendezés; azt az imgui.ini őrzi. Minden felhasználónak látható szöveg a Loc-on keresztül jön.
/// </summary>
public sealed class MainUi
{
    private const float StatusBarHeight = 26f;

    private readonly AppState _state;
    private readonly UserSettings _settings;
    private readonly FileDialogCoordinator _files;
    private bool _focusAttribute;
    private bool _focusOperation;
    private readonly CanvasView _canvas;
    private readonly ToolPalette _tools;
    private uint _modelDockId;
    private string _nameBuffer = "";
    private ElementId? _nameBufferFor;
    private string _attributeInput = "";
    private string _operationInput = "";
    private string? _memberError;
    private string? _errorToShow;
    private bool _resetLayout;
    private Action? _pendingAction;
    private bool _openDiscardDialog;
    private bool _openSettingsDialog;
    private bool _openShortcutDialog;
    private bool _shortcutDesktop = true;
    private bool _shortcutMenu = true;
    private string? _shortcutError;

    /// <summary>A parancsikon-felajánló ablak megnyitása a következő képkockán (a helyreállítási kérdés után).</summary>
    public void OfferShortcut() => _openShortcutDialog = true;
    private RecoveryInfo? _pendingRecovery;
    private bool _openRecoveryDialog;

    /// <summary>Az indításkor talált helyreállítási mentés adatai: ha van, az első képkockán felkínáljuk a visszaállítását.</summary>
    public MainUi(AppState state, UserSettings settings, RecoveryInfo? pendingRecovery = null)
    {
        _state = state;
        _settings = settings;
        _files = new FileDialogCoordinator(state, settings);
        _canvas = new CanvasView(state);
        _tools = new ToolPalette(state);
        _pendingRecovery = pendingRecovery;
        _openRecoveryDialog = pendingRecovery is not null;
    }

    public bool QuitRequested { get; private set; }

    /// <summary>Az ablak címe: a fájl neve, mentetlen változtatásnál csillaggal.</summary>
    public string WindowTitle
    {
        get
        {
            var name = _state.FilePath is { } path ? Path.GetFileName(path) : Loc.T("model.untitled");
            return (_state.IsDirty ? "* " : "") + name + " - UML Diagram Draw Tool";
        }
    }

    /// <summary>Kilépés kérése (az ablak bezárása vagy a menü): mentetlen változtatásnál előbb megerősítést kér.</summary>
    public void RequestQuit() => Guard(() => QuitRequested = true);

    /// <summary>
    /// A művelet mentetlen változtatásoknál csak megerősítés után fut le (a változtatások elvesznek): az új projekt, a megnyitás,
    /// az import és a kilépés ilyen. Ha nincs mit elveszíteni, azonnal fut.
    /// </summary>
    private void Guard(Action action)
    {
        if (!_state.IsDirty)
        {
            action();
            return;
        }
        _pendingAction = action;
        _openDiscardDialog = true;
    }

    /// <summary>Igaz, ha a felület a következő képkockát is kéri (például az import utáni illesztés még tart).</summary>
    public bool WantsFrame => _state.NeedsFit;

    public void Draw()
    {
        _state.TryAutosave(DateTime.UtcNow, _settings.AutosaveEnabled, _settings.AutosaveIntervalSeconds);
        HandleShortcuts();
        DrawMenu();

        var viewport = ImGui.GetMainViewport();
        // A WorkPos a menüsor első képkockája után frissül, ezért a magasságot magunk vesszük figyelembe.
        var menuHeight = ImGui.GetFrameHeight();
        DrawQuickBar(viewport.Pos + new Vector2(0, menuHeight), viewport.Size.X);
        var area = viewport.Pos + new Vector2(0, menuHeight + QuickBarHeight);
        var size = viewport.Size - new Vector2(0, menuHeight + QuickBarHeight + StatusBarHeight);

        DrawDockHost(area, size);
        DrawModelBrowser();
        _tools.Draw(_modelDockId);
        DrawCanvas();
        DrawProperties();
        DrawValidation();
        _focusAttribute = _focusOperation = false; // a gyorsbillentyű csak abban a képkockában él, amelyben lenyomták
        DrawStatusBar(area + new Vector2(0, size.Y), new Vector2(size.X, StatusBarHeight));

        DrawDialogs();
    }

    // ---- dokkolás ----

    private const string DockSpaceName = "MainDockSpace";

    /// <summary>Az egész munkaterületet kitöltő, láthatatlan ablak, amely a dokkolóhelyet hordozza.</summary>
    private unsafe void DrawDockHost(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);

        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking
            | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNavFocus
            | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.Begin("###dockhost", flags);
        ImGui.PopStyleVar(3);

        var id = ImGui.GetID(DockSpaceName);
        if (_resetLayout || ImGuiP.DockBuilderGetNode(id).IsNull)
        {
            BuildDefaultLayout(id, size);
            _resetLayout = false;
        }

        ImGui.DockSpace(id, Vector2.Zero, ImGuiDockNodeFlags.None);
        ImGui.End();
    }

    /// <summary>Alapelrendezés: modellböngésző balra, a tulajdonságok alul, a vászon középen.</summary>
    private static unsafe void BuildDefaultLayout(uint id, Vector2 size)
    {
        // Az ImGuiDockNodeFlags_DockSpace belső jelző (1 << 10), a publikus enum nem tartalmazza.
        const ImGuiDockNodeFlags dockSpace = (ImGuiDockNodeFlags)(1 << 10);

        ImGuiP.DockBuilderRemoveNode(id);
        ImGuiP.DockBuilderAddNode(id, dockSpace);
        ImGuiP.DockBuilderSetNodeSize(id, size);

        uint left, rest, bottom, center;
        ImGuiP.DockBuilderSplitNode(id, ImGuiDir.Left, 0.22f, &left, &rest);
        ImGuiP.DockBuilderSplitNode(rest, ImGuiDir.Down, 0.30f, &bottom, &center);

        ImGuiP.DockBuilderDockWindow("###panel_model", left);
        ImGuiP.DockBuilderDockWindow("###panel_tools", left);
        ImGuiP.DockBuilderDockWindow("###panel_canvas", center);
        ImGuiP.DockBuilderDockWindow("###panel_properties", bottom);
        ImGuiP.DockBuilderDockWindow("###panel_validation", bottom);
        ImGuiP.DockBuilderFinish(id);
    }

    // ---- menü és gyorsbillentyűk ----

    /// <summary>
    /// Globális gyorsbillentyűk. Szövegmező szerkesztése közben nem lépnek életbe (a Ctrl+C/X/V és a Ctrl+A a vászoné,
    /// mert csak ott van értelmük).
    /// </summary>
    private void HandleShortcuts()
    {
        var io = ImGui.GetIO();
        if (io.WantTextInput || !io.KeyCtrl) return;

        if (ImGui.IsKeyPressed(ImGuiKey.Z))
        {
            if (io.KeyShift) { if (_state.Stack.CanRedo) _state.Stack.Redo(); }
            else if (_state.Stack.CanUndo) _state.Stack.Undo();
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Y) && _state.Stack.CanRedo) _state.Stack.Redo();

        if (io.KeyShift)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.S)) SaveAs();
            if (ImGui.IsKeyPressed(ImGuiKey.A)) _focusAttribute = true; // a kijelölt osztály attribútum-mezőjére ugrik
            if (ImGui.IsKeyPressed(ImGuiKey.O)) _focusOperation = true; // ... és a művelet-mezőre
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.N)) Guard(_state.NewProject);
        if (ImGui.IsKeyPressed(ImGuiKey.O)) Guard(() => _files.Request(PromptKind.Open, "dialog.open.title"));
        if (ImGui.IsKeyPressed(ImGuiKey.S)) Save();
        if (ImGui.IsKeyPressed(ImGuiKey.L)) _state.AutoLayout();
    }

    /// <summary>Mentés a megnyitott fájlba; ha még nincs fájl, a "Mentés másként" párbeszédet nyitja.</summary>
    private void Save()
    {
        if (!_state.SaveToCurrentFile()) SaveAs();
    }

    private void SaveAs() => _files.Request(PromptKind.Save, "dialog.save.title");

    // ---- gyorselérési sáv ----

    private const float QuickBarHeight = 40f;
    private const float QuickButton = 30f;

    /// <summary>A menü alatti ikonsor: a leggyakoribb műveletek egy kattintásra (új, megnyitás, mentés, visszavonás, nézet, export, téma).</summary>
    private void DrawQuickBar(Vector2 position, float width)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(new Vector2(width, QuickBarHeight));
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking
                                       | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus
                                       | ImGuiWindowFlags.NoNavFocus | ImGuiWindowFlags.NoScrollbar;
        var theme = UmlTool.Rendering.NotationStyle.Current;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(theme.UiPanel.R / 255f, theme.UiPanel.G / 255f, theme.UiPanel.B / 255f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10f, 5f));
        ImGui.Begin("###quickbar", flags);
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();

        if (IconButton("new", Icons.NewFile, Loc.T("menu.file.new") + "  Ctrl+N")) Guard(_state.NewProject);
        ImGui.SameLine();
        if (IconButton("open", Icons.Open, Loc.T("menu.file.open") + "  Ctrl+O")) Guard(() => _files.Request(PromptKind.Open, "dialog.open.title"));
        ImGui.SameLine();
        if (IconButton("save", Icons.Save, Loc.T("menu.file.save") + "  Ctrl+S")) Save();

        QuickSeparator();
        var undoTip = _state.Stack.NextUndoName is { } undo ? Loc.T("menu.edit.undoNamed", undo) : Loc.T("menu.edit.undo");
        var redoTip = _state.Stack.NextRedoName is { } redo ? Loc.T("menu.edit.redoNamed", redo) : Loc.T("menu.edit.redo");
        if (IconButton("undo", Icons.Undo, undoTip + "  Ctrl+Z", _state.Stack.CanUndo)) _state.Stack.Undo();
        ImGui.SameLine();
        if (IconButton("redo", Icons.Redo, redoTip + "  Ctrl+Y", _state.Stack.CanRedo)) _state.Stack.Redo();

        QuickSeparator();
        var hasDiagram = _state.ActiveDiagram is { Nodes.Count: > 0 };
        if (IconButton("fit", Icons.FitView, Loc.T("quick.fit") + "  Ctrl+0", hasDiagram)) _state.FitViewRequested = true;
        ImGui.SameLine();
        if (IconButton("image", Icons.ExportImage, Loc.T("menu.file.exportImage"), hasDiagram))
            _files.Request(PromptKind.ExportImage, "dialog.exportImage.title", _state.ActiveDiagram!.Name);

        // A téma váltója a sor jobb szélén: az ikon azt a témát mutatja, amelyre váltana.
        ImGui.SameLine(width - QuickButton - 10f);
        if (IconButton("theme", Icons.Palette, Loc.T("quick.theme"))) ImGui.OpenPopup("quick_theme");
        if (ImGui.BeginPopup("quick_theme"))
        {
            DrawThemeItems();
            ImGui.EndPopup();
        }

        ImGui.End();
    }

    private bool IconButton(string id, string icon, string tooltip, bool enabled = true)
    {
        ImGui.BeginDisabled(!enabled);
        var clicked = ImGui.Button(icon + "###qb_" + id, new Vector2(QuickButton, QuickButton));
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled | ImGuiHoveredFlags.DelayNormal))
        {
            ImGui.BeginTooltip();
            Txt.Text(tooltip);
            ImGui.EndTooltip();
        }
        return clicked && enabled;
    }

    private static void QuickSeparator()
    {
        ImGui.SameLine(0f, 10f);
        var start = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddLine(start + new Vector2(0, 2), start + new Vector2(0, QuickButton - 2),
            ImGui.GetColorU32(ImGuiCol.Separator), 1f);
        ImGui.Dummy(new Vector2(1f, QuickButton));
        ImGui.SameLine(0f, 10f);
    }

    /// <summary>A témák listája (a Nézet menüben és a gyorselérési sáv előugró menüjében): a kiválasztott pipával.</summary>
    private void DrawThemeItems()
    {
        foreach (var theme in UmlTool.Rendering.Themes.All)
        {
            var selected = ReferenceEquals(theme, UmlTool.Rendering.NotationStyle.Current);
            if (ImGui.MenuItem(Loc.T("theme." + theme.Id) + "###theme_" + theme.Id, (string?)null, selected, true)) SetTheme(theme);
        }
    }

    private void SetTheme(UmlTool.Rendering.Theme theme)
    {
        ThemeStyle.Apply(theme);
        _settings.Theme = theme.Id;
        _settings.Save();
    }

    private void DrawMenu()
    {
        if (!ImGui.BeginMainMenuBar()) return;

        if (ImGui.BeginMenu(Loc.Id("menu.file", "menu_file")))
        {
            if (ImGui.MenuItem(Loc.Id("menu.file.new", "file_new"), "Ctrl+N")) Guard(_state.NewProject);
            if (ImGui.MenuItem(Loc.Id("menu.file.open", "file_open"), "Ctrl+O"))
                Guard(() => _files.Request(PromptKind.Open, "dialog.open.title"));
            if (ImGui.MenuItem(Loc.Id("menu.file.save", "file_save"), "Ctrl+S")) Save();
            if (ImGui.MenuItem(Loc.Id("menu.file.saveAs", "file_save_as"), "Ctrl+Shift+S")) SaveAs();
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.file.importXmi", "file_import")))
                Guard(() => _files.Request(PromptKind.ImportXmi, "dialog.import.title"));
            if (ImGui.MenuItem(Loc.Id("menu.file.exportXmi", "file_export")))
                _files.Request(PromptKind.ExportXmi, "dialog.exportXmi.title");
            if (ImGui.MenuItem(Loc.Id("menu.file.exportImage", "file_export_image"), "", false, _state.ActiveDiagram is { Nodes.Count: > 0 }))
                _files.Request(PromptKind.ExportImage, "dialog.exportImage.title", _state.ActiveDiagram!.Name);
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.file.exit", "file_exit"))) RequestQuit();
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.edit", "menu_edit")))
        {
            var undoLabel = _state.Stack.NextUndoName is { } undo ? Loc.T("menu.edit.undoNamed", undo) : Loc.T("menu.edit.undo");
            var redoLabel = _state.Stack.NextRedoName is { } redo ? Loc.T("menu.edit.redoNamed", redo) : Loc.T("menu.edit.redo");
            if (ImGui.MenuItem(undoLabel + "###edit_undo", "Ctrl+Z", false, _state.Stack.CanUndo)) _state.Stack.Undo();
            if (ImGui.MenuItem(redoLabel + "###edit_redo", "Ctrl+Y", false, _state.Stack.CanRedo)) _state.Stack.Redo();
            ImGui.Separator();
            var hasSelection = _state.Selection.Nodes.Count > 0;
            if (ImGui.MenuItem(Loc.Id("menu.edit.cut", "edit_cut"), "Ctrl+X", false, hasSelection)) _state.CutSelection();
            if (ImGui.MenuItem(Loc.Id("menu.edit.copy", "edit_copy"), "Ctrl+C", false, hasSelection)) _state.CopySelection();
            if (ImGui.MenuItem(Loc.Id("menu.edit.paste", "edit_paste"), "Ctrl+V", false, _state.CanPaste)) _state.Paste();
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.view", "menu_view")))
        {
            if (ImGui.BeginMenu(Loc.Id("menu.view.language", "view_language")))
            {
                foreach (var language in Loc.Languages)
                {
                    var selected = string.Equals(language.Code, Loc.Current, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.MenuItem(language.Name + "###lang_" + language.Code, (string?)null, selected, true))
                    {
                        Loc.Instance.SetLanguage(language.Code);
                        _settings.Language = language.Code;
                        _settings.Save();
                    }
                }
                ImGui.EndMenu();
            }
            if (ImGui.BeginMenu(Loc.Id("menu.view.theme", "view_theme")))
            {
                DrawThemeItems();
                ImGui.EndMenu();
            }
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.view.settings", "view_settings"))) _openSettingsDialog = true;
            if (ImGui.MenuItem(Loc.Id("menu.view.resetLayout", "view_reset_layout"))) _resetLayout = true;
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.diagram", "menu_diagram")))
        {
            if (ImGui.MenuItem(Loc.Id("menu.diagram.newClass", "diagram_new_class"))) _state.NewDiagram(DiagramKind.Class);
            if (ImGui.MenuItem(Loc.Id("menu.diagram.newStateMachine", "diagram_new_statemachine")))
                _state.NewDiagram(DiagramKind.StateMachine);
            if (ImGui.MenuItem(Loc.Id("menu.diagram.newActivity", "diagram_new_activity"))) _state.NewDiagram(DiagramKind.Activity);
            if (ImGui.MenuItem(Loc.Id("menu.diagram.newSequence", "diagram_new_sequence"))) _state.NewDiagram(DiagramKind.Sequence);
            if (ImGui.MenuItem(Loc.Id("menu.diagram.newUseCase", "diagram_new_usecase"))) _state.NewDiagram(DiagramKind.UseCase);
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.diagram.closeTab", "diagram_close_tab"), "Ctrl+W", false, _state.ActiveDiagram is not null))
                _state.CloseDiagram(_state.ActiveDiagram!);
            var hasNodes = _state.ActiveDiagram is { Nodes.Count: > 0 };
            if (ImGui.MenuItem(Loc.Id("menu.diagram.autoLayout", "diagram_autolayout"), "Ctrl+L", false, hasNodes))
                _state.AutoLayout();
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.help", "menu_help")))
        {
            if (ImGui.MenuItem(Loc.Id("menu.help.shortcut", "help_shortcut"))) _openShortcutDialog = true;
            ImGui.Separator();
            Txt.Disabled(Loc.T("about.text"));
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();
    }

    // ---- modellböngésző ----

    private void DrawModelBrowser()
    {
        ImGui.Begin(Loc.Id("panel.model", "panel_model"));
        _modelDockId = ImGui.GetWindowDockID();

        var model = _state.Model;
        if (model.Elements.Count == 0 && model.Diagrams.All(d => d.Nodes.Count == 0))
        {
            Txt.Disabled(Loc.T("model.empty"));
        }
        else
        {
            var children = model.Elements.ToLookup(e => e.OwnerId?.Value ?? "");

            // Del a böngészőben: a kijelölt elem törlése a modellből (a vászon Del-je csak a vászon fókuszában él).
            if (ImGui.IsWindowFocused() && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.Delete)
                && _state.CurrentElement() is { } current)
                _pendingDelete = current.Id;

            if (ImGui.TreeNodeEx((model.Name ?? Loc.T("model.untitled")) + "###model_root", ImGuiTreeNodeFlags.DefaultOpen))
            {
                DrawChildren("", children);
                ImGui.TreePop();
            }

            if (ImGui.TreeNodeEx(Loc.Id("model.diagrams", "model_diagrams"), ImGuiTreeNodeFlags.DefaultOpen))
            {
                foreach (var diagram in model.Diagrams)
                {
                    var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
                    if (diagram == _state.ActiveDiagram) flags |= ImGuiTreeNodeFlags.Selected;
                    var diagramIcon = ToolIcons.ForDiagram(diagram.Kind);
                    ImGui.TreeNodeEx(TreePadding() + diagram.Name + "###diagram_" + diagram.Id.Value, flags);
                    DrawTreeIcon(diagramIcon);
                    if (diagram.Kind == DiagramKind.StateMachine) MachineDragSource(diagram.Id, diagram.Name);

                    // A váltás felengedéskor történik és csak húzás nélkül: a húzott állapotgép diagramja nem cserélődhet ki
                    // a vászon alatt, amíg a vászonra visszük.
                    var clicked = ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Left)
                                  && ImGui.GetMouseDragDelta(ImGuiMouseButton.Left, 0f).LengthSquared() < 16f;
                    if (clicked && diagram != _state.ActiveDiagram) _state.ActivateDiagram(diagram);
                }
                ImGui.TreePop();
            }
        }

        // A törlés a fa bejárása után történik, hogy rajzolás közben ne változzon a modell.
        if (_pendingDelete is { } doomed)
        {
            _state.DeleteFromModel(doomed);
            _pendingDelete = null;
        }

        ImGui.End();
    }

    private ElementId? _pendingDelete;

    private const float TreeIconScale = 0.8f;

    /// <summary>A modellfa sorában az ábra helyét kitöltő szóközök (a címke előtt).</summary>
    private static string TreePadding() => ToolIcons.LabelPadding(ImGui.CalcTextSize(" ").X, TreeIconScale);

    /// <summary>A most kirajzolt faelem címkéje elé, a nyíl után, függőlegesen középre rajzolja az elem ábráját.</summary>
    private static void DrawTreeIcon(UmlTool.Rendering.CanvasToolKind tool)
    {
        var min = ImGui.GetItemRectMin();
        var height = ImGui.GetItemRectSize().Y;
        var origin = new Vector2(min.X + ImGui.GetTreeNodeToLabelSpacing(), min.Y + (height - ToolIcons.Height * TreeIconScale) / 2f);
        ToolIcons.Draw(ImGui.GetWindowDrawList(), tool, origin, ImGui.GetColorU32(ImGuiCol.Text), TreeIconScale);
    }

    private void DrawChildren(string ownerKey, ILookup<string, UmlElement> children)
    {
        foreach (var element in children[ownerKey])
        {
            var hasChildren = children[element.Id.Value].Any()
                || element is UmlClassifier { Properties.Count: > 0 } or UmlClassifier { Operations.Count: > 0 };

            var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
            if (!hasChildren) flags |= ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;
            if (IsHighlighted(element.Id)) flags |= ImGuiTreeNodeFlags.Selected;

            var icon = ToolIcons.ForElement(element);
            var open = ImGui.TreeNodeEx((icon is null ? "" : TreePadding()) + Label(element) + "###el_" + element.Id.Value, flags);
            if (icon is { } elementIcon) DrawTreeIcon(elementIcon);
            if (element is UmlStateMachine) MachineDragSource(element.Id, element.Name ?? "");
            if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) SelectFromBrowser(element);
            if (ImGui.BeginPopupContextItem())
            {
                if (ImGui.MenuItem(Loc.Id("canvas.delete.model", "tree_delete"), "Del", false, _state.CanDeleteFromModel(element)))
                    _pendingDelete = element.Id;
                ImGui.EndPopup();
            }

            if (open && hasChildren)
            {
                if (element is UmlClassifier classifier)
                {
                    foreach (var property in classifier.Properties)
                    {
                        Txt.Bullet(UmlSyntax.Display(property));
                        if (property.IsStatic) UnderlineLastItem(ImGui.GetTreeNodeToLabelSpacing());
                    }
                    foreach (var operation in classifier.Operations)
                    {
                        Txt.Bullet(UmlSyntax.Display(operation));
                        if (operation.IsStatic) UnderlineLastItem(ImGui.GetTreeNodeToLabelSpacing());
                    }
                }
                DrawChildren(element.Id.Value, children);
                ImGui.TreePop();
            }
        }
    }

    /// <summary>Az állapotgép a fáról a vászonra húzható (alállapotgépként illeszkedik be a megnyitott állapotgépbe).</summary>
    private unsafe void MachineDragSource(ElementId machineId, string name)
    {
        if (!ImGui.BeginDragDropSource(ImGuiDragDropFlags.None)) return;
        _state.DraggedMachine = machineId;
        ImGui.SetDragDropPayload(CanvasView.MachinePayload, null, 0);
        Txt.Text(name);
        ImGui.EndDragDropSource();
    }

    private string Label(UmlElement element)
    {
        if (element is UmlTransition transition)
        {
            var text = StateSyntax.FormatTransition(transition.Trigger, transition.Guard, transition.Effect);
            var ends = $"{_state.Model.Find(transition.Source)?.Name ?? "?"} → {_state.Model.Find(transition.Target)?.Name ?? "?"}";
            return $"{(text.Length > 0 ? text + "  " : "")}({ends})  [{TypeName(element)}]";
        }

        var name = string.IsNullOrEmpty(element.Name) ? Loc.T("model.untitled") : element.Name;
        return $"{name}  [{TypeName(element)}]";
    }

    private bool IsHighlighted(ElementId id) =>
        _state.Selection.IsNodeSelected(id) || _state.Selection.IsEdgeSelected(id) || _state.FocusedElement == id;

    private void SelectFromBrowser(UmlElement element)
    {
        var diagram = _state.ActiveDiagram;
        if (diagram is not null && diagram.Nodes.Any(n => n.ElementId == element.Id))
            _state.Selection.SelectNode(element.Id);
        else if (diagram is not null && diagram.Edges.Any(e => e.ElementId == element.Id))
            _state.Selection.SelectEdge(element.Id);
        else
            _state.Selection.Clear();

        _state.FocusedElement = element.Id; // a kijelölés változása nullázza, ezért utána állítjuk
    }

    // ---- vászon ----

    private void DrawCanvas() => _canvas.Draw();

    // ---- tulajdonságok ----

    private void DrawProperties()
    {
        ImGui.Begin(Loc.Id("panel.properties", "panel_properties"));

        var element = _state.CurrentElement();
        if (element is null)
        {
            Txt.Disabled(Loc.T("props.none"));
        }
        else
        {
            Txt.Text(Loc.T("props.type", TypeName(element)));
            if (element is not UmlNote) DrawNameField(element);
            ImGui.Separator();

            switch (element)
            {
                case UmlNote note:
                    DrawNoteProperties(note);
                    break;
                case UmlClassifier classifier:
                    DrawMembers(classifier);
                    break;
                case UmlEnumeration enumeration:
                    DrawLiterals(enumeration);
                    break;
                case UmlState state:
                    DrawStateProperties(state);
                    break;
                case UmlTransition transition:
                    DrawTransitionProperties(transition);
                    break;
                case UmlAssociation association when IsUseCaseAssociation(association):
                    DrawUseCaseAssociation(association);
                    break;
                case UmlAssociation association:
                    DrawAssociation(association);
                    break;
                case UmlActor actor:
                    DrawActorProperties(actor);
                    break;
                case UmlUseCase useCase:
                    DrawUseCaseProperties(useCase);
                    break;
                case UmlExtend extend:
                    DrawExtendProperties(extend);
                    break;
                case UmlRelationship relationship:
                    var ends = relationship.Ends.Select(id => _state.Model.Find(id)?.Name ?? "?").ToList();
                    Txt.Wrapped(Loc.T("props.relation", ends[0], ends[1]));
                    break;
            }
        }
        ImGui.End();
    }

    // ---- jegyzet tulajdonságai ----

    /// <summary>A jegyzet szövege és a megszorítás-jelölő (a szöveg a diagramon helyben, dupla kattintással is szerkeszthető).</summary>
    private void DrawNoteProperties(UmlNote note)
    {
        TextField("notetext", Loc.T("props.noteText"), note, note.Text, text => NoteCommands.SetText(note, text));
        var isConstraint = note.IsConstraint;
        if (ImGui.Checkbox(Loc.Id("props.constraint", "note_constraint"), ref isConstraint))
            _state.Stack.Execute(NoteCommands.SetConstraint(note, isConstraint));
    }

    // ---- használati eset tulajdonságai ----

    private bool IsUseCaseAssociation(UmlAssociation association) =>
        _state.Model.Find(association.End1) is UmlActor || _state.Model.Find(association.End2) is UmlUseCase;

    /// <summary>A szereplő szerepe: nincs, elsődleges vagy másodlagos (a sztereotípia a diagramon jelenik meg).</summary>
    private void DrawActorProperties(UmlActor actor)
    {
        Txt.Disabled(Loc.T("props.actorRole"));
        var roles = new[] { ActorRole.None, ActorRole.Primary, ActorRole.Secondary };
        var names = new[] { Loc.T("props.actorRole.none"), Loc.T("props.actorRole.primary"), Loc.T("props.actorRole.secondary") };
        var current = Array.IndexOf(roles, actor.Role);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("###actor_role", names[current]))
        {
            for (var i = 0; i < roles.Length; i++)
                if (ImGui.Selectable(names[i] + "###role_" + i, i == current) && i != current)
                    _state.Stack.Execute(UseCaseCommands.SetRole(actor, roles[i]));
            ImGui.EndCombo();
        }
    }

    /// <summary>A használati eset kiterjesztési pontjai vesszővel elválasztva; az extend ezekre hivatkozhat.</summary>
    private void DrawUseCaseProperties(UmlUseCase useCase)
    {
        TextField("xpoints", Loc.T("props.extensionPoints"), useCase, string.Join(", ", useCase.ExtensionPoints),
            text => UseCaseCommands.SetExtensionPoints(useCase, text.Split(',')), Loc.T("props.extensionPointsHint"));

        var subject = useCase.SubjectId is { } id ? _state.Model.Find(id)?.Name : null;
        Txt.Disabled(Loc.T("props.subject", subject ?? Loc.T("props.noSubject")));
    }

    private void DrawExtendProperties(UmlExtend extend)
    {
        Txt.Wrapped(Loc.T("props.extendRelation",
            _state.Model.Find(extend.Extension)?.Name ?? "?", _state.Model.Find(extend.Base)?.Name ?? "?"));
        ImGui.Spacing();
        TextField("xpoint", Loc.T("props.extensionPoint"), extend, extend.ExtensionPoint,
            text => UseCaseCommands.SetExtensionPoint(extend, text));
        TextField("xcond", Loc.T("props.condition"), extend, extend.Condition, text => UseCaseCommands.SetCondition(extend, text));
    }

    /// <summary>A szereplő és a használati eset közti asszociáció: a két vég multiplicitása (üresen az alapértelmezett 1..1).</summary>
    private void DrawUseCaseAssociation(UmlAssociation association)
    {
        var first = _state.Model.Find(association.End1)?.Name ?? "?";
        var second = _state.Model.Find(association.End2)?.Name ?? "?";
        Txt.Wrapped(Loc.T("props.relation", first, second));
        ImGui.Spacing();

        void DrawMultiplicityEnd(bool actorEnd, string name)
        {
            Txt.Disabled(Loc.T("props.end", name));
            TextField("ucmult" + (actorEnd ? "1" : "2"), Loc.T("props.multiplicity"), association,
                actorEnd ? association.Multiplicity1 : association.Multiplicity2,
                text =>
                {
                    var command = UseCaseCommands.SetMultiplicity(association, actorEnd, text);
                    _memberError = command is null ? Loc.T("syntax.InvalidMultiplicity") : null;
                    return command;
                }, UseCases.DefaultMultiplicity);
        }

        DrawEndsSideBySide("##uc_ends", () => DrawMultiplicityEnd(true, first), () => DrawMultiplicityEnd(false, second));
        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    /// <summary>Ennél keskenyebb panelen a két vég egymás alatt marad, hogy a mezők ne zsugorodjanak olvashatatlanná.</summary>
    private const float MinSideBySideWidth = 360f;

    /// <summary>Az asszociáció két vége egymás mellett, két egyforma oszlopban (bal: az első, jobb: a második vég).</summary>
    private static void DrawEndsSideBySide(string id, Action first, Action second)
    {
        if (ImGui.GetContentRegionAvail().X < MinSideBySideWidth
            || !ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV))
        {
            first();
            ImGui.Spacing();
            second();
            return;
        }

        ImGui.TableNextColumn();
        first();
        ImGui.TableNextColumn();
        second();
        ImGui.EndTable();
    }

    // ---- asszociáció tulajdonságai ----

    /// <summary>Az asszociáció két vége: szerepnév, multiplicitás, navigálhatóság, valamint az aggregáció fajtája.</summary>
    private void DrawAssociation(UmlAssociation association)
    {
        var first = _state.Model.Find(association.End1)?.Name ?? "?";
        var second = _state.Model.Find(association.End2)?.Name ?? "?";
        Txt.Wrapped(Loc.T("props.relation", first, second));
        ImGui.Spacing();

        DrawEndsSideBySide("##assoc_ends",
            () => DrawEnd(association, firstEnd: true, first),
            () => DrawEnd(association, firstEnd: false, second));
        ImGui.Spacing();

        // A rombusz az első (End1) vég oldalán áll.
        Txt.Disabled(Loc.T("props.aggregation"));
        var kinds = new[] { AggregationKind.None, AggregationKind.Shared, AggregationKind.Composite };
        var names = new[] { Loc.T("props.aggregation.none"), Loc.T("props.aggregation.shared"), Loc.T("props.aggregation.composite") };
        var current = Array.IndexOf(kinds, association.Aggregation);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("###aggregation", names[current]))
        {
            for (var i = 0; i < kinds.Length; i++)
                if (ImGui.Selectable(names[i] + "###agg_" + i, i == current) && i != current)
                    _state.Stack.Execute(ClassDiagramCommands.SetAggregation(association, kinds[i]));
            ImGui.EndCombo();
        }

        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    private void DrawEnd(UmlAssociation association, bool firstEnd, string className)
    {
        var suffix = firstEnd ? "1" : "2";
        Txt.Disabled(Loc.T("props.end", className));

        TextField("role" + suffix, Loc.T("props.role"), association, firstEnd ? association.Role1 : association.Role2,
            text => ClassDiagramCommands.SetRole(association, firstEnd, text));

        TextField("mult" + suffix, Loc.T("props.multiplicity"), association,
            firstEnd ? association.Multiplicity1 : association.Multiplicity2,
            text =>
            {
                if (!UmlSyntax.IsValidMultiplicity(text))
                {
                    _memberError = Loc.T("syntax.InvalidMultiplicity");
                    return null;
                }
                _memberError = null;
                return ClassDiagramCommands.SetMultiplicity(association, firstEnd, string.IsNullOrWhiteSpace(text) ? null : text.Trim());
            });

        var navigable = firstEnd ? association.Navigable1 : association.Navigable2;
        if (ImGui.Checkbox(Loc.T("props.navigable") + "###nav" + suffix, ref navigable))
            _state.Stack.Execute(ClassDiagramCommands.SetNavigable(association, firstEnd, navigable));
    }

    // ---- állapotgép tulajdonságai ----

    private readonly Dictionary<string, string> _fieldBuffers = new();

    /// <summary>Állapot: belépési, tevékenység- és kilépési viselkedés, régiók és (alállapotgép-állapotnál) az alállapotgép.</summary>
    private void DrawStateProperties(UmlState state)
    {
        TextField("entry", Loc.T("props.entry"), state, state.Entry, text => StateMachineCommands.SetEntry(state, text));
        TextField("do", Loc.T("props.doActivity"), state, state.DoActivity, text => StateMachineCommands.SetDoActivity(state, text));
        TextField("exit", Loc.T("props.exit"), state, state.Exit, text => StateMachineCommands.SetExit(state, text));
        ImGui.Separator();

        var regions = StateMachines.RegionsOf(_state.Model, state.Id).Count();
        Txt.Text(Loc.T("props.regions", regions));
        if (_state.ActiveDiagram is { } diagram
            && ImGui.Button(Loc.Id("props.addRegion", "add_region")))
            _state.Stack.Execute(StateMachineCommands.AddRegion(_state.Model, diagram, state, Loc.T("model.stateMachineRegion")));

        if (state is UmlSubmachineState submachineState)
        {
            ImGui.Separator();
            Txt.Disabled(Loc.T("props.submachine"));
            var current = submachineState.SubmachineId is { } id ? _state.Model.Find(id)?.Name : null;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("###submachine", current ?? Loc.T("props.noSubmachine")))
            {
                if (ImGui.Selectable(Loc.Id("props.noSubmachine", "sub_none"), submachineState.SubmachineId is null))
                    _state.Stack.Execute(StateMachineCommands.SetSubmachine(submachineState, null));
                foreach (var machine in _state.Model.Elements.OfType<UmlStateMachine>())
                    if (ImGui.Selectable((machine.Name ?? "?") + "###sub_" + machine.Id.Value, submachineState.SubmachineId == machine.Id))
                        _state.Stack.Execute(StateMachineCommands.SetSubmachine(submachineState, machine.Id));
                ImGui.EndCombo();
            }
        }
    }

    /// <summary>Átmenet: a "trigger [guard] / effect" címke egyetlen szövegmezőben.</summary>
    private void DrawTransitionProperties(UmlTransition transition)
    {
        Txt.Wrapped(Loc.T("props.relation",
            _state.Model.Find(transition.Source)?.Name ?? "?", _state.Model.Find(transition.Target)?.Name ?? "?"));

        var current = StateSyntax.FormatTransition(transition.Trigger, transition.Guard, transition.Effect);
        TextField("label", Loc.T("props.transitionLabel"), transition, current, text =>
        {
            if (StateSyntax.TryParseTransition(text, out _) != TransitionLabelError.None)
            {
                _memberError = Loc.T("syntax.UnclosedGuard");
                return null;
            }
            _memberError = null;
            return StateMachineCommands.SetTransitionLabel(transition, text);
        }, Loc.T("props.transitionHint"));
        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    /// <summary>
    /// Címkézett szövegmező: a módosítás a mező elhagyásakor (vagy Enterre) egyetlen visszavonható parancs.
    /// Amíg a mező nem aktív, mindig a modell aktuális értékét mutatja, így a visszavonás is látszik.
    /// </summary>
    private void TextField(string key, string label, UmlElement owner, string? current, Func<string, ICommand?> make, string? hint = null)
    {
        Txt.Disabled(label);
        var bufferKey = key + owner.Id.Value;
        var buffer = _fieldBuffers.TryGetValue(bufferKey, out var typed) ? typed : current ?? "";

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("###f_" + bufferKey, hint ?? "", ref buffer, 512);

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            _fieldBuffers.Remove(bufferKey);
            if (buffer != (current ?? "") && make(buffer) is { } command) _state.Stack.Execute(command);
        }
        else if (ImGui.IsItemActive()) _fieldBuffers[bufferKey] = buffer;
        else _fieldBuffers.Remove(bufferKey);
    }

    /// <summary>A név szerkesztése: a módosítás a mező elhagyásakor (vagy Enterre) egyetlen visszavonható parancs.</summary>
    private void DrawNameField(UmlElement element)
    {
        if (_nameBufferFor != element.Id)
        {
            _nameBuffer = element.Name ?? "";
            _nameBufferFor = element.Id;
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("###prop_name", ref _nameBuffer, 256);
        if (ImGui.IsItemDeactivatedAfterEdit() && _nameBuffer != element.Name)
            _state.Stack.Execute(ClassDiagramCommands.Rename(element, _nameBuffer));
        else if (!ImGui.IsItemActive())
            _nameBuffer = element.Name ?? "";
    }

    // A tagfelvevő sorok láthatóság-választása; amíg a felhasználó nem választ, a beállításokban megadott alapérték él.
    private UmlTool.Core.Model.Visibility? _attributeVisibility;
    private UmlTool.Core.Model.Visibility? _operationVisibility;
    private bool _attributeStatic;
    private bool _operationStatic;

    // Szerkesztésnél a tag átkerül a felvevő sorba, a régi törlődik; az újat ugyanarra a helyre tesszük vissza.
    private int? _attributeSlot;
    private int? _operationSlot;
    private ElementId? _slotOwner;
    private bool _focusAttributeInput;
    private string _attributeType = "";
    private string _attributeMultiplicity = "";
    private string _operationReturnType = "";
    private string _operationReturnMultiplicity = "";
    private bool _focusOperationInput;

    /// <summary>
    /// Attribútumok és műveletek: listázás, szerkesztés, törlés és új felvétele. Egy tag felvétele egy sorban történik:
    /// láthatóság-választó (+ - # ~), "static" jelölőnégyzet és a név mezője ("nev: String [0..1] = 0", illetve
    /// "szamol(x: int): double"). A szövegbe írt +, -, #, ~ jel felülírja a választót. A meglévő tag szerkesztése
    /// (ceruza gomb) áttölti a tagot ebbe a sorba és törli a listából; Enterre kerül vissza, ugyanarra a helyre.
    /// </summary>
    private void DrawMembers(UmlClassifier classifier)
    {
        if (_slotOwner != classifier.Id)
        {
            // Másik elemre váltva a félbehagyott szerkesztés helye érvénytelen: az új tag a lista végére kerülne.
            _attributeSlot = _operationSlot = null;
            _slotOwner = classifier.Id;
        }

        Txt.Disabled(Loc.T("props.attributes"));
        foreach (var property in classifier.Properties.ToList())
        {
            if (EditButton(property.Id.Value))
            {
                _attributeSlot = classifier.Properties.IndexOf(property);
                _attributeVisibility = property.Visibility;
                _attributeStatic = property.IsStatic;
                _attributeInput = UmlSyntax.EditText(property);
                _attributeType = property.Type ?? "";
                _attributeMultiplicity = property.Multiplicity ?? "";
                _focusAttributeInput = true;
                _memberError = null;
                _state.Stack.Execute(new RemoveItemCommand<UmlProperty>(Loc.T("command.removeMember"), classifier.Properties, property));
                continue;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("x###rm_" + property.Id.Value))
                _state.Stack.Execute(new RemoveItemCommand<UmlProperty>(Loc.T("command.removeMember"), classifier.Properties, property));
            ImGui.SameLine();
            Txt.Text(UmlSyntax.Display(property));
            if (property.IsStatic) UnderlineLastItem();
        }
        var attributeVisibility = _attributeVisibility ?? _settings.DefaultPropertyVisibility;
        var focusAttribute = _focusAttribute || _focusAttributeInput;
        _focusAttributeInput = false;
        if (MemberInput("add_attribute", "props.addAttribute", ref attributeVisibility, ref _attributeStatic,
                ref _attributeInput, focusAttribute, ref _attributeType, "props.memberType", ref _attributeMultiplicity) is { } attribute)
        {
            var isStatic = _attributeStatic;
            var type = _attributeType;
            var multiplicity = _attributeMultiplicity;
            var slot = _attributeSlot is { } at ? Math.Min(at, classifier.Properties.Count) : (int?)null;
            if (AddMember(UmlSyntax.ParseProperty(attribute, attributeVisibility, type, multiplicity).Error,
                    () => ClassDiagramCommands.AddProperty(classifier, attribute, slot, attributeVisibility, isStatic, type, multiplicity),
                    ref _attributeInput))
            {
                _attributeStatic = false; // a felvétel után a jelölő és a típus/multiplicitás alaphelyzetbe áll, a láthatóság marad
                _attributeType = _attributeMultiplicity = "";
                _attributeSlot = null;
            }
        }
        _attributeVisibility = attributeVisibility;

        ImGui.Spacing();
        Txt.Disabled(Loc.T("props.operations"));
        foreach (var operation in classifier.Operations.ToList())
        {
            if (EditButton(operation.Id.Value))
            {
                _operationSlot = classifier.Operations.IndexOf(operation);
                _operationVisibility = operation.Visibility;
                _operationStatic = operation.IsStatic;
                _operationInput = UmlSyntax.EditText(operation);
                _operationReturnType = operation.ReturnType ?? "";
                _operationReturnMultiplicity = operation.ReturnMultiplicity ?? "";
                _focusOperationInput = true;
                _memberError = null;
                _state.Stack.Execute(new RemoveItemCommand<UmlOperation>(Loc.T("command.removeMember"), classifier.Operations, operation));
                continue;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("x###rm_" + operation.Id.Value))
                _state.Stack.Execute(new RemoveItemCommand<UmlOperation>(Loc.T("command.removeMember"), classifier.Operations, operation));
            ImGui.SameLine();
            Txt.Text(UmlSyntax.Display(operation));
            if (operation.IsStatic) UnderlineLastItem();
        }
        var operationVisibility = _operationVisibility ?? _settings.DefaultOperationVisibility;
        var focusOperation = _focusOperation || _focusOperationInput;
        _focusOperationInput = false;
        if (MemberInput("add_operation", "props.addOperation", ref operationVisibility, ref _operationStatic,
                ref _operationInput, focusOperation, ref _operationReturnType, "props.returnType", ref _operationReturnMultiplicity) is { } operationText)
        {
            var isStatic = _operationStatic;
            var returnType = _operationReturnType;
            var returnMultiplicity = _operationReturnMultiplicity;
            var slot = _operationSlot is { } at ? Math.Min(at, classifier.Operations.Count) : (int?)null;
            if (AddMember(UmlSyntax.ParseOperation(operationText, operationVisibility, returnType, returnMultiplicity).Error,
                    () => ClassDiagramCommands.AddOperation(classifier, operationText, slot, operationVisibility, isStatic, returnType, returnMultiplicity),
                    ref _operationInput))
            {
                _operationStatic = false;
                _operationReturnType = _operationReturnMultiplicity = "";
                _operationSlot = null;
            }
        }
        _operationVisibility = operationVisibility;

        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    private string _literalInput = "";
    private int? _literalSlot;
    private bool _focusLiteralInput;

    /// <summary>
    /// Enumeráció literáljai: ugyanaz a felépítés, mint az osztály tagjainál (ceruza = szerkesztés, x = törlés, alul a felvevő
    /// sor), de csak a név adható meg: láthatóság, típus és static nincs.
    /// </summary>
    private void DrawLiterals(UmlEnumeration enumeration)
    {
        if (_slotOwner != enumeration.Id)
        {
            _attributeSlot = _operationSlot = _literalSlot = null;
            _slotOwner = enumeration.Id;
        }

        Txt.Disabled(Loc.T("props.literals"));
        foreach (var literal in enumeration.Literals.ToList())
        {
            if (EditButton("lit_" + literal))
            {
                _literalSlot = enumeration.Literals.IndexOf(literal);
                _literalInput = literal;
                _focusLiteralInput = true;
                _memberError = null;
                _state.Stack.Execute(new RemoveItemCommand<string>(Loc.T("command.removeMember"), enumeration.Literals, literal));
                continue;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("x###rm_lit_" + literal))
                _state.Stack.Execute(new RemoveItemCommand<string>(Loc.T("command.removeMember"), enumeration.Literals, literal));
            ImGui.SameLine();
            Txt.Text(literal);
        }

        if (_focusLiteralInput) ImGui.SetKeyboardFocusHere();
        _focusLiteralInput = false;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("###add_literal", Loc.T("props.addLiteral"), ref _literalInput, 256, ImGuiInputTextFlags.EnterReturnsTrue)
            && _literalInput.Trim().Length > 0)
        {
            var error = UmlSyntax.ParseLiteral(_literalInput) is { Ok: true } parsed && enumeration.Literals.Contains(parsed.Value!)
                ? SyntaxError.DuplicateName
                : UmlSyntax.ParseLiteral(_literalInput).Error;
            var slot = _literalSlot is { } at ? Math.Min(at, enumeration.Literals.Count) : (int?)null;
            if (AddMember(error, () => ClassDiagramCommands.AddLiteral(enumeration, _literalInput, slot), ref _literalInput))
                _literalSlot = null;
        }

        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    /// <summary>A tag előtti szerkesztés gomb: kis ceruza ikon, az x gombbal azonos méretű keretben. Igaz, ha rákattintottak.</summary>
    private static unsafe bool EditButton(string idSuffix)
    {
        // Az x gombbal azonos geometria: ugyanolyan kis gomb, csak a felirata (egy x) láthatatlan, és az ikont mi rajzoljuk rá.
        ImGui.PushStyleColor(ImGuiCol.Text, 0u);
        var clicked = ImGui.SmallButton("x###edit_" + idSuffix);
        ImGui.PopStyleColor();
        var size = ImGui.GetItemRectSize();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayNormal))
        {
            ImGui.BeginTooltip();
            Txt.Text(Loc.T("props.editMember"));
            ImGui.EndTooltip();
        }

        // A Lucide ikon a betűnél nagyobbnak látszik, ezért kisebb méretben, a gomb közepére rajzoljuk.
        var iconSize = ImGui.GetFontSize() * 0.75f;
        var iconWidth = ImGui.CalcTextSize(Icons.Edit).X * 0.75f;
        var min = ImGui.GetItemRectMin();
        var at = new Vector2(min.X + (size.X - iconWidth) / 2f, min.Y + (size.Y - iconSize) / 2f);
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), iconSize, at, ImGui.GetColorU32(ImGuiCol.Text), Icons.Edit);
        return clicked;
    }

    /// <summary>A most kirajzolt szöveg aláhúzása (statikus tag); a <paramref name="skip"/> a szöveg előtti rész (felsoroláspont).</summary>
    private static void UnderlineLastItem(float skip = 0f)
    {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X + skip, max.Y - 1f), new Vector2(max.X, max.Y - 1f),
            ImGui.GetColorU32(ImGuiCol.Text));
    }

    /// <summary>
    /// Egy tag beviteli sora: láthatóság-választó, "static" jelölőnégyzet, névmező, majd a típus (műveletnél visszatérési típus) és a multiplicitás mezője. Enterre visszaadja a szöveget
    /// (üres szövegnél null).
    /// </summary>
    private string? MemberInput(string id, string hintKey, ref UmlTool.Core.Model.Visibility visibility, ref bool isStatic,
        ref string buffer, bool focus, ref string type, string typeHintKey, ref string multiplicity)
    {
        static string Name(UmlTool.Core.Model.Visibility v) => Loc.T("visibility." + v.ToString().ToLowerInvariant());

        ImGui.SetNextItemWidth(100f);
        if (ImGui.BeginCombo("###vis_" + id, Name(visibility)))
        {
            foreach (var value in Enum.GetValues<UmlTool.Core.Model.Visibility>())
            {
                if (ImGui.Selectable(Name(value) + "###vis_" + id + value, value == visibility)) visibility = value;
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.Checkbox(Loc.T("props.static") + "###static_" + id, ref isStatic);
        ImGui.SameLine();

        // A név mezője kitölti a sort, a típus és a multiplicitás mezői (beírható, legördülővel) utána állnak a jobb szélen.
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var arrow = ImGui.GetFrameHeight();
        var tail = 2 * spacing + TypeFieldWidth + MultiplicityFieldWidth + 2 * arrow;
        if (focus) ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(Math.Max(120f, ImGui.GetContentRegionAvail().X - tail));
        var entered = ImGui.InputTextWithHint("###" + id, Loc.T(hintKey), ref buffer, 256, ImGuiInputTextFlags.EnterReturnsTrue);

        ImGui.SameLine();
        entered |= ComboInput(id + "_type", Loc.T(typeHintKey), ref type, TypeFieldWidth, TypeChoices);
        ImGui.SameLine();
        entered |= ComboInput(id + "_mult", Loc.T("props.memberMultiplicity"), ref multiplicity, MultiplicityFieldWidth, MultiplicityChoices);
        return entered && buffer.Trim().Length > 0 ? buffer : null;
    }

    private const float TypeFieldWidth = 150f;
    private const float MultiplicityFieldWidth = 70f;

    private static readonly string[] PrimitiveTypes = { "int", "long", "float", "double", "boolean", "char", "String" };
    private static readonly string[] MultiplicityValues = { "1", "0..1", "*", "0..*", "1..*" };

    /// <summary>A típus legördülő tartalma: alaptípusok, majd a modell enumerációi, osztályai és interfészei csoportokra bontva.</summary>
    private List<(string? Group, string[] Items)> TypeChoices()
    {
        var elements = _state.Model.Elements;
        string[] NamesOf<T>() where T : UmlElement =>
            elements.OfType<T>().Select(e => e.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).Distinct().ToArray();

        var groups = new List<(string?, string[])> { (Loc.T("props.typeGroup.primitive"), PrimitiveTypes) };
        foreach (var (key, names) in new[]
                 {
                     ("props.typeGroup.enumerations", NamesOf<UmlEnumeration>()),
                     ("props.typeGroup.classes", NamesOf<UmlClass>()),
                     ("props.typeGroup.interfaces", NamesOf<UmlInterface>()),
                 })
            if (names.Length > 0) groups.Add((Loc.T(key), names));
        return groups;
    }

    private static List<(string? Group, string[] Items)> MultiplicityChoices() => new() { (null, MultiplicityValues) };

    /// <summary>
    /// Beírható mező legördülő listával: a lista egy kattintással kitölti, de a szöveg kézzel is megadható. Az első sor ("nincs")
    /// kiüríti a mezőt. Enterre igazat ad (a tag felvétele a sor bármelyik mezőjéből indítható).
    /// </summary>
    private static bool ComboInput(string id, string hint, ref string text, float width, Func<List<(string? Group, string[] Items)>> choices)
    {
        ImGui.SetNextItemWidth(width);
        var entered = ImGui.InputTextWithHint("###" + id, hint, ref text, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine(0f, 0f);
        var popup = "###" + id + "_pop";
        if (ImGui.ArrowButton("###" + id + "_dd", ImGuiDir.Down)) ImGui.OpenPopup(popup);

        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, 320f));
        if (ImGui.BeginPopup(popup))
        {
            if (ImGui.Selectable(Loc.T("props.noChoice") + "###" + id + "_none")) text = "";
            foreach (var (group, items) in choices())
            {
                if (group is not null) Txt.Disabled(group);
                foreach (var item in items)
                    if (ImGui.Selectable(item + "###" + id + "_" + group + item, item == text)) text = item;
            }
            ImGui.EndPopup();
        }
        return entered;
    }

    /// <summary>Felveszi a tagot; igaz, ha sikerült (hibás szövegnél a hibát kiírja és hamisat ad).</summary>
    private bool AddMember(SyntaxError error, Func<ICommand?> create, ref string buffer)
    {
        if (error != SyntaxError.None)
        {
            _memberError = Loc.T("syntax." + error);
            return false;
        }
        if (create() is { } command) _state.Stack.Execute(command);
        _memberError = null;
        buffer = "";
        ImGui.SetKeyboardFocusHere(-1); // a mező marad aktív: több tag gyorsan egymás után felvehető
        return true;
    }

    private static void List(string title, IEnumerable<string> lines)
    {
        var items = lines.ToList();
        if (items.Count == 0) return;
        Txt.Disabled(title);
        foreach (var line in items) Txt.Bullet(line);
    }

    /// <summary>Láthatóság-választó a beállításokban: a választás azonnal mentődik.</summary>
    private void DrawVisibilityChoice(string labelKey, string id, UmlTool.Core.Model.Visibility current,
        Action<UmlTool.Core.Model.Visibility> apply)
    {
        static string Name(UmlTool.Core.Model.Visibility v) => Loc.T("visibility." + v.ToString().ToLowerInvariant());

        ImGui.SetNextItemWidth(180f);
        if (!ImGui.BeginCombo(Loc.T(labelKey) + "###" + id, Name(current))) return;
        foreach (var value in Enum.GetValues<UmlTool.Core.Model.Visibility>())
        {
            if (!ImGui.Selectable(Name(value) + "###" + id + value, value == current)) continue;
            apply(value);
            _settings.Save();
        }
        ImGui.EndCombo();
    }

    // ---- állapotsor ----

    // ---- validáció ----

    /// <summary>A validációs hibák listája; egy sorra kattintva a hibás elem kijelölődik (ha a diagramon áll).</summary>
    private void DrawValidation()
    {
        ImGui.Begin(Loc.Id("panel.validation", "panel_validation"));

        var issues = _state.Issues;
        if (issues.Count == 0)
        {
            Txt.Disabled(Loc.T("validation.none"));
            ImGui.End();
            return;
        }

        for (var i = 0; i < issues.Count; i++)
        {
            var issue = issues[i];
            var name = issue.ElementId is { } id ? _state.Model.Find(id)?.Name : null;
            var text = Loc.T("validation." + issue.Code, string.IsNullOrEmpty(name) ? Loc.T("model.untitled") : name, issue.Detail ?? "");

            var error = issue.Severity == UmlTool.Core.Validation.ValidationSeverity.Error;
            ImGui.PushStyleColor(ImGuiCol.Text, error ? ErrorColor : WarningColor);
            var clicked = ImGui.Selectable((error ? Icons.Error : Icons.Warning) + "  " + text + "###issue_" + i);
            ImGui.PopStyleColor();

            if (clicked && issue.ElementId is { } target) SelectIssueTarget(target);
        }
        ImGui.End();
    }

    // Mindkét szín világos és sötét háttéren is jól olvasható.
    private static readonly Vector4 ErrorColor = new(0.95f, 0.32f, 0.30f, 1f);
    private static readonly Vector4 WarningColor = new(0.93f, 0.66f, 0.12f, 1f);

    private void SelectIssueTarget(ElementId id)
    {
        var diagram = _state.ActiveDiagram;
        if (diagram is not null && diagram.Nodes.Any(n => n.ElementId == id)) _state.Selection.SelectNode(id);
        else if (diagram is not null && diagram.Edges.Any(e => e.ElementId == id)) _state.Selection.SelectEdge(id);
        else _state.Selection.Clear();

        _state.FocusedElement = id; // a kijelölés változása nullázza, ezért utána állítjuk
    }

    private void DrawStatusBar(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking
                                       | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus;
        ImGui.Begin("###statusbar", flags);

        var selected = _state.Selection.Nodes.Count + _state.Selection.Edges.Count;
        Txt.Text(Icons.ZoomIn + " " + Loc.T("status.zoom", (int)MathF.Round(_state.Viewport.Zoom * 100)));
        ImGui.SameLine(0, 24);
        Txt.Text(Icons.Pointer + " " + Loc.T("status.selection", selected));
        ImGui.SameLine(0, 24);

        // A figyelmeztetések száma színes jelzést kap, ha van hiba vagy figyelmeztetés.
        var issues = _state.Issues;
        var hasError = issues.Any(i => i.Severity == UmlTool.Core.Validation.ValidationSeverity.Error);
        if (issues.Count == 0) ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        else ImGui.PushStyleColor(ImGuiCol.Text, hasError ? ErrorColor : WarningColor);
        Txt.Text((hasError ? Icons.Error : Icons.Warning) + " " + Loc.T("status.warnings", issues.Count));
        ImGui.PopStyleColor();
        ImGui.End();
    }

    // ---- párbeszédek ----

    private void DrawDialogs()
    {
        DrawRecoveryDialog();
        DrawShortcutDialog();
        DrawDiscardDialog();
        DrawSettingsDialog();

        if (_files.Draw() is { } result)
        {
            switch (result.Kind)
            {
                case PromptKind.Open: _state.Open(result.Path); break;
                case PromptKind.Save: _state.Save(result.Path); break;
                case PromptKind.ImportXmi: _state.ImportXmi(result.Path); break;
                case PromptKind.ExportXmi: _state.ExportXmi(result.Path); break;
                case PromptKind.ExportImage: _state.ExportImage(FileDialogRequestFactory.EnsureExtension(PromptKind.ExportImage, result.Path),
                    _settings.ExportWithTheme ? UmlTool.Rendering.NotationStyle.Current : null); break;
            }
        }

        if (_state.LastError is { } error)
        {
            _errorToShow = error;
            _state.LastError = null;
            ImGui.OpenPopup(Loc.Id("dialog.error.title", "dialog_error"));
        }

        var open = true;
        if (ImGui.BeginPopupModal(Loc.Id("dialog.error.title", "dialog_error"), ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            Txt.Wrapped(Loc.T("dialog.error.generic", _errorToShow ?? ""));
            if (ImGui.Button(Loc.Id("dialog.ok", "error_ok"))) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }

    // ---- mentetlen változtatások, helyreállítás, beállítások ----

    /// <summary>Az automatikusan méretezett párbeszédek szövege: rögzített törési szélesség, hogy ne tördelődjön szűk oszlopba.</summary>
    private static void WrappedText(string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 420f);
        Txt.Text(text);
        ImGui.PopTextWrapPos();
    }

    /// <summary>Mentetlen változtatásoknál a megerősítés: a folytatás a változtatásokat elveti, a mégse visszavisz a munkához.</summary>
    private void DrawDiscardDialog()
    {
        var id = Loc.Id("dialog.discard.title", "dialog_discard");
        if (_openDiscardDialog)
        {
            ImGui.OpenPopup(id);
            _openDiscardDialog = false;
        }

        var open = true;
        if (!ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            // Az ablak X gombjával vagy Esc-szel zárva a függő művelet elmarad.
            if (!ImGui.IsPopupOpen(id) && !_openDiscardDialog) _pendingAction = null;
            return;
        }

        WrappedText(Loc.T("dialog.discard.text"));
        ImGui.Spacing();
        if (ImGui.Button(Loc.Id("dialog.discard.continue", "discard_continue")))
        {
            var action = _pendingAction;
            _pendingAction = null;
            ImGui.CloseCurrentPopup();
            action?.Invoke();
        }
        ImGui.SameLine();
        if (ImGui.Button(Loc.Id("dialog.discard.cancel", "discard_cancel")))
        {
            _pendingAction = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    /// <summary>Az előző munkamenet nem mentett munkájának felkínálása indításkor: visszaállítás vagy elvetés.</summary>
    private void DrawRecoveryDialog()
    {
        var id = Loc.Id("dialog.recovery.title", "dialog_recovery");
        if (_openRecoveryDialog)
        {
            ImGui.OpenPopup(id);
            _openRecoveryDialog = false;
        }

        if (!ImGui.BeginPopupModal(id, ImGuiWindowFlags.AlwaysAutoResize)) return;

        var info = _pendingRecovery;
        var when = info is null ? "" : info.SavedAtUtc.ToLocalTime().ToString("g");
        var file = info?.OriginalPath is { } path ? Path.GetFileName(path) : Loc.T("dialog.recovery.unsaved");
        WrappedText(Loc.T("dialog.recovery.text", when, file));
        ImGui.Spacing();

        if (ImGui.Button(Loc.Id("dialog.recovery.restore", "recovery_restore")))
        {
            _state.RestoreRecovery();
            _pendingRecovery = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button(Loc.Id("dialog.recovery.discard", "recovery_discard")))
        {
            _state.DiscardRecovery();
            _pendingRecovery = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    /// <summary>
    /// Parancsikon felajánlása (első indításkor, illetve a Súgó menüből). Bármelyik válasz után nem kérdezünk többet magunktól.
    /// </summary>
    private void DrawShortcutDialog()
    {
        var id = Loc.Id("dialog.shortcut.title", "dialog_shortcut");
        if (_openShortcutDialog && _pendingRecovery is null)
        {
            ImGui.OpenPopup(id);
            _openShortcutDialog = false;
            _shortcutError = null;
        }

        var open = true;
        if (!ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.AlwaysAutoResize)) return;

        WrappedText(Loc.T("dialog.shortcut.text"));
        ImGui.Spacing();
        ImGui.Checkbox(Loc.Id("dialog.shortcut.menu", "shortcut_menu"), ref _shortcutMenu);
        ImGui.Checkbox(Loc.Id("dialog.shortcut.desktop", "shortcut_desktop"), ref _shortcutDesktop);
        if (_shortcutError is not null) WrappedText(Loc.T("dialog.shortcut.failed", _shortcutError));
        ImGui.Spacing();

        ImGui.BeginDisabled(!_shortcutMenu && !_shortcutDesktop);
        var create = ImGui.Button(Loc.Id("dialog.shortcut.create", "shortcut_create"));
        ImGui.EndDisabled();
        ImGui.SameLine();
        var later = ImGui.Button(Loc.Id("dialog.shortcut.later", "shortcut_later"));

        if (create)
        {
            try
            {
                Platform.Shortcuts.Create(Environment.ProcessPath!, Platform.Shortcuts.DefaultLocations(), _shortcutMenu, _shortcutDesktop);
                _shortcutError = null;
                ImGui.CloseCurrentPopup();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                           or System.Runtime.InteropServices.COMException)
            {
                _shortcutError = ex.Message;
            }
        }
        if (later) ImGui.CloseCurrentPopup();

        if ((create && _shortcutError is null) || later || !open)
        {
            _settings.ShortcutOffered = true;
            _settings.Save();
        }
        ImGui.EndPopup();
    }

    /// <summary>Beállítások: az automatikus mentés ki-be kapcsolása és időköze. A változás azonnal mentődik a beállításfájlba.</summary>
    private void DrawSettingsDialog()
    {
        var id = Loc.Id("dialog.settings.title", "dialog_settings");
        if (_openSettingsDialog)
        {
            ImGui.OpenPopup(id);
            _openSettingsDialog = false;
        }

        var open = true;
        if (!ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.AlwaysAutoResize)) return;

        var enabled = _settings.AutosaveEnabled;
        if (ImGui.Checkbox(Loc.T("settings.autosave") + "###set_autosave", ref enabled))
        {
            _settings.AutosaveEnabled = enabled;
            _settings.Save();
        }

        ImGui.BeginDisabled(!_settings.AutosaveEnabled);
        var seconds = _settings.AutosaveIntervalSeconds;
        ImGui.SetNextItemWidth(120f);
        if (ImGui.InputInt(Loc.T("settings.autosaveInterval") + "###set_interval", ref seconds))
        {
            _settings.AutosaveIntervalSeconds = Math.Clamp(seconds, UserSettings.MinAutosaveSeconds, UserSettings.MaxAutosaveSeconds);
            _settings.Save();
        }
        ImGui.EndDisabled();

        // Az új tagok láthatósága, ha a beírt szöveg elején nincs jel.
        DrawVisibilityChoice("settings.defaultPropertyVisibility", "set_prop_vis", _settings.DefaultPropertyVisibility,
            value => _settings.DefaultPropertyVisibility = value);
        DrawVisibilityChoice("settings.defaultOperationVisibility", "set_op_vis", _settings.DefaultOperationVisibility,
            value => _settings.DefaultOperationVisibility = value);

        var exportWithTheme = _settings.ExportWithTheme;
        if (ImGui.Checkbox(Loc.T("settings.exportWithTheme") + "###set_export_theme", ref exportWithTheme))
        {
            _settings.ExportWithTheme = exportWithTheme;
            _settings.Save();
        }

        Txt.Disabled(Loc.T("settings.recoveryFolder", UserSettings.RecoveryDirectory));
        ImGui.Spacing();
        if (ImGui.Button(Loc.Id("dialog.close", "settings_close"))) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private static string TypeName(UmlElement element) => Loc.T(element switch
    {
        UmlPackage => "element.package",
        UmlClass => "element.class",
        UmlInterface => "element.interface",
        UmlEnumeration => "element.enumeration",
        UmlAssociation => "element.association",
        UmlGeneralization => "element.generalization",
        UmlDependency => "element.dependency",
        UmlNote { IsConstraint: true } => "element.constraint",
        UmlNote => "element.note",
        UmlNoteLink => "element.noteLink",
        UmlRealization => "element.realization",
        UmlProperty => "element.property",
        UmlOperation => "element.operation",
        UmlStateMachine => "element.stateMachine",
        UmlRegion => "element.region",
        UmlSubmachineState => "element.submachineState",
        UmlState => "element.state",
        UmlFinalState => "element.finalState",
        UmlPseudostate p => "pseudo." + char.ToLowerInvariant(p.Kind.ToString()[0]) + p.Kind.ToString()[1..],
        UmlTransition => "element.transition",
        UmlActivity => "element.activity",
        UmlActivityNode => "element.activityNode",
        UmlActivityEdge => "element.activityEdge",
        UmlPartition => "element.partition",
        UmlInterruptibleRegion => "element.interruptibleRegion",
        UmlInteraction => "element.interaction",
        UmlLifeline => "element.lifeline",
        UmlMessage => "element.message",
        UmlCombinedFragment => "element.combinedFragment",
        UmlOperand => "element.operand",
        UmlActor => "element.actor",
        UmlUseCase => "element.useCase",
        UmlSubject => "element.subject",
        UmlInclude => "element.include",
        UmlExtend => "element.extend",
        _ => "model.untitled",
    });
}
