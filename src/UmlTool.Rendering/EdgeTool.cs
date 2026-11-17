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
}

public static class CanvasTools
{
    public static bool IsPlacement(this CanvasToolKind kind) =>
        kind is CanvasToolKind.AddClass or CanvasToolKind.AddInterface
             or CanvasToolKind.AddEnumeration or CanvasToolKind.AddPackage;

    public static bool IsRelationship(this CanvasToolKind kind) =>
        kind is CanvasToolKind.Association or CanvasToolKind.Aggregation or CanvasToolKind.Composition
             or CanvasToolKind.Generalization or CanvasToolKind.Dependency;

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
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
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
            CanvasToolKind.Association => new UmlAssociation(id, source, target),
            CanvasToolKind.Aggregation => new UmlAssociation(id, source, target) { Aggregation = AggregationKind.Shared },
            CanvasToolKind.Composition => new UmlAssociation(id, source, target) { Aggregation = AggregationKind.Composite },
            CanvasToolKind.Generalization => new UmlGeneralization(id, source, target),
            CanvasToolKind.Dependency => new UmlDependency(id, source, target),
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

    public EdgeTool(Diagram diagram, UmlModel model, CommandStack stack, Selection selection, Viewport viewport)
    {
        _diagram = diagram;
        _model = model;
        _stack = stack;
        _selection = selection;
        _viewport = viewport;
    }

    public CanvasToolKind Kind { get; set; } = CanvasToolKind.Association;
    public bool IsDragging => _source is not null;

    /// <summary>Az előnézeti vonal: a forrás doboz határától az egérig. Null, ha nincs húzás.</summary>
    public (Vector2 From, Vector2 To)? PreviewLine
    {
        get
        {
            if (_source is not { } id) return null;
            var node = _diagram.Nodes.FirstOrDefault(n => n.ElementId == id);
            return node is null ? null : (EdgeGeometry.BoxExit(node, _current), _current);
        }
    }

    /// <summary>A csomópont, amelyre a felengedéskor a kapcsolat csatlakozna (a vászon kiemelheti).</summary>
    public ElementId? Target { get; private set; }

    public void MouseDown(Vector2 world)
    {
        Cancel();
        var hit = NodeAt(world);
        if (hit is null) return;
        _source = hit;
        _current = world;
        _selection.SelectNode(hit.Value);
    }

    public void MouseMove(Vector2 world)
    {
        if (_source is null) return;
        _current = world;
        Target = NodeAt(world);
    }

    /// <summary>Felengedés: igaz, ha létrejött a kapcsolat.</summary>
    public bool MouseUp(Vector2 world)
    {
        if (_source is not { } source) return false;
        MouseMove(world);
        var target = Target;
        Cancel();

        // Az asszociáció visszahurkolhat az osztályra, a többi kapcsolat önmagára nem értelmes.
        if (target is null || (target == source && Kind != CanvasToolKind.Association)) return false;

        var relationship = CanvasTools.CreateRelationship(Kind, source, target.Value);
        _stack.Execute(ClassDiagramCommands.Connect(_model, _diagram, relationship));
        _selection.SelectEdge(relationship.Id);
        return true;
    }

    public void Cancel()
    {
        _source = null;
        Target = null;
    }

    private ElementId? NodeAt(Vector2 world)
    {
        var hit = HitTester.Hit(_diagram, world, 1f / _viewport.Scale);
        return hit.Kind == HitKind.Node ? hit.Id : null;
    }
}
