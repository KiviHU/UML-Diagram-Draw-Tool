using ImGuiNET;
using SDL2;

namespace UmlTool.App.Platform;

/// <summary>
/// Betűtípus betöltése magyar ékezetekkel. Az alapértelmezett ImGui-betű nem tartalmazza
/// az ő és ű karaktereket (Latin Extended-A), ezért a mellékelt Noto Sans kell.
/// A fájl: Assets/NotoSans-Regular.ttf (SIL OFL 1.1). Ha hiányzik, az alapbetű marad,
/// és az ő/ű kérdőjelként jelenik meg.
/// </summary>
internal static unsafe class FontSetup
{
    private const float BaseSize = 16f;

    public static void Load(ImGuiIOPtr io, IntPtr window, IntPtr renderer)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "NotoSans-Regular.ttf");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("Figyelem: hiányzik az Assets/NotoSans-Regular.ttf, az ő/ű nem fog látszani.");
            io.Fonts.AddFontDefault();
            return;
        }

        // DPI-skála: az SDL a képpont- és az ablakméret hányadosa alapján adja.
        var scale = GetDpiScale(window, renderer);

        var builder = new ImFontGlyphRangesBuilderPtr(ImGuiNative.ImFontGlyphRangesBuilder_ImFontGlyphRangesBuilder());
        builder.AddRanges(io.Fonts.GetGlyphRangesDefault());
        // Latin Extended-A teljes tartománya (ő = U+0151, ű = U+0171 is ide tartozik).
        for (var c = 0x0100; c <= 0x017F; c++) builder.AddChar((ushort)c);
        builder.BuildRanges(out ImVector ranges);

        io.Fonts.AddFontFromFileTTF(path, BaseSize * scale, null, ranges.Data);
        io.FontGlobalScale = 1f / scale;
        builder.Destroy();
    }

    private static float GetDpiScale(IntPtr window, IntPtr renderer)
    {
        SDL.SDL_GetWindowSize(window, out var w, out _);
        SDL.SDL_GetRendererOutputSize(renderer, out var pixelWidth, out _);
        return w > 0 ? Math.Max(1f, (float)pixelWidth / w) : 1f;
    }
}
