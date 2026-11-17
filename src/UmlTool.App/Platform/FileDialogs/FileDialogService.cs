using UmlTool.App.Ui;

namespace UmlTool.App.Platform.FileDialogs;

/// <summary>A főszálnak átadott, lezárult párbeszéd.</summary>
public sealed record FileDialogCompletion(FileDialogRequest Request, FileDialogResult Result);

/// <summary>
/// A natív fájlválasztót háttérszálon futtatja, hogy az SDL/ImGui főciklus ne fagyjon le. Az eredményt a főszál a
/// <see cref="Poll"/> hívással veszi át, így az AppState-et továbbra is csak a főszál módosítja.
/// </summary>
public sealed class FileDialogService
{
    private readonly IReadOnlyList<IFileDialog> _chain;
    private readonly Action? _wake;
    private readonly Action<string>? _log;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private FileDialogCompletion? _completed;
    private int _generation;

    /// <param name="wake">Hívódik a háttérszálról, amikor eredmény érkezett (pl. az SDL ciklus felébresztése).</param>
    public FileDialogService(IReadOnlyList<IFileDialog> chain, Action? wake = null, Action<string>? log = null)
    {
        _chain = chain;
        _wake = wake;
        _log = log;
    }

    public bool IsBusy { get { lock (_gate) return _cts is not null; } }

    /// <summary>Elindítja a párbeszédet. Hamis, ha már fut egy (egyszerre csak egy lehet).</summary>
    public bool Begin(FileDialogRequest request)
    {
        int generation;
        CancellationToken token;
        lock (_gate)
        {
            if (_cts is not null) return false;
            _cts = new CancellationTokenSource();
            _completed = null;
            generation = ++_generation;
            token = _cts.Token;
        }

        var thread = new Thread(() => Work(request, generation, token)) { IsBackground = true, Name = "FileDialog" };
        // A Windows közös párbeszédhez (shell kiterjesztések) egyszálas lakás kell; máshol nincs ilyen fogalom.
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return true;
    }

    /// <summary>A futó párbeszéd elengedése: az eredményét eldobjuk, a háttér lehetőleg bezárja az ablakot.</summary>
    public void Cancel()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
            _completed = null;
            _generation++;
        }
        try { cts?.Cancel(); }
        catch (AggregateException) { /* a visszahívások hibái nem érdekesek */ }
    }

    /// <summary>A főszál hívja képkockánként; a lezárult párbeszédet egyszer adja vissza.</summary>
    public FileDialogCompletion? Poll()
    {
        lock (_gate)
        {
            var completed = _completed;
            _completed = null;
            return completed;
        }
    }

    private void Work(FileDialogRequest request, int generation, CancellationToken token)
    {
        FileDialogResult result;
        try
        {
            result = FileDialogChain.Run(_chain, request, token, _log);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log?.Invoke("A fájlválasztó összeomlott: " + ex.Message);
            result = FileDialogResult.Unavailable;
        }

        lock (_gate)
        {
            if (generation != _generation) return; // közben megszakították
            if (result.Status == FileDialogStatus.Selected && result.Path is { } path)
                result = FileDialogResult.Selected(FileDialogRequestFactory.EnsureExtension(request.Kind, path));
            _completed = new FileDialogCompletion(request, result);
            _cts?.Dispose();
            _cts = null;
        }
        try { _wake?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _log?.Invoke("Az ébresztés nem sikerült: " + ex.Message); }
    }
}
