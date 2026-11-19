using UmlTool.App.Ui;

namespace UmlTool.App.Platform.FileDialogs;

/// <summary>Egy fájlszűrő: megjelenő név és glob minták (pl. <c>*.umlproj</c>).</summary>
public sealed record FileFilter(string Label, IReadOnlyList<string> Patterns);

/// <summary>A natív fájlválasztónak átadott kérés. Minden szöveg már lokalizált.</summary>
public sealed record FileDialogRequest(
    PromptKind Kind,
    string Title,
    string? InitialDirectory,
    string? DefaultFileName,
    IReadOnlyList<FileFilter> Filters)
{
    public bool IsSave => Kind is PromptKind.Save or PromptKind.ExportXmi or PromptKind.ExportImage;

    /// <summary>A mentéskor kikényszerített alapértelmezett kiterjesztés (ponttal), megnyitásnál null.</summary>
    public string? DefaultExtension => IsSave ? FileDialogRequestFactory.ExtensionFor(Kind) : null;
}

public enum FileDialogStatus
{
    /// <summary>A felhasználó kiválasztott egy fájlt.</summary>
    Selected,

    /// <summary>A felhasználó a Mégse gombbal bezárta a párbeszédet: nem történhet semmi.</summary>
    Cancelled,

    /// <summary>Ez a háttér nem használható (nincs telepítve, nincs kijelző, hiba): jöhet a következő.</summary>
    Unavailable,
}

public readonly record struct FileDialogResult(FileDialogStatus Status, string? Path = null)
{
    public static FileDialogResult Selected(string path) => new(FileDialogStatus.Selected, path);
    public static FileDialogResult Cancelled => new(FileDialogStatus.Cancelled);
    public static FileDialogResult Unavailable => new(FileDialogStatus.Unavailable);
}

/// <summary>
/// Egy natív fájlválasztó háttér (Windows közös párbeszéd, XDG portál, kdialog, zenity). A <see cref="Show"/>
/// blokkol, ezért csak háttérszálról hívható; az eredményt a hívó adja át a főszálnak.
/// </summary>
public interface IFileDialog
{
    string Name { get; }

    /// <summary>Olcsó előzetes ellenőrzés (operációs rendszer, eszköz a PATH-on); nem nyit ablakot.</summary>
    bool IsSupported { get; }

    FileDialogResult Show(FileDialogRequest request, CancellationToken cancellation);
}
