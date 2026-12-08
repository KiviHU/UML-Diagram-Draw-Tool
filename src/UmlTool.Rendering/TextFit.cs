using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>
/// Felirat a doboz méretéhez igazítva: a szöveg szavanként (a túl hosszú szó betűnként) sorokra törik, és ha így sem fér el,
/// kisebb betűvel próbáljuk. A legkisebb betűméretnél is kilógó rész levágódik.
/// </summary>
public static class TextFit
{
    public const float MinSize = 9f;
    private const float Inset = 6f;

    /// <summary>A felirat középre igazítva a megadott téglalapban.</summary>
    public static void DrawCentered(IDrawSurface s, Vector2 min, Vector2 max, string text, Color color, float size)
    {
        if (string.IsNullOrEmpty(text)) return;
        var width = Math.Max(1f, max.X - min.X - 2 * Inset);
        var height = max.Y - min.Y - 2f;

        var lines = Wrap(s, text, size, width);
        while (lines.Count * s.MeasureText(text, size).Y > height && size > MinSize)
        {
            size = Math.Max(MinSize, size - 1f);
            lines = Wrap(s, text, size, width);
        }

        var lineHeight = s.MeasureText(text, size).Y;
        var y = Math.Max(min.Y + 1f, (min.Y + max.Y - lines.Count * lineHeight) / 2f - 1f);
        s.PushClip(min, max);
        foreach (var line in lines)
        {
            s.Text(new Vector2((min.X + max.X - s.MeasureText(line, size).X) / 2f, y), line, color, size);
            y += lineHeight;
        }
        s.PopClip();
    }

    public static List<string> Wrap(IDrawSurface s, string text, float size, float width)
    {
        bool Fits(string line) => s.MeasureText(line, size).X <= width;
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var joined = current.Length == 0 ? word : current + " " + word;
            if (Fits(joined))
            {
                current = joined;
                continue;
            }
            if (current.Length > 0) lines.Add(current);

            var rest = word;
            while (rest.Length > 1 && !Fits(rest))
            {
                var take = rest.Length - 1;
                while (take > 1 && !Fits(rest[..take])) take--;
                lines.Add(rest[..take]);
                rest = rest[take..];
            }
            current = rest;
        }
        if (current.Length > 0) lines.Add(current);
        return lines;
    }
}
