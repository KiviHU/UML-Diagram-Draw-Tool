using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A diagram képpé alakítása: SVG (vektoros) és PNG (képpontos). A rajz a jelölésrajzolóké, ugyanaz a kód, amely a vásznon is
/// rajzol; a kép a diagram tartalmához igazodik (csomópontok, élek és címkék), körülötte fehér margóval, kijelölés és rács nélkül.
/// </summary>
public static class DiagramExporter
{
    /// <summary>A tartalom körüli margó világegységben (a szélső címkék is ráférnek).</summary>
    public const float Margin = 32f;

    public const float DefaultPngScale = 2f;

    private const int MaxPixelsPerSide = 8192;
    private const long SupersampleBudget = 24_000_000; // a szuperminta-puffer legfeljebb ennyi képpont

    /// <summary>A kép tartalma világkoordinátában, margóval; null, ha a diagram üres.</summary>
    public static (Vector2 Min, Vector2 Max)? Bounds(Diagram diagram, UmlModel model, INotationRenderer notation)
    {
        if (diagram.Nodes.Count == 0) return null;
        var bounds = notation.ContentBounds(diagram, model);
        if (bounds is null) return null;

        var (min, max) = bounds.Value;
        // Az élek töréspontjai és vonalai a csomópontok befoglalóján túl is nyúlhatnak.
        foreach (var edge in diagram.Edges)
        {
            var route = notation.RouteOf(edge, diagram, model) ?? EdgeGeometry.Route(edge, diagram);
            foreach (var point in route)
            {
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
        }
        return (min - new Vector2(Margin), max + new Vector2(Margin));
    }

    /// <summary>A diagram SVG-je. Üres diagramnál <see cref="InvalidOperationException"/>.</summary>
    public static string ToSvg(Diagram diagram, UmlModel model, INotationRenderer notation, FontMetrics? font, Theme? theme = null)
    {
        var (min, max) = Bounds(diagram, model, notation) ?? throw new InvalidOperationException("A diagram üres.");

        theme ??= Themes.Light;
        using var _ = NotationStyle.Use(theme);
        var surface = new SvgDrawSurface(min, max - min, font, theme.ExportBackground);
        DiagramPainter.Paint(diagram, model, notation, surface);
        return surface.ToSvg();
    }

    /// <summary>
    /// A diagram PNG-je a megadott nagyítással (képpont per világegység; alapérték 2, élesebb kép). A túl nagy kép kisebb nagyítást
    /// kap (oldalanként legfeljebb 8192 képpont), a szuperminta pedig a kép méretéhez igazodik. Üres diagramnál
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    public static byte[] ToPng(Diagram diagram, UmlModel model, INotationRenderer notation, FontMetrics? font, float scale = DefaultPngScale, Theme? theme = null)
    {
        var (min, max) = Bounds(diagram, model, notation) ?? throw new InvalidOperationException("A diagram üres.");
        var size = max - min;

        scale = Math.Max(0.1f, scale);
        scale = Math.Min(scale, MaxPixelsPerSide / Math.Max(size.X, size.Y));
        var width = Math.Max(1, (int)MathF.Ceiling(size.X * scale));
        var height = Math.Max(1, (int)MathF.Ceiling(size.Y * scale));

        var supersample = 3;
        while (supersample > 1 && (long)width * height * supersample * supersample > SupersampleBudget) supersample--;

        theme ??= Themes.Light;
        using var _ = NotationStyle.Use(theme);
        var surface = new RasterDrawSurface(width, height, min, scale, font, theme.ExportBackground, supersample);
        DiagramPainter.Paint(diagram, model, notation, surface);
        return surface.ToPng();
    }
}
