using System.Numerics;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Validation;
using UmlTool.Interop.Xmi;
using UmlTool.Layout;
using UmlTool.Persistence;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>Adatcsomópontok, pinek, objektumfolyam és kivételkezelő él.</summary>
public class ActivityDataFlowTests
{
    private sealed record Setup(AppState State, Diagram Diagram, UmlActivity Activity)
    {
        public UmlActivityNode Add(ActivityNodeKind kind, float x, float y)
        {
            var (command, node) = ActivityCommands.CreateNode(State.Model, Diagram, Activity, kind, new Vector2(x, y), kind.ToString());
            State.Stack.Execute(command);
            return node;
        }

        public DiagramNode Node(UmlElement element) => Diagram.Nodes.First(n => n.ElementId == element.Id);

        public void Drag(Vector2 from, Vector2 to)
        {
            var select = State.SelectTool!;
            select.MouseDown(from);
            select.MouseMove(to);
            select.MouseUp(to);
        }
    }

    private static Setup New()
    {
        var state = new AppState();
        state.NewDiagram(DiagramKind.Activity);
        var diagram = state.ActiveDiagram!;
        return new Setup(state, diagram, Activities.Of(state.Model, diagram)!);
    }

    [Fact]
    public void APin_SticksToTheAction_MovesWithIt_AndIsDeletedWithIt()
    {
        var s = New();
        var action = s.Add(ActivityNodeKind.Action, 96, 96);
        var pin = s.Add(ActivityNodeKind.InputPin, 80, 112);
        var host = s.Node(action);
        var node = s.Node(pin);

        Assert.Equal(action.Id, node.ParentNodeId);
        Assert.Equal(host.Position.X, node.Position.X + node.Size.X / 2f);

        var offset = node.Position - host.Position;
        s.Drag(host.Position + new Vector2(60, 25), host.Position + new Vector2(60 + 160, 25 + 80));
        Assert.Equal(offset, node.Position - host.Position);

        Assert.True(s.State.DeleteFromModel(action.Id));
        Assert.Null(s.State.Model.Find(pin.Id));
        s.State.Stack.Undo();
        Assert.NotNull(s.State.Model.Find(pin.Id));
    }

    [Fact]
    public void APinFarFromEveryAction_StaysFree()
    {
        var s = New();
        s.Add(ActivityNodeKind.Action, 96, 96);

        var pin = s.Add(ActivityNodeKind.OutputPin, 600, 600);

        Assert.Null(s.Node(pin).ParentNodeId);
    }

    [Fact]
    public void ObjectFlowAndExceptionHandler_HaveTheirOwnRules()
    {
        var s = New();
        var a = s.Add(ActivityNodeKind.Action, 0, 0);
        var b = s.Add(ActivityNodeKind.Action, 300, 0);
        var store = s.Add(ActivityNodeKind.DataStore, 0, 200);

        Assert.Equal(ActivityEdgeIssue.NoDataEnd, ActivityCommands.CheckObjectFlow(s.State.Model, a.Id, b.Id));
        Assert.Equal(ActivityEdgeIssue.None, ActivityCommands.CheckObjectFlow(s.State.Model, a.Id, store.Id));
        Assert.Equal(ActivityEdgeIssue.NotAnAction, ActivityCommands.CheckExceptionHandler(s.State.Model, a.Id, store.Id));

        s.State.Stack.Execute(ActivityCommands.ConnectExceptionHandler(s.State.Model, s.Diagram, a.Id, b.Id));
        var path = Path.Combine(Path.GetTempPath(), "umltool_df_" + Guid.NewGuid().ToString("N") + ".umlproj");
        try
        {
            new UmlProjectStore().Save(new UmlProject { Model = s.State.Model }, path);
            var loaded = new UmlProjectStore().Load(path).Model;
            Assert.True(loaded.Elements.OfType<UmlActivityEdge>().Single().IsExceptionHandler);
            Assert.Equal(ActivityNodeKind.DataStore, ((UmlActivityNode)loaded.Find(store.Id)!).Kind);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void FlowsThroughPins_CountForTheAction_InValidationExportAndLayout()
    {
        var s = New();
        var start = s.Add(ActivityNodeKind.Initial, 0, 0);
        var a = s.Add(ActivityNodeKind.Action, 0, 96);
        var b = s.Add(ActivityNodeKind.Action, 0, 320);
        var end = s.Add(ActivityNodeKind.ActivityFinal, 0, 480);
        var output = s.Add(ActivityNodeKind.OutputPin, 56, 140);
        var input = s.Add(ActivityNodeKind.InputPin, 56, 312);
        s.State.Stack.Execute(ActivityCommands.Connect(s.State.Model, s.Diagram, start.Id, a.Id));
        s.State.Stack.Execute(ActivityCommands.ConnectObjectFlow(s.State.Model, s.Diagram, output.Id, input.Id));
        s.State.Stack.Execute(ActivityCommands.Connect(s.State.Model, s.Diagram, b.Id, end.Id));

        var issues = ModelValidator.Validate(s.State.Model);
        Assert.DoesNotContain(issues, i => i.Code is ValidationCode.DeadEndNode or ValidationCode.UnreachableNode);

        var xml = XmiCoreExporter.ToXml(s.State.Model).ToString();
        Assert.DoesNotContain(output.Id.Value, xml);
        Assert.Contains("source=\"" + a.Id.Value + "\"", xml);

        var result = DiagramLayouts.For(DiagramKind.Activity).Compute(s.Diagram, s.State.Model);
        Assert.Equal(s.Node(output).Position - s.Node(a).Position, result.Positions[output.Id] - result.Positions[a.Id]);
    }
}
