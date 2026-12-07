using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using UmlTool.Core.Model;

namespace UmlTool.Interop.Xmi;

/// <summary>
/// A Core modell kiírása XMI-be, ugyanabban a nyelvjárásban, amelyet az importer olvas (Eclipse UML2 3.0.0, XMI 2.1,
/// a Modelio "Objing" exportálója): így a fájl visszaolvasható a Modelióba. Az eredeti xmi:id-k megmaradnak;
/// amiknek a Core nem tárol azonosítót (paraméterek, asszociációs végek, felsorolás-literálok), azok származtatott,
/// de a modellből mindig ugyanúgy képzett azonosítót kapnak.
/// Az osztálydiagram elemeit írja ki: csomag, osztály, interfész, felsorolás, asszociáció, általánosítás, függőség.
/// </summary>
public static class XmiCoreExporter
{
    private static readonly XNamespace Xmi = "http://schema.omg.org/spec/XMI/2.1";
    private static readonly XNamespace Uml = "http://www.eclipse.org/uml2/3.0.0/UML";

    private const string UmlPrimitivesLibrary = "pathmap://UML_LIBRARIES/UMLPrimitiveTypes.library.uml#";
    private const string EcorePrimitivesLibrary = "pathmap://UML_LIBRARIES/EcorePrimitiveTypes.library.uml#";

    private static readonly HashSet<string> UmlPrimitives = new(StringComparer.Ordinal)
    {
        "Integer", "String", "Boolean", "UnlimitedNatural", "Real",
    };

    private static readonly HashSet<string> EcorePrimitives = new(StringComparer.Ordinal)
    {
        "EBigDecimal", "EBigInteger", "EBoolean", "EBooleanObject", "EByte", "EByteArray", "EByteObject", "EChar",
        "ECharacterObject", "EDate", "EDouble", "EDoubleObject", "EFloat", "EFloatObject", "EInt", "EIntegerObject",
        "ELong", "ELongObject", "EShort", "EShortObject", "EString",
    };

    private static readonly Regex MultiplicityPattern =
        new(@"^(?<lower>\d+|\*)(\.\.(?<upper>\d+|\*))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static XDocument Export(UmlModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new Writer(model).Build();
    }

    /// <summary>Atomi mentés: ideiglenes fájlba ír, majd átnevezi, így megszakadt írás nem csonkítja a meglévő fájlt.</summary>
    public static void Save(UmlModel model, string path)
    {
        var document = Export(model);
        var temp = path + ".tmp";

        var settings = new XmlWriterSettings
        {
            Indent = true,
            IndentChars = "  ",
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
        };
        using (var writer = XmlWriter.Create(temp, settings))
            document.Save(writer);

        File.Move(temp, path, overwrite: true);
    }

