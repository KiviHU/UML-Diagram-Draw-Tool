using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>
/// Képpontokra rajzoló <see cref="IDrawSurface"/> tiszta C#-ban (natív függőség és ablak nélkül, ezért fejetlen környezetben és
/// tesztben is fut). Az élsimítás szuperminta: a rajz a kimenet többszörös felbontású pufferébe készül, majd dobozszűrővel
/// kicsinyítődik. A sokszögek pásztázóvonalas kitöltéssel, a vonalak vastag négyszögekkel, az ellipszisek és lekerekített
/// téglalapok sokszög-közelítéssel rajzolódnak; a szöveg a <see cref="FontMetrics"/> betűképeiből áll. A világkoordinátákat az
/// origó és a nagyítás képpontokká alakítja. A kimenet átlátszatlan (a háttérszínnel kezdődik).
/// </summary>
public sealed class RasterDrawSurface : IDrawSurface
{
    private readonly int _width;
    private readonly int _height;
    private readonly int _super;
    private readonly int _bufferWidth;
    private readonly int _bufferHeight;
    private readonly byte[] _buffer;
    private readonly Vector2 _origin;
    private readonly float _scale;
    private readonly FontMetrics? _font;
    private readonly Stack<(int X0, int Y0, int X1, int Y1)> _clips = new();
    private (int X0, int Y0, int X1, int Y1) _clip;

