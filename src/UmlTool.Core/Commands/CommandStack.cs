namespace UmlTool.Core.Commands;

/// <summary>Korlátlan visszavonás és újra. Egy húzás egy parancs (lásd CompositeCommand).</summary>
public sealed class CommandStack
{
    private readonly Stack<ICommand> _undo = new();
    private readonly Stack<ICommand> _redo = new();

    /// <summary>Minden Execute, Undo és Redo után lefut.</summary>
    public event Action? ModelChanged;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? NextUndoName => _undo.Count > 0 ? _undo.Peek().Name : null;
    public string? NextRedoName => _redo.Count > 0 ? _redo.Peek().Name : null;

    public void Execute(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Execute();
        _undo.Push(command);
        _redo.Clear();
        ModelChanged?.Invoke();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        var command = _undo.Pop();
        command.Undo();
        _redo.Push(command);
        ModelChanged?.Invoke();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var command = _redo.Pop();
        command.Execute();
        _undo.Push(command);
        ModelChanged?.Invoke();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        ModelChanged?.Invoke();
    }
}
