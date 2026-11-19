using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
	/// <summary>A használati eset diagram XMI-ből olvasott elemei: szereplők, használati esetek (kiterjesztési pontokkal, include és extend gyerekekkel), rendszerhatárok és asszociációk.</summary>
	public sealed class UmlUseCaseDiagram
	{
		public string? Id { get; set; }
		public string? Name { get; set; }
		public List<UmlActorElement> Actors { get; } = new List<UmlActorElement>();
		public List<UmlUseCaseElement> UseCases { get; } = new List<UmlUseCaseElement>();
		public List<UmlSubjectElement> Subjects { get; } = new List<UmlSubjectElement>();
		public List<UmlAssociation> Associations { get; } = new List<UmlAssociation>();
	}

	public sealed class UmlActorElement
	{
		public string? Id { get; set; }
		public string? Name { get; set; }

		/// <summary>Az UmlTool jegyzetből: "primary" vagy "secondary"; null, ha nincs.</summary>
		public string? Role { get; set; }

		public List<UmlGeneralization> Generalizations { get; } = new List<UmlGeneralization>();
		public List<UmlProperty> OwnedAttributes { get; } = new List<UmlProperty>();
	}

	public sealed class UmlUseCaseElement
	{
		public string? Id { get; set; }
		public string? Name { get; set; }
		public string? SubjectId { get; set; }
		public List<UmlExtensionPoint> ExtensionPoints { get; } = new List<UmlExtensionPoint>();
		public List<UmlIncludeElement> Includes { get; } = new List<UmlIncludeElement>();
		public List<UmlExtendElement> Extends { get; } = new List<UmlExtendElement>();
		public List<UmlGeneralization> Generalizations { get; } = new List<UmlGeneralization>();
		public List<UmlProperty> OwnedAttributes { get; } = new List<UmlProperty>();
	}

	public sealed class UmlExtensionPoint
	{
		public string? Id { get; set; }
		public string? Name { get; set; }
	}

	public sealed class UmlIncludeElement
	{
		public string? Id { get; set; }
		public string? AdditionId { get; set; }
	}

	public sealed class UmlExtendElement
	{
		public string? Id { get; set; }
		public string? ExtendedCaseId { get; set; }
		public string? ExtensionLocationId { get; set; }

		/// <summary>A kiterjesztési pont neve az UmlTool jegyzetből (ha a pont nem azonosítóval hivatkozott).</summary>
		public string? ExtensionPointName { get; set; }

		public string? Condition { get; set; }
	}

	public sealed class UmlSubjectElement
	{
		public string? Id { get; set; }
		public string? Name { get; set; }
	}

	public sealed class XmiUseCaseDiagramImporter
	{
		public UmlUseCaseDiagram Import(string filePath)
		{
			var model = XmiDiagramXml.LoadModel(filePath);
			var diagram = new UmlUseCaseDiagram
			{
				Id = XmiDiagramXml.GetId(model),
				Name = XmiDiagramXml.GetAttribute(model, "name")
			};

			var referencedSubjects = new HashSet<string>();
			var components = new List<XElement>();
			Read(model, diagram, referencedSubjects, components);

			// A rendszerhatár: a használati eset subject attribútuma által hivatkozott elem, vagy az UmlTool jegyzettel jelölt komponens.
			foreach (var component in components)
			{
				var id = XmiDiagramXml.GetId(component);
				if (id is null || !(referencedSubjects.Contains(id) || HasAnnotation(component, "kind", "subject"))) continue;
				diagram.Subjects.Add(new UmlSubjectElement { Id = id, Name = XmiDiagramXml.GetAttribute(component, "name") });
			}

			if (diagram.Actors.Count == 0 && diagram.UseCases.Count == 0)
			{
				throw new InvalidDataException("The XMI model does not contain a UML Actor or UseCase.");
			}

			return diagram;
		}

		private static void Read(XElement container, UmlUseCaseDiagram diagram, HashSet<string> referencedSubjects, List<XElement> components)
		{
			foreach (var element in XmiDiagramXml.PackagedElements(container))
			{
				switch (XmiDiagramXml.GetMetaclass(element))
				{
					case "Actor":
						diagram.Actors.Add(ReadActor(element));
						break;
					case "UseCase":
						var useCase = ReadUseCase(element);
						if (useCase.SubjectId is not null) referencedSubjects.Add(useCase.SubjectId);
						diagram.UseCases.Add(useCase);
						break;
					case "Association":
						diagram.Associations.Add(XmiClassDiagramImporter.ReadAssociation(
							element, XmiDiagramXml.GetId(element), XmiDiagramXml.GetAttribute(element, "name")));
						break;
					case "Component":
					case "Class":
						components.Add(element);
						break;
					case "Package":
						Read(element, diagram, referencedSubjects, components);
						break;
				}
			}
		}

		private static UmlActorElement ReadActor(XElement element)
		{
			var actor = new UmlActorElement
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name"),
				Role = ReadAnnotation(element, "role")
			};
			ReadClassifierParts(element, actor.Generalizations, actor.OwnedAttributes);
			return actor;
		}

		private static UmlUseCaseElement ReadUseCase(XElement element)
		{
			var useCase = new UmlUseCaseElement
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name"),
				SubjectId = XmiDiagramXml.GetAttribute(element, "subject")
			};
			ReadClassifierParts(element, useCase.Generalizations, useCase.OwnedAttributes);

			foreach (var point in element.Elements().Where(child => child.Name.LocalName == "extensionPoint"))
			{
				useCase.ExtensionPoints.Add(new UmlExtensionPoint
				{
					Id = XmiDiagramXml.GetId(point),
					Name = XmiDiagramXml.GetAttribute(point, "name")
				});
			}

			foreach (var include in element.Elements().Where(child => child.Name.LocalName == "include"))
			{
				useCase.Includes.Add(new UmlIncludeElement
				{
					Id = XmiDiagramXml.GetId(include),
					AdditionId = XmiDiagramXml.GetAttribute(include, "addition")
				});
			}

			foreach (var extend in element.Elements().Where(child => child.Name.LocalName == "extend"))
			{
				var condition = extend.Elements().FirstOrDefault(child => child.Name.LocalName == "condition");
				var specification = condition?.Elements().FirstOrDefault(child => child.Name.LocalName == "specification");
				useCase.Extends.Add(new UmlExtendElement
				{
					Id = XmiDiagramXml.GetId(extend),
					ExtendedCaseId = XmiDiagramXml.GetAttribute(extend, "extendedCase"),
					ExtensionLocationId = XmiDiagramXml.GetAttribute(extend, "extensionLocation"),
					ExtensionPointName = ReadAnnotation(extend, "extensionPoint"),
					Condition = XmiDiagramXml.GetLiteralValue(specification) ?? XmiDiagramXml.GetAttribute(condition ?? extend, "name")
				});
			}
			return useCase;
		}

		private static void ReadClassifierParts(XElement element, List<UmlGeneralization> generalizations, List<UmlProperty> attributes)
		{
			foreach (var generalization in element.Elements().Where(child => child.Name.LocalName == "generalization"))
			{
				generalizations.Add(new UmlGeneralization
				{
					Id = XmiDiagramXml.GetId(generalization),
					Metaclass = "Generalization",
					GeneralId = XmiDiagramXml.GetAttribute(generalization, "general")
				});
			}

			foreach (var attribute in element.Elements().Where(child => child.Name.LocalName == "ownedAttribute"))
			{
				attributes.Add(XmiClassDiagramImporter.ReadProperty(attribute));
			}
		}

		/// <summary>Az UmlTool forrású jegyzet (eAnnotations) adott kulcsú értéke; null, ha nincs.</summary>
		private static string? ReadAnnotation(XElement element, string key)
		{
			return element.Elements().Where(child => child.Name.LocalName == "eAnnotations"
					&& XmiDiagramXml.GetAttribute(child, "source") == "UmlTool")
				.SelectMany(child => child.Elements().Where(detail => detail.Name.LocalName == "details"))
				.Where(detail => XmiDiagramXml.GetAttribute(detail, "key") == key)
				.Select(detail => XmiDiagramXml.GetAttribute(detail, "value"))
				.FirstOrDefault();
		}

		private static bool HasAnnotation(XElement element, string key, string value) => ReadAnnotation(element, key) == value;
	}
}
