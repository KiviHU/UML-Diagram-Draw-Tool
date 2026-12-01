using System.Runtime.Versioning;

namespace UmlTool.App.Platform;

/// <summary>
/// Parancsikon az alkalmazáshoz (Windows: Start menü és Asztal; Linux: alkalmazásmenü és Asztal). A kicsomagolt, de nem
/// telepített alkalmazás is kap így indítót: a parancsikon az éppen futó programra mutat, semmit nem másol. A nevek
/// megegyeznek a telepítőkéivel, így a telepítő eltávolítója ezeket is törli.
/// </summary>
public static class Shortcuts
{
    public const string AppName = "UML Diagram Draw Tool";

    /// <summary>A menübeli és az asztali parancsikon fájlja.</summary>
    public sealed record Locations(string Menu, string Desktop);

    public static Locations DefaultLocations()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (OperatingSystem.IsWindows())
            return new Locations(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"),
                Path.Combine(desktop, AppName + ".lnk"));

        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return new Locations(Path.Combine(dataHome, "applications", "umltool.desktop"), Path.Combine(desktop, "umltool.desktop"));
    }

    /// <summary>Fejlesztői kimeneti mappából (bin/Debug, bin/Release) fut-e: oda nem érdemes parancsikont tenni magunktól.</summary>
    public static bool IsDevelopmentBuild(string baseDirectory)
    {
        var parts = baseDirectory.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < parts.Length; i++)
            if (parts[i].Equals("bin", StringComparison.OrdinalIgnoreCase)
                && (parts[i + 1].Equals("Debug", StringComparison.OrdinalIgnoreCase)
                    || parts[i + 1].Equals("Release", StringComparison.OrdinalIgnoreCase)))
                return true;
        return false;
    }

    /// <summary>Fel kell-e ajánlani indításkor: még nem kérdeztük, nem fejlesztői build, és nincs még parancsikon.</summary>
    public static bool ShouldOffer(bool alreadyOffered, string baseDirectory, Locations where) =>
        !alreadyOffered && !IsDevelopmentBuild(baseDirectory) && !File.Exists(where.Menu) && !File.Exists(where.Desktop);

    /// <summary>A kért parancsikonok létrehozása (a meglévő felülíródik). Hiba esetén kivételt dob.</summary>
    public static void Create(string executable, Locations where, bool menu, bool desktop)
    {
        if (menu) CreateOne(executable, where.Menu, onDesktop: false);
        if (desktop) CreateOne(executable, where.Desktop, onDesktop: true);
    }

    /// <summary>A Linuxos indítóbejegyzés (.desktop) szövege.</summary>
    public static string DesktopEntry(string executable, string icon) => string.Join('\n',
        "[Desktop Entry]",
        "Type=Application",
        "Name=" + AppName,
        "Exec=\"" + executable + "\" %f",
        "Icon=" + icon,
        "Terminal=false",
        "Categories=Development;",
        "");

    private static void CreateOne(string executable, string path, bool onDesktop)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (OperatingSystem.IsWindows())
        {
            CreateWindowsLink(executable, path);
            return;
        }

        var icon = Path.Combine(Path.GetDirectoryName(executable)!, "Assets", "Icon", "umltool-256.png");
        File.WriteAllText(path, DesktopEntry(executable, icon));
        // Az asztali indítót a legtöbb asztali környezet csak futtathatóként indítja el.
        if (onDesktop)
            File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute);
    }

    [SupportedOSPlatform("windows")]
    private static void CreateWindowsLink(string executable, string path)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell")
                   ?? throw new NotSupportedException("A WScript.Shell nem érhető el.");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = executable;
        link.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        link.IconLocation = executable + ",0";
        link.Description = AppName;
        link.Save();
    }
}
