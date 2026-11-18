using System.Numerics;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.Core.Commands;

/// <summary>A használati eset diagram kapcsolattípusai (EA06).</summary>
public enum UseCaseConnection { Association, Generalization, Include, Extend }

/// <summary>Miért nem húzható egy kapcsolat két elem között.</summary>
public enum UseCaseConnectionIssue { None, NotAUseCaseElement, WrongEnds, Self, Duplicate }

/// <summary>A használati eset diagram méretei.</summary>
public static class UseCaseGeometry
{
    public static readonly Vector2 ActorSize = new(70, 100);
    public static readonly Vector2 UseCaseSize = new(160, 64);
    public static readonly Vector2 SubjectSize = new(380, 320);

    /// <summary>A rendszerhatár a használati esetek mögött áll.</summary>
    public const int SubjectZOrder = -1000;

    /// <summary>A rendszerhatár fejléce (a név sora).</summary>
    public const float SubjectHeader = 28f;
}

/// <summary>
/// A használati eset diagram parancsai: szereplő, használati eset, rendszerhatár és a négyféle kapcsolat. Mind egy visszavonási lépés.
/// A rendszerhatárban álló használati eset a <see cref="UmlUseCase.SubjectId"/>-n át tartozik hozzá; mozgatáskor a hozzárendelés igazodik.
/// </summary>
public static class UseCaseCommands
{
    public static (ICommand Command, UmlActor Actor) CreateActor(UmlModel model, Diagram diagram, Vector2 position, string name,
        ActorRole role = ActorRole.None)
    {
        var actor = new UmlActor(ElementId.New()) { Name = name, Role = role };
        var command = new CompositeCommand("Szereplő létrehozása", new ICommand[]
        {
            new AddElementCommand(model, actor),
            new AddNodeCommand(diagram, new DiagramNode(actor.Id, position, UseCaseGeometry.ActorSize)),
        });
        return (command, actor);
    }

    /// <summary>Új használati eset; ha a közepe egy rendszerhatár fölé esik, abba kerül.</summary>
    public static (ICommand Command, UmlUseCase UseCase) CreateUseCase(UmlModel model, Diagram diagram, Vector2 position, string name,
        Vector2? size = null)
    {
        var nodeSize = size ?? UseCaseGeometry.UseCaseSize;
        var useCase = new UmlUseCase(ElementId.New())
        {
            Name = name, SubjectId = SubjectAt(model, diagram, position + nodeSize / 2f),
        };
        var command = new CompositeCommand("Használati eset létrehozása", new ICommand[]
        {
            new AddElementCommand(model, useCase),
            new AddNodeCommand(diagram, new DiagramNode(useCase.Id, position, nodeSize)),
        });
        return (command, useCase);
    }

    /// <summary>Új rendszerhatár (a háttérben álló, nagy keret); a már alatta álló használati esetek bekerülnek.</summary>
    public static (ICommand Command, UmlSubject Subject) CreateSubject(UmlModel model, Diagram diagram, Vector2 position, string name,
        Vector2? size = null)
    {
        var frameSize = size ?? UseCaseGeometry.SubjectSize;
        var subject = new UmlSubject(ElementId.New()) { Name = name };
        var node = new DiagramNode(subject.Id, position, frameSize) { ZOrder = UseCaseGeometry.SubjectZOrder };

        var commands = new List<ICommand> { new AddElementCommand(model, subject), new AddNodeCommand(diagram, node) };
        foreach (var useCaseNode in diagram.Nodes)
        {
            if (model.Find(useCaseNode.ElementId) is not UmlUseCase useCase || useCase.SubjectId is not null) continue;
            var center = useCaseNode.Position + useCaseNode.Size / 2f;
            if (center.X >= position.X && center.X <= position.X + frameSize.X && center.Y >= position.Y && center.Y <= position.Y + frameSize.Y)
                commands.Add(new SetValueCommand<ElementId?>("Rendszerhatár", useCase.SubjectId, subject.Id, v => useCase.SubjectId = v));
        }
        return (new CompositeCommand("Rendszerhatár létrehozása", commands), subject);
    }

