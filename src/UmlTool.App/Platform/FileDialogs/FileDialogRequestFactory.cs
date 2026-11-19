using UmlTool.App.Ui;

namespace UmlTool.App.Platform.FileDialogs;

/// <summary>A kérés összeállításához szükséges, a főszálról összegyűjtött állapot.</summary>
public sealed record FileDialogContext(
    string? CurrentFilePath,
    string? ModelName,
    string? LastDirectory,
    Func<string, bool> DirectoryExists,
    string FallbackDirectory,
    string? SuggestedName = null);

/// <summary>
/// A választó szűrőinek, alapértelmezett fájlnevének és kezdőmappájának meghatározása. Tiszta logika,
/// platformfüggő hívás nélkül, ezért egységtesztelhető.
/// </summary>
public static class FileDialogRequestFactory
{
    public const string ProjectExtension = ".umlproj";
    public const string XmiExtension = ".xmi";
    public const string UmlExtension = ".uml";
    public const string PngExtension = ".png";
    public const string SvgExtension = ".svg";
    public const string DefaultProjectName = "project";
    public const string DefaultModelName = "model";
    public const string DefaultDiagramName = "diagram";

    private static readonly char[] InvalidNameChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|', '\0'];

    public static string ExtensionFor(PromptKind kind) => kind switch
    {
        PromptKind.ImportXmi or PromptKind.ExportXmi => XmiExtension,
        PromptKind.ExportImage => PngExtension,
        _ => ProjectExtension,
    };

    /// <param name="t">Lokalizáló függvény (Loc.T), hogy a logika ne függjön a Loc-tól.</param>
    public static FileDialogRequest Create(PromptKind kind, string title, FileDialogContext context, Func<string, string> t) =>
        new(kind, title, ResolveInitialDirectory(kind, context), DefaultFileName(kind, context), FiltersFor(kind, t));

    public static IReadOnlyList<FileFilter> FiltersFor(PromptKind kind, Func<string, string> t)
    {
        var all = new FileFilter(t("dialog.filter.all"), ["*"]);
        return kind switch
        {
            PromptKind.Open => [new FileFilter(t("dialog.filter.project"), ["*" + ProjectExtension]), all],
            PromptKind.Save => [new FileFilter(t("dialog.filter.project"), ["*" + ProjectExtension])],
            PromptKind.ImportXmi => [new FileFilter(t("dialog.filter.xmiImport"), ["*" + XmiExtension, "*" + UmlExtension]), all],
            PromptKind.ExportXmi => [new FileFilter(t("dialog.filter.xmi"), ["*" + XmiExtension])],
            PromptKind.ExportImage => [new FileFilter(t("dialog.filter.png"), ["*" + PngExtension]), new FileFilter(t("dialog.filter.svg"), ["*" + SvgExtension])],
            _ => [all],
        };
    }

    /// <summary>
    /// Mentés/export: a megnyitott projekt mappája, különben a legutóbb használt mappa. Megnyitás/import:
    /// fordítva. Ha egyik sem létezik, a tartalék (dokumentumok / saját mappa).
    /// </summary>
    public static string ResolveInitialDirectory(PromptKind kind, FileDialogContext context)
    {
        var current = DirectoryOf(context.CurrentFilePath);
        var last = string.IsNullOrWhiteSpace(context.LastDirectory) ? null : context.LastDirectory;
        var candidates = kind is PromptKind.Save or PromptKind.ExportXmi or PromptKind.ExportImage ? new[] { current, last } : new[] { last, current };
        foreach (var candidate in candidates)
            if (candidate is not null && context.DirectoryExists(candidate)) return candidate;
        return context.FallbackDirectory;
    }

    /// <summary>
    /// Mentés/export alapértelmezett fájlneve: a projektfájl neve, ennek híján a modell neve. Megnyitásnál és
    /// importnál nincs alapértelmezett név (null).
    /// </summary>
    public static string? DefaultFileName(PromptKind kind, FileDialogContext context)
    {
        switch (kind)
        {
            case PromptKind.Save:
                if (!string.IsNullOrWhiteSpace(context.CurrentFilePath))
                    return Path.GetFileName(context.CurrentFilePath);
                return SafeBaseName(context.ModelName, DefaultProjectName) + ProjectExtension;
            case PromptKind.ExportImage:
                // A kép neve a diagram neve (ennek híján a modellé).
                return SafeBaseName(context.SuggestedName ?? context.ModelName, DefaultDiagramName) + PngExtension;
            case PromptKind.ExportXmi:
                if (!string.IsNullOrWhiteSpace(context.CurrentFilePath))
                    return Path.ChangeExtension(Path.GetFileName(context.CurrentFilePath), XmiExtension);
                return SafeBaseName(context.ModelName, DefaultModelName) + XmiExtension;
            default:
                return null;
        }
    }

    /// <summary>A modellnévből fájlnév-alapot csinál (tiltott karakterek cseréje), üres név esetén az alapértelmezettet adja.</summary>
    public static string SafeBaseName(string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        var cleaned = string.Concat(name.Trim().Select(c => Array.IndexOf(InvalidNameChars, c) >= 0 || char.IsControl(c) ? '_' : c)).Trim(' ', '.');
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    /// <summary>A tartalék útvonalbekérő kezdőértéke: mappa + alapértelmezett fájlnév (név nélkül a mappa és egy elválasztó).</summary>
    public static string FallbackPromptPath(FileDialogRequest request)
    {
        var directory = request.InitialDirectory ?? "";
        return request.DefaultFileName is { } name
            ? Path.Combine(directory, name)
            : directory.Length == 0 ? "" : Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar;
    }

    /// <summary>Mentéskor/exportkor kiterjesztés nélküli névhez hozzáfűzi az alapértelmezett kiterjesztést.</summary>
    public static string EnsureExtension(PromptKind kind, string path)
    {
        if (kind is not (PromptKind.Save or PromptKind.ExportXmi or PromptKind.ExportImage)) return path;
        return Path.GetExtension(path).Length == 0 ? path + ExtensionFor(kind) : path;
    }

    /// <summary>A kiválasztott fájl mappája teljes útvonallal, vagy null, ha nem állapítható meg.</summary>
    public static string? DirectoryOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            return string.IsNullOrEmpty(directory) ? null : directory;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
