using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.Rendering;

namespace UmlTool.App.Platform;

/// <summary>
/// Az <see cref="IDrawSurface"/> képernyős megvalósítása az ImGui rajzlistájára. A világkoordinátákat a nézetablak
/// (Viewport) alakítja képernyőpozícióvá; az ImGui koordinátái logikai pontok, ezért a Viewport.DpiScale itt 1.
/// A szöveg a nagyítással arányos méretben készül, az ImGui 1.92 dinamikus betűatlasza miatt minden nagyításnál éles.
/// </summary>
public sealed unsafe class ImGuiDrawSurface : IDrawSurface
{
    /// <summary>Ennél kisebb képernyőméretű szöveget nem rajzolunk (olvashatatlan, csak a rajzolólistát növelné).</summary>
    private const float MinReadableTextPixels = 4f;

    private readonly ImDrawListPtr _list;
    private readonly Viewport _viewport;
    private readonly Vector2 _origin;
    private readonly ImFontPtr _font;
    private readonly float _baseFontSize;

    public ImGuiDrawSurface(ImDrawListPtr list, Viewport viewport, Vector2 origin)
    {
        _list = list;
        _viewport = viewport;
        _origin = origin;
        _font = ImGui.GetFont();
        _baseFontSize = ImGui.GetFontSize();
    }

    private Vector2 S(Vector2 world) => _origin + _viewport.WorldToScreen(world);

    private float Thickness(float thickness) => MathF.Max(1f, thickness * _viewport.Zoom);

    private static uint Pack(Color c) => ((uint)c.A << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f) =>
        _list.AddLine(S(a), S(b), Pack(color), Thickness(thickness));

    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false)
    {
        if (points.Length < 2) return;
        var screen = ToScreen(points);
        fixed (Vector2* p = screen)
            _list.AddPolyline(p, screen.Length, Pack(color), closed ? ImDrawFlags.Closed : ImDrawFlags.None, Thickness(thickness));
    }

    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f)
    {
        if (fill.A > 0) _list.AddRectFilled(S(min), S(max), Pack(fill));
        if (stroke.A > 0) _list.AddRect(S(min), S(max), Pack(stroke), 0f, ImDrawFlags.None, Thickness(thickness));
    }

    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f)
    {
        var r = radius * _viewport.Zoom;
        if (fill.A > 0) _list.AddRectFilled(S(min), S(max), Pack(fill), r);
        if (stroke.A > 0) _list.AddRect(S(min), S(max), Pack(stroke), r, ImDrawFlags.None, Thickness(thickness));
    }

    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f)
    {
        var r = radii * _viewport.Zoom;
        if (fill.A > 0) _list.AddEllipseFilled(S(center), r, Pack(fill));
        if (stroke.A > 0) _list.AddEllipse(S(center), r, Pack(stroke), 0f, 0, Thickness(thickness));
    }

    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f)
    {
        if (points.Length < 3) return;
        var screen = ToScreen(points);
        fixed (Vector2* p = screen)
        {
            // Az AddConvexPolyFilled csak konvex alakzatot tölt (nyílhegy, rombusz: az).
            if (fill.A > 0) _list.AddConvexPolyFilled(p, screen.Length, Pack(fill));
            if (stroke.A > 0) _list.AddPolyline(p, screen.Length, Pack(stroke), ImDrawFlags.Closed, Thickness(thickness));
        }
    }

    public void Text(Vector2 position, string text, Color color, float size = 13f)
    {
        var pixels = size * _viewport.Zoom;
        if (pixels < MinReadableTextPixels || text.Length == 0) return;
        _list.AddText(_font, pixels, S(position), Pack(color), text);
    }

    /// <summary>A szöveg mérete világegységben, a nagyítástól függetlenül (a méretezés ne ugráljon zoomolás közben).</summary>
    public Vector2 MeasureText(string text, float size = 13f)
    {
        if (text.Length == 0) return new Vector2(0, size);
        var measured = ImGui.CalcTextSize(text);
        return measured * (size / _baseFontSize);
    }

    public void PushClip(Vector2 min, Vector2 max) => _list.PushClipRect(S(min), S(max), true);

    public void PopClip() => _list.PopClipRect();

    private Vector2[] ToScreen(ReadOnlySpan<Vector2> points)
    {
        var screen = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++) screen[i] = S(points[i]);
        return screen;
    }
}
