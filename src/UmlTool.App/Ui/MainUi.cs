using System.Numerics;
using ImGuiNET;
using UmlTool.App.Localization;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.App.Ui;

/// <summary>
/// A főablak felülete: menü, modellböngésző, vászon, tulajdonságpanel és állapotsor. Az ImGui.NET csomag nem
/// tartalmaz dokkolást, ezért a panelek szabadon mozgatható ablakok, amelyek első indításkor a helyükre kerülnek,
/// az elrendezést pedig az imgui.ini őrzi meg. Minden felhasználónak látható szöveg a Loc-on keresztül jön.
/// </summary>
public sealed class MainUi
{
    private const float StatusBarHeight = 26f;

    private readonly AppState _state;
    private readonly UserSettings _settings;
    private readonly PathPrompt _prompt = new();
    private string? _errorToShow;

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
        var leftWidth = MathF.Min(280f, size.X * 0.22f);
        var rightWidth = MathF.Min(300f, size.X * 0.24f);

        DrawModelBrowser(area, new Vector2(leftWidth, size.Y));
        DrawCanvas(area + new Vector2(leftWidth, 0), new Vector2(size.X - leftWidth - rightWidth, size.Y));
        DrawProperties(area + new Vector2(size.X - rightWidth, 0), new Vector2(rightWidth, size.Y));
        DrawStatusBar(area + new Vector2(0, size.Y), new Vector2(size.X, StatusBarHeight));

        DrawDialogs();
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
                    if (ImGui.MenuItem(language.Name + "###lang_" + language.Code, null, selected, true))
                    {
                        Loc.Instance.SetLanguage(language.Code);
                        _settings.Language = language.Code;
                        _settings.Save();
                    }
                }
                ImGui.EndMenu();
            }
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu(Loc.Id("menu.help", "menu_help")))
        {
            ImGui.TextDisabled(Loc.T("about.text"));
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();
    }

    // ---- modellböngésző ----

    private void DrawModelBrowser(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
        ImGui.Begin(Loc.Id("panel.model", "panel_model"));

        var model = _state.Model;
        if (model.Elements.Count == 0 && model.Diagrams.All(d => d.Nodes.Count == 0))
        {
            ImGui.TextDisabled(Loc.T("model.empty"));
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
                    foreach (var property in classifier.Properties) ImGui.BulletText(UmlSyntax.Format(property));
                    foreach (var operation in classifier.Operations) ImGui.BulletText(UmlSyntax.Format(operation));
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

    private void DrawCanvas(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
        ImGui.Begin(Loc.Id("panel.canvas", "panel_canvas"));

        if (_state.ActiveDiagram is { } diagram)
        {
            ImGui.Text(diagram.Name);
            ImGui.TextDisabled(Loc.T("canvas.info", diagram.Name, diagram.Nodes.Count, diagram.Edges.Count));
        }
        ImGui.Separator();
        ImGui.TextDisabled(Loc.T("canvas.placeholder"));
        ImGui.End();
    }

    // ---- tulajdonságok ----

    private void DrawProperties(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
        ImGui.Begin(Loc.Id("panel.properties", "panel_properties"));

        var element = _state.CurrentElement();
        if (element is null)
        {
            ImGui.TextDisabled(Loc.T("props.none"));
        }
        else
        {
            ImGui.Text(Loc.T("props.type", TypeName(element)));
            ImGui.TextWrapped(Loc.T("props.name", element.Name ?? Loc.T("model.untitled")));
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
                    ImGui.TextWrapped(Loc.T("props.relation", ends[0], ends[1]));
                    break;
            }
        }
        ImGui.End();
    }

    private static void List(string title, IEnumerable<string> lines)
    {
        var items = lines.ToList();
        if (items.Count == 0) return;
        ImGui.TextDisabled(title);
        foreach (var line in items) ImGui.BulletText(line);
    }

    // ---- állapotsor ----

    private void DrawStatusBar(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove
                                       | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus;
        ImGui.Begin("###statusbar", flags);

        var selected = _state.Selection.Nodes.Count + _state.Selection.Edges.Count;
        ImGui.Text(Loc.T("status.zoom", 100));
        ImGui.SameLine(0, 24);
        ImGui.Text(Loc.T("status.selection", selected));
        ImGui.SameLine(0, 24);
        ImGui.Text(Loc.T("status.warnings", 0));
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
            ImGui.TextWrapped(Loc.T("dialog.error.generic", _errorToShow ?? ""));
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
