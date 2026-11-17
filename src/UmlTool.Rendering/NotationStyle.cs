namespace UmlTool.Rendering;

/// <summary>A jelölésrajzolók közös színei és méretei (világegységben). Egy helyen van, hogy a téma később cserélhető legyen.</summary>
public static class NotationStyle
{
    public static readonly Color Background = new(250, 250, 250);
    public static readonly Color GridMinor = new(236, 236, 236);
    public static readonly Color GridMajor = new(222, 222, 222);

    public static readonly Color White = Color.White;
    public static readonly Color NodeFill = new(255, 255, 230);
    public static readonly Color NodeStroke = new(60, 60, 60);
    public static readonly Color HeaderFill = new(255, 247, 200);
    public static readonly Color Text = new(20, 20, 20);
    public static readonly Color TextMuted = new(90, 90, 90);

    public static readonly Color EdgeStroke = new(50, 50, 50);
    public static readonly Color Accent = new(30, 110, 230);
    public static readonly Color AccentFill = new(30, 110, 230, 40);
    public static readonly Color HandleFill = new(255, 255, 255);

    public const float TextSize = 12f;
    public const float NameSize = 14f;
    public const float StereotypeSize = 11f;
    public const float LabelSize = 11f;

    public const float Padding = 6f;
    public const float RowHeight = 17f;
    public const float HeaderLine = 18f;
    public const float MinWidth = 120f;
    public const float ArrowSize = 12f;
    public const float GridStep = 8f;
}
