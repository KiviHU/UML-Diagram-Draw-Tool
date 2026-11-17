using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;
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
            var source = new EclipseUML2Integration.XmiClassDiagramImporter().Import(path);
            var result = XmiToCoreMapper.Map(source);
            Replace(result.Model, result.Diagram, null);
        });
    }

    public void Open(string path)
    {
        Run(() =>
        {
            var project = _store.Load(path);
            Replace(project.Model, project.Diagrams.FirstOrDefault(), path);
        });
    }

    public void Save(string path)
    {
        Run(() =>
        {
            _store.Save(new UmlProject { Model = Model }, path);
            FilePath = path;
        });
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
        ActiveDiagram = diagram;
        FilePath = path;
        Stack = new CommandStack();
        Selection = new Selection();
        FocusedElement = null;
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
