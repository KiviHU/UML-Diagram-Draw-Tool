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
                    case "Interface":
                        elements.Add(ReadClass(element, id, name, metaclass));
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
            string? name,
            string metaclass)
        {
            var umlClass = new UmlClass
            {
                Id = id,
                Name = name,
                Metaclass = metaclass,
                IsAbstract = ReadBool(element, "isAbstract")
            };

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
                    Visibility = XmiDiagramXml.GetAttribute(operation, "visibility"),
                    IsStatic = ReadBool(operation, "isStatic"),
                    IsAbstract = ReadBool(operation, "isAbstract")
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

            foreach (var realization in element.Elements()
                         .Where(child => child.Name.LocalName == "interfaceRealization"))
            {
                umlClass.Realizations.Add(new UmlInterfaceRealization
                {
                    Id = XmiDiagramXml.GetId(realization),
                    ContractId = XmiDiagramXml.GetAttribute(realization, "contract")
                                 ?? XmiDiagramXml.GetAttribute(realization, "supplier")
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

        internal static UmlAssociation ReadAssociation(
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
                    XmiDiagramXml.GetAttribute(element, "memberEnd")),
                NavigableOwnedEndIds = XmiDiagramXml.GetIdList(
                    XmiDiagramXml.GetAttribute(element, "navigableOwnedEnd"))
            };

            foreach (var end in element.Elements()
                         .Where(child => child.Name.LocalName == "ownedEnd"))
            {
                association.OwnedEnds.Add(ReadProperty(end));
            }

            return association;
        }

        internal static UmlProperty ReadProperty(XElement element)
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
                IsUnique = isUnique,
                IsStatic = ReadBool(element, "isStatic"),
                DefaultValue = ReadDefaultValue(element)
            };
        }

        private static bool ReadBool(XElement element, string attribute)
        {
            return bool.TryParse(XmiDiagramXml.GetAttribute(element, attribute), out var value) && value;
        }

        /// <summary>Az alapértelmezett érték literáljának szövege; az üres érték (az exportáló mindig kiírja) nem számít.</summary>
        private static string? ReadDefaultValue(XElement element)
        {
            var literal = element.Elements()
                .FirstOrDefault(child => child.Name.LocalName == "defaultValue");
            var value = literal == null ? null : XmiDiagramXml.GetAttribute(literal, "value");
            return string.IsNullOrEmpty(value) ? null : value;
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