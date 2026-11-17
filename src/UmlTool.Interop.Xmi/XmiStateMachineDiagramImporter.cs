using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
	public sealed class XmiStateMachineDiagramImporter
	{
		public UmlStateMachineDiagram Import(string filePath)
		{
			var model = XmiDiagramXml.LoadModel(filePath);
			var stateMachine = XmiDiagramXml.FindPackagedElement(model, "StateMachine")
				?? throw new InvalidDataException("The XMI model does not contain a UML StateMachine.");

			var diagram = new UmlStateMachineDiagram
			{
				Id = XmiDiagramXml.GetId(stateMachine),
				Name = XmiDiagramXml.GetAttribute(stateMachine, "name"),
				ModelId = XmiDiagramXml.GetId(model),
				ModelName = XmiDiagramXml.GetAttribute(model, "name")
			};

			foreach (var region in stateMachine.Elements().Where(element => element.Name.LocalName == "region"))
			{
				diagram.Regions.Add(ReadRegion(region));
			}

			return diagram;
		}

		private static UmlStateRegion ReadRegion(XElement element)
		{
			var region = new UmlStateRegion
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name")
			};

			foreach (var vertex in element.Elements().Where(child => child.Name.LocalName == "subvertex"))
			{
				region.Vertices.Add(ReadVertex(vertex));
			}

			foreach (var transition in element.Elements().Where(child => child.Name.LocalName == "transition"))
			{
				region.Transitions.Add(ReadTransition(transition));
			}

			return region;
		}

		private static UmlStateVertex ReadVertex(XElement element)
		{
			var vertex = new UmlStateVertex
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name"),
				Metaclass = XmiDiagramXml.GetMetaclass(element),
				Kind = XmiDiagramXml.GetAttribute(element, "kind"),
				SubmachineId = XmiDiagramXml.GetAttribute(element, "submachine")
			};

			foreach (var connectionPoint in element.Elements()
						 .Where(child => child.Name.LocalName == "connectionPoint"))
			{
				vertex.ConnectionPoints.Add(new UmlStateConnectionPoint
				{
					Id = XmiDiagramXml.GetId(connectionPoint),
					Name = XmiDiagramXml.GetAttribute(connectionPoint, "name"),
					Kind = XmiDiagramXml.GetAttribute(connectionPoint, "kind")
				});
			}

			foreach (var behavior in element.Elements()
						 .Where(child => child.Name.LocalName is "entry" or "doActivity" or "exit"))
			{
				var body = behavior.Elements().FirstOrDefault(child => child.Name.LocalName == "body");
				vertex.Behaviors.Add(new UmlStateBehavior
				{
					Feature = behavior.Name.LocalName,
					Id = XmiDiagramXml.GetId(behavior),
					Metaclass = XmiDiagramXml.GetMetaclass(behavior),
					Body = body?.Value
				});
			}

			foreach (var region in element.Elements().Where(child => child.Name.LocalName == "region"))
			{
				vertex.Regions.Add(ReadRegion(region));
			}

			return vertex;
		}

		private static UmlStateTransition ReadTransition(XElement element)
		{
			var transition = new UmlStateTransition
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name"),
				SourceId = XmiDiagramXml.GetAttribute(element, "source"),
				TargetId = XmiDiagramXml.GetAttribute(element, "target"),
				GuardId = XmiDiagramXml.GetAttribute(element, "guard")
			};

			var guard = element.Elements().FirstOrDefault(child => child.Name.LocalName == "ownedRule");
			if (guard != null)
			{
				var specification = guard.Elements()
					.FirstOrDefault(child => child.Name.LocalName == "specification");
				transition.GuardName = XmiDiagramXml.GetAttribute(guard, "name");
				transition.GuardExpression = XmiDiagramXml.GetLiteralValue(specification);
			}

			var triggers = element.Elements().Where(child => child.Name.LocalName == "trigger").ToList();
			transition.TriggerIds.AddRange(triggers.Select(XmiDiagramXml.GetId).Where(id => id != null)!);
			transition.TriggerNames.AddRange(triggers
				.Select(trigger => XmiDiagramXml.GetAttribute(trigger, "name"))
				.Where(name => !string.IsNullOrEmpty(name))!);

			var effect = element.Elements().FirstOrDefault(child => child.Name.LocalName == "effect");
			transition.Effect = effect?.Elements().FirstOrDefault(child => child.Name.LocalName == "body")?.Value;
			return transition;
		}
	}
}
