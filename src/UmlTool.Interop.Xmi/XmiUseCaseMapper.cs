using System.Numerics;
using Dto = EclipseUML2Integration;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>
/// A használati eset diagram XMI-importjának (EclipseUML2Integration DTO-k) átalakítása Core modellé és diagrammá. Az eredeti
/// xmi:id-k megmaradnak. A rendszerhatár a használati esetek subject hivatkozásából (vagy az UmlTool jegyzetből) jön létre, az
/// extend kiterjesztési pontja az extensionLocation hivatkozásból. Az asszociáció végei normalizáltak: az első a szereplő.
/// Az XMI nem tárol elrendezést: az elemek alapméretet kapnak, a helyüket az UmlTool.Layout használati eset-elrendezése adja.
/// </summary>
public static class XmiUseCaseMapper
{
    public static XmiMappingResult Map(Dto.UmlUseCaseDiagram source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new Mapper().Run(source);
    }

    private sealed class Mapper
    {
        private readonly UmlModel _model = new();
        private readonly List<string> _skipped = new();
        private readonly Dictionary<string, ElementId> _ids = new();
        private readonly Dictionary<string, string> _extensionPointNames = new();
        private readonly Dictionary<string, Dto.UmlProperty> _endsById = new();
        private readonly Dictionary<string, string> _typeNames = new();
        private Diagram _diagram = null!;
        private int _z;

        public XmiMappingResult Run(Dto.UmlUseCaseDiagram source)
        {
            _model.Name = source.Name;
            if (!string.IsNullOrEmpty(source.Id)) _model.Id = new ElementId(source.Id);
            _diagram = new Diagram(ElementId.New(), source.Name ?? "Use case", DiagramKind.UseCase);
            _model.Diagrams.Add(_diagram);

            // Az azonosítók előre, hogy a kapcsolatok bármelyik elemre hivatkozhassanak.
            foreach (var subject in source.Subjects) Register(subject.Id);
            foreach (var actor in source.Actors) Register(actor.Id);
            foreach (var useCase in source.UseCases)
            {
                Register(useCase.Id);
                foreach (var point in useCase.ExtensionPoints)
                    if (point.Id is not null && point.Name is not null) _extensionPointNames[point.Id] = point.Name;
            }
            IndexAssociationEnds(source);

            foreach (var subject in source.Subjects) MapSubject(subject);
            foreach (var actor in source.Actors) MapActor(actor);
            foreach (var useCase in source.UseCases) MapUseCase(useCase);

            foreach (var actor in source.Actors) MapGeneralizations(actor.Id, actor.Generalizations);
            foreach (var useCase in source.UseCases)
            {
                MapGeneralizations(useCase.Id, useCase.Generalizations);
                MapIncludesAndExtends(useCase);
            }
            foreach (var association in source.Associations) MapAssociation(association);

            ConnectEdges();
            return new XmiMappingResult(_model, _diagram, _skipped);
        }

        private void Register(string? xmiId)
        {
            if (xmiId is not null && !_ids.ContainsKey(xmiId)) _ids[xmiId] = new ElementId(xmiId);
        }

        private ElementId NewId(string? xmiId)
        {
            if (xmiId is not null && _ids.TryGetValue(xmiId, out var known)) return known;
            if (xmiId is not null)
            {
                var id = new ElementId(xmiId);
                _ids[xmiId] = id;
                return id;
            }
            return ElementId.New();
        }

        private ElementId? Resolve(string? xmiId) => xmiId is not null && _ids.TryGetValue(xmiId, out var id) ? id : null;

        private void IndexAssociationEnds(Dto.UmlUseCaseDiagram source)
        {
            foreach (var association in source.Associations)
                foreach (var end in association.OwnedEnds)
                    if (end.Id is not null) _endsById[end.Id] = end;
            foreach (var attribute in source.Actors.SelectMany(a => a.OwnedAttributes).Concat(source.UseCases.SelectMany(u => u.OwnedAttributes)))
                if (attribute.Id is not null) _endsById[attribute.Id] = attribute;
        }

        // ---- elemek ----

        private void MapSubject(Dto.UmlSubjectElement source)
        {
            var subject = new UmlSubject(NewId(source.Id)) { Name = Blank(source.Name) };
            _model.Add(subject);
            _diagram.Nodes.Add(new DiagramNode(subject.Id, Vector2.Zero, UseCaseGeometry.SubjectSize) { ZOrder = UseCaseGeometry.SubjectZOrder });
        }

        private void MapActor(Dto.UmlActorElement source)
        {
            var actor = new UmlActor(NewId(source.Id))
            {
                Name = Blank(source.Name),
                Role = source.Role?.ToLowerInvariant() switch
                {
                    "primary" => ActorRole.Primary,
                    "secondary" => ActorRole.Secondary,
                    _ => ActorRole.None,
                },
            };
            _model.Add(actor);
            AddNode(actor.Id, UseCaseGeometry.ActorSize);
            if (source.Name is not null && source.Id is not null) _typeNames[source.Id] = source.Name;
        }

