using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

/// <summary>
/// A vágólap tartalma: a kijelölt osztálydiagram-elemek önálló másolata, a köztük lévő kapcsolatokkal.
/// Értékpéldány: a forrás elemek későbbi változása nem érinti, és többször is beilleszthető.
/// </summary>
public sealed class ClipboardSnapshot
{
    internal ClipboardSnapshot(DiagramKind kind, List<UmlElement> elements, List<(ElementId Id, Vector2 Position, Vector2 Size)> nodes,
        List<(UmlRelationship Relationship, List<Vector2> Waypoints)> relationships)
    {
        Kind = kind;
        Elements = elements;
        Nodes = nodes;
        Relationships = relationships;
    }

    internal List<UmlElement> Elements { get; }
    internal List<(ElementId Id, Vector2 Position, Vector2 Size)> Nodes { get; }
    internal List<(UmlRelationship Relationship, List<Vector2> Waypoints)> Relationships { get; }

    /// <summary>A diagram fajtája, amelyről a másolat származik: csak ugyanolyan fajtájú diagramba illeszthető be.</summary>
    public DiagramKind Kind { get; }

    public int NodeCount => Nodes.Count;
    public int RelationshipCount => Relationships.Count;
}

/// <summary>A beillesztés eredménye: a parancs és az új csomópontok azonosítói (a vászon ezeket jelöli ki).</summary>
public sealed record PasteResult(ICommand Command, IReadOnlyList<ElementId> NewNodeIds);

/// <summary>
/// Másolás és beillesztés az osztály- és az aktivitásdiagramon. Osztálydiagram: osztály, interfész, felsorolás és csomag
/// (a tagjaikkal), valamint az asszociáció, általánosítás és függőség. Aktivitásdiagram: csomópontok, partíciók és a
/// folyamok. A kapcsolatok csak akkor másolódnak, ha mindkét végük a másolt elemek között van. Az új elemek új azonosítót
/// kapnak. Más elemfajták (például állapotgép-elemek) kimaradnak, mert azok a szerkezetükkel együtt másolhatók csak értelmesen.
/// </summary>
public static class Clipboard
{
    public static bool CanCopy(UmlElement? element) =>
        element is UmlClassifier or UmlEnumeration or UmlPackage or UmlActivityNode or UmlPartition;

    /// <summary>Másolat a kijelölt csomópontokról; null, ha egyik sem másolható.</summary>
    public static ClipboardSnapshot? Copy(UmlModel model, Diagram diagram, IEnumerable<ElementId> nodeIds)
    {
        var wanted = nodeIds.ToHashSet();
        var elements = new List<UmlElement>();
        var nodes = new List<(ElementId, Vector2, Vector2)>();

        foreach (var node in diagram.Nodes.Where(n => wanted.Contains(n.ElementId)))
        {
            if (model.Find(node.ElementId) is not { } element || !CanCopy(element)) continue;
            elements.Add(Clone(element, element.Id));
            nodes.Add((element.Id, node.Position, node.Size));
        }
        if (nodes.Count == 0) return null;

        var copied = nodes.Select(n => n.Item1).ToHashSet();
        var relationships = new List<(UmlRelationship, List<Vector2>)>();
        foreach (var edge in diagram.Edges)
        {
            if (model.Find(edge.ElementId) is not UmlRelationship relationship) continue;
            if (!relationship.Ends.All(copied.Contains)) continue;
            relationships.Add((CloneRelationship(relationship, relationship.Id, new Dictionary<ElementId, ElementId>()), edge.Waypoints.ToList()));
        }
        return new ClipboardSnapshot(diagram.Kind, elements, nodes, relationships);
    }

    /// <summary>
    /// Beilleszti a másolatot az eltolással. A <paramref name="rename"/> az új elem nevét adja meg (hogy egyedi legyen).
    /// Egyetlen visszavonási lépés.
    /// </summary>
    public static PasteResult Paste(UmlModel model, Diagram diagram, ClipboardSnapshot snapshot, Vector2 offset,
        Func<string?, string?>? rename = null)
    {
        var map = new Dictionary<ElementId, ElementId>();
        var commands = new List<ICommand>();
        var newNodes = new List<ElementId>();
        var activity = diagram.Kind == DiagramKind.Activity ? Activities.Of(model, diagram) : null;
        foreach (var element in snapshot.Elements) map[element.Id] = ElementId.New();

        foreach (var element in snapshot.Elements)
        {
            var id = map[element.Id];
            var copy = Clone(element, id);
            var (_, position, size) = snapshot.Nodes.First(n => n.Id == element.Id);
            var placed = Snap(position + offset);
            var zOrder = 0;

            if (copy is UmlActivityNode or UmlPartition)
            {
                // Az aktivitás-elemek neve megmarad (az UML-ben ugyanolyan nevű akciók megengedettek); a tulajdonos az
                // aktivitás, a csomópont a sávjába kerül: a vele együtt másolt sávba, vagy a helye alatti sávba.
                copy.OwnerId = activity?.Id;
                if (copy is UmlActivityNode activityNode)
                {
                    activityNode.PartitionId = activityNode.PartitionId is { } original && map.TryGetValue(original, out var copiedLane)
                        ? copiedLane
                        : ActivityCommands.PartitionAt(model, diagram, placed + size / 2f);
                }
                else
                {
                    zOrder = ActivityCommands.PartitionZOrder;
                }
            }
            else
            {
                copy.Name = rename?.Invoke(element.Name) ?? element.Name;
                // a csomagba tartozás nem másolódik: az új elem a gyökérbe kerül
                copy.OwnerId = null;
                foreach (var member in OwnedMembers(copy)) member.OwnerId = id;
            }

            commands.Add(new AddElementCommand(model, copy));
            commands.Add(new AddNodeCommand(diagram, new DiagramNode(id, placed, size) { ZOrder = zOrder }));
            newNodes.Add(id);
        }

        foreach (var (relationship, waypoints) in snapshot.Relationships)
        {
            var id = ElementId.New();
            var copy = CloneRelationship(relationship, id, map);
            if (copy is UmlActivityEdge) copy.OwnerId = activity?.Id;
            var ends = copy.Ends.ToList();
            var edge = new DiagramEdge(id, ends[0], ends[1]);
            edge.Waypoints.AddRange(waypoints.Select(w => Snap(w + offset)));

            commands.Add(new AddElementCommand(model, copy));
            commands.Add(new AddEdgeCommand(diagram, edge));
        }

        return new PasteResult(new CompositeCommand("Beillesztés", commands), newNodes);
    }

