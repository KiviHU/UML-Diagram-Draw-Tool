using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>A leképezés eredménye: a Core modell és az átugrott (még nem támogatott) elemek metaosztályai.</summary>
public sealed class XmiMappingResult
{
    public XmiMappingResult(UmlModel model, Diagram diagram, IReadOnlyList<string> skipped)
    {
        Model = model;
        Diagram = diagram;
        Skipped = skipped;
    }

    public UmlModel Model { get; }

    /// <summary>Az XMI nem tárol elrendezést: a csomópontok egyszerű rácsban állnak (az automatikus elrendezés a 3. napon jön).</summary>
    public Diagram Diagram { get; }

    /// <summary>Az átugrott elemek metaosztályai (ismeretlen XML megőrzése az 5. napi feladat).</summary>
    public IReadOnlyList<string> Skipped { get; }
}

/// <summary>
/// Az XMI-import DTO-k (EclipseUML2Integration) átalakítása Core modellé. Az eredeti xmi:id-k megmaradnak.
/// Az osztálydiagram elemeit támogatja: csomag, osztály, felsorolás, asszociáció, általánosítás, függőség.
/// </summary>
public static class XmiToCoreMapper
{
    private const float ColumnWidth = 240f;
    private const int Columns = 4;

    public static XmiMappingResult Map(Dto.UmlClassDiagram source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var mapper = new Mapper();
        return mapper.Run(source);
    }

    private sealed class Mapper
    {
        private readonly UmlModel _model = new();
        private readonly List<string> _skipped = new();
        private readonly Dictionary<string, string> _typeNames = new();
        private readonly Dictionary<string, Dto.UmlProperty> _endsById = new();
        // Navigálható vég: az osztály attribútuma (association attribútummal) vagy az asszociáció navigableOwnedEnd-je.
        private readonly HashSet<string> _navigableEnds = new();
        private readonly Dictionary<string, ElementId> _ids = new();

        public XmiMappingResult Run(Dto.UmlClassDiagram source)
        {
            _model.Name = source.Name;
            if (!string.IsNullOrEmpty(source.Id)) _model.Id = new ElementId(source.Id);
            Index(source.PackagedElements);

            var diagram = new Diagram(NewId(source.Id), source.Name ?? "Osztálydiagram", DiagramKind.Class);
            _model.Diagrams.Add(diagram);

            // Két menet: előbb az elemek, aztán a kapcsolatok, mert azok a másik oldal elemeire hivatkoznak.
            var relationships = new List<(Dto.UmlElement Dto, ElementId? Owner)>();
            MapElements(source.PackagedElements, null, relationships);
            foreach (var (dto, owner) in relationships) MapRelationship(dto, owner);

            LayoutAndConnect(diagram);
            return new XmiMappingResult(_model, diagram, _skipped);
        }

        // ---- előfeldolgozás ----

        private void Index(IEnumerable<Dto.UmlElement> elements)
        {
            foreach (var element in elements)
            {
                if (element.Id is not null && element.Name is not null) _typeNames[element.Id] = element.Name;

                switch (element)
                {
                    case Dto.UmlPackage package:
                        Index(package.PackagedElements);
                        break;
                    case Dto.UmlClass umlClass:
                        foreach (var attribute in umlClass.Attributes)
                        {
                            if (attribute.Id is null) continue;
                            _endsById[attribute.Id] = attribute;
                            if (attribute.AssociationId is not null) _navigableEnds.Add(attribute.Id);
                        }
                        break;
                    case Dto.UmlAssociation association:
                        foreach (var end in association.OwnedEnds)
                            if (end.Id is not null) _endsById[end.Id] = end;
                        foreach (var id in association.NavigableOwnedEndIds) _navigableEnds.Add(id);
                        break;
                }
            }
        }

        private ElementId NewId(string? xmiId)
        {
            if (xmiId is not null && !_ids.ContainsKey(xmiId))
            {
                var id = new ElementId(xmiId);
                _ids[xmiId] = id;
                return id;
            }
            return ElementId.New();
        }

        private ElementId? Resolve(string? xmiId) =>
            xmiId is not null && _ids.TryGetValue(xmiId, out var id) ? id : null;

        // ---- elemek ----

