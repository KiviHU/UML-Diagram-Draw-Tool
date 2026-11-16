using System.Runtime.InteropServices;

namespace UmlTool.App.Platform;

/// <summary>
/// Az SDL2-CS kötés SDL_RenderGeometryRaw-ja tömböket vár, nekünk nyers mutatók kellenek.
/// Az SDL2 natív könyvtárat az SDL2-CS csomag szállítja (SDL 2.0.18+ szükséges).
/// </summary>
internal static unsafe class SdlNative
{
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SDL_RenderGeometryRaw(
        IntPtr renderer, IntPtr texture,
        float* xy, int xyStride,
        int* color, int colorStride,
        float* uv, int uvStride,
        int numVertices,
        void* indices, int numIndices, int sizeIndices);
}
