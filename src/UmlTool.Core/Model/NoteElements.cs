namespace UmlTool.Core.Model;

/// <summary>
/// Jegyzet vagy megszorítás (UML Comment / Constraint): szabad szöveg egy diagramon, szaggatott vonallal elemhez köthető.
/// A megszorítás szövege kapcsos zárójelek között áll ({...}), a jegyzeté nem. Nem része a modell szerkezetének:
/// az ellenőrzés és az automatikus elrendezés figyelmen kívül hagyja.
/// </summary>
public sealed class UmlNote : UmlElement
{
    public UmlNote(ElementId id) : base(id) { }

    public string Text { get; set; } = "";

    /// <summary>Igaz: megszorítás (a szöveg {kapcsos zárójelben} jelenik meg).</summary>
    public bool IsConstraint { get; set; }

    /// <summary>A kirajzolt szöveg: megszorításnál kapcsos zárójelbe zárva (ha még nincs benne).</summary>
    public string DisplayText
    {
        get
        {
            var text = Text.Trim();
            if (!IsConstraint) return Text;
            return text.StartsWith('{') && text.EndsWith('}') ? text : "{" + text + "}";
        }
    }
}

/// <summary>A jegyzet és az általa magyarázott elem kapcsolata (szaggatott vonal, nyílhegy nélkül). Az első vég a jegyzet.</summary>
public sealed class UmlNoteLink : UmlRelationship
{
    public UmlNoteLink(ElementId id, ElementId note, ElementId annotated) : base(id)
    {
        Note = note;
        Annotated = annotated;
    }

    public ElementId Note { get; }
    public ElementId Annotated { get; }

    public override IEnumerable<ElementId> Ends => new[] { Note, Annotated };
}
