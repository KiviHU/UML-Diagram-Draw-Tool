using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
/*
    ez egyenlőre csak a class diagramot tudja beolvasni
    a többi külön .cs fileban lesz megírva


*/
namespace EclipseUML2Integration
{
    public sealed class XmiClassDiagramImporter
    {
        public UmlModel Import(string filePath)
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

            var document = XDocument.Load(reader);
            var documentRoot = document.Root
                ?? throw new InvalidDataException("The XMI document has no root element.");
            var xmiNamespace = documentRoot.GetNamespaceOfPrefix("xmi")?.NamespaceName
                ?? throw new InvalidDataException("The document does not declare the xmi namespace.");
            var modelElement = documentRoot
                .DescendantsAndSelf()
                .FirstOrDefault(element => GetMetaclass(element, xmiNamespace) == "Model")
                ?? throw new InvalidDataException("The XMI document does not contain a UML Model.");

            var model = new UmlModel
            {
                Id = GetXmiAttribute(modelElement, "id", xmiNamespace),
                Name = (string?)modelElement.Attribute("name"),
                Metaclass = "Model",
                XmiVersion = GetXmiAttribute(documentRoot, "version", xmiNamespace)
            };

            ReadPackagedElements(modelElement, model.PackagedElements, xmiNamespace);
            return model;
        }

        private static void ReadPackagedElements(
            XElement container,
            List<UmlElement> elements,
            string xmiNamespace)
        {
            foreach (var element in container.Elements()
                         .Where(child => child.Name.LocalName == "packagedElement"))
            {
                var metaclass = GetMetaclass(element, xmiNamespace);
                var id = GetXmiAttribute(element, "id", xmiNamespace);
                var name = (string?)element.Attribute("name");

                switch (metaclass)
                {
                    case "Class":
                        elements.Add(ReadClass(element, id, name, xmiNamespace));
                        break;
                    case "Enumeration":
                        elements.Add(ReadEnumeration(element, id, name, xmiNamespace));
                        break;
                    case "Association":
                        elements.Add(ReadAssociation(element, id, name, xmiNamespace));
                        break;
                    case "Dependency":
                        elements.Add(new UmlDependency
                        {
                            Id = id,
                            Name = name,
                            Metaclass = metaclass,
                            ClientIds = ReadIdList((string?)element.Attribute("client")),
                            SupplierIds = ReadIdList((string?)element.Attribute("supplier"))
                        });
                        break;
                    case "Package":
                        var package = new UmlPackage { Id = id, Name = name, Metaclass = metaclass };
                        ReadPackagedElements(element, package.PackagedElements, xmiNamespace);
                        elements.Add(package);
                        break;
                    default:
                        elements.Add(new UmlElement { Id = id, Name = name, Metaclass = metaclass });
                        break;
                }
            }
        }

