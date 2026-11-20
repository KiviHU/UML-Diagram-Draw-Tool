using UmlTool.Core.Model;
using UmlTool.Rendering;

namespace UmlTool.App;

/// <summary>A diagramtípushoz tartozó jelölésrajzoló. A rajzolók állapotmentesek, ezért egy példány elég.</summary>
internal static class Notations
{
    // Mindegyik köré kerül a jegyzetkezelő: a jegyzet minden diagramtípuson ugyanúgy működik.
    private static readonly INotationRenderer Class = new NoteAwareNotation(new ClassNotation());
    private static readonly INotationRenderer State = new NoteAwareNotation(new StateNotation());

    private static readonly INotationRenderer Activity = new NoteAwareNotation(new ActivityNotation());
    private static readonly INotationRenderer Sequence = new NoteAwareNotation(new SequenceNotation());
    private static readonly INotationRenderer UseCase = new NoteAwareNotation(new UseCaseNotation());

    public static INotationRenderer For(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => State,
        DiagramKind.Activity => Activity,
        DiagramKind.Sequence => Sequence,
        DiagramKind.UseCase => UseCase,
        _ => Class,
    };
}
