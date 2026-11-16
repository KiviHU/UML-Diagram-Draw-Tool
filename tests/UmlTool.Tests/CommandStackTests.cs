using UmlTool.Core.Commands;
using Xunit;

namespace UmlTool.Tests;

public class CommandStackTests
{
    private sealed class AddValue(List<int> target, int value) : ICommand
    {
        public string Name => "Hozzáadás";
        public void Execute() => target.Add(value);
        public void Undo() => target.RemoveAt(target.Count - 1);
    }

    [Fact]
    public void ExecuteUndoExecute_ReturnsToSameState()
    {
        var list = new List<int>();
        var stack = new CommandStack();

        stack.Execute(new AddValue(list, 1));
        stack.Execute(new AddValue(list, 2));
        stack.Undo();
        Assert.Equal(new[] { 1 }, list);

        stack.Redo();
        Assert.Equal(new[] { 1, 2 }, list);
    }

    [Fact]
    public void NewCommandAfterUndo_ClearsRedo()
    {
        var list = new List<int>();
        var stack = new CommandStack();

        stack.Execute(new AddValue(list, 1));
        stack.Undo();
        stack.Execute(new AddValue(list, 5));

        Assert.False(stack.CanRedo);
        Assert.Equal(new[] { 5 }, list);
    }

    [Fact]
    public void CompositeCommand_UndoesAsOneStep()
    {
        var list = new List<int>();
        var stack = new CommandStack();
        var composite = new CompositeCommand("Két elem",
            new ICommand[] { new AddValue(list, 1), new AddValue(list, 2) });

        stack.Execute(composite);
        stack.Undo();

        Assert.Empty(list);
    }

    [Fact]
    public void ModelChanged_FiresOnEveryChange()
    {
        var list = new List<int>();
        var stack = new CommandStack();
        var count = 0;
        stack.ModelChanged += () => count++;

        stack.Execute(new AddValue(list, 1));
        stack.Undo();
        stack.Redo();

        Assert.Equal(3, count);
    }
}