    /// <summary>A pont alatti rendszerhatár (több egymásba ágyazottnál a legkisebb területű); null, ha nincs.</summary>
    public static ElementId? SubjectAt(UmlModel model, Diagram diagram, Vector2 point)
    {
        DiagramNode? best = null;
        foreach (var frame in diagram.Nodes)
        {
            if (model.Find(frame.ElementId) is not UmlSubject) continue;
            var max = frame.Position + frame.Size;
            if (point.X < frame.Position.X || point.X > max.X || point.Y < frame.Position.Y || point.Y > max.Y) continue;
            if (best is null || frame.Size.X * frame.Size.Y < best.Size.X * best.Size.Y) best = frame;
        }
        return best?.ElementId;
    }

    /// <summary>
    /// Mozgatás után a használati esetek rendszerhatárhoz rendelését igazítja a keretek és a használati esetek új helyéhez.
    /// A <paramref name="moved"/> a mozgatott gyökércsomópontok, a <paramref name="delta"/> az eltolás (a modell még a mozgatás
    /// előtti állapotban van). Null, ha semmi sem változik.
    /// </summary>
    public static ICommand? ReassignSubjects(UmlModel model, Diagram diagram, IEnumerable<DiagramNode> moved, Vector2 delta)
    {
        var movedIds = moved.Select(n => n.ElementId).ToHashSet();
        Vector2 Shift(DiagramNode n) => movedIds.Contains(n.ElementId) ? delta : Vector2.Zero;

        var frames = diagram.Nodes.Where(n => model.Find(n.ElementId) is UmlSubject)
            .Select(n => (Node: n, Min: n.Position + Shift(n), Max: n.Position + Shift(n) + n.Size)).ToList();

        var commands = new List<ICommand>();
        foreach (var node in diagram.Nodes)
        {
            if (model.Find(node.ElementId) is not UmlUseCase useCase) continue;
            var center = node.Position + Shift(node) + node.Size / 2f;
            var inside = frames.Where(f => center.X >= f.Min.X && center.X <= f.Max.X && center.Y >= f.Min.Y && center.Y <= f.Max.Y)
                .OrderBy(f => (f.Max.X - f.Min.X) * (f.Max.Y - f.Min.Y)).FirstOrDefault();
            var target = inside.Node?.ElementId;
            if (target != useCase.SubjectId)
                commands.Add(new SetValueCommand<ElementId?>("Rendszerhatár", useCase.SubjectId, target, v => useCase.SubjectId = v));
        }
        return commands.Count == 0 ? null : new CompositeCommand("Rendszerhatár", commands);
    }

    // ---- kapcsolatok ----

    /// <summary>
    /// A kapcsolat húzhatósága. Asszociáció: szereplő és használati eset között (bármelyik irányban); általánosítás: két szereplő vagy két
    /// használati eset között; include és extend: két használati eset között. Önmagára egyik sem; ugyanaz a kapcsolat kétszer sem.
    /// </summary>
    public static UseCaseConnectionIssue CheckConnection(UmlModel model, UseCaseConnection kind, ElementId source, ElementId target)
    {
        var from = model.Find(source);
        var to = model.Find(target);
        if (from is not (UmlActor or UmlUseCase) || to is not (UmlActor or UmlUseCase)) return UseCaseConnectionIssue.NotAUseCaseElement;
        if (source == target) return UseCaseConnectionIssue.Self;

        var ok = kind switch
        {
            UseCaseConnection.Association => from is UmlActor && to is UmlUseCase || from is UmlUseCase && to is UmlActor,
            UseCaseConnection.Generalization => from is UmlActor && to is UmlActor || from is UmlUseCase && to is UmlUseCase,
            _ => from is UmlUseCase && to is UmlUseCase,
        };
        if (!ok) return UseCaseConnectionIssue.WrongEnds;

        var duplicate = model.Elements.OfType<UmlRelationship>().Any(r => kind switch
        {
            UseCaseConnection.Association => r is UmlAssociation a && SamePair(a.End1, a.End2, source, target),
            UseCaseConnection.Generalization => r is UmlGeneralization g && g.Specific == source && g.General == target,
            UseCaseConnection.Include => r is UmlInclude i && i.Including == source && i.Included == target,
            _ => r is UmlExtend e && e.Extension == source && e.Base == target,
        });
        return duplicate ? UseCaseConnectionIssue.Duplicate : UseCaseConnectionIssue.None;
    }

