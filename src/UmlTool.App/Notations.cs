using UmlTool.Core.Model;
using UmlTool.Rendering;

namespace UmlTool.App;

/// <summary>A diagramtípushoz tartozó jelölésrajzoló. A rajzolók állapotmentesek, ezért egy példány elég.</summary>
internal static class Notations
{
    private static readonly ClassNotation Class = new();
    private static readonly StateNotation State = new();

    public static INotationRenderer For(DiagramKind kind) => kind == DiagramKind.StateMachine ? State : Class;
}
