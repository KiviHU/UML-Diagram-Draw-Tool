using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>
/// Díszítő rajzfelület: minden körvonal alá egy vastagabb, áttetsző másolatot rajzol, így a vonalak "világítanak" (neon téma).
/// A kitöltést és a szöveget nem érinti. Bármely <see cref="IDrawSurface"/> köré tehető, ezért a képernyő és az export is használhatja.
/// </summary>
public sealed class GlowDrawSurface(IDrawSurface inner) : IDrawSurface
{
    /// <summary>A fénylő sáv vastagsága a vonal vastagságának többszöröse.</summary>
    public const float WidthFactor = 5f;

    /// <summary>A fény átlátszatlansága (0-255), a vonal saját átlátszatlanságával szorozva.</summary>
    public const byte GlowAlpha = 90;

    private static Color Halo(Color c) => c with { A = (byte)(c.A * GlowAlpha / 255) };

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        inner.Line(a, b, Halo(color), thickness * WidthFactor);
        inner.Line(a, b, color, thickness);
    }

    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false)
    {
        inner.Polyline(points, Halo(color), thickness * WidthFactor, closed);
        inner.Polyline(points, color, thickness, closed);
    }

    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f)
    {
        inner.Rect(min, max, Halo(stroke), Color.Transparent, thickness * WidthFactor);
        inner.Rect(min, max, stroke, fill, thickness);
    }

    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f)
    {
        inner.RoundRect(min, max, radius, Halo(stroke), Color.Transparent, thickness * WidthFactor);
        inner.RoundRect(min, max, radius, stroke, fill, thickness);
    }

    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f)
    {
        inner.Ellipse(center, radii, Halo(stroke), Color.Transparent, thickness * WidthFactor);
        inner.Ellipse(center, radii, stroke, fill, thickness);
    }

    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f)
    {
        inner.Polygon(points, Halo(stroke), Color.Transparent, thickness * WidthFactor);
        inner.Polygon(points, stroke, fill, thickness);
    }

    public void Text(Vector2 position, string text, Color color, float size = 13f) => inner.Text(position, text, color, size);

    public Vector2 MeasureText(string text, float size = 13f) => inner.MeasureText(text, size);

    public void PushClip(Vector2 min, Vector2 max) => inner.PushClip(min, max);

    public void PopClip() => inner.PopClip();
}
