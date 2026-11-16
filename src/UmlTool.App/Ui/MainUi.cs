using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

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
    private readonly PathPrompt _prompt = new();
    private string? _errorToShow;
    private bool _resetLayout;

    public MainUi(AppState state, UserSettings settings)
    {
        _state = state;
        _settings = settings;
    }

    public bool QuitRequested { get; private set; }

    public void Draw()
    {
        HandleShortcuts();
        DrawMenu();

        var viewport = ImGui.GetMainViewport();
        // A WorkPos a menüsor első képkockája után frissül, ezért a magasságot magunk vesszük figyelembe.
        var menuHeight = ImGui.GetFrameHeight();
        var area = viewport.Pos + new Vector2(0, menuHeight);
        var size = viewport.Size - new Vector2(0, menuHeight + StatusBarHeight);

        DrawDockHost(area, size);
        DrawModelBrowser();
        DrawCanvas();
        DrawProperties();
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
        ImGuiP.DockBuilderDockWindow("###panel_canvas", center);
        ImGuiP.DockBuilderDockWindow("###panel_properties", bottom);
        ImGuiP.DockBuilderFinish(id);
    }

    // ---- menü és gyorsbillentyűk ----

    private void HandleShortcuts()
    {
        var io = ImGui.GetIO();
        if (io.WantTextInput || !io.KeyCtrl) return;

        if (ImGui.IsKeyPressed(ImGuiKey.Z) && _state.Stack.CanUndo) _state.Stack.Undo();
        if (ImGui.IsKeyPressed(ImGuiKey.Y) && _state.Stack.CanRedo) _state.Stack.Redo();
    }

    private void DrawMenu()
    {
        if (!ImGui.BeginMainMenuBar()) return;

        if (ImGui.BeginMenu(Loc.Id("menu.file", "menu_file")))
        {
            if (ImGui.MenuItem(Loc.Id("menu.file.new", "file_new"))) _state.NewProject();
            if (ImGui.MenuItem(Loc.Id("menu.file.open", "file_open")))
                _prompt.Open(PromptKind.Open, "dialog.open.title", _state.FilePath ?? "project.umlproj");
            if (ImGui.MenuItem(Loc.Id("menu.file.save", "file_save")))
                _prompt.Open(PromptKind.Save, "dialog.save.title", _state.FilePath ?? "project.umlproj");
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.file.importXmi", "file_import")))
                _prompt.Open(PromptKind.ImportXmi, "dialog.import.title", "samples/lab02_3.xmi");
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.file.exit", "file_exit"))) QuitRequested = true;
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.edit", "menu_edit")))
        {
            var undoLabel = _state.Stack.NextUndoName is { } undo ? Loc.T("menu.edit.undoNamed", undo) : Loc.T("menu.edit.undo");
            var redoLabel = _state.Stack.NextRedoName is { } redo ? Loc.T("menu.edit.redoNamed", redo) : Loc.T("menu.edit.redo");
            if (ImGui.MenuItem(undoLabel + "###edit_undo", "Ctrl+Z", false, _state.Stack.CanUndo)) _state.Stack.Undo();
            if (ImGui.MenuItem(redoLabel + "###edit_redo", "Ctrl+Y", false, _state.Stack.CanRedo)) _state.Stack.Redo();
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
            ImGui.Separator();
            if (ImGui.MenuItem(Loc.Id("menu.view.resetLayout", "view_reset_layout"))) _resetLayout = true;
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.help", "menu_help")))
        {
            Txt.Disabled(Loc.T("about.text"));
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();
    }

    // ---- modellböngésző ----

    private void DrawModelBrowser()
    {
        ImGui.Begin(Loc.Id("panel.model", "panel_model"));

        var model = _state.Model;
        if (model.Elements.Count == 0 && model.Diagrams.All(d => d.Nodes.Count == 0))
        {
            Txt.Disabled(Loc.T("model.empty"));
        }
        else
        {
            var children = model.Elements.ToLookup(e => e.OwnerId?.Value ?? "");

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
                    ImGui.TreeNodeEx(diagram.Name + "###diagram_" + diagram.Id.Value, flags);
                }
                ImGui.TreePop();
            }
        }

        ImGui.End();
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

            var open = ImGui.TreeNodeEx(Label(element) + "###el_" + element.Id.Value, flags);
            if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) SelectFromBrowser(element);

            if (open && hasChildren)
            {
                if (element is UmlClassifier classifier)
                {
                    foreach (var property in classifier.Properties) Txt.Bullet(UmlSyntax.Format(property));
                    foreach (var operation in classifier.Operations) Txt.Bullet(UmlSyntax.Format(operation));
                }
                DrawChildren(element.Id.Value, children);
                ImGui.TreePop();
            }
        }
    }

    private string Label(UmlElement element)
    {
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

    private void DrawCanvas()
    {
        ImGui.Begin(Loc.Id("panel.canvas", "panel_canvas"));

        if (_state.ActiveDiagram is { } diagram)
        {
            Txt.Text(diagram.Name);
            Txt.Disabled(Loc.T("canvas.info", diagram.Name, diagram.Nodes.Count, diagram.Edges.Count));
        }
        ImGui.Separator();
        Txt.Disabled(Loc.T("canvas.placeholder"));
        ImGui.End();
    }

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
            Txt.Wrapped(Loc.T("props.name", element.Name ?? Loc.T("model.untitled")));
            ImGui.Separator();

            switch (element)
            {
                case UmlClassifier classifier:
                    List(Loc.T("props.attributes"), classifier.Properties.Select(UmlSyntax.Format));
                    List(Loc.T("props.operations"), classifier.Operations.Select(UmlSyntax.Format));
                    break;
                case UmlEnumeration enumeration:
                    List(Loc.T("props.literals"), enumeration.Literals);
                    break;
                case UmlRelationship relationship:
                    var ends = relationship.Ends.Select(id => _state.Model.Find(id)?.Name ?? "?").ToList();
                    Txt.Wrapped(Loc.T("props.relation", ends[0], ends[1]));
                    break;
            }
        }
        ImGui.End();
    }

    private static void List(string title, IEnumerable<string> lines)
    {
        var items = lines.ToList();
        if (items.Count == 0) return;
        Txt.Disabled(title);
        foreach (var line in items) Txt.Bullet(line);
    }

    // ---- állapotsor ----

    private void DrawStatusBar(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking
                                       | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus;
        ImGui.Begin("###statusbar", flags);

        var selected = _state.Selection.Nodes.Count + _state.Selection.Edges.Count;
        Txt.Text(Loc.T("status.zoom", 100));
        ImGui.SameLine(0, 24);
        Txt.Text(Loc.T("status.selection", selected));
        ImGui.SameLine(0, 24);
        Txt.Text(Loc.T("status.warnings", 0));
        ImGui.End();
    }

    // ---- párbeszédek ----

    private void DrawDialogs()
    {
        if (_prompt.Draw() is { } result)
        {
            switch (result.Kind)
            {
                case PromptKind.Open: _state.Open(result.Path); break;
                case PromptKind.Save: _state.Save(result.Path); break;
                case PromptKind.ImportXmi: _state.ImportXmi(result.Path); break;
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

    private static string TypeName(UmlElement element) => Loc.T(element switch
    {
        UmlPackage => "element.package",
        UmlClass => "element.class",
        UmlInterface => "element.interface",
        UmlEnumeration => "element.enumeration",
        UmlAssociation => "element.association",
        UmlGeneralization => "element.generalization",
        UmlDependency => "element.dependency",
        UmlProperty => "element.property",
        UmlOperation => "element.operation",
        _ => "model.untitled",
    });
}
