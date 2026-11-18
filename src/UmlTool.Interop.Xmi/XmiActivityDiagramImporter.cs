using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
	public sealed class XmiActivityDiagramImporter
	{
		public UmlActivityDiagram Import(string filePath)
		{
			var model = XmiDiagramXml.LoadModel(filePath);
			var activity = XmiDiagramXml.FindPackagedElement(model, "Activity")
				?? throw new InvalidDataException("The XMI model does not contain a UML Activity.");

			var diagram = new UmlActivityDiagram
			{
				Id = XmiDiagramXml.GetId(activity),
				Name = XmiDiagramXml.GetAttribute(activity, "name")
			};

			foreach (var node in activity.Elements().Where(element => element.Name.LocalName == "node"))
			{
				var activityNode = new UmlActivityNode
				{
					Id = XmiDiagramXml.GetId(node),
					Name = XmiDiagramXml.GetAttribute(node, "name"),
					Metaclass = XmiDiagramXml.GetMetaclass(node),
					Body = node.Elements()
						.FirstOrDefault(child => child.Name.LocalName == "body")?.Value
				};
				activityNode.BehaviorId = XmiDiagramXml.GetAttribute(node, "behavior");
					activityNode.TypeName = ResolveTypeName(model, node);
					if (node.Elements().FirstOrDefault(child => child.Name.LocalName == "trigger") is { } trigger)
					{
						activityNode.TriggerName = XmiDiagramXml.GetAttribute(trigger, "name");
						if (XmiDiagramXml.GetAttribute(trigger, "event") is { } eventId)
						{
							activityNode.EventMetaclass = model.Descendants()
								.Where(element => XmiDiagramXml.GetId(element) == eventId)
								.Select(XmiDiagramXml.GetMetaclass).FirstOrDefault();
						}
					}
					activityNode.IncomingIds.AddRange(XmiDiagramXml.GetIdList(
					XmiDiagramXml.GetAttribute(node, "incoming")));
				activityNode.OutgoingIds.AddRange(XmiDiagramXml.GetIdList(
					XmiDiagramXml.GetAttribute(node, "outgoing")));
				activityNode.PartitionIds.AddRange(XmiDiagramXml.GetIdList(
					XmiDiagramXml.GetAttribute(node, "inPartition")));

				foreach (var input in node.Elements().Where(child => child.Name.LocalName == "inputValue"))
				{
					var activityInput = new UmlActivityInput
					{
						Id = XmiDiagramXml.GetId(input),
						Name = XmiDiagramXml.GetAttribute(input, "name"),
						UpperBound = input.Elements()
							.FirstOrDefault(child => child.Name.LocalName == "upperBound") is { } upperBound
								? XmiDiagramXml.GetLiteralValue(upperBound)
								: null
					};
					activityInput.IncomingIds.AddRange(XmiDiagramXml.GetIdList(
						XmiDiagramXml.GetAttribute(input, "incoming")));
					activityNode.Inputs.Add(activityInput);
				}

				diagram.Nodes.Add(activityNode);
			}

			foreach (var edge in activity.Elements().Where(element => element.Name.LocalName == "edge"))
			{
				var guard = edge.Elements().FirstOrDefault(child => child.Name.LocalName == "guard");
				var weight = edge.Elements().FirstOrDefault(child => child.Name.LocalName == "weight");
				diagram.Edges.Add(new UmlActivityEdge
				{
					Id = XmiDiagramXml.GetId(edge),
					Name = XmiDiagramXml.GetAttribute(edge, "name"),
					Metaclass = XmiDiagramXml.GetMetaclass(edge),
					SourceId = XmiDiagramXml.GetAttribute(edge, "source"),
					TargetId = XmiDiagramXml.GetAttribute(edge, "target"),
					Guard = XmiDiagramXml.GetLiteralValue(guard),
					Weight = XmiDiagramXml.GetLiteralValue(weight)
				});
			}

			foreach (var group in activity.Elements().Where(element => element.Name.LocalName == "group"))
			{
				var partition = new UmlActivityPartition
				{
					Id = XmiDiagramXml.GetId(group),
					Name = XmiDiagramXml.GetAttribute(group, "name")
				};
				partition.NodeIds.AddRange(XmiDiagramXml.GetIdList(
					XmiDiagramXml.GetAttribute(group, "node")));
				diagram.Partitions.Add(partition);
			}

			return diagram;
		}

		/// <summary>A csomópont típusának neve: a type hivatkozás feloldva az elemre, vagy a könyvtári href utolsó tagja.</summary>
		private static string? ResolveTypeName(XElement model, XElement node)
		{
			var type = XmiDiagramXml.GetAttribute(node, "type");
			if (type is not null)
			{
				return model.Descendants().Where(element => XmiDiagramXml.GetId(element) == type)
					.Select(element => XmiDiagramXml.GetAttribute(element, "name")).FirstOrDefault();
			}

			var href = node.Elements().FirstOrDefault(child => child.Name.LocalName == "type") is { } typeElement
				? XmiDiagramXml.GetAttribute(typeElement, "href")
				: null;
			return href is null ? null : href.Substring(href.LastIndexOf('#') + 1);
		}
	}
}
