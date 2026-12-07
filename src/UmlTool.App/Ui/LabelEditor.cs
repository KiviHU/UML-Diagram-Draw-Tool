using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Core.Syntax;

namespace UmlTool.App.Ui;

/// <summary>A helyben szerkesztés tartalma: a kiinduló szöveg és a parancs, amelyet a megerősített szövegből kell készíteni.</summary>
/// <param name="Commit">A szövegből parancsot készít; null, ha a szöveg érvénytelen (ilyenkor nem változik semmi).</param>
/// <param name="Multiline">Igaz: többsoros a szerkesztő (jegyzet); az Enter megerősít, a Ctrl+Enter új sort kezd.</param>
public sealed record LabelEdit(string Text, Func<string, ICommand?> Commit, bool Multiline = false);

/// <summary>
/// Eldönti, mi szerkeszthető helyben (dupla kattintás vagy F2) egy elemen: a nevek, az átmenet címkéje
/// ("trigger [guard] / effect"), az aktivitásél őrfeltétele. A pszeudoállapotoknak és az általánosításnak nincs címkéjük.
/// </summary>
public static class LabelEditor
{
    public static LabelEdit? For(UmlElement? element) => element switch
    {
        UmlTransition transition => new LabelEdit(
            StateSyntax.FormatTransition(transition.Trigger, transition.Guard, transition.Effect),
            text => StateSyntax.TryParseTransition(text, out _) != TransitionLabelError.None
                ? null
                : StateMachineCommands.SetTransitionLabel(transition, text)),

        UmlActivityEdge edge => new LabelEdit(edge.Guard ?? "", text => ActivityCommands.SetGuard(edge, text)),

        // A jegyzet és a megszorítás szövege több soros lehet.
        UmlNote note => new LabelEdit(note.Text, text => NoteCommands.SetText(note, text), Multiline: true),

        // Szekvenciadiagram: az üzenet neve, az életvonal "név : típus" felirata.
        UmlMessage message => new LabelEdit(message.Name ?? "",
            text => text.Trim() == (message.Name ?? "") ? null : SequenceCommands.SetMessageName(message, text)),
        UmlLifeline lifeline => new LabelEdit(SequenceCommands.LifelineLabel(lifeline), text => SequenceCommands.SetLifelineLabel(lifeline, text)),

        // Az események szövege a felirat; a többi csomópontnál a név.
        UmlActivityNode { Kind: ActivityNodeKind.AcceptEvent or ActivityNodeKind.SendSignal or ActivityNodeKind.AcceptTimeEvent
            or ActivityNodeKind.ValuePin } eventNode =>
            new LabelEdit(eventNode.Text ?? "", text => text.Trim() == (eventNode.Text ?? "") ? null : ActivityCommands.SetText(eventNode, text)),

        UmlAssociation or UmlDependency or UmlClassifier or UmlEnumeration or UmlPackage or UmlActor or UmlUseCase or UmlSubject
            or UmlState or UmlStateMachine or UmlRegion or UmlActivityNode or UmlPartition or UmlInterruptibleRegion
            => Renaming(element),

        _ => null,
    };

    private static LabelEdit Renaming(UmlElement element) =>
        new(element.Name ?? "", text => text == (element.Name ?? "") ? null : ClassDiagramCommands.Rename(element, text));
}
