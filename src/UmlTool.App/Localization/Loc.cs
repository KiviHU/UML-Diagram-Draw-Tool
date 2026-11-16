namespace UmlTool.App.Localization;

/// <summary>Az alkalmazás egyetlen nyelvi szolgáltatása: <c>Loc.T("menu.file")</c>.</summary>
public static class Loc
{
    public static Localizer Instance { get; } = new();

    public static string Current => Instance.Current;
    public static IReadOnlyList<LanguageInfo> Languages => Instance.Languages;

    public static string T(string key) => Instance.T(key);
    public static string T(string key, params object[] args) => Instance.T(key, args);

    /// <summary>
    /// ImGui-címke stabil azonosítóval: a "###" utáni rész az azonosító, így a nyelvváltás nem rontja el
    /// az ablakok mentett elrendezését (imgui.ini) és a gombok állapotát.
    /// </summary>
    public static string Id(string key, string id) => Instance.T(key) + "###" + id;

    /// <summary>A mellékelt (Assets/Lang) és a felhasználói (lang/) nyelvi csomagok betöltése.</summary>
    public static IReadOnlyList<string> Initialize(string? preferredLanguage)
    {
        var failed = new List<string>();
        failed.AddRange(Instance.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "Assets", "Lang")));
        failed.AddRange(Instance.LoadDirectory(UserSettings.UserLangDirectory));

        if (preferredLanguage is null || !Instance.SetLanguage(preferredLanguage))
            Instance.SetLanguage(DetectSystemLanguage());
        return failed;
    }

    private static string DetectSystemLanguage()
    {
        var two = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Instance.Languages.Any(l => string.Equals(l.Code, two, StringComparison.OrdinalIgnoreCase))
            ? two
            : Localizer.FallbackCode;
    }
}