        private void MapUseCase(Dto.UmlUseCaseElement source)
        {
            var useCase = new UmlUseCase(NewId(source.Id))
            {
                Name = Blank(source.Name),
                SubjectId = Resolve(source.SubjectId) is { } subject && _model.Find(subject) is UmlSubject ? subject : null,
            };
            useCase.ExtensionPoints.AddRange(source.ExtensionPoints.Select(p => Blank(p.Name)).Where(n => n is not null).Select(n => n!));
            _model.Add(useCase);
            AddNode(useCase.Id, UseCaseGeometry.UseCaseSize);
            if (source.Name is not null && source.Id is not null) _typeNames[source.Id] = source.Name;
        }

        private void AddNode(ElementId id, Vector2 size) =>
            _diagram.Nodes.Add(new DiagramNode(id, Vector2.Zero, size) { ZOrder = _z++ });

        // ---- kapcsolatok ----

        private void MapGeneralizations(string? specificXmiId, IEnumerable<Dto.UmlGeneralization> generalizations)
        {
            foreach (var generalization in generalizations)
            {
                var specific = Resolve(specificXmiId);
                var general = Resolve(generalization.GeneralId);
                // Szereplő és használati eset között nincs általánosítás: az ilyen nem jön át.
                if (specific is null || general is null || _model.Find(specific.Value) is null || _model.Find(general.Value) is null
                    || (_model.Find(specific.Value) is UmlActor) != (_model.Find(general.Value) is UmlActor))
                {
                    _skipped.Add("Generalization");
                    continue;
                }
                _model.Add(new UmlGeneralization(NewId(generalization.Id), specific.Value, general.Value));
            }
        }

        private void MapIncludesAndExtends(Dto.UmlUseCaseElement source)
        {
            var owner = Resolve(source.Id);
            foreach (var include in source.Includes)
            {
                var addition = Resolve(include.AdditionId);
                if (owner is null || addition is null || _model.Find(addition.Value) is not UmlUseCase) { _skipped.Add("Include"); continue; }
                _model.Add(new UmlInclude(NewId(include.Id), owner.Value, addition.Value));
            }

            foreach (var extend in source.Extends)
            {
                var baseCase = Resolve(extend.ExtendedCaseId);
                if (owner is null || baseCase is null || _model.Find(baseCase.Value) is not UmlUseCase) { _skipped.Add("Extend"); continue; }

                var point = extend.ExtensionLocationId is not null && _extensionPointNames.TryGetValue(extend.ExtensionLocationId, out var name)
                    ? name
                    : Blank(extend.ExtensionPointName);
                _model.Add(new UmlExtend(NewId(extend.Id), owner.Value, baseCase.Value)
                {
                    ExtensionPoint = point, Condition = Blank(extend.Condition),
                });
            }
        }

        private void MapAssociation(Dto.UmlAssociation association)
        {
            if (association.MemberEndIds.Count != 2
                || !_endsById.TryGetValue(association.MemberEndIds[0], out var endA)
                || !_endsById.TryGetValue(association.MemberEndIds[1], out var endB)
                || Resolve(endA.Type?.Id) is not { } typeA || Resolve(endB.Type?.Id) is not { } typeB)
            {
                _skipped.Add("Association");
                return;
            }

            // Az első vég a szereplő, a második a használati eset (a modellben normalizált sorrend).
            var (actorEnd, caseEnd, actorId, caseId) = _model.Find(typeA) is UmlActor
                ? (endA, endB, typeA, typeB)
                : (endB, endA, typeB, typeA);
            if (_model.Find(actorId) is not UmlActor || _model.Find(caseId) is not UmlUseCase)
            {
                _skipped.Add("Association");
                return;
            }

            _model.Add(new UmlAssociation(NewId(association.Id), actorId, caseId)
            {
                Name = Blank(association.Name),
                Role1 = Blank(actorEnd.Name), Role2 = Blank(caseEnd.Name),
                Multiplicity1 = Multiplicity(actorEnd.LowerBound, actorEnd.UpperBound),
                Multiplicity2 = Multiplicity(caseEnd.LowerBound, caseEnd.UpperBound),
            });
        }

        private void ConnectEdges()
        {
            var onDiagram = _diagram.Nodes.Select(n => n.ElementId).ToHashSet();
            foreach (var relationship in _model.Elements.OfType<UmlRelationship>())
            {
                var ends = relationship.Ends.ToList();
                if (ends.All(onDiagram.Contains)) _diagram.Edges.Add(new DiagramEdge(relationship.Id, ends[0], ends[1]));
            }
        }

        private static string? Multiplicity(string? lower, string? upper)
        {
            if (lower is null && upper is null) return null;
            if (upper is null) return lower;
            lower ??= upper == "1" ? "1" : "0";
            return lower == upper ? lower : lower + ".." + upper;
        }

        private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
