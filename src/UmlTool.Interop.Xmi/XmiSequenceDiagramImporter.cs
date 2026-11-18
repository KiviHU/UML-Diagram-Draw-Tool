using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace EclipseUML2Integration
{
	public sealed class XmiSequenceDiagramImporter
	{
		public UmlSequenceDiagram Import(string filePath)
		{
			var model = XmiDiagramXml.LoadModel(filePath);
			var interaction = XmiDiagramXml.FindPackagedElement(model, "Interaction")
				?? throw new InvalidDataException("The XMI model does not contain a UML Interaction.");

			var diagram = new UmlSequenceDiagram
			{
				Id = XmiDiagramXml.GetId(interaction),
				Name = XmiDiagramXml.GetAttribute(interaction, "name")
			};

			foreach (var lifeline in interaction.Elements()
						 .Where(element => element.Name.LocalName == "lifeline"))
			{
				var umlLifeline = new UmlLifeline
				{
					Id = XmiDiagramXml.GetId(lifeline),
					Name = XmiDiagramXml.GetAttribute(lifeline, "name"),
					RepresentsId = XmiDiagramXml.GetAttribute(lifeline, "represents")
				};
				ReadParticipantType(model, umlLifeline);
				umlLifeline.CoveredElementIds.AddRange(XmiDiagramXml.GetIdList(
					XmiDiagramXml.GetAttribute(lifeline, "coveredBy")));
				diagram.Lifelines.Add(umlLifeline);
			}

			foreach (var fragment in interaction.Elements()
						 .Where(element => element.Name.LocalName == "fragment"))
			{
				diagram.Fragments.Add(ReadFragment(fragment));
			}

			foreach (var message in interaction.Elements()
						 .Where(element => element.Name.LocalName == "message"))
			{
				var umlMessage = new UmlMessage
				{
					Id = XmiDiagramXml.GetId(message),
					Name = XmiDiagramXml.GetAttribute(message, "name"),
					MessageSort = XmiDiagramXml.GetAttribute(message, "messageSort"),
					SendEventId = XmiDiagramXml.GetAttribute(message, "sendEvent"),
					ReceiveEventId = XmiDiagramXml.GetAttribute(message, "receiveEvent")
				};
				umlMessage.Arguments.AddRange(message.Elements()
					.Where(element => element.Name.LocalName == "argument")
					.Select(XmiDiagramXml.GetLiteralValue)
					.Where(value => value != null)!);
				diagram.Messages.Add(umlMessage);
			}

			diagram.Events.AddRange(XmiDiagramXml.PackagedElements(model)
				.Where(element => XmiDiagramXml.GetMetaclass(element).EndsWith("Event"))
				.Select(element => new UmlSequenceEvent
				{
					Id = XmiDiagramXml.GetId(element),
					Metaclass = XmiDiagramXml.GetMetaclass(element),
					OperationId = XmiDiagramXml.GetAttribute(element, "operation")
				}));

			return diagram;
		}

		/// <summary>
		/// Az életvonal által képviselt tulajdonság (represents) típusa: a type hivatkozás feloldva az elem nevére és
		/// metaosztályára, vagy a könyvtári href utolsó tagja.
		/// </summary>
		private static void ReadParticipantType(XElement model, UmlLifeline lifeline)
		{
			if (lifeline.RepresentsId is not { } representsId) return;
			var property = model.Descendants().FirstOrDefault(element => XmiDiagramXml.GetId(element) == representsId);
			if (property is null) return;

			var typeId = XmiDiagramXml.GetAttribute(property, "type");
			if (typeId is not null)
			{
				var type = model.Descendants().FirstOrDefault(element => XmiDiagramXml.GetId(element) == typeId);
				lifeline.TypeName = type is null ? null : XmiDiagramXml.GetAttribute(type, "name");
				lifeline.TypeMetaclass = type is null ? null : XmiDiagramXml.GetMetaclass(type);
				return;
			}

			var href = property.Elements().FirstOrDefault(child => child.Name.LocalName == "type") is { } typeElement
				? XmiDiagramXml.GetAttribute(typeElement, "href")
				: null;
			if (href is not null) lifeline.TypeName = href.Substring(href.LastIndexOf('#') + 1);
		}

		private static UmlInteractionFragment ReadFragment(XElement element)
		{
			var fragment = new UmlInteractionFragment
			{
				Id = XmiDiagramXml.GetId(element),
				Name = XmiDiagramXml.GetAttribute(element, "name"),
				Metaclass = XmiDiagramXml.GetMetaclass(element),
				CoveredIds = XmiDiagramXml.GetAttribute(element, "covered"),
				EventId = XmiDiagramXml.GetAttribute(element, "event"),
				MessageId = XmiDiagramXml.GetAttribute(element, "message"),
				StartId = XmiDiagramXml.GetAttribute(element, "start"),
				FinishId = XmiDiagramXml.GetAttribute(element, "finish"),
				InteractionOperator = XmiDiagramXml.GetAttribute(element, "interactionOperator")
			};

			foreach (var operand in element.Elements().Where(child => child.Name.LocalName == "operand"))
			{
				var guard = operand.Elements().FirstOrDefault(child => child.Name.LocalName == "guard");
				var specification = guard?.Elements()
					.FirstOrDefault(child => child.Name.LocalName == "specification");
				var umlOperand = new UmlInteractionOperand
				{
					Id = XmiDiagramXml.GetId(operand),
					Name = XmiDiagramXml.GetAttribute(operand, "name"),
					Guard = XmiDiagramXml.GetLiteralValue(specification)
				};

				foreach (var nestedFragment in operand.Elements()
							 .Where(child => child.Name.LocalName == "fragment"))
				{
					umlOperand.Fragments.Add(ReadFragment(nestedFragment));
				}

				fragment.Operands.Add(umlOperand);
			}

			return fragment;
		}
	}
}
