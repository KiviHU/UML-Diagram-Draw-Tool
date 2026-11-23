using System.Runtime.InteropServices;
using SDL2;

namespace UmlTool.App.Platform;

/// <summary>
/// Az ablak ikonja (tálca, címsor, Alt+Tab). A 64x64-es, nyers RGBA-bájtokból álló ikon az Assets/Icon mappában van
/// (az umltool.svg-ből generálva), így nincs szükség képdekódolóra. Waylanden az ikont az asztali fájl adja, ott ez nem hat.
/// Hiányzó vagy hibás fájlnál az ablak ikon nélkül marad, az alkalmazás fut.
/// </summary>
internal static class WindowIcon
{
    private const int Size = 64;

    public static void Apply(IntPtr window)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Icon", "umltool-64.rgba");
        try
        {
            if (!File.Exists(path)) return;
            var pixels = File.ReadAllBytes(path);
            if (pixels.Length != Size * Size * 4) return;

            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                // Bájtsorrend: R, G, B, A (little-endian gépen a maszkok ennek megfelelőek).
                var surface = SDL.SDL_CreateRGBSurfaceFrom(handle.AddrOfPinnedObject(), Size, Size, 32, Size * 4,
                    0x000000FF, 0x0000FF00, 0x00FF0000, 0xFF000000);
                if (surface == IntPtr.Zero) return;
                SDL.SDL_SetWindowIcon(window, surface); // az SDL lemásolja a pixeleket
                SDL.SDL_FreeSurface(surface);
            }
            finally
            {
                handle.Free();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // az ikon hiánya nem végzetes
        }
    }
}