    private static bool SamePair(ElementId a, ElementId b, ElementId x, ElementId y) => a == x && b == y || a == y && b == x;

    /// <summary>
    /// Kapcsolat két elem között. Az asszociáció végei normalizáltak: az első vég a szereplő, a második a használati eset. A
    /// diagramon az él a megadott irányban fut (általánosítás: leszármazott → ős, include: tartalmazó → tartalmazott, extend:
    /// kiterjesztés → alap). Érvénytelen kapcsolatra <see cref="InvalidOperationException"/>-t dob (a hívó előbb a
    /// <see cref="CheckConnection"/>-t használja).
    /// </summary>
    public static (ICommand Command, UmlRelationship Relationship) Connect(UmlModel model, Diagram diagram, UseCaseConnection kind,
        ElementId source, ElementId target)
    {
        var issue = CheckConnection(model, kind, source, target);
        if (issue != UseCaseConnectionIssue.None) throw new InvalidOperationException($"A kapcsolat nem húzható: {issue}.");

        var id = ElementId.New();
        UmlRelationship relationship = kind switch
        {
            UseCaseConnection.Association => model.Find(source) is UmlActor
                ? new UmlAssociation(id, source, target)
                : new UmlAssociation(id, target, source),
            UseCaseConnection.Generalization => new UmlGeneralization(id, source, target),
            UseCaseConnection.Include => new UmlInclude(id, source, target),
            _ => new UmlExtend(id, source, target),
        };

        var command = new CompositeCommand("Kapcsolat rajzolása", new ICommand[]
        {
            new AddElementCommand(model, relationship),
            new AddEdgeCommand(diagram, new DiagramEdge(id, source, target)),
        });
        return (command, relationship);
    }

    // ---- tulajdonságok ----

    public static ICommand SetRole(UmlActor actor, ActorRole role) =>
        new SetValueCommand<ActorRole>("Szerep", actor.Role, role, v => actor.Role = v);

    /// <summary>A használati eset kiterjesztési pontjainak teljes listája; az üres és az ismétlődő nevek elmaradnak.</summary>
    public static ICommand SetExtensionPoints(UmlUseCase useCase, IEnumerable<string> points)
    {
        var cleaned = points.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var before = useCase.ExtensionPoints.ToList();
        return new SetValueCommand<List<string>>("Kiterjesztési pontok", before, cleaned, v =>
        {
            useCase.ExtensionPoints.Clear();
            useCase.ExtensionPoints.AddRange(v);
        });
    }

    public static ICommand SetExtensionPoint(UmlExtend extend, string? point)
    {
        var value = string.IsNullOrWhiteSpace(point) ? null : point.Trim();
        return new SetValueCommand<string?>("Kiterjesztési pont", extend.ExtensionPoint, value, v => extend.ExtensionPoint = v);
    }

    public static ICommand SetCondition(UmlExtend extend, string? condition)
    {
        var value = string.IsNullOrWhiteSpace(condition) ? null : condition.Trim();
        return new SetValueCommand<string?>("Feltétel", extend.Condition, value, v => extend.Condition = v);
    }

    /// <summary>
    /// Az asszociáció egyik végének multiplicitása ("1", "0..1", "1..*", "*"). Null, ha a szöveg érvénytelen; az üres szöveg az
    /// alapértelmezést (1..1) állítja vissza.
    /// </summary>
    public static ICommand? SetMultiplicity(UmlAssociation association, bool actorEnd, string? text)
    {
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (value is not null && !UmlSyntax.IsValidMultiplicity(value)) return null;
        return ClassDiagramCommands.SetMultiplicity(association, actorEnd, value);
    }
}