        private static UmlClass ReadClass(
            XElement element,
            string? id,
            string? name,
            string xmiNamespace)
        {
            var umlClass = new UmlClass { Id = id, Name = name, Metaclass = "Class" };

            foreach (var attribute in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedAttribute"))
            {
                umlClass.Attributes.Add(ReadProperty(attribute, xmiNamespace));
            }

            foreach (var operation in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedOperation"))
            {
                var umlOperation = new UmlOperation
                {
                    Id = GetXmiAttribute(operation, "id", xmiNamespace),
                    Name = (string?)operation.Attribute("name"),
                    Metaclass = "Operation",
                    Visibility = (string?)operation.Attribute("visibility")
                };

                foreach (var parameter in operation.Elements()
                             .Where(child => child.Name.LocalName == "ownedParameter"))
                {
                    umlOperation.Parameters.Add(ReadProperty(parameter, xmiNamespace));
                }

                umlClass.Operations.Add(umlOperation);
            }

            foreach (var generalization in element.Elements()
                         .Where(child => child.Name.LocalName == "generalization"))
            {
                umlClass.Generalizations.Add(new UmlGeneralization
                {
                    Id = GetXmiAttribute(generalization, "id", xmiNamespace),
                    Metaclass = "Generalization",
                    GeneralId = (string?)generalization.Attribute("general")
                });
            }

            return umlClass;
        }

        private static UmlEnumeration ReadEnumeration(
            XElement element,
            string? id,
            string? name,
            string xmiNamespace)
        {
            var enumeration = new UmlEnumeration { Id = id, Name = name, Metaclass = "Enumeration" };
            enumeration.Literals.AddRange(element.Elements()
                .Where(child => child.Name.LocalName == "ownedLiteral")
                .Select(literal => new UmlEnumerationLiteral
                {
                    Id = GetXmiAttribute(literal, "id", xmiNamespace),
                    Name = (string?)literal.Attribute("name"),
                    Metaclass = "EnumerationLiteral"
                }));
            return enumeration;
        }

        private static UmlAssociation ReadAssociation(
            XElement element,
            string? id,
            string? name,
            string xmiNamespace)
        {
            var association = new UmlAssociation
            {
                Id = id,
                Name = name,
                Metaclass = "Association",
                MemberEndIds = ReadIdList((string?)element.Attribute("memberEnd"))
            };

            foreach (var end in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedEnd"))
            {
                association.OwnedEnds.Add(ReadProperty(end, xmiNamespace));
            }

            return association;
        }

        private static UmlProperty ReadProperty(XElement element, string xmiNamespace)
        {
            bool? isUnique = bool.TryParse((string?)element.Attribute("isUnique"), out var unique)
                ? unique
                : null;

            return new UmlProperty
            {
                Id = GetXmiAttribute(element, "id", xmiNamespace),
                Name = (string?)element.Attribute("name"),
                Metaclass = GetMetaclass(element, xmiNamespace),
                Visibility = (string?)element.Attribute("visibility"),
                Type = ReadTypeReference(element, xmiNamespace),
                LowerBound = ReadBound(element, "lowerValue"),
                UpperBound = ReadBound(element, "upperValue"),
                Aggregation = (string?)element.Attribute("aggregation"),
                AssociationId = (string?)element.Attribute("association"),
                Direction = (string?)element.Attribute("direction"),
                IsUnique = isUnique
            };
        }

        private static UmlTypeReference? ReadTypeReference(XElement element, string xmiNamespace)
        {
            var typeElement = element.Elements()
                .FirstOrDefault(child => child.Name.LocalName == "type");
            var typeId = (string?)element.Attribute("type")
                ?? (typeElement == null ? null : GetXmiAttribute(typeElement, "id", xmiNamespace));
            var href = (string?)typeElement?.Attribute("href");
            var metaclass = typeElement == null ? null : GetMetaclass(typeElement, xmiNamespace);

            if (typeId == null && href == null)
            {
                return null;
            }

            return new UmlTypeReference { Id = typeId, Href = href, Metaclass = metaclass };
        }

        private static string? ReadBound(XElement element, string boundElementName)
        {
            var boundElement = element.Elements()
                .FirstOrDefault(child => child.Name.LocalName == boundElementName);
            return (string?)boundElement?.Attribute("value");
        }

        private static List<string> ReadIdList(string? value)
        {
            return value?.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList() ?? new List<string>();
        }

        private static string? GetXmiAttribute(XElement element, string name, string xmiNamespace)
        {
            return (string?)element.Attribute(XName.Get(name, xmiNamespace));
        }

        private static string GetMetaclass(XElement element, string xmiNamespace)
        {
            var xmiType = GetXmiAttribute(element, "type", xmiNamespace);
            return xmiType == null
                ? element.Name.LocalName
                : xmiType.Substring(xmiType.IndexOf(':') + 1);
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

    public sealed class UmlModel : UmlPackage
    {
        public string? XmiVersion { get; set; }
    }

    public sealed class UmlClass : UmlElement
    {
        public List<UmlProperty> Attributes { get; } = new List<UmlProperty>();
        public List<UmlOperation> Operations { get; } = new List<UmlOperation>();
        public List<UmlGeneralization> Generalizations { get; } = new List<UmlGeneralization>();
    }

    public sealed class UmlEnumeration : UmlElement
    {
        public List<UmlEnumerationLiteral> Literals { get; } = new List<UmlEnumerationLiteral>();
    }

    public sealed class UmlAssociation : UmlElement
    {
        public List<string> MemberEndIds { get; set; } = new List<string>();
        public List<UmlProperty> OwnedEnds { get; } = new List<UmlProperty>();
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
    }

    public sealed class UmlOperation : UmlElement
    {
        public string? Visibility { get; set; }
        public List<UmlProperty> Parameters { get; } = new List<UmlProperty>();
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
}