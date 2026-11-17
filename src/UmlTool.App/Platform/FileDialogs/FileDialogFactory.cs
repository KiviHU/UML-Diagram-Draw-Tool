namespace UmlTool.App.Platform.FileDialogs;

/// <summary>Az adott platformhoz való háttérlánc összeállítása.</summary>
public static class FileDialogFactory
{
    /// <summary>
    /// Linuxon: XDG portál → (KDE-n kdialog, majd zenity; máshol zenity, majd kdialog). A lánc végén az ImGui-s
    /// útvonalbeviteli tartalék áll (azt a felület kezeli, ha minden háttér "nem elérhető").
    /// </summary>
    public static IReadOnlyList<string> LinuxOrder(string? desktop, string? kdeFullSession)
    {
        var isKde = (desktop?.Contains("KDE", StringComparison.OrdinalIgnoreCase) ?? false)
                    || string.Equals(kdeFullSession, "true", StringComparison.OrdinalIgnoreCase);
        return isKde ? ["portal", "kdialog", "zenity"] : ["portal", "zenity", "kdialog"];
    }

    /// <summary>
    /// A <c>UMLTOOL_FILEDIALOG</c> környezeti változó (pl. <c>kdialog</c>, <c>portal,zenity</c> vagy <c>prompt</c>)
    /// kikényszeríti a háttereket és azok sorrendjét; hibakereséshez és ha a portál nem megfelelő. A <c>prompt</c>
    /// kikapcsolja a natív választót.
    /// </summary>
    public static IReadOnlyList<string> ApplyOverride(IReadOnlyList<string> defaultOrder, string? overrideValue)
    {
        if (string.IsNullOrWhiteSpace(overrideValue)) return defaultOrder;
        var names = overrideValue.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant())
            .Where(n => n is "portal" or "kdialog" or "zenity" or "windows")
            .Distinct()
            .ToList();
        return names;
    }

    public static IReadOnlyList<string> DefaultOrder(Func<string, string?>? environment = null, bool? isWindows = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        if (isWindows ?? OperatingSystem.IsWindows()) return ["windows"];
        return LinuxOrder(environment("XDG_CURRENT_DESKTOP"), environment("KDE_FULL_SESSION"));
    }

    public static IFileDialog Create(string name) => name switch
    {
        "windows" => new WindowsFileDialog(),
        "portal" => new DBus.PortalFileDialog(),
        "kdialog" => ProcessFileDialog.KDialog(),
        "zenity" => ProcessFileDialog.Zenity(),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    public static IReadOnlyList<IFileDialog> CreateDefault()
    {
        var order = ApplyOverride(DefaultOrder(), Environment.GetEnvironmentVariable("UMLTOOL_FILEDIALOG"));
        return order.Select(Create).ToList();
    }
}
