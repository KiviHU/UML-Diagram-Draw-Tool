using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.Core.Commands;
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
    private readonly CanvasView _canvas;
    private string _nameBuffer = "";
    private ElementId? _nameBufferFor;
    private string _attributeInput = "";
    private string _operationInput = "";
    private string? _memberError;
    private string? _errorToShow;
    private bool _resetLayout;

    public MainUi(AppState state, UserSettings settings)
    {
        _state = state;
        _settings = settings;
        _canvas = new CanvasView(state);
    }

    public bool QuitRequested { get; private set; }

    /// <summary>Igaz, ha a felület a következő képkockát is kéri (például az import utáni illesztés még tart).</summary>
    public bool WantsFrame => _state.NeedsFit;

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
        if (ImGui.IsKeyPressed(ImGuiKey.L)) _state.AutoLayout();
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
            if (ImGui.MenuItem(Loc.Id("menu.file.exportXmi", "file_export")))
                _prompt.Open(PromptKind.ExportXmi, "dialog.exportXmi.title", DefaultExportPath());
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

        if (ImGui.BeginMenu(Loc.Id("menu.diagram", "menu_diagram")))
        {
            var hasNodes = _state.ActiveDiagram is { Nodes.Count: > 0 };
            if (ImGui.MenuItem(Loc.Id("menu.diagram.autoLayout", "diagram_autolayout"), "Ctrl+L", false, hasNodes))
                _state.AutoLayout();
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
            DrawNameField(element);
            ImGui.Separator();

            switch (element)
            {
                case UmlClassifier classifier:
                    DrawMembers(classifier);
                    break;
                case UmlEnumeration enumeration:
                    List(Loc.T("props.literals"), enumeration.Literals);
                    break;
                case UmlAssociation association:
                    DrawAssociation(association);
                    break;
                case UmlRelationship relationship:
                    var ends = relationship.Ends.Select(id => _state.Model.Find(id)?.Name ?? "?").ToList();
                    Txt.Wrapped(Loc.T("props.relation", ends[0], ends[1]));
                    break;
            }
        }
        ImGui.End();
    }

    // ---- asszociáció tulajdonságai ----

    private string? _activeField;
    private string _fieldBuffer = "";
    private string? _fieldError;

    /// <summary>Az asszociáció két vége: szerepnév, multiplicitás, navigálhatóság, valamint az aggregáció fajtája.</summary>
    private void DrawAssociation(UmlAssociation association)
    {
        var first = _state.Model.Find(association.End1)?.Name ?? "?";
        var second = _state.Model.Find(association.End2)?.Name ?? "?";
        Txt.Wrapped(Loc.T("props.relation", first, second));
        ImGui.Spacing();

        DrawEnd(association, firstEnd: true, first);
        ImGui.Spacing();
        DrawEnd(association, firstEnd: false, second);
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

        if (_fieldError is not null) Txt.Wrapped(_fieldError);
    }

    private void DrawEnd(UmlAssociation association, bool firstEnd, string className)
    {
        var suffix = firstEnd ? "1" : "2";
        Txt.Disabled(Loc.T("props.end", className));

        TextField("role" + suffix + association.Id.Value, Loc.T("props.role"),
            firstEnd ? association.Role1 : association.Role2,
            value => _state.Stack.Execute(ClassDiagramCommands.SetRole(association, firstEnd, value)));

        TextField("mult" + suffix + association.Id.Value, Loc.T("props.multiplicity"),
            firstEnd ? association.Multiplicity1 : association.Multiplicity2,
            value =>
            {
                if (!UmlSyntax.IsValidMultiplicity(value)) { _fieldError = Loc.T("syntax.InvalidMultiplicity"); return; }
                _fieldError = null;
                _state.Stack.Execute(ClassDiagramCommands.SetMultiplicity(association, firstEnd, string.IsNullOrWhiteSpace(value) ? null : value.Trim()));
            });

        var navigable = firstEnd ? association.Navigable1 : association.Navigable2;
        if (ImGui.Checkbox(Loc.T("props.navigable") + "###nav" + suffix, ref navigable))
            _state.Stack.Execute(ClassDiagramCommands.SetNavigable(association, firstEnd, navigable));
    }

    /// <summary>Szövegmező, amely a mező elhagyásakor (vagy Enterre) egyetlen visszavonható parancsot ad.</summary>
    private void TextField(string key, string label, string? current, Action<string> commit)
    {
        var id = "###field_" + key;
        var editing = _activeField == id;
        var buffer = editing ? _fieldBuffer : current ?? "";

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint(id, label, ref buffer, 64);

        if (ImGui.IsItemActivated()) _activeField = id;
        if (ImGui.IsItemActive()) _fieldBuffer = buffer;

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            if (buffer != (current ?? "")) commit(buffer);
            _activeField = null;
        }
        else if (ImGui.IsItemDeactivated())
        {
            _activeField = null;
        }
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

    /// <summary>Attribútumok és műveletek: listázás, törlés és új felvétele UML-szintaxissal (pl. "- nev: String [0..1]").</summary>
    private void DrawMembers(UmlClassifier classifier)
    {
        Txt.Disabled(Loc.T("props.attributes"));
        foreach (var property in classifier.Properties.ToList())
        {
            if (ImGui.SmallButton("x###rm_" + property.Id.Value))
                _state.Stack.Execute(new RemoveItemCommand<UmlProperty>(Loc.T("command.removeMember"), classifier.Properties, property));
            ImGui.SameLine();
            Txt.Text(UmlSyntax.Format(property));
        }
        if (MemberInput("###add_attribute", "props.addAttribute", ref _attributeInput) is { } attribute)
            AddMember(UmlSyntax.ParseProperty(attribute).Error, () => ClassDiagramCommands.AddProperty(classifier, attribute), ref _attributeInput);

        ImGui.Spacing();
        Txt.Disabled(Loc.T("props.operations"));
        foreach (var operation in classifier.Operations.ToList())
        {
            if (ImGui.SmallButton("x###rm_" + operation.Id.Value))
                _state.Stack.Execute(new RemoveItemCommand<UmlOperation>(Loc.T("command.removeMember"), classifier.Operations, operation));
            ImGui.SameLine();
            Txt.Text(UmlSyntax.Format(operation));
        }
        if (MemberInput("###add_operation", "props.addOperation", ref _operationInput) is { } operationText)
            AddMember(UmlSyntax.ParseOperation(operationText).Error, () => ClassDiagramCommands.AddOperation(classifier, operationText), ref _operationInput);

        if (_memberError is not null) Txt.Wrapped(_memberError);
    }

    /// <summary>Beviteli mező hinttel; Enterre visszaadja a szöveget.</summary>
    private static string? MemberInput(string id, string hintKey, ref string buffer)
    {
        ImGui.SetNextItemWidth(-1);
        var entered = ImGui.InputTextWithHint(id, Loc.T(hintKey), ref buffer, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        return entered && buffer.Trim().Length > 0 ? buffer : null;
    }

    private void AddMember(SyntaxError error, Func<ICommand?> create, ref string buffer)
    {
        if (error != SyntaxError.None)
        {
            _memberError = Loc.T("syntax." + error);
            return;
        }
        if (create() is { } command) _state.Stack.Execute(command);
        _memberError = null;
        buffer = "";
        ImGui.SetKeyboardFocusHere(-1); // a mező marad aktív: több tag gyorsan egymás után felvehető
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
        Txt.Text(Loc.T("status.zoom", (int)MathF.Round(_state.Viewport.Zoom * 100)));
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
                case PromptKind.ExportXmi: _state.ExportXmi(result.Path); break;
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

    /// <summary>Az export alapértelmezett útvonala: a projektfájl vagy a modell neve, .xmi kiterjesztéssel.</summary>
    private string DefaultExportPath()
    {
        if (_state.FilePath is { } path) return Path.ChangeExtension(path, ".xmi");
        var name = string.IsNullOrWhiteSpace(_state.Model.Name) ? "model" : _state.Model.Name;
        return name + ".xmi";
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
