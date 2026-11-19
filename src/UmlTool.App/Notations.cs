using UmlTool.Core.Model;
using UmlTool.Rendering;

namespace UmlTool.App;

/// <summary>A diagramtípushoz tartozó jelölésrajzoló. A rajzolók állapotmentesek, ezért egy példány elég.</summary>
internal static class Notations
{
    private static readonly ClassNotation Class = new();
    private static readonly StateNotation State = new();

    private static readonly ActivityNotation Activity = new();
    private static readonly SequenceNotation Sequence = new();
    private static readonly UseCaseNotation UseCase = new();

    public static INotationRenderer For(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => State,
        DiagramKind.Activity => Activity,
        DiagramKind.Sequence => Sequence,
        DiagramKind.UseCase => UseCase,
        _ => Class,
    };
}
