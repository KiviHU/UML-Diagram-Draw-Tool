using System.Globalization;
using System.Numerics;
using System.Text;

namespace UmlTool.Rendering;

/// <summary>
/// SVG-be író <see cref="IDrawSurface"/>: ugyanaz a jelölésrajzoló kód, amely a képernyőre rajzol, vektoros szöveget ad. A
/// szöveg mérése a mellékelt betű mérőszámaival történik (mint a képexportnál és a képernyőn), a szöveg tényleges megjelenítését
/// a megtekintő végzi a Noto Sans, Segoe UI, Arial betűcsaláddal. A kimenet világegységben ír (a viewBox a világ egy téglalapja),
/// és a háttér fehér. A fájl önálló: nincs külső hivatkozás.
/// </summary>
public sealed class SvgDrawSurface : IDrawSurface
{
    private const string FontFamily = "'Noto Sans', 'Segoe UI', Arial, sans-serif";

    private readonly StringBuilder _body = new();
    private readonly Vector2 _origin;
    private readonly Vector2 _size;
    private readonly FontMetrics? _font;
    private readonly Color _background;
    private int _clipCount;
    private int _openClips;

    /// <param name="origin">A világkoordináta, amely a kép bal felső sarkába kerül.</param>
    /// <param name="size">A kép mérete világegységben.</param>
    /// <param name="font">A szöveg méréséhez; nélküle a mérés közelítő.</param>
    public SvgDrawSurface(Vector2 origin, Vector2 size, FontMetrics? font, Color background)
    {
        _origin = origin;
        _size = size;
        _font = font;
        _background = background;
    }