        private void MapElements(IEnumerable<Dto.UmlElement> elements, ElementId? owner,
            List<(Dto.UmlElement, ElementId?)> relationships)
        {
            foreach (var element in elements)
            {
                switch (element)
                {
                    case Dto.UmlPackage package:
                        var umlPackage = new UmlPackage(NewId(package.Id)) { Name = package.Name, OwnerId = owner };
                        _model.Add(umlPackage);
                        MapElements(package.PackagedElements, umlPackage.Id, relationships);
                        break;

                    case Dto.UmlClass umlClass:
                        MapClass(umlClass, owner);
                        relationships.Add((umlClass, owner)); // az általánosítások később
                        break;

                    case Dto.UmlEnumeration enumeration:
                        var e = new UmlEnumeration(NewId(enumeration.Id)) { Name = enumeration.Name, OwnerId = owner };
                        e.Literals.AddRange(enumeration.Literals.Select(l => l.Name ?? ""));
                        _model.Add(e);
                        break;

                    case Dto.UmlAssociation or Dto.UmlDependency:
                        relationships.Add((element, owner));
                        break;

                    // A típusok (PrimitiveType, DataType) csak névként kellenek, a Core-ban nem külön elemek.
                    case { Metaclass: "PrimitiveType" or "DataType" }:
                        break;

                    default:
                        _skipped.Add(element.Metaclass);
                        break;
                }
            }
        }

        private void MapClass(Dto.UmlClass source, ElementId? owner)
        {
            UmlClassifier umlClass = source.Metaclass == "Interface"
                ? new UmlInterface(NewId(source.Id))
                : new UmlClass(NewId(source.Id));
            umlClass.Name = source.Name;
            umlClass.OwnerId = owner;
            umlClass.IsAbstract = source.IsAbstract;

            // Az asszociációhoz tartozó végek (association attribútum) nem tulajdonságok, hanem a kapcsolat végei.
            foreach (var attribute in source.Attributes.Where(a => a.AssociationId is null))
            {
                umlClass.Properties.Add(new UmlProperty(NewId(attribute.Id))
                {
                    Name = attribute.Name,
                    OwnerId = umlClass.Id,
                    Visibility = ParseVisibility(attribute.Visibility),
                    Type = TypeName(attribute.Type),
                    Multiplicity = Multiplicity(attribute.LowerBound, attribute.UpperBound),
                    DefaultValue = attribute.DefaultValue,
                    IsStatic = attribute.IsStatic,
                });
            }

            foreach (var op in source.Operations)
            {
                var operation = new UmlOperation(NewId(op.Id))
                {
                    Name = op.Name,
                    OwnerId = umlClass.Id,
                    Visibility = ParseVisibility(op.Visibility),
                    IsStatic = op.IsStatic,
                    IsAbstract = op.IsAbstract,
                };
                foreach (var parameter in op.Parameters)
                {
                    if (parameter.Direction == "return")
                    {
                        operation.ReturnType = TypeName(parameter.Type);
                        // Az "1" az alapérték (a Modelio minden visszatérésre kiírja): csak a ténylegesen eltérőt (pl. "*") őrizzük meg.
                        var multiplicity = operation.ReturnType is null ? null : Multiplicity(parameter.LowerBound, parameter.UpperBound);
                        operation.ReturnMultiplicity = multiplicity == "1" ? null : multiplicity;
                    }
                    else operation.Parameters.Add(new UmlParameter(parameter.Name ?? "", TypeName(parameter.Type)));
                }
                umlClass.Operations.Add(operation);
            }

            _model.Add(umlClass);
        }

        // ---- kapcsolatok ----

        private void MapRelationship(Dto.UmlElement source, ElementId? owner)
        {
            switch (source)
            {
                case Dto.UmlClass umlClass:
                    foreach (var generalization in umlClass.Generalizations)
                    {
                        var specific = Resolve(umlClass.Id);
                        var general = Resolve(generalization.GeneralId);
                        if (specific is null || general is null) { _skipped.Add("Generalization"); continue; }
                        _model.Add(new UmlGeneralization(NewId(generalization.Id), specific.Value, general.Value)
                        {
                            OwnerId = specific,
                        });
                    }

                    foreach (var realization in umlClass.Realizations)
                    {
                        var client = Resolve(umlClass.Id);
                        var contract = Resolve(realization.ContractId);
                        if (client is null || contract is null) { _skipped.Add("InterfaceRealization"); continue; }
                        _model.Add(new UmlRealization(NewId(realization.Id), client.Value, contract.Value) { OwnerId = client });
                    }
                    break;

                case Dto.UmlAssociation association:
                    MapAssociation(association, owner);
                    break;

                case Dto.UmlDependency dependency:
                    var first = true;
                    foreach (var clientId in dependency.ClientIds)
                    foreach (var supplierId in dependency.SupplierIds)
                    {
                        var client = Resolve(clientId);
                        var supplier = Resolve(supplierId);
                        if (client is null || supplier is null) { _skipped.Add("Dependency"); continue; }
                        // Az első pár megtartja az eredeti azonosítót, a továbbiak újat kapnak.
                        var id = first ? NewId(dependency.Id) : ElementId.New();
                        first = false;
                        _model.Add(new UmlDependency(id, client.Value, supplier.Value)
                        {
                            Name = dependency.Name,
                            OwnerId = owner,
                        });
                    }
                    break;
            }
        }

