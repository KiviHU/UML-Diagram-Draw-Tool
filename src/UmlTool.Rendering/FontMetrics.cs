using System.Numerics;
using System.Runtime.InteropServices;
using StbTrueTypeSharp;

namespace UmlTool.Rendering;

/// <summary>Egy betűkép (glyph) alfa-bitképe a vonalzóponthoz (alapvonal) viszonyított eltolással.</summary>
public sealed record GlyphBitmap(int Width, int Height, int OffsetX, int OffsetY, byte[] Alpha);

/// <summary>
/// A mellékelt TrueType betű (Noto Sans) mérőszámai és betűképei tiszta C#-ban (StbTrueTypeSharp), natív függőség nélkül. A méret
/// ugyanúgy "képpontmagasság" (a betű emelkedése és süllyedése együtt), mint az ImGui-nál, ezért a kép- és SVG-export szövegei
/// ugyanakkorák és ugyanolyan szélesek, mint a képernyőn. Szálbiztos használatra nem készült (a gyorsítótár közös).
/// </summary>
public sealed unsafe class FontMetrics : IDisposable
{
    private readonly GCHandle _pin;
    private readonly StbTrueType.stbtt_fontinfo _info = new();
    private readonly Dictionary<(int Codepoint, int SizeKey), GlyphBitmap> _glyphs = new();
    private readonly int _ascent;
    private readonly int _descent;
    private readonly float _unitsPerEm;

    public FontMetrics(byte[] fontData)
    {
        ArgumentNullException.ThrowIfNull(fontData);
        _pin = GCHandle.Alloc(fontData, GCHandleType.Pinned);
        var pointer = (byte*)_pin.AddrOfPinnedObject();
        if (StbTrueType.stbtt_InitFont(_info, pointer, 0) == 0)
        {
            _pin.Free();
            throw new InvalidDataException("A betűfájl nem érvényes TrueType betű.");
        }

        int ascent, descent, gap;
        StbTrueType.stbtt_GetFontVMetrics(_info, &ascent, &descent, &gap);
        _ascent = ascent;
        _descent = descent;
        _unitsPerEm = 1f / StbTrueType.stbtt_ScaleForMappingEmToPixels(_info, 1f);
    }

    /// <summary>Betöltés fájlból; null, ha a fájl nem olvasható vagy nem betű.</summary>
    public static FontMetrics? TryLoad(string path)
    {
        try
        {
            return File.Exists(path) ? new FontMetrics(File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private float ScaleFor(float pixelHeight) => StbTrueType.stbtt_ScaleForPixelHeight(_info, pixelHeight);

    /// <summary>Az alapvonal távolsága a sor tetejétől a megadott magasságnál.</summary>
    public float Ascent(float pixelHeight) => _ascent * ScaleFor(pixelHeight);

    /// <summary>
    /// Az "em" méret a megadott képpontmagassághoz (az SVG font-size ezt várja): az emelkedés és süllyedés összege az em
    /// töredéke, így a magasságból az em visszaszámolható.
    /// </summary>
    public float EmSize(float pixelHeight) => pixelHeight / ((_ascent - _descent) / _unitsPerEm);

    public float Advance(int codepoint, float pixelHeight)
    {
        int advance, bearing;
        StbTrueType.stbtt_GetCodepointHMetrics(_info, codepoint, &advance, &bearing);
        return advance * ScaleFor(pixelHeight);
    }

    /// <summary>A szöveg mérete: a szélesség a betűk előrehaladásának összege, a magasság a megadott képpontmagasság (soronként).</summary>
    public Vector2 Measure(string text, float pixelHeight)
    {
        if (string.IsNullOrEmpty(text)) return new Vector2(0, pixelHeight);

        var scale = ScaleFor(pixelHeight);
        var width = 0f;
        for (var i = 0; i < text.Length; i++)
        {
            var codepoint = char.ConvertToUtf32(text, i);
            if (char.IsHighSurrogate(text[i])) i++;
            width += AdvanceUnits(codepoint) * scale;
        }
        return new Vector2(width, pixelHeight);
    }

    private int AdvanceUnits(int codepoint)
    {
        int advance, bearing;
        StbTrueType.stbtt_GetCodepointHMetrics(_info, codepoint, &advance, &bearing);
        return advance;
    }

    /// <summary>A betű alfa-bitképe a megadott képpontmagasságnál; üres (szóköz) betűnél null. Gyorsítótárazott.</summary>
    public GlyphBitmap? Glyph(int codepoint, float pixelHeight)
    {
        var key = (codepoint, (int)MathF.Round(pixelHeight * 16f));
        if (_glyphs.TryGetValue(key, out var cached)) return cached.Width == 0 ? null : cached;

        var scale = ScaleFor(pixelHeight);
        int width, height, offsetX, offsetY;
        var bitmap = StbTrueType.stbtt_GetCodepointBitmap(_info, scale, scale, codepoint, &width, &height, &offsetX, &offsetY);

        GlyphBitmap glyph;
        if (bitmap == null || width <= 0 || height <= 0)
        {
            glyph = new GlyphBitmap(0, 0, 0, 0, Array.Empty<byte>());
        }
        else
        {
            var alpha = new byte[width * height];
            Marshal.Copy((IntPtr)bitmap, alpha, 0, alpha.Length);
            glyph = new GlyphBitmap(width, height, offsetX, offsetY, alpha);
            StbTrueType.stbtt_FreeBitmap(bitmap, null);
        }

        _glyphs[key] = glyph;
        return glyph.Width == 0 ? null : glyph;
    }

    public void Dispose()
    {
        if (_pin.IsAllocated) _pin.Free();
    }
}