    // ---- IDrawSurface ----

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        if (color.A == 0) return;
        _body.Append("<line x1=\"").Append(X(a)).Append("\" y1=\"").Append(Y(a)).Append("\" x2=\"").Append(X(b)).Append("\" y2=\"").Append(Y(b))
            .Append('"').Append(Stroke(color, thickness)).AppendLine("/>");
    }

    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false)
    {
        if (color.A == 0 || points.Length < 2) return;
        _body.Append(closed ? "<polygon" : "<polyline").Append(" points=\"").Append(Points(points)).Append("\" fill=\"none\"")
            .Append(Stroke(color, thickness)).AppendLine("/>");
    }

    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f)
    {
        _body.Append("<rect x=\"").Append(X(min)).Append("\" y=\"").Append(Y(min)).Append("\" width=\"").Append(Number(max.X - min.X))
            .Append("\" height=\"").Append(Number(max.Y - min.Y)).Append('"').Append(Fill(fill)).Append(Stroke(stroke, thickness)).AppendLine("/>");
    }

    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f)
    {
        var r = Math.Min(radius, Math.Min(max.X - min.X, max.Y - min.Y) / 2f);
        _body.Append("<rect x=\"").Append(X(min)).Append("\" y=\"").Append(Y(min)).Append("\" width=\"").Append(Number(max.X - min.X))
            .Append("\" height=\"").Append(Number(max.Y - min.Y)).Append("\" rx=\"").Append(Number(r)).Append("\" ry=\"").Append(Number(r)).Append('"')
            .Append(Fill(fill)).Append(Stroke(stroke, thickness)).AppendLine("/>");
    }

    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f)
    {
        _body.Append("<ellipse cx=\"").Append(X(center)).Append("\" cy=\"").Append(Y(center)).Append("\" rx=\"").Append(Number(Math.Abs(radii.X)))
            .Append("\" ry=\"").Append(Number(Math.Abs(radii.Y))).Append('"').Append(Fill(fill)).Append(Stroke(stroke, thickness)).AppendLine("/>");
    }

    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f)
    {
        if (points.Length < 3) return;
        _body.Append("<polygon points=\"").Append(Points(points)).Append('"').Append(Fill(fill)).Append(Stroke(stroke, thickness)).AppendLine("/>");
    }

    public void Text(Vector2 position, string text, Color color, float size = 13f)
    {
        if (string.IsNullOrEmpty(text) || color.A == 0) return;

        // A pozíció a szövegdoboz bal felső sarka; az SVG az alapvonalra helyez, az em-méret pedig a betű emelkedéséből és süllyedéséből adódik.
        var baseline = position.Y + (_font?.Ascent(size) ?? size * 0.8f);
        var em = _font?.EmSize(size) ?? size * 0.73f;
        _body.Append("<text x=\"").Append(X(position)).Append("\" y=\"").Append(Number(baseline)).Append("\" font-size=\"").Append(Number(em))
            .Append("\" font-family=\"").Append(FontFamily).Append('"').Append(" fill=\"").Append(Rgb(color)).Append('"')
            .Append(Opacity("fill-opacity", color)).Append(" xml:space=\"preserve\">").Append(Escape(text)).AppendLine("</text>");
    }

    public Vector2 MeasureText(string text, float size = 13f) =>
        _font is null ? new Vector2((text?.Length ?? 0) * size * 0.55f, size) : _font.Measure(text ?? "", size);

    public void PushClip(Vector2 min, Vector2 max)
    {
        var id = "clip" + (++_clipCount);
        _body.Append("<clipPath id=\"").Append(id).Append("\"><rect x=\"").Append(X(min)).Append("\" y=\"").Append(Y(min)).Append("\" width=\"")
            .Append(Number(max.X - min.X)).Append("\" height=\"").Append(Number(max.Y - min.Y)).AppendLine("\"/></clipPath>");
        _body.Append("<g clip-path=\"url(#").Append(id).AppendLine(")\">");
        _openClips++;
    }

    public void PopClip()
    {
        if (_openClips == 0) return;
        _body.AppendLine("</g>");
        _openClips--;
    }

    // ---- kimenet ----

    /// <summary>A kész SVG dokumentum (UTF-8 szöveg). A nyitva maradt vágások lezárulnak.</summary>
    public string ToSvg()
    {
        var body = new StringBuilder(_body.ToString());
        for (var i = 0; i < _openClips; i++) body.AppendLine("</g>");

        var width = Number(_size.X);
        var height = Number(_size.Y);
        var document = new StringBuilder();
        document.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        document.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(width).Append("\" height=\"").Append(height)
            .Append("\" viewBox=\"0 0 ").Append(width).Append(' ').Append(height).AppendLine("\">");
        document.Append("<rect width=\"").Append(width).Append("\" height=\"").Append(height).Append("\" fill=\"").Append(Rgb(_background)).AppendLine("\"/>");
        document.Append(body);
        document.AppendLine("</svg>");
        return document.ToString();
    }

    // ---- segédek ----

    private string X(Vector2 p) => Number(p.X - _origin.X);
    private string Y(Vector2 p) => Number(p.Y - _origin.Y);

    private string Points(ReadOnlySpan<Vector2> points)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < points.Length; i++)
        {
            if (i > 0) builder.Append(' ');
            builder.Append(X(points[i])).Append(',').Append(Y(points[i]));
        }
        return builder.ToString();
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Rgb(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static string Opacity(string attribute, Color c) =>
        c.A == 255 ? "" : $" {attribute}=\"{(c.A / 255f).ToString("0.###", CultureInfo.InvariantCulture)}\"";

    private static string Fill(Color c) => c.A == 0 ? " fill=\"none\"" : " fill=\"" + Rgb(c) + "\"" + Opacity("fill-opacity", c);

    private static string Stroke(Color c, float thickness) =>
        c.A == 0 ? " stroke=\"none\"" : " stroke=\"" + Rgb(c) + "\"" + Opacity("stroke-opacity", c) + " stroke-width=\"" + Number(thickness) + "\"";

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case '&': builder.Append("&amp;"); break;
                case '<': builder.Append("&lt;"); break;
                case '>': builder.Append("&gt;"); break;
                case '"': builder.Append("&quot;"); break;
                default: if (!char.IsControl(c) || c is '\t') builder.Append(c); break;
            }
        }
        return builder.ToString();
    }
}
