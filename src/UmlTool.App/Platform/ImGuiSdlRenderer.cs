using System.Runtime.InteropServices;
using ImGuiNET;
using SDL2;

namespace UmlTool.App.Platform;

/// <summary>
/// Dear ImGui backend az SDL_Renderer fölött (SDL_RenderGeometryRaw, SDL 2.0.18+).
/// Az ImGui hivatalos imgui_impl_sdlrenderer2 backendjének C# portja.
/// </summary>
public sealed unsafe class ImGuiSdlRenderer : IDisposable
{
    private readonly IntPtr _renderer;
    private IntPtr _fontTexture;

    public ImGuiSdlRenderer(IntPtr renderer)
    {
        _renderer = renderer;
        CreateFontTexture();
    }

    /// <summary>Újraépíti a betűtípus-atlaszt (betűtípus vagy DPI-skála változása után).</summary>
    public void CreateFontTexture()
    {
        DestroyFontTexture();

        var io = ImGui.GetIO();
        io.Fonts.GetTexDataAsRGBA32(out IntPtr pixels, out int width, out int height, out int bytesPerPixel);

        // Az ImGui RGBA bájtsorrendje little-endian gépen ABGR8888.
        _fontTexture = SDL.SDL_CreateTexture(
            _renderer, SDL.SDL_PIXELFORMAT_ABGR8888,
            (int)SDL.SDL_TextureAccess.SDL_TEXTUREACCESS_STATIC, width, height);
        if (_fontTexture == IntPtr.Zero)
            throw new InvalidOperationException("SDL_CreateTexture hiba: " + SDL.SDL_GetError());

        SDL.SDL_UpdateTexture(_fontTexture, IntPtr.Zero, pixels, width * bytesPerPixel);
        SDL.SDL_SetTextureBlendMode(_fontTexture, SDL.SDL_BlendMode.SDL_BLENDMODE_BLEND);
        SDL.SDL_SetTextureScaleMode(_fontTexture, SDL.SDL_ScaleMode.SDL_ScaleModeLinear);

        io.Fonts.SetTexID(_fontTexture);
        io.Fonts.ClearTexData();
    }

    public void Render(ImDrawDataPtr drawData)
    {
        var fbWidth = (int)(drawData.DisplaySize.X * drawData.FramebufferScale.X);
        var fbHeight = (int)(drawData.DisplaySize.Y * drawData.FramebufferScale.Y);
        if (fbWidth <= 0 || fbHeight <= 0) return;

        var clipOff = drawData.DisplayPos;
        var clipScale = drawData.FramebufferScale;

        SDL.SDL_RenderGetClipRect(_renderer, out var oldClip);
        var wasClipping = SDL.SDL_RenderIsClipEnabled(_renderer) == SDL.SDL_bool.SDL_TRUE;

        for (var n = 0; n < drawData.CmdListsCount; n++)
        {
            var cmdList = drawData.CmdLists[n];
            var vtxBuffer = (ImDrawVert*)cmdList.VtxBuffer.Data;
            var idxBuffer = (ushort*)cmdList.IdxBuffer.Data;

            for (var i = 0; i < cmdList.CmdBuffer.Size; i++)
            {
                var cmd = cmdList.CmdBuffer[i];
                if (cmd.UserCallback != IntPtr.Zero) continue;

                var minX = (cmd.ClipRect.X - clipOff.X) * clipScale.X;
                var minY = (cmd.ClipRect.Y - clipOff.Y) * clipScale.Y;
                var maxX = (cmd.ClipRect.Z - clipOff.X) * clipScale.X;
                var maxY = (cmd.ClipRect.W - clipOff.Y) * clipScale.Y;
                minX = Math.Max(minX, 0); minY = Math.Max(minY, 0);
                maxX = Math.Min(maxX, fbWidth); maxY = Math.Min(maxY, fbHeight);
                if (maxX <= minX || maxY <= minY) continue;

                var clip = new SDL.SDL_Rect
                {
                    x = (int)minX, y = (int)minY,
                    w = (int)(maxX - minX), h = (int)(maxY - minY),
                };
                SDL.SDL_RenderSetClipRect(_renderer, ref clip);

                // VtxOffset-et nem jelezzük (RendererHasVtxOffset kikapcsolva), ezért a
                // csúcspuffer indexei a parancslista elejéhez viszonyítottak.
                var vertices = vtxBuffer + cmd.VtxOffset;
                SDL.SDL_RenderGeometryRaw(
                    _renderer, cmd.TextureId,
                    (IntPtr)(&vertices->pos), sizeof(ImDrawVert),
                    (IntPtr)(&vertices->col), sizeof(ImDrawVert),
                    (IntPtr)(&vertices->uv), sizeof(ImDrawVert),
                    cmdList.VtxBuffer.Size - (int)cmd.VtxOffset,
                    (IntPtr)(idxBuffer + cmd.IdxOffset), (int)cmd.ElemCount, sizeof(ushort));
            }
        }

        // Ha nem volt aktív vágás, a teljes képkockát engedjük át (ugyanaz, mint a kikapcsolt vágás).
        var restore = wasClipping
            ? oldClip
            : new SDL.SDL_Rect { x = 0, y = 0, w = fbWidth, h = fbHeight };
        SDL.SDL_RenderSetClipRect(_renderer, ref restore);
    }

    private void DestroyFontTexture()
    {
        if (_fontTexture == IntPtr.Zero) return;
        SDL.SDL_DestroyTexture(_fontTexture);
        _fontTexture = IntPtr.Zero;
    }

    public void Dispose() => DestroyFontTexture();
}