    // ---- klónozás ----

    private static Vector2 Snap(Vector2 v) => new(MathF.Round(v.X / 8f) * 8f, MathF.Round(v.Y / 8f) * 8f);

    private static IEnumerable<UmlElement> OwnedMembers(UmlElement element) => element switch
    {
        UmlClassifier c => c.Properties.Cast<UmlElement>().Concat(c.Operations),
        _ => Enumerable.Empty<UmlElement>(),
    };

    private static UmlElement Clone(UmlElement source, ElementId id)
    {
        switch (source)
        {
            case UmlClassifier classifier:
            {
                UmlClassifier copy = classifier is UmlInterface ? new UmlInterface(id) : new UmlClass(id);
                copy.Name = classifier.Name;
                copy.OwnerId = classifier.OwnerId;
                copy.IsAbstract = classifier.IsAbstract;
                foreach (var p in classifier.Properties)
                    copy.Properties.Add(new UmlProperty(id == classifier.Id ? p.Id : ElementId.New())
                    {
                        Name = p.Name, OwnerId = id, Visibility = p.Visibility, Type = p.Type,
                        Multiplicity = p.Multiplicity, DefaultValue = p.DefaultValue, IsStatic = p.IsStatic,
                    });
                foreach (var o in classifier.Operations)
                {
                    var operation = new UmlOperation(id == classifier.Id ? o.Id : ElementId.New())
                    {
                        Name = o.Name, OwnerId = id, Visibility = o.Visibility, ReturnType = o.ReturnType, ReturnMultiplicity = o.ReturnMultiplicity,
                        IsStatic = o.IsStatic, IsAbstract = o.IsAbstract,
                    };
                    operation.Parameters.AddRange(o.Parameters.Select(x => new UmlParameter(x.Name, x.Type)));
                    copy.Operations.Add(operation);
                }
                return copy;
            }
            case UmlEnumeration enumeration:
            {
                var copy = new UmlEnumeration(id) { Name = enumeration.Name, OwnerId = enumeration.OwnerId };
                copy.Literals.AddRange(enumeration.Literals);
                return copy;
            }
            case UmlPackage package:
                return new UmlPackage(id) { Name = package.Name, OwnerId = package.OwnerId };
            case UmlActivityNode node:
                // A sávhoz tartozást (PartitionId) a beillesztés dönti el, a hívott aktivitás hivatkozása megmarad.
                return new UmlActivityNode(id, node.Kind)
                {
                    Name = node.Name, Text = node.Text, CalledActivityId = node.CalledActivityId,
                    OwnerId = node.OwnerId, PartitionId = node.PartitionId,
                };
            case UmlPartition partition:
                return new UmlPartition(id) { Name = partition.Name, OwnerId = partition.OwnerId };
            default:
                throw new NotSupportedException(source.GetType().Name);
        }
    }

    private static UmlRelationship CloneRelationship(UmlRelationship source, ElementId id, Dictionary<ElementId, ElementId> map)
    {
        ElementId Map(ElementId end) => map.TryGetValue(end, out var mapped) ? mapped : end;

        UmlRelationship copy = source switch
        {
            UmlAssociation a => new UmlAssociation(id, Map(a.End1), Map(a.End2))
            {
                Role1 = a.Role1, Role2 = a.Role2, Multiplicity1 = a.Multiplicity1, Multiplicity2 = a.Multiplicity2,
                Aggregation = a.Aggregation, Navigable1 = a.Navigable1, Navigable2 = a.Navigable2,
            },
            UmlGeneralization g => new UmlGeneralization(id, Map(g.Specific), Map(g.General)),
            UmlDependency d => new UmlDependency(id, Map(d.Client), Map(d.Supplier)),
            UmlRealization r => new UmlRealization(id, Map(r.Client), Map(r.Supplier)),
            UmlActivityEdge e => new UmlActivityEdge(id, Map(e.Source), Map(e.Target))
            {
                Guard = e.Guard, Weight = e.Weight, IsObjectFlow = e.IsObjectFlow, IsExceptionHandler = e.IsExceptionHandler, OwnerId = e.OwnerId,
            },
            _ => throw new NotSupportedException(source.GetType().Name),
        };
        copy.Name = source.Name;
        return copy;
    }
}
