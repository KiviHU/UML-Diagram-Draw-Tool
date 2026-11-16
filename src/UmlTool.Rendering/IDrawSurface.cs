using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>RGBA szín, csatornánként 0-255.</summary>
public readonly record struct Color(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Color Black = new(0, 0, 0);
    public static readonly Color White = new(255, 255, 255);
    public static readonly Color Transparent = new(0, 0, 0, 0);
}

/// <summary>
/// Rajzfelület. A jelölésrajzolók csak erre rajzolnak, így ugyanaz a kód ad
/// képernyőképet (ImGui), SVG-t és PNG-t. A koordináták világkoordinátában érkeznek,
/// a transzformációt a megvalósítás végzi.
/// </summary>
public interface IDrawSurface
{
    void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f);
    void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false);
    void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f);
    void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f);
    void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f);
    void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f);
    void Text(Vector2 position, string text, Color color, float size = 13f);
    Vector2 MeasureText(string text, float size = 13f);
    void PushClip(Vector2 min, Vector2 max);
    void PopClip();
}
