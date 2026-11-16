namespace UmlTool.Core.Commands;

/// <summary>
/// A modell minden módosítása egy parancs. A C szál (Core) bővíti konkrét
/// parancsokkal, az A és B szál csak ezen az interfészen keresztül módosít.
/// </summary>
public interface ICommand
{
    /// <summary>Emberi olvasatú név a Szerkesztés menühöz ("Mozgatás", "Törlés").</summary>
    string Name { get; }

    void Execute();
    void Undo();
}
