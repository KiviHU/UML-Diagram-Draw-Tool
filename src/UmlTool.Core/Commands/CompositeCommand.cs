namespace UmlTool.Core.Commands;

/// <summary>Több parancs egyetlen visszavonási lépésként.</summary>
public sealed class CompositeCommand : ICommand
{
    private readonly IReadOnlyList<ICommand> _commands;

    public CompositeCommand(string name, IEnumerable<ICommand> commands)
    {
        Name = name;
        _commands = commands.ToList();
    }

    public string Name { get; }

    public void Execute()
    {
        foreach (var command in _commands) command.Execute();
    }

    public void Undo()
    {
        for (var i = _commands.Count - 1; i >= 0; i--) _commands[i].Undo();
    }
}
