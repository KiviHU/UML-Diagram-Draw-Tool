namespace UmlTool.App.Platform.FileDialogs;

/// <summary>Az egymás után kipróbált háttérláncot futtatja: az első nem "Unavailable" válasz dönt.</summary>
public static class FileDialogChain
{
    public static FileDialogResult Run(
        IEnumerable<IFileDialog> chain, FileDialogRequest request, CancellationToken cancellation, Action<string>? log = null)
    {
        foreach (var dialog in chain)
        {
            if (cancellation.IsCancellationRequested) return FileDialogResult.Cancelled;
            if (!dialog.IsSupported)
            {
                log?.Invoke($"{dialog.Name}: nem támogatott");
                continue;
            }

            FileDialogResult result;
            try
            {
                result = dialog.Show(request, cancellation);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                log?.Invoke($"{dialog.Name}: hiba: {ex.Message}");
                continue;
            }

            if (result.Status == FileDialogStatus.Unavailable)
            {
                log?.Invoke($"{dialog.Name}: nem elérhető");
                continue;
            }
            if (result.Status == FileDialogStatus.Selected && string.IsNullOrWhiteSpace(result.Path))
                return FileDialogResult.Cancelled;
            return result;
        }
        return FileDialogResult.Unavailable;
    }
}
