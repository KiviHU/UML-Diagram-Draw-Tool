namespace UmlTool.Rendering;

/// <summary>
/// A jelölésrajzolók közös színei és méretei (világegységben). A színek az aktuális <see cref="Theme"/>-ből jönnek, így a téma
/// egy helyen cserélhető. A méretek témától függetlenek.
/// </summary>
public static class NotationStyle
{
    private static Theme _global = Themes.Light;

    [ThreadStatic] private static Theme? _scoped;

    /// <summary>A kezelőfelület témája. A szálra szűkített <see cref="Use"/> felülírhatja (kép export, tesztek).</summary>
    public static Theme Current
    {
        get => _scoped ?? _global;
        set => _global = value;
    }

    /// <summary>
    /// Egy blokk erejéig, csak az aktuális szálon a megadott témát használja (pl. a képexport mindig a világos témát), a globális
    /// témához nem nyúl. A visszaadott érték eldobása visszaállítja az előzőt.
    /// </summary>
    public static IDisposable Use(Theme theme)
    {
        var previous = _scoped;
        _scoped = theme;
        return new Restore(previous);
    }

    private sealed class Restore(Theme? previous) : IDisposable
    {
        public void Dispose() => _scoped = previous;
    }

    public static Color Background => Current.Background;
    public static Color GridMinor => Current.GridMinor;
    public static Color GridMajor => Current.GridMajor;

    /// <summary>A zárt alakzatok belső kitöltése (világos témában fehér).</summary>
    public static Color Surface => Current.Surface;
    public static Color NodeFill => Current.NodeFill;
    public static Color NodeStroke => Current.NodeStroke;
    public static Color HeaderFill => Current.HeaderFill;
    public static Color Text => Current.Text;
    public static Color TextMuted => Current.TextMuted;

    public static Color EdgeStroke => Current.EdgeStroke;
    public static Color Accent => Current.Accent;
    public static Color AccentFill => Current.AccentFill;
    public static Color HandleFill => Current.HandleFill;

    public static Color LaneFill => Current.LaneFill;
    public static Color FrameFill => Current.FrameFill;
    public static Color BarFill => Current.BarFill;
    public static Color CompositeFill => Current.CompositeFill;
    public static Color SubjectFill => Current.SubjectFill;

    public const float TextSize = 12f;
    public const float NameSize = 14f;

    /// <summary>Az osztály, interfész, felsorolás és csomag neve a fejlécben: nagyobb, és vastagítva rajzolódik.</summary>
    public const float ClassNameSize = 16f;

    /// <summary>A vastagítás eltolása: a csomagban nincs félkövér betű, ezért a nevet kétszer, ennyivel eltolva rajzoljuk.</summary>
    public const float BoldOffset = 0.6f;
    public const float StereotypeSize = 11f;
    public const float LabelSize = 11f;

    public const float Padding = 6f;
    public const float RowHeight = 17f;
    public const float HeaderLine = 18f;
    public const float MinWidth = 120f;
    public const float ArrowSize = 12f;
    public const float GridStep = 8f;
}
