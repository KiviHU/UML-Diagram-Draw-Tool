using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
    internal static class XmiDiagramXml
    {
        private static readonly XNamespace XmiNamespace = "http://schema.omg.org/spec/XMI/2.1";

        public static XElement LoadModel(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("An XMI file path is required.", nameof(filePath));
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("The XMI file could not be found.", filePath);
            }

            using var reader = XmlReader.Create(filePath, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });

            var root = XDocument.Load(reader).Root
                ?? throw new InvalidDataException("The XMI document has no root element.");
            return root.DescendantsAndSelf()
                .FirstOrDefault(element => GetMetaclass(element) == "Model")
                ?? throw new InvalidDataException("The XMI document does not contain a UML Model.");
        }

        public static IEnumerable<XElement> PackagedElements(XElement model)
        {
            return model.Elements().Where(element => element.Name.LocalName == "packagedElement");
        }

        public static XElement? FindPackagedElement(XElement model, string metaclass)
        {
            return PackagedElements(model).FirstOrDefault(element => GetMetaclass(element) == metaclass);
        }

        public static string? GetId(XElement element)
        {
            return (string?)element.Attribute(XmiNamespace + "id");
        }

        public static string? GetVersion(XElement model)
        {
            return (string?)model.Document?.Root?.Attribute(XmiNamespace + "version");
        }

        public static string GetMetaclass(XElement element)
        {
            var xmiType = (string?)element.Attribute(XmiNamespace + "type");
            return xmiType == null
                ? element.Name.LocalName
                : xmiType.Substring(xmiType.LastIndexOf(':') + 1);
        }

        public static string? GetAttribute(XElement element, string name)
        {
            return (string?)element.Attribute(name);
        }

        public static List<string> GetIdList(string? value)
        {
            return value?.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList() ?? new List<string>();
        }

        public static string? GetLiteralValue(XElement? element)
        {
            if (element == null)
            {
                return null;
            }

            var value = GetAttribute(element, "value");
            return value ?? (string.IsNullOrWhiteSpace(element.Value) ? null : element.Value);
        }
    }

    public class UmlElement
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string Metaclass { get; set; } = string.Empty;
    }

    public class UmlPackage : UmlElement
    {
        public List<UmlElement> PackagedElements { get; } = new List<UmlElement>();
    }

    public sealed class UmlClassDiagram : UmlPackage
    {
        public string? XmiVersion { get; set; }
    }

    public sealed class UmlClass : UmlElement
    {
        public List<UmlProperty> Attributes { get; } = new List<UmlProperty>();
        public List<UmlOperation> Operations { get; } = new List<UmlOperation>();
        public List<UmlGeneralization> Generalizations { get; } = new List<UmlGeneralization>();
        public List<UmlInterfaceRealization> Realizations { get; } = new List<UmlInterfaceRealization>();
        public bool IsAbstract { get; set; }
    }

    /// <summary>Az osztály interfész-megvalósítása: a megvalósított interfész (contract) azonosítója.</summary>
    public sealed class UmlInterfaceRealization
    {
        public string? Id { get; set; }
        public string? ContractId { get; set; }
    }

    public sealed class UmlEnumeration : UmlElement
    {
        public List<UmlEnumerationLiteral> Literals { get; } = new List<UmlEnumerationLiteral>();
    }

    public sealed class UmlAssociation : UmlElement
    {
        public List<string> MemberEndIds { get; set; } = new List<string>();
        public List<UmlProperty> OwnedEnds { get; } = new List<UmlProperty>();

        /// <summary>Az asszociáció saját végei közül a navigálhatók (a navigableOwnedEnd attribútum).</summary>
        public List<string> NavigableOwnedEndIds { get; set; } = new List<string>();
    }

    public sealed class UmlDependency : UmlElement
    {
        public List<string> ClientIds { get; set; } = new List<string>();
        public List<string> SupplierIds { get; set; } = new List<string>();
    }

    public sealed class UmlProperty : UmlElement
    {
        public string? Visibility { get; set; }
        public UmlTypeReference? Type { get; set; }
        public string? LowerBound { get; set; }
        public string? UpperBound { get; set; }
        public string? Aggregation { get; set; }
        public string? AssociationId { get; set; }
        public string? Direction { get; set; }
        public bool? IsUnique { get; set; }
        public bool IsStatic { get; set; }
        public string? DefaultValue { get; set; }
    }

    public sealed class UmlOperation : UmlElement
    {
        public string? Visibility { get; set; }
        public List<UmlProperty> Parameters { get; } = new List<UmlProperty>();
        public bool IsStatic { get; set; }
        public bool IsAbstract { get; set; }
    }

    public sealed class UmlGeneralization : UmlElement
    {
        public string? GeneralId { get; set; }
    }

    public sealed class UmlEnumerationLiteral : UmlElement
    {
    }

    public sealed class UmlTypeReference
    {
        public string? Id { get; set; }
        public string? Href { get; set; }
        public string? Metaclass { get; set; }
    }

    public sealed class UmlStateMachineDiagram
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        /// <summary>A uml:Model azonosítója és neve: az export ugyanezekkel írja vissza a gyökeret.</summary>
        public string? ModelId { get; set; }
        public string? ModelName { get; set; }
        public List<UmlStateRegion> Regions { get; } = new List<UmlStateRegion>();
    }

    public sealed class UmlStateRegion
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<UmlStateVertex> Vertices { get; } = new List<UmlStateVertex>();
        public List<UmlStateTransition> Transitions { get; } = new List<UmlStateTransition>();
    }

    public sealed class UmlStateVertex
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string Metaclass { get; set; } = string.Empty;
        public string? Kind { get; set; }
        /// <summary>Alállapotgépet hivatkozó állapotnál a submachine attribútum (az állapotgép azonosítója).</summary>
        public string? SubmachineId { get; set; }
        public List<UmlStateRegion> Regions { get; } = new List<UmlStateRegion>();
        public List<UmlStateConnectionPoint> ConnectionPoints { get; } = new List<UmlStateConnectionPoint>();
        public List<UmlStateBehavior> Behaviors { get; } = new List<UmlStateBehavior>();
    }

    public sealed class UmlStateConnectionPoint
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Kind { get; set; }
    }

    public sealed class UmlStateBehavior
    {
        public string Feature { get; set; } = string.Empty;
        public string? Id { get; set; }
        public string? Metaclass { get; set; }
        public string? Body { get; set; }
    }

    public sealed class UmlStateTransition
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? SourceId { get; set; }
        public string? TargetId { get; set; }
        public string? GuardId { get; set; }
        public string? GuardName { get; set; }
        public string? GuardExpression { get; set; }
        public string? Effect { get; set; }
        public List<string> TriggerIds { get; } = new List<string>();
        public List<string> TriggerNames { get; } = new List<string>();
    }

    public sealed class UmlActivityDiagram
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<UmlActivityNode> Nodes { get; } = new List<UmlActivityNode>();
        public List<UmlActivityEdge> Edges { get; } = new List<UmlActivityEdge>();
        public List<UmlActivityPartition> Partitions { get; } = new List<UmlActivityPartition>();
    }

    public sealed class UmlActivityNode
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string Metaclass { get; set; } = string.Empty;
        public string? Body { get; set; }

        /// <summary>A hívott viselkedés (CallBehaviorAction) xmi:id-ja.</summary>
        public string? BehaviorId { get; set; }

        /// <summary>Az objektumcsomópont típusának neve (a type hivatkozás vagy könyvtári href feloldva).</summary>
        public string? TypeName { get; set; }

        /// <summary>Az esemény fogadása akció első triggerének neve.</summary>
        public string? TriggerName { get; set; }

        /// <summary>A trigger eseményének metaosztálya (például TimeEvent); null, ha nincs esemény.</summary>
        public string? EventMetaclass { get; set; }

        public List<string> IncomingIds { get; } = new List<string>();
        public List<string> OutgoingIds { get; } = new List<string>();
        public List<string> PartitionIds { get; } = new List<string>();
        public List<UmlActivityInput> Inputs { get; } = new List<UmlActivityInput>();
    }

    public sealed class UmlActivityInput
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<string> IncomingIds { get; } = new List<string>();
        public string? UpperBound { get; set; }
    }

    public sealed class UmlActivityEdge
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string Metaclass { get; set; } = string.Empty;
        public string? SourceId { get; set; }
        public string? TargetId { get; set; }
        public string? Guard { get; set; }
        public string? Weight { get; set; }
    }

    public sealed class UmlActivityPartition
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<string> NodeIds { get; } = new List<string>();
    }

    public sealed class UmlSequenceDiagram
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<UmlLifeline> Lifelines { get; } = new List<UmlLifeline>();
        public List<UmlInteractionFragment> Fragments { get; } = new List<UmlInteractionFragment>();
        public List<UmlMessage> Messages { get; } = new List<UmlMessage>();
        public List<UmlSequenceEvent> Events { get; } = new List<UmlSequenceEvent>();
    }

    public sealed class UmlLifeline
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? RepresentsId { get; set; }

        /// <summary>A képviselt résztvevő (tulajdonság) típusának neve; null, ha nincs típus.</summary>
        public string? TypeName { get; set; }

        /// <summary>A típus metaosztálya (például Actor, Class); null, ha nincs típus.</summary>
        public string? TypeMetaclass { get; set; }

        public List<string> CoveredElementIds { get; } = new List<string>();
    }

    public sealed class UmlInteractionFragment
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string Metaclass { get; set; } = string.Empty;
        public string? CoveredIds { get; set; }
        public string? EventId { get; set; }
        public string? MessageId { get; set; }
        public string? StartId { get; set; }
        public string? FinishId { get; set; }
        public string? InteractionOperator { get; set; }
        public List<UmlInteractionOperand> Operands { get; } = new List<UmlInteractionOperand>();
    }

    public sealed class UmlInteractionOperand
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Guard { get; set; }
        public List<UmlInteractionFragment> Fragments { get; } = new List<UmlInteractionFragment>();
    }

    public sealed class UmlMessage
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? MessageSort { get; set; }
        public string? SendEventId { get; set; }
        public string? ReceiveEventId { get; set; }
        public List<string> Arguments { get; } = new List<string>();
    }

    public sealed class UmlSequenceEvent
    {
        public string? Id { get; set; }
        public string Metaclass { get; set; } = string.Empty;
        public string? OperationId { get; set; }
    }
}