using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
    public sealed class XmiClassDiagramImporter
    {
        public UmlClassDiagram Import(string filePath)
        {
            var model = XmiDiagramXml.LoadModel(filePath);
            var diagram = new UmlClassDiagram
            {
                Id = XmiDiagramXml.GetId(model),
                Name = XmiDiagramXml.GetAttribute(model, "name"),
                XmiVersion = XmiDiagramXml.GetVersion(model)
            };

            ReadPackagedElements(model, diagram.PackagedElements);
            return diagram;
        }

        private static void ReadPackagedElements(
            XElement container,
            List<UmlElement> elements)
        {
            foreach (var element in container.Elements()
                         .Where(child => child.Name.LocalName == "packagedElement"))
            {
                var metaclass = XmiDiagramXml.GetMetaclass(element);
                var id = XmiDiagramXml.GetId(element);
                var name = XmiDiagramXml.GetAttribute(element, "name");

                switch (metaclass)
                {
                    case "Class":
                        elements.Add(ReadClass(element, id, name));
                        break;
                    case "Enumeration":
                        elements.Add(ReadEnumeration(element, id, name));
                        break;
                    case "Association":
                        elements.Add(ReadAssociation(element, id, name));
                        break;
                    case "Dependency":
                        elements.Add(new UmlDependency
                        {
                            Id = id,
                            Name = name,
                            Metaclass = metaclass,
                            ClientIds = XmiDiagramXml.GetIdList(
                                XmiDiagramXml.GetAttribute(element, "client")),
                            SupplierIds = XmiDiagramXml.GetIdList(
                                XmiDiagramXml.GetAttribute(element, "supplier"))
                        });
                        break;
                    case "Package":
                        var package = new UmlPackage { Id = id, Name = name, Metaclass = metaclass };
                        ReadPackagedElements(element, package.PackagedElements);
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
            string? name)
        {
            var umlClass = new UmlClass { Id = id, Name = name, Metaclass = "Class" };

            foreach (var attribute in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedAttribute"))
            {
                umlClass.Attributes.Add(ReadProperty(attribute));
            }

            foreach (var operation in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedOperation"))
            {
                var umlOperation = new UmlOperation
                {
                    Id = XmiDiagramXml.GetId(operation),
                    Name = XmiDiagramXml.GetAttribute(operation, "name"),
                    Metaclass = "Operation",
                    Visibility = XmiDiagramXml.GetAttribute(operation, "visibility")
                };

                foreach (var parameter in operation.Elements()
                             .Where(child => child.Name.LocalName == "ownedParameter"))
                {
                    umlOperation.Parameters.Add(ReadProperty(parameter));
                }

                umlClass.Operations.Add(umlOperation);
            }

            foreach (var generalization in element.Elements()
                         .Where(child => child.Name.LocalName == "generalization"))
            {
                umlClass.Generalizations.Add(new UmlGeneralization
                {
                    Id = XmiDiagramXml.GetId(generalization),
                    Metaclass = "Generalization",
                    GeneralId = XmiDiagramXml.GetAttribute(generalization, "general")
                });
            }

            return umlClass;
        }

        private static UmlEnumeration ReadEnumeration(
            XElement element,
            string? id,
            string? name)
        {
            var enumeration = new UmlEnumeration { Id = id, Name = name, Metaclass = "Enumeration" };
            enumeration.Literals.AddRange(element.Elements()
                .Where(child => child.Name.LocalName == "ownedLiteral")
                .Select(literal => new UmlEnumerationLiteral
                {
                    Id = XmiDiagramXml.GetId(literal),
                    Name = XmiDiagramXml.GetAttribute(literal, "name"),
                    Metaclass = "EnumerationLiteral"
                }));
            return enumeration;
        }

        private static UmlAssociation ReadAssociation(
            XElement element,
            string? id,
            string? name)
        {
            var association = new UmlAssociation
            {
                Id = id,
                Name = name,
                Metaclass = "Association",
                MemberEndIds = XmiDiagramXml.GetIdList(
                    XmiDiagramXml.GetAttribute(element, "memberEnd"))
            };

            foreach (var end in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedEnd"))
            {
                association.OwnedEnds.Add(ReadProperty(end));
            }

            return association;
        }

        private static UmlProperty ReadProperty(XElement element)
        {
            bool? isUnique = bool.TryParse(XmiDiagramXml.GetAttribute(element, "isUnique"), out var unique)
                ? unique
                : null;

            return new UmlProperty
            {
                Id = XmiDiagramXml.GetId(element),
                Name = XmiDiagramXml.GetAttribute(element, "name"),
                Metaclass = XmiDiagramXml.GetMetaclass(element),
                Visibility = XmiDiagramXml.GetAttribute(element, "visibility"),
                Type = ReadTypeReference(element),
                LowerBound = ReadBound(element, "lowerValue"),
                UpperBound = ReadBound(element, "upperValue"),
                Aggregation = XmiDiagramXml.GetAttribute(element, "aggregation"),
                AssociationId = XmiDiagramXml.GetAttribute(element, "association"),
                Direction = XmiDiagramXml.GetAttribute(element, "direction"),
                IsUnique = isUnique
            };
        }

        private static UmlTypeReference? ReadTypeReference(XElement element)
        {
            var typeElement = element.Elements()
                .FirstOrDefault(child => child.Name.LocalName == "type");
            var typeId = XmiDiagramXml.GetAttribute(element, "type")
                ?? (typeElement == null ? null : XmiDiagramXml.GetId(typeElement));
            var href = typeElement == null ? null : XmiDiagramXml.GetAttribute(typeElement, "href");
            var metaclass = typeElement == null ? null : XmiDiagramXml.GetMetaclass(typeElement);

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
            return boundElement == null
                ? null
                : XmiDiagramXml.GetAttribute(boundElement, "value");
        }
    }
}