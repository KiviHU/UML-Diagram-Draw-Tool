using Hexa.NET.ImGui;
using SDL2;

namespace UmlTool.App.Platform;

/// <summary>
/// Dear ImGui backend az SDL_Renderer fölött (SDL_RenderGeometryRaw, SDL 2.0.18+).
/// Az ImGui hivatalos imgui_impl_sdlrenderer2 backendjének C# portja, a 1.92-es textúramodellel
/// (RendererHasTextures): az ImGui maga kéri a textúrák létrehozását, frissítését és törlését,
/// így a betűatlasz igény szerint bővül (az ő és ű is ezen át kerül be), és nincs előre megadott karaktertartomány.
/// </summary>
public sealed unsafe class ImGuiSdlRenderer : IDisposable
{
    private readonly IntPtr _renderer;
    private readonly HashSet<IntPtr> _textures = new();

    public ImGuiSdlRenderer(IntPtr renderer)
    {
        _renderer = renderer;
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures;
    }

    public void Render(ImDrawDataPtr drawData)
    {
        var fbWidth = (int)(drawData.DisplaySize.X * drawData.FramebufferScale.X);
        var fbHeight = (int)(drawData.DisplaySize.Y * drawData.FramebufferScale.Y);
        if (fbWidth <= 0 || fbHeight <= 0) return;

        // A textúrákat minden rajzolás előtt szinkronizáljuk (létrehozás, részleges frissítés, törlés).
        UpdateTextures(drawData);

        var clipOff = drawData.DisplayPos;
        var clipScale = drawData.FramebufferScale;

        SDL.SDL_RenderGetClipRect(_renderer, out var oldClip);
        var wasClipping = SDL.SDL_RenderIsClipEnabled(_renderer) == SDL.SDL_bool.SDL_TRUE;

        for (var n = 0; n < drawData.CmdListsCount; n++)
        {
            var cmdList = drawData.CmdLists[n];
            var vtxBuffer = cmdList.VtxBuffer.Data;
            var idxBuffer = cmdList.IdxBuffer.Data;

            for (var i = 0; i < cmdList.CmdBuffer.Size; i++)
            {
                var cmd = cmdList.CmdBuffer[i];
                if (cmd.UserCallback != null) continue;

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

                // A VtxOffset-et a mutató eltolásával vesszük figyelembe (RendererHasVtxOffset be van kapcsolva).
                var vertices = vtxBuffer + cmd.VtxOffset;
                var texture = (IntPtr)(nint)cmd.GetTexID().Handle;

                SdlNative.SDL_RenderGeometryRaw(
                    _renderer, texture,
                    (float*)&vertices->Pos, sizeof(ImDrawVert),
                    (int*)&vertices->Col, sizeof(ImDrawVert),
                    (float*)&vertices->Uv, sizeof(ImDrawVert),
                    cmdList.VtxBuffer.Size - (int)cmd.VtxOffset,
                    idxBuffer + cmd.IdxOffset, (int)cmd.ElemCount, sizeof(ushort));
            }
        }

        // Ha nem volt aktív vágás, a teljes képkockát engedjük át (ugyanaz, mint a kikapcsolt vágás).
        var restore = wasClipping
            ? oldClip
            : new SDL.SDL_Rect { x = 0, y = 0, w = fbWidth, h = fbHeight };
        SDL.SDL_RenderSetClipRect(_renderer, ref restore);
    }

    private void UpdateTextures(ImDrawDataPtr drawData)
    {
        var textures = drawData.Textures;
        for (var i = 0; i < textures.Size; i++)
        {
            var tex = textures.Data[i];
            if (tex.Status != ImTextureStatus.Ok) UpdateTexture(tex);
        }
    }

    private void UpdateTexture(ImTextureDataPtr tex)
    {
        switch (tex.Status)
        {
            case ImTextureStatus.WantCreate:
            {
                // Az ImGui RGBA bájtsorrendje little-endian gépen ABGR8888.
                var texture = SDL.SDL_CreateTexture(
                    _renderer, SDL.SDL_PIXELFORMAT_ABGR8888,
                    (int)SDL.SDL_TextureAccess.SDL_TEXTUREACCESS_STATIC, tex.Width, tex.Height);
                if (texture == IntPtr.Zero)
                    throw new InvalidOperationException("SDL_CreateTexture hiba: " + SDL.SDL_GetError());

                SDL.SDL_UpdateTexture(texture, IntPtr.Zero, (IntPtr)tex.GetPixels(), tex.GetPitch());
                SDL.SDL_SetTextureBlendMode(texture, SDL.SDL_BlendMode.SDL_BLENDMODE_BLEND);
                SDL.SDL_SetTextureScaleMode(texture, SDL.SDL_ScaleMode.SDL_ScaleModeLinear);

                _textures.Add(texture);
                tex.SetTexID(new ImTextureID((ulong)(nint)texture));
                tex.SetStatus(ImTextureStatus.Ok);
                break;
            }

            case ImTextureStatus.WantUpdates:
            {
                var texture = (IntPtr)(nint)tex.GetTexID().Handle;
                for (var i = 0; i < tex.Updates.Size; i++)
                {
                    var r = tex.Updates.Data[i];
                    var rect = new SDL.SDL_Rect { x = r.X, y = r.Y, w = r.W, h = r.H };
                    SDL.SDL_UpdateTexture(texture, ref rect, (IntPtr)tex.GetPixelsAt(r.X, r.Y), tex.GetPitch());
                }
                tex.SetStatus(ImTextureStatus.Ok);
                break;
            }

            case ImTextureStatus.WantDestroy:
            {
                DestroyTexture((IntPtr)(nint)tex.GetTexID().Handle);
                tex.SetTexID(new ImTextureID(0));
                tex.SetStatus(ImTextureStatus.Destroyed);
                break;
            }
        }
    }

    private void DestroyTexture(IntPtr texture)
    {
        if (texture == IntPtr.Zero || !_textures.Remove(texture)) return;
        SDL.SDL_DestroyTexture(texture);
    }

    public void Dispose()
    {
        foreach (var texture in _textures) SDL.SDL_DestroyTexture(texture);
        _textures.Clear();
    }
}