    public static string ToXml(UmlModel model)
    {
        var builder = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, IndentChars = "  ", Encoding = new UTF8Encoding(false) };
        using (var writer = XmlWriter.Create(builder, settings))
            Export(model).Save(writer);
        return builder.ToString();
    }

    private sealed class Writer
    {
        private readonly UmlModel _model;
        private readonly HashSet<string> _usedIds = new(StringComparer.Ordinal);
        private readonly Dictionary<ElementId, XElement> _classifierElements = new();
        private readonly Dictionary<string, XElement> _containers = new();
        private readonly Dictionary<string, ElementId> _localTypes = new(StringComparer.Ordinal);
        private readonly List<XElement> _localTypeElements = new();
        private readonly Dictionary<ElementId, XElement> _useCaseElements = new();
        private readonly Dictionary<(ElementId UseCase, string Name), ElementId> _extensionPointIds = new();
        private Dictionary<ElementId, ElementId> _sendIds = new();
        private Dictionary<ElementId, ElementId> _receiveIds = new();

        public Writer(UmlModel model)
        {
            _model = model;
            _usedIds.Add(model.Id.Value);
            foreach (var element in model.Elements)
            {
                _usedIds.Add(element.Id.Value);
                if (element is UmlClassifier classifier)
                {
                    foreach (var property in classifier.Properties) _usedIds.Add(property.Id.Value);
                    foreach (var operation in classifier.Operations) _usedIds.Add(operation.Id.Value);
                }
            }
        }

        public XDocument Build()
        {
            var root = new XElement(Uml + "Model",
                new XAttribute(XNamespace.Xmlns + "xmi", Xmi),
                new XAttribute(XNamespace.Xmlns + "uml", Uml),
                new XAttribute(Xmi + "version", "2.1"),
                new XAttribute(Xmi + "id", _model.Id.Value));
            if (_model.Name is not null) root.SetAttributeValue("name", _model.Name);

            root.Add(ExporterAnnotation());
            _containers[""] = root;

            // 1. menet: a tartalmazók és típusok (a kapcsolatok az ő elemeikre hivatkoznak).
            var children = _model.Elements.ToLookup(e => e.OwnerId?.Value ?? "");
            EmitContainers("", children);

            // 2. menet: a kapcsolatok, a tulajdonos elem már létezik.
            foreach (var relationship in _model.Elements.OfType<UmlRelationship>())
                EmitRelationship(relationship);

            foreach (var type in _localTypeElements) root.Add(type);
            return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        }

        // ---- fejléc ----

        private XElement ExporterAnnotation()
        {
            // Az Objing exportáló jelölése; a Modelio ugyanezt a szerkezetet írja.
            return new XElement("eAnnotations",
                new XAttribute(Xmi + "id", Derive(_model.Id, "annotation")),
                new XAttribute("source", "Objing"),
                new XElement("contents",
                    new XAttribute(Xmi + "type", "uml:Property"),
                    new XAttribute(Xmi + "id", Derive(_model.Id, "exporter")),
                    new XAttribute("name", "exporterVersion"),
                    new XElement("defaultValue",
                        new XAttribute(Xmi + "type", "uml:LiteralString"),
                        new XAttribute(Xmi + "id", Derive(_model.Id, "exporter_value")),
                        new XAttribute("value", "3.0.0"))));
        }

        // ---- elemek ----

        private void EmitContainers(string ownerKey, ILookup<string, UmlElement> children)
        {
            var parent = _containers[ownerKey];
            foreach (var element in children[ownerKey])
            {
                switch (element)
                {
                    case UmlPackage package:
                        var packageElement = NewPackaged("uml:Package", package);
                        parent.Add(packageElement);
                        _containers[package.Id.Value] = packageElement;
                        EmitContainers(package.Id.Value, children);
                        break;

                    case UmlClassifier classifier:
                        var classifierElement = NewPackaged(classifier is UmlInterface ? "uml:Interface" : "uml:Class", classifier);
                        if (classifier.IsAbstract) classifierElement.SetAttributeValue("isAbstract", "true");
                        foreach (var property in classifier.Properties) classifierElement.Add(WriteProperty(property));
                        foreach (var operation in classifier.Operations) classifierElement.Add(WriteOperation(operation));
                        parent.Add(classifierElement);
                        _classifierElements[classifier.Id] = classifierElement;
                        break;

                    case UmlStateMachine machine:
                        parent.Add(WriteStateMachine(machine, children));
                        break;

                    case UmlActivity activity:
                        parent.Add(WriteActivity(activity, children, parent));
                        break;

                    case UmlInteraction interaction:
                        parent.Add(WriteInteraction(interaction, parent));
                        break;

                    case UmlActor actor:
                        parent.Add(WriteActor(actor));
                        break;

                    case UmlUseCase useCase:
                        parent.Add(WriteUseCase(useCase));
                        break;

                    case UmlSubject subject:
                        parent.Add(WriteSubject(subject));
                        break;

                    case UmlEnumeration enumeration:
                        var enumerationElement = NewPackaged("uml:Enumeration", enumeration);
                        var index = 0;
                        foreach (var literal in enumeration.Literals)
                            enumerationElement.Add(new XElement("ownedLiteral",
                                new XAttribute(Xmi + "id", Derive(enumeration.Id, "literal" + index++)),
                                new XAttribute("name", literal)));
                        parent.Add(enumerationElement);
                        break;
                }
            }
        }

        // ---- használati eset ----

        /// <summary>
        /// Szereplő (uml:Actor), használati eset (uml:UseCase kiterjesztési pontokkal és a rendszerhatárra mutató subject
        /// attribútummal) és rendszerhatár (uml:Component, UmlTool jegyzettel). A szereplő szerepe (elsődleges, másodlagos) az
        /// UmlTool forrású jegyzetben utazik, amelyet a Modelio figyelmen kívül hagy.
        /// </summary>
        private XElement WriteActor(UmlActor actor)
        {
            var element = NewPackaged("uml:Actor", actor);
            if (actor.Role != ActorRole.None) element.Add(Annotation(actor.Id, "role", actor.Role.ToString().ToLowerInvariant()));
            _useCaseElements[actor.Id] = element;
            return element;
        }

        private XElement WriteUseCase(UmlUseCase useCase)
        {
            var element = NewPackaged("uml:UseCase", useCase);
            if (useCase.SubjectId is { } subject && _model.Find(subject) is UmlSubject)
                element.SetAttributeValue("subject", subject.Value);

            for (var i = 0; i < useCase.ExtensionPoints.Count; i++)
            {
                var pointId = Derive(useCase.Id, "xp" + i);
                _extensionPointIds[(useCase.Id, useCase.ExtensionPoints[i])] = pointId;
                element.Add(new XElement("extensionPoint",
                    new XAttribute(Xmi + "id", pointId.Value),
                    new XAttribute("name", useCase.ExtensionPoints[i])));
            }
            _useCaseElements[useCase.Id] = element;
            return element;
        }

        private XElement WriteSubject(UmlSubject subject)
        {
            var element = NewPackaged("uml:Component", subject);
            element.Add(Annotation(subject.Id, "kind", "subject"));
            return element;
        }

        /// <summary>UmlTool forrású jegyzet egy kulcs-érték párral: a saját információnk, amelyet más eszköz átugorhat.</summary>
        private XElement Annotation(ElementId owner, string key, string value) =>
            new("eAnnotations",
                new XAttribute(Xmi + "id", Derive(owner, "an_" + key).Value),
                new XAttribute("source", "UmlTool"),
                new XElement("details",
                    new XAttribute(Xmi + "id", Derive(owner, "dt_" + key).Value),
                    new XAttribute("key", key),
                    new XAttribute("value", value)));

        private void EmitInclude(UmlInclude include)
        {
            if (!_useCaseElements.TryGetValue(include.Including, out var owner) || _model.Find(include.Included) is not UmlUseCase) return;
            owner.Add(new XElement("include",
                new XAttribute(Xmi + "id", include.Id.Value),
                new XAttribute("addition", include.Included.Value)));
        }

        private void EmitExtend(UmlExtend extend)
        {
            if (!_useCaseElements.TryGetValue(extend.Extension, out var owner) || _model.Find(extend.Base) is not UmlUseCase) return;

            var result = new XElement("extend",
                new XAttribute(Xmi + "id", extend.Id.Value),
                new XAttribute("extendedCase", extend.Base.Value));

            if (!string.IsNullOrWhiteSpace(extend.ExtensionPoint))
            {
                var point = extend.ExtensionPoint!.Trim();
                if (_extensionPointIds.TryGetValue((extend.Base, point), out var pointId))
                    result.SetAttributeValue("extensionLocation", pointId.Value);
                else
                    result.Add(Annotation(extend.Id, "extensionPoint", point)); // a pont nem az alap kiterjesztési pontja: a név így sem vész el
            }

            if (!string.IsNullOrWhiteSpace(extend.Condition))
            {
                result.Add(new XElement("condition",
                    new XAttribute(Xmi + "type", "uml:Constraint"),
                    new XAttribute(Xmi + "id", Derive(extend.Id, "cond").Value),
                    new XElement("specification",
                        new XAttribute(Xmi + "type", "uml:LiteralString"),
                        new XAttribute(Xmi + "id", Derive(extend.Id, "condspec").Value),
                        new XAttribute("value", extend.Condition!.Trim()))));
            }
            owner.Add(result);
        }

        // ---- szekvencia ----

        /// <summary>
        /// Az interakció az UML2 szerkezetében: életvonalak (a képviselt résztvevő tulajdonsága a típusával; az aktor típusa
        /// uml:Actor), a fragmensek időrendben (üzenet-előfordulások, kombinált fragmensek operandusokkal és őrfeltétellel,
        /// futási specifikációk) és az üzenetek. Az aktor típusa a tartalmazó csomagba kerül.
        /// </summary>
        private XElement WriteInteraction(UmlInteraction interaction, XElement container)
        {
            var element = NewPackaged("uml:Interaction", interaction);
            var lifelines = Sequences.Lifelines(_model, interaction.Id).ToList();
            var messages = Sequences.Messages(_model, interaction.Id);

            // Az előfordulások azonosítói előre, hogy a futási specifikációk és az üzenetek hivatkozhassanak rájuk.
            var sendOccurrence = _sendIds = messages.ToDictionary(m => m.Id, m => Derive(m.Id, "send"));
            var receiveOccurrence = _receiveIds = messages.ToDictionary(m => m.Id, m => Derive(m.Id, "recv"));

            var coveredBy = lifelines.ToDictionary(l => l.Id, _ => new List<string>());
            var actors = new Dictionary<string, ElementId>(StringComparer.Ordinal);

            foreach (var lifeline in lifelines)
            {
                var lifelineElement = new XElement("lifeline", new XAttribute(Xmi + "id", lifeline.Id.Value));
                if (!string.IsNullOrEmpty(lifeline.Name)) lifelineElement.SetAttributeValue("name", lifeline.Name);

                if (!string.IsNullOrEmpty(lifeline.TypeName))
                {
                    var partId = Derive(lifeline.Id, "part");
                    var part = new XElement("ownedAttribute", new XAttribute(Xmi + "id", partId.Value));
                    if (!string.IsNullOrEmpty(lifeline.Name)) part.SetAttributeValue("name", lifeline.Name);

                    if (lifeline.IsActor)
                    {
                        if (!actors.TryGetValue(lifeline.TypeName!, out var actorId))
                        {
                            actorId = Derive(_model.Id, "actor_" + Regex.Replace(lifeline.TypeName!, "[^A-Za-z0-9_]", "_"));
                            actors[lifeline.TypeName!] = actorId;
                            container.Add(new XElement("packagedElement",
                                new XAttribute(Xmi + "type", "uml:Actor"),
                                new XAttribute(Xmi + "id", actorId.Value),
                                new XAttribute("name", lifeline.TypeName!)));
                        }
                        part.SetAttributeValue("type", actorId.Value);
                    }
                    else
                    {
                        ApplyType(part, lifeline.TypeName);
                    }

                    element.Add(part);
                    lifelineElement.SetAttributeValue("represents", partId.Value);
                }
                element.Add(lifelineElement);
            }

            var fragments = new List<XElement>();
            EmitInteractionContents(fragments, interaction.Id, coveredBy);

            // Futási specifikációk: a hívás fogadó előfordulásától a válasz küldő előfordulásáig.
            foreach (var activation in Sequences.Activations(_model, interaction.Id).Where(a => a.EndMessage is not null))
            {
                var execution = new XElement("fragment",
                    new XAttribute(Xmi + "type", "uml:BehaviorExecutionSpecification"),
                    new XAttribute(Xmi + "id", Derive(activation.StartMessage, "exec").Value),
                    new XAttribute("covered", activation.Lifeline.Value),
                    new XAttribute("start", receiveOccurrence[activation.StartMessage].Value),
                    new XAttribute("finish", sendOccurrence[activation.EndMessage!.Value].Value));
                fragments.Add(execution);
                if (coveredBy.TryGetValue(activation.Lifeline, out var list)) list.Add(execution.Attribute(Xmi + "id")!.Value);
            }

            foreach (var fragment in fragments) element.Add(fragment);

            foreach (var message in messages)
            {
                var result = new XElement("message", new XAttribute(Xmi + "id", message.Id.Value));
                if (!string.IsNullOrEmpty(message.Name)) result.SetAttributeValue("name", message.Name);
                result.SetAttributeValue("messageSort", MessageSort(message.Kind));
                result.SetAttributeValue("sendEvent", sendOccurrence[message.Id].Value);
                result.SetAttributeValue("receiveEvent", receiveOccurrence[message.Id].Value);
                element.Add(result);
            }

            // Az életvonalak coveredBy listája a rájuk eső előfordulásokból és fragmensekből.
            foreach (var lifelineElement in element.Elements("lifeline"))
            {
                var id = new ElementId((string)lifelineElement.Attribute(Xmi + "id")!);
                if (coveredBy.TryGetValue(id, out var list) && list.Count > 0)
                    lifelineElement.SetAttributeValue("coveredBy", string.Join(" ", list));
            }
            return element;
        }

        /// <summary>A tároló tartalma időrendben: az üzenetek két előfordulása, a kombinált fragmensek operandusaikkal (rekurzívan).</summary>
        private void EmitInteractionContents(List<XElement> host, ElementId container, Dictionary<ElementId, List<string>> coveredBy)
        {
            foreach (var child in Sequences.OrderedChildren(_model, container))
            {
                switch (child)
                {
                    case UmlMessage message:
                        host.Add(Occurrence(message, isSend: true, message.Source, coveredBy));
                        host.Add(Occurrence(message, isSend: false, message.Target, coveredBy));
                        break;

                    case UmlCombinedFragment fragment:
                        host.Add(WriteCombinedFragment(fragment, coveredBy));
                        break;
                }
            }
        }

        private XElement Occurrence(UmlMessage message, bool isSend, ElementId lifeline, Dictionary<ElementId, List<string>> coveredBy)
        {
            // A megszüntetés fogadó vége az életvonal vége (DestructionOccurrenceSpecification).
            var type = !isSend && message.Kind == MessageKind.Destroy
                ? "uml:DestructionOccurrenceSpecification"
                : "uml:MessageOccurrenceSpecification";
            var id = (isSend ? _sendIds : _receiveIds)[message.Id];
            var result = new XElement("fragment",
                new XAttribute(Xmi + "type", type),
                new XAttribute(Xmi + "id", id.Value),
                new XAttribute("covered", lifeline.Value),
                new XAttribute("message", message.Id.Value));
            if (coveredBy.TryGetValue(lifeline, out var list)) list.Add(id.Value);
            return result;
        }

        private XElement WriteCombinedFragment(UmlCombinedFragment fragment, Dictionary<ElementId, List<string>> coveredBy)
        {
            var covered = Sequences.MessagesWithin(_model, fragment)
                .SelectMany(m => new[] { m.Source, m.Target }).Distinct().Where(coveredBy.ContainsKey).ToList();
            var result = new XElement("fragment",
                new XAttribute(Xmi + "type", "uml:CombinedFragment"),
                new XAttribute(Xmi + "id", fragment.Id.Value),
                new XAttribute("interactionOperator", fragment.Operator.ToString().ToLowerInvariant()));
            if (covered.Count > 0) result.SetAttributeValue("covered", string.Join(" ", covered.Select(c => c.Value)));
            foreach (var lifeline in covered) coveredBy[lifeline].Add(fragment.Id.Value);

            foreach (var operand in Sequences.Operands(_model, fragment.Id))
            {
                var operandElement = new XElement("operand", new XAttribute(Xmi + "id", operand.Id.Value));
                if (!string.IsNullOrWhiteSpace(operand.Guard))
                {
                    operandElement.Add(new XElement("guard",
                        new XAttribute(Xmi + "type", "uml:InteractionConstraint"),
                        new XAttribute(Xmi + "id", Derive(operand.Id, "guard").Value),
                        new XElement("specification",
                            new XAttribute(Xmi + "type", "uml:LiteralString"),
                            new XAttribute(Xmi + "id", Derive(operand.Id, "guardspec").Value),
                            new XAttribute("value", operand.Guard!.Trim()))));
                }

                var nested = new List<XElement>();
                EmitInteractionContents(nested, operand.Id, coveredBy);
                foreach (var item in nested) operandElement.Add(item);
                result.Add(operandElement);
            }
            return result;
        }

        private static string MessageSort(MessageKind kind) => kind switch
        {
            MessageKind.Async => "asynchCall",
            MessageKind.Reply => "reply",
            MessageKind.Create => "createMessage",
            MessageKind.Destroy => "deleteMessage",
            _ => "synchCall",
        };

        // ---- aktivitás ----

        /// <summary>
        /// Az aktivitás csomópontjai (node), élei (edge) és partíciói (group) az UML2 szerkezetében. A csomópontok
        /// incoming/outgoing listáját az élekből számoljuk. Az eseményeknek és a jelzésnek a felirat a nevük (a trigger
        /// neve is), az időeseményhez TimeEvent elem tartozik a tartalmazó csomagban.
        /// </summary>
        private XElement WriteActivity(UmlActivity activity, ILookup<string, UmlElement> children, XElement container)
        {
            var element = NewPackaged("uml:Activity", activity);
            // Az akcióhoz tapadt pinek nem kerülnek az exportba (mint a jegyzetek): a folyamuk az akcióhoz kapcsolódik.
            var hosts = _model.Diagrams.SelectMany(d => d.Nodes)
                .Where(n => n.ParentNodeId is not null && _model.Find(n.ElementId) is UmlActivityNode { IsPin: true })
                .GroupBy(n => n.ElementId).ToDictionary(g => g.Key, g => g.First().ParentNodeId!.Value);
            ElementId Exported(ElementId end) => hosts.TryGetValue(end, out var host) ? host : end;
            var nodes = children[activity.Id.Value].OfType<UmlActivityNode>().Where(n => !hosts.ContainsKey(n.Id)).ToList();
            var nodeIds = nodes.Select(n => n.Id).ToHashSet();
            var edges = _model.Elements.OfType<UmlActivityEdge>()
                .Where(e => nodeIds.Contains(Exported(e.Source)) && nodeIds.Contains(Exported(e.Target))).ToList();

            foreach (var node in nodes)
            {
                var result = WriteActivityNode(node, container);
                var incoming = edges.Where(e => Exported(e.Target) == node.Id).Select(e => e.Id.Value).ToList();
                var outgoing = edges.Where(e => Exported(e.Source) == node.Id).Select(e => e.Id.Value).ToList();
                if (incoming.Count > 0) result.SetAttributeValue("incoming", string.Join(" ", incoming));
                if (outgoing.Count > 0) result.SetAttributeValue("outgoing", string.Join(" ", outgoing));
                if (node.PartitionId is { } partition && _model.Find(partition) is UmlPartition)
                    result.SetAttributeValue("inPartition", partition.Value);
                element.Add(result);
            }

            foreach (var edge in edges)
            {
                var written = WriteActivityEdge(edge);
                written.SetAttributeValue("source", Exported(edge.Source).Value);
                written.SetAttributeValue("target", Exported(edge.Target).Value);
                element.Add(written);
            }

            foreach (var partition in children[activity.Id.Value].OfType<UmlPartition>())
            {
                var group = new XElement("group",
                    new XAttribute(Xmi + "type", "uml:ActivityPartition"),
                    new XAttribute(Xmi + "id", partition.Id.Value));
                if (partition.Name is not null) group.SetAttributeValue("name", partition.Name);
                var members = nodes.Where(n => n.PartitionId == partition.Id).Select(n => n.Id.Value).ToList();
                if (members.Count > 0) group.SetAttributeValue("node", string.Join(" ", members));
                element.Add(group);
            }
            return element;
        }

        private XElement WriteActivityNode(UmlActivityNode node, XElement container)
        {
            var type = node.Kind switch
            {
                ActivityNodeKind.Action => "uml:OpaqueAction",
                ActivityNodeKind.CallActivity => "uml:CallBehaviorAction",
                ActivityNodeKind.Initial => "uml:InitialNode",
                ActivityNodeKind.ActivityFinal => "uml:ActivityFinalNode",
                ActivityNodeKind.FlowFinal => "uml:FlowFinalNode",
                ActivityNodeKind.Decision => "uml:DecisionNode",
                ActivityNodeKind.Merge => "uml:MergeNode",
                ActivityNodeKind.Fork => "uml:ForkNode",
                ActivityNodeKind.Join => "uml:JoinNode",
                // A pinek közül csak a leválasztottak jutnak ide (lásd WriteActivity).
                ActivityNodeKind.Object or ActivityNodeKind.CentralBuffer or ActivityNodeKind.InputPin or ActivityNodeKind.OutputPin
                    or ActivityNodeKind.ValuePin or ActivityNodeKind.ExpansionInput or ActivityNodeKind.ExpansionOutput => "uml:CentralBufferNode",
                ActivityNodeKind.DataStore => "uml:DataStoreNode",
                ActivityNodeKind.ActivityParameter => "uml:ActivityParameterNode",
                ActivityNodeKind.SendSignal => "uml:SendSignalAction",
                _ => "uml:AcceptEventAction",
            };
            var result = new XElement("node", new XAttribute(Xmi + "type", type), new XAttribute(Xmi + "id", node.Id.Value));

            var eventKind = node.Kind is ActivityNodeKind.AcceptEvent or ActivityNodeKind.AcceptTimeEvent or ActivityNodeKind.SendSignal;
            var label = eventKind ? node.Text ?? node.Name : node.Name;
            if (!string.IsNullOrEmpty(label)) result.SetAttributeValue("name", label);

            switch (node.Kind)
            {
                case ActivityNodeKind.CallActivity when node.CalledActivityId is { } called && _model.Find(called) is UmlActivity:
                    result.SetAttributeValue("behavior", called.Value);
                    break;

                case ActivityNodeKind.Object or ActivityNodeKind.DataStore or ActivityNodeKind.CentralBuffer or ActivityNodeKind.ActivityParameter:
                    ApplyType(result, node.Text);
                    break;

                case ActivityNodeKind.AcceptEvent or ActivityNodeKind.AcceptTimeEvent:
                    var trigger = new XElement("trigger", new XAttribute(Xmi + "id", Derive(node.Id, "trigger").Value));
                    if (!string.IsNullOrEmpty(node.Text)) trigger.SetAttributeValue("name", node.Text);
                    if (node.Kind == ActivityNodeKind.AcceptTimeEvent)
                    {
                        var eventId = Derive(node.Id, "event");
                        trigger.SetAttributeValue("event", eventId.Value);
                        var timeEvent = new XElement("packagedElement",
                            new XAttribute(Xmi + "type", "uml:TimeEvent"),
                            new XAttribute(Xmi + "id", eventId.Value));
                        if (!string.IsNullOrEmpty(node.Text)) timeEvent.SetAttributeValue("name", node.Text);
                        container.Add(timeEvent);
                    }
                    result.Add(trigger);
                    break;
            }
            return result;
        }

        private XElement WriteActivityEdge(UmlActivityEdge edge)
        {
            var result = new XElement("edge",
                new XAttribute(Xmi + "type", edge.IsObjectFlow ? "uml:ObjectFlow" : "uml:ControlFlow"),
                new XAttribute(Xmi + "id", edge.Id.Value));
            if (edge.Name is not null) result.SetAttributeValue("name", edge.Name);
            result.SetAttributeValue("source", edge.Source.Value);
            result.SetAttributeValue("target", edge.Target.Value);

            if (!string.IsNullOrWhiteSpace(edge.Guard))
                result.Add(new XElement("guard",
                    new XAttribute(Xmi + "type", "uml:LiteralString"),
                    new XAttribute(Xmi + "id", Derive(edge.Id, "guard").Value),
                    new XAttribute("value", edge.Guard!.Trim())));
            if (!string.IsNullOrWhiteSpace(edge.Weight))
            {
                var weight = edge.Weight!.Trim();
                var integer = int.TryParse(weight, out _);
                result.Add(new XElement("weight",
                    new XAttribute(Xmi + "type", integer ? "uml:LiteralInteger" : "uml:LiteralString"),
                    new XAttribute(Xmi + "id", Derive(edge.Id, "weight").Value),
                    new XAttribute("value", weight)));
            }
            return result;
        }

        // ---- állapotgép ----

        private XElement WriteStateMachine(UmlStateMachine machine, ILookup<string, UmlElement> children)
        {
            var element = NewPackaged("uml:StateMachine", machine);

            // Az átmenet abba a régióba kerül, amely mindkét végét tartalmazza (legközelebbi közös régió).
            var transitionsByRegion = _model.Elements.OfType<UmlTransition>()
                .Select(t => (Transition: t, Region: StateMachines.ContainingRegion(_model, t)))
                .Where(x => x.Region is not null)
                .ToLookup(x => x.Region!.Id.Value, x => x.Transition);

            foreach (var region in children[machine.Id.Value].OfType<UmlRegion>())
                element.Add(WriteRegion(region, children, transitionsByRegion));
            return element;
        }

        private XElement WriteRegion(UmlRegion region, ILookup<string, UmlElement> children,
            ILookup<string, UmlTransition> transitionsByRegion)
        {
            var result = new XElement("region", new XAttribute(Xmi + "id", region.Id.Value));
            if (region.Name is not null) result.SetAttributeValue("name", region.Name);

            foreach (var vertex in children[region.Id.Value].OfType<UmlVertex>())
                result.Add(WriteVertex(vertex, children, transitionsByRegion));
            foreach (var transition in transitionsByRegion[region.Id.Value])
                result.Add(WriteTransition(transition));
            return result;
        }

        private XElement WriteVertex(UmlVertex vertex, ILookup<string, UmlElement> children,
            ILookup<string, UmlTransition> transitionsByRegion)
        {
            var type = vertex switch
            {
                UmlFinalState => "uml:FinalState",
                UmlPseudostate => "uml:Pseudostate",
                _ => "uml:State",
            };
            var result = new XElement("subvertex",
                new XAttribute(Xmi + "type", type),
                new XAttribute(Xmi + "id", vertex.Id.Value));
            if (vertex.Name is not null) result.SetAttributeValue("name", vertex.Name);

            switch (vertex)
            {
                case UmlPseudostate pseudostate:
                    var kind = PseudostateKindName(pseudostate.Kind);
                    if (kind is not null) result.SetAttributeValue("kind", kind);
                    break;

                case UmlState state:
                    if (state is UmlSubmachineState { SubmachineId: { } submachine })
                        result.SetAttributeValue("submachine", submachine.Value);

                    foreach (var point in children[state.Id.Value].OfType<UmlPseudostate>().Where(p => p.IsConnectionPoint))
                    {
                        var connection = new XElement("connectionPoint", new XAttribute(Xmi + "id", point.Id.Value));
                        if (point.Name is not null) connection.SetAttributeValue("name", point.Name);
                        connection.SetAttributeValue("kind", PseudostateKindName(point.Kind));
                        result.Add(connection);
                    }
                    AddBehavior(result, "entry", state.Id, state.Entry);
                    AddBehavior(result, "doActivity", state.Id, state.DoActivity);
                    AddBehavior(result, "exit", state.Id, state.Exit);
                    foreach (var region in children[state.Id.Value].OfType<UmlRegion>())
                        result.Add(WriteRegion(region, children, transitionsByRegion));
                    break;
            }
            return result;
        }

        private void AddBehavior(XElement state, string feature, ElementId owner, string? body)
        {
            if (string.IsNullOrWhiteSpace(body)) return;
            state.Add(new XElement(feature,
                new XAttribute(Xmi + "type", "uml:OpaqueBehavior"),
                new XAttribute(Xmi + "id", Derive(owner, feature)),
                new XElement("body", body)));
        }

        private XElement WriteTransition(UmlTransition transition)
        {
            var result = new XElement("transition", new XAttribute(Xmi + "id", transition.Id.Value));
            if (transition.Name is not null) result.SetAttributeValue("name", transition.Name);
            result.SetAttributeValue("source", transition.Source.Value);
            result.SetAttributeValue("target", transition.Target.Value);

            XElement? rule = null;
            if (!string.IsNullOrWhiteSpace(transition.Guard))
            {
                var ruleId = Derive(transition.Id, "guard");
                result.SetAttributeValue("guard", ruleId.Value);
                rule = new XElement("ownedRule",
                    new XAttribute(Xmi + "id", ruleId.Value),
                    new XAttribute("name", transition.Guard!),
                    new XAttribute("constrainedElement", transition.Id.Value),
                    new XElement("specification",
                        new XAttribute(Xmi + "type", "uml:LiteralString"),
                        new XAttribute(Xmi + "id", Derive(transition.Id, "guardspec")),
                        new XAttribute("value", transition.Guard!)));
            }

            if (rule is not null) result.Add(rule);
            if (!string.IsNullOrWhiteSpace(transition.Trigger))
                result.Add(new XElement("trigger",
                    new XAttribute(Xmi + "id", Derive(transition.Id, "trigger")),
                    new XAttribute("name", transition.Trigger!)));
            AddBehavior(result, "effect", transition.Id, transition.Effect);
            return result;
        }

        /// <summary>Az UML kind értéke; a kezdő állapot az alapértelmezés, ezért nincs attribútuma (mint a Modelio exportban).</summary>
        private static string? PseudostateKindName(PseudostateKind kind) => kind switch
        {
            PseudostateKind.Initial => null,
            PseudostateKind.Choice => "choice",
            PseudostateKind.Junction => "junction",
            PseudostateKind.Fork => "fork",
            PseudostateKind.Join => "join",
            PseudostateKind.Terminate => "terminate",
            PseudostateKind.ShallowHistory => "shallowHistory",
            PseudostateKind.DeepHistory => "deepHistory",
            PseudostateKind.EntryPoint => "entryPoint",
            _ => "exitPoint",
        };

        private static XElement NewPackaged(string xmiType, UmlElement element)
        {
            var result = new XElement("packagedElement",
                new XAttribute(Xmi + "type", xmiType),
                new XAttribute(Xmi + "id", element.Id.Value));
            if (element.Name is not null) result.SetAttributeValue("name", element.Name);
            return result;
        }

        // ---- tagok ----

        private XElement WriteProperty(UmlProperty property)
        {
            var result = new XElement("ownedAttribute", new XAttribute(Xmi + "id", property.Id.Value));
            if (property.Name is not null) result.SetAttributeValue("name", property.Name);
            result.SetAttributeValue("visibility", Visibility(property.Visibility));
            if (property.IsStatic) result.SetAttributeValue("isStatic", "true");

            ApplyType(result, property.Type);
            result.SetAttributeValue("isUnique", "false");
            AddMultiplicity(result, property.Id, property.Multiplicity);
            if (!string.IsNullOrEmpty(property.DefaultValue))
                result.Add(new XElement("defaultValue",
                    new XAttribute(Xmi + "type", "uml:LiteralString"),
                    new XAttribute(Xmi + "id", Derive(property.Id, "default")),
                    new XAttribute("value", property.DefaultValue)));
            return result;
        }

        private XElement WriteOperation(UmlOperation operation)
        {
            var result = new XElement("ownedOperation", new XAttribute(Xmi + "id", operation.Id.Value));
            if (operation.Name is not null) result.SetAttributeValue("name", operation.Name);
            result.SetAttributeValue("visibility", Visibility(operation.Visibility));
            if (operation.IsStatic) result.SetAttributeValue("isStatic", "true");
            if (operation.IsAbstract) result.SetAttributeValue("isAbstract", "true");

            var index = 0;
            foreach (var parameter in operation.Parameters)
            {
                var p = new XElement("ownedParameter",
                    new XAttribute(Xmi + "id", Derive(operation.Id, "param" + index++)),
                    new XAttribute("name", parameter.Name));
                ApplyType(p, parameter.Type);
                p.SetAttributeValue("isUnique", "false");
                result.Add(p);
            }

            if (operation.ReturnType is not null)
            {
                var r = new XElement("ownedParameter", new XAttribute(Xmi + "id", Derive(operation.Id, "return")));
                ApplyType(r, operation.ReturnType);
                r.SetAttributeValue("isUnique", "false");
                r.SetAttributeValue("direction", "return");
                AddMultiplicity(r, operation.Id, operation.ReturnMultiplicity);
                result.Add(r);
            }
            return result;
        }

        // ---- kapcsolatok ----

        private void EmitRelationship(UmlRelationship relationship)
        {
            var parent = _containers.GetValueOrDefault(relationship.OwnerId?.Value ?? "", _containers[""]);

            switch (relationship)
            {
                case UmlRealization realization:
                    // Az interfész megvalósítása a megvalósító osztály gyereke (UML2: interfaceRealization).
                    if (_classifierElements.TryGetValue(realization.Client, out var implementing) && _model.Find(realization.Supplier) is UmlInterface)
                    {
                        implementing.Add(new XElement("interfaceRealization",
                            new XAttribute(Xmi + "id", realization.Id.Value),
                            new XAttribute("supplier", realization.Supplier.Value),
                            new XAttribute("client", realization.Client.Value),
                            new XAttribute("contract", realization.Supplier.Value)));
                    }
                    break;

                case UmlInclude include:
                    EmitInclude(include);
                    break;

                case UmlExtend extend:
                    EmitExtend(extend);
                    break;

                case UmlGeneralization generalization:
                    // Az általánosítás a leszármazott osztály (szereplő, használati eset) gyereke.
                    if ((_classifierElements.TryGetValue(generalization.Specific, out var specific)
                         || _useCaseElements.TryGetValue(generalization.Specific, out specific))
                        && _model.Find(generalization.General) is not null)
                    {
                        specific.AddFirst(new XElement("generalization",
                            new XAttribute(Xmi + "id", generalization.Id.Value),
                            new XAttribute("general", generalization.General.Value)));
                    }
                    break;

                case UmlDependency dependency:
                    var dependencyElement = new XElement("packagedElement",
                        new XAttribute(Xmi + "type", "uml:Dependency"),
                        new XAttribute(Xmi + "id", dependency.Id.Value),
                        new XAttribute("name", dependency.Name ?? ""),
                        new XAttribute("supplier", dependency.Supplier.Value),
                        new XAttribute("client", dependency.Client.Value));
                    parent.Add(dependencyElement);
                    if (_classifierElements.TryGetValue(dependency.Client, out var client))
                    {
                        var existing = (string?)client.Attribute("clientDependency");
                        client.SetAttributeValue("clientDependency", existing is null ? dependency.Id.Value : existing + " " + dependency.Id.Value);
                    }
                    break;

                case UmlAssociation association:
                    EmitAssociation(association, parent);
                    break;
            }
        }

        /// <summary>
        /// Az asszociáció két vége az Objing módján. Az End1 típusú vég az első memberEnd, az End2 típusú a második.
        /// Egy vég tulajdonosa mutatja a navigálhatóságot: a navigálható vég a másik végen álló osztály attribútuma,
        /// a nem navigálható az asszociáció saját ownedEnd-je. Az aggregáció az End2 típusú véget jelöli, mert a rombusz
        /// az ellenkező, End1 oldalon áll.
        /// </summary>
        private void EmitAssociation(UmlAssociation association, XElement parent)
        {
            var first = Derive(association.Id, "end1");
            var second = Derive(association.Id, "end2");

            var element = new XElement("packagedElement",
                new XAttribute(Xmi + "type", "uml:Association"),
                new XAttribute(Xmi + "id", association.Id.Value));
            if (association.Name is not null) element.SetAttributeValue("name", association.Name);
            element.SetAttributeValue("memberEnd", first.Value + " " + second.Value);

            // Az End1 típusú vég az End2 osztályban él (ha navigálható), az End2 típusú az End1 osztályban.
            var endOne = NewEnd(association.Navigable1 && _classifierElements.ContainsKey(association.End2) ? "ownedAttribute" : "ownedEnd",
                first, association.Role1, association.End1, association, AggregationKind.None);
            AddMultiplicity(endOne, first, association.Multiplicity1);

            var endTwo = NewEnd(association.Navigable2 && _classifierElements.ContainsKey(association.End1) ? "ownedAttribute" : "ownedEnd",
                second, association.Role2, association.End2, association, association.Aggregation);
            AddMultiplicity(endTwo, second, association.Multiplicity2);

            Place(endOne, element, association.End2);
            Place(endTwo, element, association.End1);
            parent.Add(element);
        }

        /// <summary>Az attribútumként kiírt vég a tulajdonos osztályba kerül, az ownedEnd az asszociációba.</summary>
        private void Place(XElement end, XElement association, ElementId owner)
        {
            if (end.Name.LocalName == "ownedAttribute" && _classifierElements.TryGetValue(owner, out var classifier))
                classifier.Add(end);
            else
                association.Add(end);
        }

        private static XElement NewEnd(string name, ElementId id, string? role, ElementId type, UmlAssociation association,
            AggregationKind aggregation)
        {
            var result = new XElement(name, new XAttribute(Xmi + "id", id.Value));
            if (!string.IsNullOrEmpty(role)) result.SetAttributeValue("name", role);
            result.SetAttributeValue("visibility", "public");
            result.SetAttributeValue("type", type.Value);
            result.SetAttributeValue("isUnique", "false");
            if (aggregation != AggregationKind.None)
                result.SetAttributeValue("aggregation", aggregation == AggregationKind.Composite ? "composite" : "shared");
            result.SetAttributeValue("association", association.Id.Value);
            return result;
        }

        // ---- típusok és multiplicitás ----

        /// <summary>
        /// A típusnév feloldása: modellbeli elem esetén azonosító-hivatkozás, ismert UML/Ecore primitívnél a könyvtári
        /// href, minden más névhez helyi PrimitiveType jön létre (így a hivatkozás sosem lóg a levegőben).
        /// </summary>
        private void ApplyType(XElement target, string? typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return;

            var modelType = _model.Elements.FirstOrDefault(e =>
                e.Name == typeName && e is UmlClassifier or UmlEnumeration);
            if (modelType is not null)
            {
                target.SetAttributeValue("type", modelType.Id.Value);
                return;
            }

            string? href = UmlPrimitives.Contains(typeName) ? UmlPrimitivesLibrary + typeName
                         : EcorePrimitives.Contains(typeName) ? EcorePrimitivesLibrary + typeName
                         : null;
            if (href is not null)
            {
                target.Add(new XElement("type",
                    new XAttribute(Xmi + "type", "uml:PrimitiveType"),
                    new XAttribute("href", href)));
                return;
            }

            target.SetAttributeValue("type", LocalType(typeName).Value);
        }

        private ElementId LocalType(string name)
        {
            if (_localTypes.TryGetValue(name, out var existing)) return existing;

            var id = Derive(_model.Id, "type_" + Regex.Replace(name, "[^A-Za-z0-9_]", "_"));
            _localTypes[name] = id;
            _localTypeElements.Add(new XElement("packagedElement",
                new XAttribute(Xmi + "type", "uml:PrimitiveType"),
                new XAttribute(Xmi + "id", id.Value),
                new XAttribute("name", name)));
            return id;
        }

        /// <summary>
        /// "0..*", "1", "2..5" vagy "*" alsó és felső határrá. Az alsó határt mindig kiírjuk (az üres lowerValue
        /// visszaolvasáskor nem különböztethető meg a hiányzótól); a "*" jelentése 0..*.
        /// </summary>
        private void AddMultiplicity(XElement target, ElementId owner, string? multiplicity)
        {
            if (string.IsNullOrWhiteSpace(multiplicity)) return;
            var match = MultiplicityPattern.Match(multiplicity.Trim());
            if (!match.Success) return; // érvénytelen szöveget nem írunk ki: az import sem tudná értelmezni

            string lower, upper;
            if (match.Groups["upper"].Success)
            {
                lower = match.Groups["lower"].Value;
                upper = match.Groups["upper"].Value;
            }
            else if (match.Groups["lower"].Value == "*")
            {
                lower = "0";
                upper = "*";
            }
            else
            {
                lower = upper = match.Groups["lower"].Value;
            }

            target.Add(new XElement("upperValue",
                new XAttribute(Xmi + "type", "uml:LiteralUnlimitedNatural"),
                new XAttribute(Xmi + "id", Derive(owner, "upper")),
                new XAttribute("value", upper)));
            target.Add(new XElement("lowerValue",
                new XAttribute(Xmi + "type", "uml:LiteralInteger"),
                new XAttribute(Xmi + "id", Derive(owner, "lower")),
                new XAttribute("value", lower)));
        }

        private static string Visibility(UmlTool.Core.Model.Visibility visibility) => visibility switch
        {
            UmlTool.Core.Model.Visibility.Private => "private",
            UmlTool.Core.Model.Visibility.Protected => "protected",
            UmlTool.Core.Model.Visibility.Package => "package",
            _ => "public",
        };

        /// <summary>Származtatott azonosító: a tulajdonos azonosítójából és egy utótagból, ütközés esetén sorszámmal.</summary>
        private ElementId Derive(ElementId owner, string suffix)
        {
            var candidate = owner.Value + "_" + suffix;
            for (var n = 2; !_usedIds.Add(candidate); n++) candidate = owner.Value + "_" + suffix + n;
            return new ElementId(candidate);
        }
    }
}
