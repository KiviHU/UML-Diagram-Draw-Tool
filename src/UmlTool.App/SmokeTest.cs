using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Interop.Xmi;

namespace UmlTool.App;

/// <summary>
/// Az <c>--smoke</c> kapcsolóval induló önteszt: a valódi felület néhány képkockáját futtatja le, miközben mind az öt
/// diagramtípust megnyitja (így a vászon rajzoló kódja is lefut), majd kép-exportot, XMI-exportot és mentést próbál, és
/// kilép: 0 a sikeres, 1 a hibás futás. A csomagolt alkalmazás indulásának ellenőrzésére való (CI: xvfb alatt Linuxon,
/// Windowson közvetlenül), a felhasználónak nincs dolga vele. Képkockánként egy lépést tesz, hogy a rajzolás is sorra kerüljön.
/// </summary>
internal sealed class SmokeTest
{
    private const int WarmupFrames = 5;

    private readonly AppState _state;
    private readonly List<string> _log = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "umltool_smoke_" + Guid.NewGuid().ToString("N"));
    private int _frame;
    private bool _failed;
    private bool _done;

    public SmokeTest(AppState state) => _state = state;

    public bool Passed => _done && !_failed;

    public string Report => (Passed ? "SMOKE OK" : "SMOKE FAILED") + Environment.NewLine + string.Join(Environment.NewLine, _log);

    /// <summary>Egy képkocka lépése. Igaz, ha az önteszt végzett (a hívó kilép).</summary>
    public bool Step()
    {
        _frame++;
        if (_frame <= WarmupFrames) return false;

        try
        {
            switch (_frame - WarmupFrames)
            {
                case 1: Open(DiagramKind.StateMachine); break;
                case 3: Open(DiagramKind.Activity); break;
                case 5: Open(DiagramKind.Sequence); break;
                case 7: Open(DiagramKind.UseCase); break;
                case 9: Open(DiagramKind.Class); break;
                case 12: Exports(); break;
                case 15: _done = true; break;
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            _log.Add("hiba a(z) " + (_frame - WarmupFrames) + ". lépésben: " + ex);
            _done = true;
        }

        if (_done) Cleanup();
        return _done;
    }

    private void Open(DiagramKind kind)
    {
        _state.NewDiagram(kind);
        var diagram = _state.ActiveDiagram ?? throw new InvalidOperationException("Nincs aktív diagram.");
        if (diagram.Kind != kind) throw new InvalidOperationException("Rossz diagramtípus: " + diagram.Kind);

        // Elem a diagramra, hogy a jelölésrajzoló is dolgozzon a következő képkockákon.
        switch (kind)
        {
            case DiagramKind.Class:
                _state.Stack.Execute(ClassDiagramCommands.CreateElement(_state.Model, diagram,
                    new UmlClass(ElementId.New()) { Name = "Smoke" }, new System.Numerics.Vector2(40, 40), "smoke"));
                break;
            case DiagramKind.Activity:
                ActivityCommands.AddNode(_state.Model, diagram, Activities.Of(_state.Model, diagram)!, ActivityNodeKind.Action,
                    new System.Numerics.Vector2(40, 40), "Smoke").Execute();
                break;
            case DiagramKind.Sequence:
                SequenceCommands.AddLifeline(_state.Model, diagram, Sequences.Of(_state.Model, diagram)!,
                    new System.Numerics.Vector2(40, SequenceGeometry.LifelineTop), "smoke", "Smoke").Command.Execute();
                break;
            case DiagramKind.UseCase:
                UseCaseCommands.CreateUseCase(_state.Model, diagram, new System.Numerics.Vector2(40, 40), "Smoke").Command.Execute();
                break;
        }
        _log.Add("megnyitva: " + kind);
    }

    /// <summary>Kép-, XMI-export és mentés az aktív (osztály)diagramról a ideiglenes mappába, majd ellenőrzés, hogy a fájlok megvannak.</summary>
    private void Exports()
    {
        Directory.CreateDirectory(_directory);
        var png = Path.Combine(_directory, "smoke.png");
        var svg = Path.Combine(_directory, "smoke.svg");
        var xmi = Path.Combine(_directory, "smoke.xmi");
        var project = Path.Combine(_directory, "smoke.umlproj");

        _state.ExportImage(png);
        _state.ExportImage(svg);
        _state.ExportXmi(xmi);
        _state.Save(project);
        if (_state.LastError is { } error) throw new InvalidOperationException(error);

        foreach (var file in new[] { png, svg, xmi, project })
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length == 0) throw new InvalidOperationException("Hiányzó vagy üres kimenet: " + file);
        }
        _log.Add("exportok és mentés rendben");
    }

    private void Cleanup()
    {
        try
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Az ideiglenes mappa takarítása nem lényeges.
        }
    }
}
