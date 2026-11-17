using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.App.Platform;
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
    private static readonly CanvasToolKind[] ElementTools =
    {
        CanvasToolKind.Select, CanvasToolKind.AddClass, CanvasToolKind.AddInterface,
        CanvasToolKind.AddEnumeration, CanvasToolKind.AddPackage,
    };

    private static readonly CanvasToolKind[] RelationshipTools =
    {
        CanvasToolKind.Association, CanvasToolKind.Aggregation, CanvasToolKind.Composition,
        CanvasToolKind.Generalization, CanvasToolKind.Dependency,
    };

    private const string ContextPopup = "canvas_ctx";
    private const float HandleSize = 7f;

    private readonly AppState _state;
    private readonly ClassNotation _notation = new();

    private const int SettleFrames = 6;

    private bool _arranged;
    private int _settleFrames;
    private bool _panning;
    private bool _leftActive;
    private CanvasToolKind _leftTool;
    private Vector2 _contextWorld;

    public CanvasView(AppState state) => _state = state;

    public void Draw()
    {
        ImGui.Begin(Loc.Id("panel.canvas", "panel_canvas"), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawToolbar();

        var diagram = _state.ActiveDiagram;
        var origin = ImGui.GetCursorScreenPos();
        var size = ImGui.GetContentRegionAvail();
        if (diagram is null || size.X < 20 || size.Y < 20)
        {
            ImGui.End();
            return;
        }

        ImGui.InvisibleButton("##canvas", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();

        var viewport = _state.Viewport;
        var list = ImGui.GetWindowDrawList();
        var surface = new ImGuiDrawSurface(list, viewport, origin);

        if (_state.NeedsFit)
        {
            // A dobozokat egyszer méretezzük és rendezzük rácsba. A nézet illesztését néhány képkockán át ismételjük,
            // mert induláskor a dokkolt ablak mérete csak pár képkocka után lesz végleges.
            if (!_arranged)
            {
                NodeFitter.FitSizes(diagram, _state.Model, _notation, surface);
                new LayeredLayout().Compute(diagram, _state.Model).ApplyTo(diagram);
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
        }

        HandleInput(diagram, origin, size, hovered);

        list.PushClipRect(origin, origin + size, true);
        list.AddRectFilled(origin, origin + size, Pack(NotationStyle.Background));
        DrawGrid(list, origin, size, viewport);
        DrawDiagram(diagram, surface, list, origin, viewport);
        if (diagram.Nodes.Count == 0 && !_leftActive)
            list.AddText(origin + new Vector2(16, 16), Pack(NotationStyle.TextMuted), Loc.T("canvas.hint"));
        list.PopClipRect();

        DrawContextMenu(diagram, size);
        ImGui.End();
    }

    // ---- eszköztár ----

    private void DrawToolbar()
    {
        // Az elemek és a kapcsolatok eszközei egy sorban; a gombok közé SameLine kerül, de a sor végére nem,
        // különben a vászon az utolsó gomb mellé csúszna.
        var first = true;
        foreach (var tool in ElementTools.Concat(RelationshipTools))
        {
            if (!first)
            {
                ImGui.SameLine();
                if (tool == RelationshipTools[0])
                {
                    Txt.Disabled("|");
                    ImGui.SameLine();
                }
            }
            first = false;
            ToolButton(tool);
        }
    }

    private void ToolButton(CanvasToolKind tool)
    {
        var active = _state.ActiveTool == tool;
        if (active) ImGui.PushStyleColor(ImGuiCol.Button, Pack(NotationStyle.Accent with { A = 150 }));

        if (ImGui.Button(Loc.Id("tool." + tool.ToString().ToLowerInvariant(), "tool_" + tool))) _state.ActiveTool = tool;

        if (active) ImGui.PopStyleColor();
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

        // Bal gomb: az aktív eszköz.
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _leftTool = _state.ActiveTool;
            if (_leftTool.IsPlacement())
            {
                Place(diagram, _leftTool, world);
                _state.ActiveTool = CanvasToolKind.Select;
            }
            else
            {
                _leftActive = true;
                if (_leftTool.IsRelationship())
                {
                    edges.Kind = _leftTool;
                    edges.MouseDown(world);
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
            if (_leftTool.IsRelationship())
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
            var hit = HitTester.Hit(diagram, world, 1f / viewport.Scale, _state.Selection.Nodes);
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
            _leftActive = false;
            _state.ActiveTool = CanvasToolKind.Select;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Delete)) DeleteSelection(diagram, fromModel: io.KeyShift);

        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Key0)) FitView(diagram, size);
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.A))
            _state.Selection.SelectNodes(diagram.Nodes.Select(n => n.ElementId), additive: false);
    }

    private void DeleteSelection(Diagram diagram, bool fromModel)
    {
        if (_state.SelectTool?.DeleteSelected(_state.Model, fromModel) is not { } command) return;
        _state.Stack.Execute(command);
        _state.Selection.Prune(diagram);
    }

    private void FitView(Diagram diagram, Vector2 size)
    {
        if (NodeFitter.Bounds(diagram) is { } bounds) _state.Viewport.Fit(bounds.Min, bounds.Max, size);
    }

    /// <summary>Új elem a kattintás helyén: elem és csomópont egyetlen parancsban, a tartalomhoz mért mérettel.</summary>
    private void Place(Diagram diagram, CanvasToolKind kind, Vector2 world)
    {
        var baseName = Loc.T("new." + kind.ToString().Substring(3).ToLowerInvariant());
        var element = CanvasTools.CreateElement(kind, _state.NewName(baseName));

        var node = new DiagramNode(element.Id, Viewport.SnapToGrid(world), SelectTool.MinNodeSize);
        var measuring = new UmlModel();
        measuring.Add(element);
        var surface = new ImGuiDrawSurface(ImGui.GetWindowDrawList(), _state.Viewport, Vector2.Zero);
        node.Size = Vector2.Max(_notation.Measure(node, measuring, surface), SelectTool.MinNodeSize);

        _state.Stack.Execute(UmlTool.Core.Commands.ClassDiagramCommands.CreateElement(
            _state.Model, diagram, element, node, Loc.T("command.create")));
        _state.Selection.SelectNode(element.Id);
    }

    private void DrawContextMenu(Diagram diagram, Vector2 size)
    {
        if (!ImGui.BeginPopup(ContextPopup)) return;

        foreach (var kind in new[] { CanvasToolKind.AddClass, CanvasToolKind.AddInterface, CanvasToolKind.AddEnumeration, CanvasToolKind.AddPackage })
        {
            if (ImGui.MenuItem(Loc.Id("tool." + kind.ToString().ToLowerInvariant(), "ctx_" + kind)))
                Place(diagram, kind, _contextWorld);
        }

        ImGui.Separator();
        var hasSelection = !_state.Selection.IsEmpty;
        if (ImGui.MenuItem(Loc.Id("canvas.delete.diagram", "ctx_del_diagram"), "Del", false, hasSelection))
            DeleteSelection(diagram, fromModel: false);
        if (ImGui.MenuItem(Loc.Id("canvas.delete.model", "ctx_del_model"), "Shift+Del", false, hasSelection))
            DeleteSelection(diagram, fromModel: true);

        ImGui.Separator();
        if (ImGui.MenuItem(Loc.Id("canvas.fit", "ctx_fit"), "Ctrl+0")) FitView(diagram, size);
        ImGui.EndPopup();
    }

    // ---- rajzolás ----

    private void DrawDiagram(Diagram diagram, ImGuiDrawSurface surface, ImDrawListPtr list, Vector2 origin, Viewport viewport)
    {
        var select = _state.SelectTool!;
        var edges = _state.EdgeTool!;
        var model = _state.Model;
        var selection = _state.Selection;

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
        preview.Edges.AddRange(diagram.Edges);

        foreach (var edge in diagram.Edges)
            _notation.DrawEdge(edge, preview, model, surface, selection.IsEdgeSelected(edge.ElementId));

        foreach (var (node, _) in preview.Nodes.Select((n, i) => (n, i)).OrderBy(x => x.n.ZOrder).ThenBy(x => x.i))
            _notation.DrawNode(node, model, surface, selection.IsNodeSelected(node.ElementId));

        // Átméretezési fogópontok: csak pontosan egy kijelölt csomópontnál.
        if (selection.Nodes.Count == 1 && select.State is SelectState.Idle or SelectState.Resize or SelectState.Pressed)
        {
            var selected = preview.Nodes.FirstOrDefault(n => selection.IsNodeSelected(n.ElementId));
            if (selected is not null) DrawHandles(list, origin, viewport, selected);
        }

        // Kapcsolatrajzolás előnézete és a célelem kiemelése.
        if (edges.PreviewLine is { } line)
        {
            surface.Line(line.From, line.To, NotationStyle.Accent, 2f);
            if (edges.Target is { } target && preview.Nodes.FirstOrDefault(n => n.ElementId == target) is { } targetNode)
                surface.Rect(targetNode.Position, targetNode.Position + targetNode.Size, NotationStyle.Accent, new Color(0, 0, 0, 0), 3f);
        }

        // Keretes kijelölés.
        if (select.RubberBand is { } band)
            surface.Rect(band.Min, band.Max, NotationStyle.Accent, NotationStyle.AccentFill, 1f);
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