        private void MapAssociation(Dto.UmlAssociation association, ElementId? owner)
        {
            if (association.MemberEndIds.Count != 2
                || !_endsById.TryGetValue(association.MemberEndIds[0], out var endA)
                || !_endsById.TryGetValue(association.MemberEndIds[1], out var endB))
            {
                _skipped.Add("Association");
                return;
            }

            var typeA = Resolve(endA.Type?.Id);
            var typeB = Resolve(endB.Type?.Id);
            if (typeA is null || typeB is null) { _skipped.Add("Association"); return; }

            // Egy vég típusa az az osztály, amely azon az oldalon áll; az aggregáció rombusza az ellenkező oldalra kerül.
            var aggregationA = ParseAggregation(endA.Aggregation); // rombusz a B oldalon
            var aggregationB = ParseAggregation(endB.Aggregation); // rombusz az A oldalon

            var result = new UmlAssociation(NewId(association.Id), typeA.Value, typeB.Value)
            {
                Name = association.Name,
                OwnerId = owner,
                Role1 = Blank(endA.Name), Role2 = Blank(endB.Name),
                Multiplicity1 = Multiplicity(endA.LowerBound, endA.UpperBound),
                Multiplicity2 = Multiplicity(endB.LowerBound, endB.UpperBound),
                Aggregation = aggregationB,
                Navigable1 = IsNavigable(endA),
                Navigable2 = IsNavigable(endB),
            };

            if (aggregationA != AggregationKind.None && aggregationB == AggregationKind.None)
            {
                // A rombusz a B oldalon áll: a modellben a rombusz mindig az End1 oldalán van, ezért felcseréljük a végeket.
                result = new UmlAssociation(result.Id, typeB.Value, typeA.Value)
                {
                    Name = result.Name,
                    OwnerId = owner,
                    Role1 = result.Role2, Role2 = result.Role1,
                    Multiplicity1 = result.Multiplicity2, Multiplicity2 = result.Multiplicity1,
                    Aggregation = aggregationA,
                    Navigable1 = result.Navigable2, Navigable2 = result.Navigable1,
                };
            }

            _model.Add(result);
        }

        // ---- diagram ----

        private void LayoutAndConnect(Diagram diagram)
        {
            var y = 0f;
            var rowHeight = 0f;
            var column = 0;

            foreach (var element in _model.Elements.Where(e => e is UmlClassifier or UmlEnumeration))
            {
                var members = element switch
                {
                    UmlClassifier c => c.Properties.Count + c.Operations.Count,
                    UmlEnumeration en => en.Literals.Count,
                    _ => 0,
                };
                var size = new Vector2(180, Math.Max(80, 44 + 18 * members));

                diagram.Nodes.Add(new DiagramNode(element.Id, new Vector2(column * ColumnWidth, y), size)
                {
                    ZOrder = diagram.Nodes.Count,
                });

                rowHeight = Math.Max(rowHeight, size.Y);
                if (++column == Columns)
                {
                    column = 0;
                    y += rowHeight + 60;
                    rowHeight = 0;
                }
            }

            var onDiagram = diagram.Nodes.Select(n => n.ElementId).ToHashSet();
            foreach (var relationship in _model.Elements.OfType<UmlRelationship>())
            {
                var ends = relationship.Ends.ToList();
                if (ends.All(onDiagram.Contains))
                    diagram.Edges.Add(new DiagramEdge(relationship.Id, ends[0], ends[1]));
            }
        }

        // ---- segédek ----

        private string? TypeName(Dto.UmlTypeReference? type)
        {
            if (type is null) return null;
            if (type.Id is not null && _typeNames.TryGetValue(type.Id, out var name)) return name;
            if (type.Href is not null)
            {
                var hash = type.Href.LastIndexOf('#');
                return hash >= 0 ? type.Href[(hash + 1)..] : type.Href;
            }
            return type.Id;
        }

        private static string? Multiplicity(string? lower, string? upper)
        {
            if (lower is null && upper is null) return null;
            if (upper is null) return lower;
            // Üres alsó határ (lowerValue érték nélkül) az UML-ben 0.
            lower ??= upper == "1" ? "1" : "0";
            return lower == upper ? lower : lower + ".." + upper;
        }

        private bool IsNavigable(Dto.UmlProperty end) => end.Id is not null && _navigableEnds.Contains(end.Id);

        private static string? Blank(string? s) => string.IsNullOrEmpty(s) ? null : s;

        private static Visibility ParseVisibility(string? value) => value switch
        {
            "private" => Visibility.Private,
            "protected" => Visibility.Protected,
            "package" => Visibility.Package,
            _ => Visibility.Public,
        };

        private static AggregationKind ParseAggregation(string? value) => value switch
        {
            "shared" => AggregationKind.Shared,
            "composite" => AggregationKind.Composite,
            _ => AggregationKind.None,
        };
    }
}