    /// <param name="width">A kimenet szélessége képpontban.</param>
    /// <param name="height">A kimenet magassága képpontban.</param>
    /// <param name="origin">A világkoordináta, amely a kép bal felső sarkába kerül.</param>
    /// <param name="scale">Képpont per világegység.</param>
    /// <param name="font">A szöveg betűje; nélküle a szöveg nem látszik, a mérés közelítő.</param>
    /// <param name="supersample">A szuperminta tényezője (1 = élsimítás nélkül, 3 = alapértelmezett).</param>
    public RasterDrawSurface(int width, int height, Vector2 origin, float scale, FontMetrics? font, Color background, int supersample = 3)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "A kép mérete pozitív legyen.");
        _width = width;
        _height = height;
        _super = Math.Clamp(supersample, 1, 4);
        _bufferWidth = width * _super;
        _bufferHeight = height * _super;
        _origin = origin;
        _scale = scale;
        _font = font;
        _clip = (0, 0, _bufferWidth, _bufferHeight);

        _buffer = new byte[_bufferWidth * _bufferHeight * 4];
        for (var i = 0; i < _buffer.Length; i += 4)
        {
            _buffer[i] = background.R;
            _buffer[i + 1] = background.G;
            _buffer[i + 2] = background.B;
            _buffer[i + 3] = 255;
        }
    }

    public int Width => _width;
    public int Height => _height;

    // ---- IDrawSurface ----

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f) =>
        StrokePolyline(new[] { Map(a), Map(b) }, color, thickness, closed: false);

    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false) =>
        StrokePolyline(MapAll(points), color, thickness, closed);

    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f) =>
        Shape(new[] { Map(min), Map(new Vector2(max.X, min.Y)), Map(max), Map(new Vector2(min.X, max.Y)) }, stroke, fill, thickness);

    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f)
    {
        var a = Map(min);
        var b = Map(max);
        var r = Math.Min(radius * _scale * _super, Math.Min(b.X - a.X, b.Y - a.Y) / 2f);
        if (r <= 0.5f)
        {
            Rect(min, max, stroke, fill, thickness);
            return;
        }

        var points = new List<Vector2>();
        // A négy sarok negyedkörei az óramutató járásával, a bal felsőtől.
        AddArc(points, new Vector2(a.X + r, a.Y + r), r, MathF.PI, 1.5f * MathF.PI);
        AddArc(points, new Vector2(b.X - r, a.Y + r), r, 1.5f * MathF.PI, 2f * MathF.PI);
        AddArc(points, new Vector2(b.X - r, b.Y - r), r, 0f, 0.5f * MathF.PI);
        AddArc(points, new Vector2(a.X + r, b.Y - r), r, 0.5f * MathF.PI, MathF.PI);
        Shape(points.ToArray(), stroke, fill, thickness);
    }

    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f)
    {
        var c = Map(center);
        var rx = Math.Abs(radii.X) * _scale * _super;
        var ry = Math.Abs(radii.Y) * _scale * _super;
        var segments = (int)Math.Clamp(Math.Max(rx, ry) * 0.9f + 16f, 16f, 240f);

        var points = new Vector2[segments];
        for (var i = 0; i < segments; i++)
        {
            var angle = 2f * MathF.PI * i / segments;
            points[i] = new Vector2(c.X + rx * MathF.Cos(angle), c.Y + ry * MathF.Sin(angle));
        }
        Shape(points, stroke, fill, thickness);
    }

    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f) =>
        Shape(MapAll(points), stroke, fill, thickness);

    public void Text(Vector2 position, string text, Color color, float size = 13f)
    {
        if (_font is null || string.IsNullOrEmpty(text) || color.A == 0) return;

        var pixelHeight = size * _scale * _super;
        var start = Map(position);
        var baseline = start.Y + _font.Ascent(pixelHeight);
        var pen = start.X;

        for (var i = 0; i < text.Length; i++)
        {
            var codepoint = char.ConvertToUtf32(text, i);
            if (char.IsHighSurrogate(text[i])) i++;

            if (_font.Glyph(codepoint, pixelHeight) is { } glyph)
                DrawGlyph(glyph, (int)MathF.Round(pen) + glyph.OffsetX, (int)MathF.Round(baseline) + glyph.OffsetY, color);
            pen += _font.Advance(codepoint, pixelHeight);
        }
    }

    public Vector2 MeasureText(string text, float size = 13f) =>
        _font is null ? new Vector2((text?.Length ?? 0) * size * 0.55f, size) : _font.Measure(text ?? "", size);

    public void PushClip(Vector2 min, Vector2 max)
    {
        _clips.Push(_clip);
        var a = Map(min);
        var b = Map(max);
        _clip = (Math.Max(_clip.X0, (int)MathF.Floor(a.X)), Math.Max(_clip.Y0, (int)MathF.Floor(a.Y)),
                 Math.Min(_clip.X1, (int)MathF.Ceiling(b.X)), Math.Min(_clip.Y1, (int)MathF.Ceiling(b.Y)));
    }

    public void PopClip()
    {
        if (_clips.Count > 0) _clip = _clips.Pop();
    }

    // ---- kimenet ----

    /// <summary>A kész kép RGBA képpontjai (a szuperminta kicsinyítve), soronként, felülről lefelé.</summary>
    public byte[] ToRgba()
    {
        var output = new byte[_width * _height * 4];
        var samples = _super * _super;

        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                int r = 0, g = 0, b = 0;
                for (var sy = 0; sy < _super; sy++)
                {
                    var row = ((y * _super + sy) * _bufferWidth + x * _super) * 4;
                    for (var sx = 0; sx < _super; sx++)
                    {
                        var at = row + sx * 4;
                        r += _buffer[at];
                        g += _buffer[at + 1];
                        b += _buffer[at + 2];
                    }
                }

                var o = (y * _width + x) * 4;
                output[o] = (byte)(r / samples);
                output[o + 1] = (byte)(g / samples);
                output[o + 2] = (byte)(b / samples);
                output[o + 3] = 255;
            }
        }
        return output;
    }

    public byte[] ToPng() => PngEncoder.Encode(_width, _height, ToRgba());

    // ---- alakzatok ----

    private Vector2 Map(Vector2 world) => (world - _origin) * (_scale * _super);

    private Vector2[] MapAll(ReadOnlySpan<Vector2> points)
    {
        var result = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++) result[i] = Map(points[i]);
        return result;
    }

    private void Shape(Vector2[] points, Color stroke, Color fill, float thickness)
    {
        FillPolygon(points, fill);
        StrokePolyline(points, stroke, thickness, closed: true);
    }

    private static void AddArc(List<Vector2> points, Vector2 center, float radius, float from, float to)
    {
        var steps = Math.Clamp((int)(radius * 0.5f) + 4, 4, 24);
        for (var i = 0; i <= steps; i++)
        {
            var angle = from + (to - from) * i / steps;
            points.Add(new Vector2(center.X + radius * MathF.Cos(angle), center.Y + radius * MathF.Sin(angle)));
        }
    }

    /// <summary>
    /// Vonallánc vastag négyszögekkel (egy szakasz egy négyszög); a vastagabb vonal csatlakozásai kerekítettek, hogy ne maradjon
    /// rés a töréseknél. A legkisebb vastagság egy képpont (a kimeneten), hogy a vékony vonal se tűnjön el.
    /// </summary>
    private void StrokePolyline(Vector2[] points, Color color, float thickness, bool closed)
    {
        if (color.A == 0 || points.Length < 2) return;

        var width = Math.Max(1f, thickness * _scale) * _super;
        var half = width / 2f;
        var segments = closed ? points.Length : points.Length - 1;

        for (var i = 0; i < segments; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            var direction = b - a;
            if (direction.LengthSquared() < 1e-6f) continue;

            direction = Vector2.Normalize(direction);
            var normal = new Vector2(-direction.Y, direction.X) * half;
            FillPolygon(new[] { a + normal, b + normal, b - normal, a - normal }, color);
        }

        if (width >= 2.5f * _super)
        {
            foreach (var point in points) FillDisc(point, half, color);
        }
    }

    private void FillDisc(Vector2 center, float radius, Color color)
    {
        var steps = Math.Clamp((int)(radius * 1.2f) + 8, 8, 48);
        var polygon = new Vector2[steps];
        for (var i = 0; i < steps; i++)
        {
            var angle = 2f * MathF.PI * i / steps;
            polygon[i] = new Vector2(center.X + radius * MathF.Cos(angle), center.Y + radius * MathF.Sin(angle));
        }
        FillPolygon(polygon, color);
    }

    /// <summary>Pásztázóvonalas (páros-páratlan) kitöltés: minden képpontsor közepén metszi az éleket, és kitölti a párok közét.</summary>
    private void FillPolygon(Vector2[] points, Color color)
    {
        if (color.A == 0 || points.Length < 3) return;

        var minY = float.MaxValue;
        var maxY = float.MinValue;
        foreach (var p in points)
        {
            minY = Math.Min(minY, p.Y);
            maxY = Math.Max(maxY, p.Y);
        }

        var firstRow = Math.Max(_clip.Y0, (int)MathF.Ceiling(minY - 0.5f));
        var lastRow = Math.Min(_clip.Y1 - 1, (int)MathF.Floor(maxY - 0.5f));
        var crossings = new List<float>(8);

        for (var y = firstRow; y <= lastRow; y++)
        {
            var sampleY = y + 0.5f;
            crossings.Clear();
            for (var i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                // Az él akkor metszi a sort, ha a két vég a sor két oldalán áll (az alsó vég kizárva: nincs dupla metszés a csúcsoknál).
                if (a.Y <= sampleY == b.Y <= sampleY) continue;
                crossings.Add(a.X + (sampleY - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            crossings.Sort();

            for (var k = 0; k + 1 < crossings.Count; k += 2)
            {
                var from = Math.Max(_clip.X0, (int)MathF.Ceiling(crossings[k] - 0.5f));
                var to = Math.Min(_clip.X1 - 1, (int)MathF.Ceiling(crossings[k + 1] - 0.5f) - 1);
                for (var x = from; x <= to; x++) Blend(x, y, color, 255);
            }
        }
    }

    private void DrawGlyph(GlyphBitmap glyph, int left, int top, Color color)
    {
        for (var gy = 0; gy < glyph.Height; gy++)
        {
            var y = top + gy;
            if (y < _clip.Y0 || y >= _clip.Y1) continue;
            for (var gx = 0; gx < glyph.Width; gx++)
            {
                var x = left + gx;
                if (x < _clip.X0 || x >= _clip.X1) continue;
                var coverage = glyph.Alpha[gy * glyph.Width + gx];
                if (coverage != 0) Blend(x, y, color, coverage);
            }
        }
    }

    /// <summary>A forrásszín alfa- és lefedettség szerinti keverése az (átlátszatlan) pufferbe.</summary>
    private void Blend(int x, int y, Color color, int coverage)
    {
        var alpha = color.A * coverage / 255;
        if (alpha <= 0) return;

        var at = (y * _bufferWidth + x) * 4;
        if (alpha >= 255)
        {
            _buffer[at] = color.R;
            _buffer[at + 1] = color.G;
            _buffer[at + 2] = color.B;
            return;
        }

        var inverse = 255 - alpha;
        _buffer[at] = (byte)((color.R * alpha + _buffer[at] * inverse) / 255);
        _buffer[at + 1] = (byte)((color.G * alpha + _buffer[at + 1] * inverse) / 255);
        _buffer[at + 2] = (byte)((color.B * alpha + _buffer[at + 2] * inverse) / 255);
    }
}
