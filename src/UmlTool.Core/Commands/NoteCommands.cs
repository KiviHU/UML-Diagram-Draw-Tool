using UmlTool.Core.Model;

namespace UmlTool.Core.Commands;

public static class NoteCommands
{
    /// <summary>A jegyzet szövegének módosítása; null, ha nem változik.</summary>
    public static ICommand? SetText(UmlNote note, string text) =>
        text == note.Text ? null : new SetValueCommand<string>("Jegyzet szövege", note.Text, text, v => note.Text = v);

    /// <summary>Jegyzet és megszorítás közötti váltás.</summary>
    public static ICommand SetConstraint(UmlNote note, bool isConstraint) =>
        new SetValueCommand<bool>("Megszorítás", note.IsConstraint, isConstraint, v => note.IsConstraint = v);

    /// <summary>
    /// A jegyzet és az elem összekötése: a jegyzet az első vég. Null, ha nem kötheti össze (nem jegyzet az egyik oldal,
    /// két jegyzet között, vagy már össze van kötve).
    /// </summary>
    public static (ICommand Command, UmlNoteLink Link)? Link(UmlModel model, Diagram diagram, ElementId first, ElementId second)
    {
        var (note, other) = model.Find(first) is UmlNote ? (first, second) : (second, first);
        if (model.Find(note) is not UmlNote || model.Find(other) is null or UmlNote) return null;
        if (model.Elements.OfType<UmlNoteLink>().Any(l => l.Note == note && l.Annotated == other)) return null;

        var link = new UmlNoteLink(ElementId.New(), note, other);
        return (ClassDiagramCommands.Connect(model, diagram, link), link);
    }
}
