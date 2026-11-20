namespace UmlTool.Rendering;

/// <summary>
/// Egy megjelenési téma: a diagram (vászon, rács, jelölések) és a kezelőfelület keretének színei. A felület stílusát az alkalmazás
/// a <c>Ui*</c> színekből állítja össze, a diagramot a jelölésrajzolók a <see cref="NotationStyle"/>-on keresztül olvassák.
/// </summary>
public sealed record Theme
{
    /// <summary>Állandó azonosító (a beállításfájlban és a nyelvi kulcsokban: <c>theme.&lt;Id&gt;</c>).</summary>
    public required string Id { get; init; }
    public required bool IsDark { get; init; }

    // Vászon.
    public required Color Background { get; init; }
    public required Color GridMinor { get; init; }
    public required Color GridMajor { get; init; }

    // Jelölések.
    /// <summary>A zárt alakzatok belső kitöltése (kezdő/végállapot belseje, rombusz, háromszög).</summary>
    public required Color Surface { get; init; }
    public required Color NodeFill { get; init; }
    public required Color NodeStroke { get; init; }
    public required Color HeaderFill { get; init; }
    public required Color Text { get; init; }
    public required Color TextMuted { get; init; }
    public required Color EdgeStroke { get; init; }
    public required Color Accent { get; init; }
    public required Color AccentFill { get; init; }
    public required Color HandleFill { get; init; }
    public required Color LaneFill { get; init; }
    public required Color FrameFill { get; init; }
    public required Color BarFill { get; init; }
    public required Color CompositeFill { get; init; }
    public required Color SubjectFill { get; init; }

    /// <summary>Igaz: a körvonalak alá fényudvar kerül (neon téma), lásd <see cref="GlowDrawSurface"/>.</summary>
    public bool Glow { get; init; }

    /// <summary>A képexport háttere, ha az export ezt a témát használja.</summary>
    public required Color ExportBackground { get; init; }

    // Kezelőfelület.
    public required Color UiWindow { get; init; }
    public required Color UiPanel { get; init; }
    public required Color UiFrame { get; init; }
    public required Color UiText { get; init; }
    public required Color UiTextMuted { get; init; }
    public required Color UiBorder { get; init; }
    public required Color UiAccent { get; init; }
}

/// <summary>A beépített témák.</summary>
public static class Themes
{
    public static readonly Theme Light = new()
    {
        Id = "light", IsDark = false,
        Background = new(250, 250, 250), GridMinor = new(236, 236, 236), GridMajor = new(222, 222, 222),
        Surface = Color.White, NodeFill = new(255, 255, 230), NodeStroke = new(60, 60, 60), HeaderFill = new(255, 247, 200),
        Text = new(20, 20, 20), TextMuted = new(90, 90, 90), EdgeStroke = new(50, 50, 50),
        Accent = new(30, 110, 230), AccentFill = new(30, 110, 230, 40), HandleFill = Color.White,
        LaneFill = new(250, 251, 253), FrameFill = new(250, 250, 252, 120), BarFill = new(255, 255, 224),
        CompositeFill = new(252, 252, 244), SubjectFill = new(250, 251, 253, 90),
        ExportBackground = Color.White,
        UiWindow = new(240, 241, 244), UiPanel = new(250, 250, 251), UiFrame = new(228, 231, 237),
        UiText = new(24, 26, 31), UiTextMuted = new(105, 110, 122), UiBorder = new(205, 209, 218), UiAccent = new(30, 110, 230),
    };

    public static readonly Theme Dark = new()
    {
        Id = "dark", IsDark = true,
        Background = new(30, 31, 36), GridMinor = new(40, 42, 48), GridMajor = new(54, 57, 65),
        Surface = new(45, 47, 54), NodeFill = new(52, 56, 66), NodeStroke = new(170, 176, 190), HeaderFill = new(64, 71, 88),
        Text = new(230, 232, 238), TextMuted = new(150, 156, 170), EdgeStroke = new(185, 190, 204),
        Accent = new(90, 160, 255), AccentFill = new(90, 160, 255, 50), HandleFill = new(30, 31, 36),
        LaneFill = new(38, 40, 46), FrameFill = new(45, 47, 54, 120), BarFill = new(74, 80, 98),
        CompositeFill = new(40, 43, 50), SubjectFill = new(40, 43, 50, 90),
        ExportBackground = new(30, 31, 36),
        UiWindow = new(33, 35, 40), UiPanel = new(40, 42, 48), UiFrame = new(54, 57, 66),
        UiText = new(228, 230, 236), UiTextMuted = new(140, 146, 160), UiBorder = new(62, 66, 76), UiAccent = new(90, 160, 255),
    };

    public static readonly Theme Paper = new()
    {
        Id = "paper", IsDark = false,
        Background = new(247, 241, 224), GridMinor = new(218, 228, 232), GridMajor = new(190, 208, 220),
        Surface = new(252, 248, 236), NodeFill = new(253, 250, 238), NodeStroke = new(36, 52, 100), HeaderFill = new(255, 236, 160),
        Text = new(30, 40, 80), TextMuted = new(110, 112, 132), EdgeStroke = new(36, 52, 100),
        Accent = new(196, 58, 48), AccentFill = new(196, 58, 48, 40), HandleFill = new(252, 248, 236),
        LaneFill = new(243, 238, 222), FrameFill = new(250, 246, 232, 120), BarFill = new(255, 236, 160),
        CompositeFill = new(246, 240, 222), SubjectFill = new(246, 240, 222, 90),
        ExportBackground = new(250, 246, 232),
        UiWindow = new(232, 224, 204), UiPanel = new(244, 238, 222), UiFrame = new(222, 212, 188),
        UiText = new(40, 36, 30), UiTextMuted = new(120, 110, 90), UiBorder = new(200, 188, 160), UiAccent = new(196, 58, 48),
    };

    public static readonly Theme Neon = new()
    {
        Id = "neon", IsDark = true, Glow = true,
        Background = new(10, 10, 20), GridMinor = new(22, 20, 40), GridMajor = new(40, 32, 70),
        Surface = new(16, 14, 30), NodeFill = new(20, 18, 38), NodeStroke = new(0, 229, 255), HeaderFill = new(44, 18, 70),
        Text = new(230, 245, 255), TextMuted = new(130, 150, 190), EdgeStroke = new(255, 43, 214),
        Accent = new(255, 230, 0), AccentFill = new(255, 230, 0, 40), HandleFill = new(10, 10, 20),
        LaneFill = new(14, 12, 28), FrameFill = new(20, 18, 38, 120), BarFill = new(64, 22, 96),
        CompositeFill = new(16, 14, 32), SubjectFill = new(16, 14, 32, 90),
        ExportBackground = new(10, 10, 20),
        UiWindow = new(12, 11, 24), UiPanel = new(20, 18, 36), UiFrame = new(36, 30, 64),
        UiText = new(225, 240, 255), UiTextMuted = new(125, 140, 185), UiBorder = new(70, 44, 120), UiAccent = new(0, 229, 255),
    };

    public static IReadOnlyList<Theme> All { get; } = new[] { Light, Dark, Paper, Neon };

    /// <summary>A téma azonosító szerint; ismeretlen vagy üres azonosítónál a világos.</summary>
    public static Theme ById(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Light;
}
