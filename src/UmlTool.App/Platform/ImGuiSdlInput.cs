using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using SDL2;

namespace UmlTool.App.Platform;

/// <summary>SDL2 események átadása az ImGui-nak: egér, görgő, szöveg, billentyűk.</summary>
public sealed class ImGuiSdlInput
{
    private static readonly Dictionary<SDL.SDL_Keycode, ImGuiKey> KeyMap = new()
    {
        [SDL.SDL_Keycode.SDLK_TAB] = ImGuiKey.Tab,
        [SDL.SDL_Keycode.SDLK_LEFT] = ImGuiKey.LeftArrow,
        [SDL.SDL_Keycode.SDLK_RIGHT] = ImGuiKey.RightArrow,
        [SDL.SDL_Keycode.SDLK_UP] = ImGuiKey.UpArrow,
        [SDL.SDL_Keycode.SDLK_DOWN] = ImGuiKey.DownArrow,
        [SDL.SDL_Keycode.SDLK_HOME] = ImGuiKey.Home,
        [SDL.SDL_Keycode.SDLK_END] = ImGuiKey.End,
        [SDL.SDL_Keycode.SDLK_DELETE] = ImGuiKey.Delete,
        [SDL.SDL_Keycode.SDLK_BACKSPACE] = ImGuiKey.Backspace,
        [SDL.SDL_Keycode.SDLK_RETURN] = ImGuiKey.Enter,
        [SDL.SDL_Keycode.SDLK_ESCAPE] = ImGuiKey.Escape,
        [SDL.SDL_Keycode.SDLK_SPACE] = ImGuiKey.Space,
        [SDL.SDL_Keycode.SDLK_F2] = ImGuiKey.F2,
        [SDL.SDL_Keycode.SDLK_0] = ImGuiKey.Key0,
        [SDL.SDL_Keycode.SDLK_a] = ImGuiKey.A,
        [SDL.SDL_Keycode.SDLK_n] = ImGuiKey.N,
        [SDL.SDL_Keycode.SDLK_l] = ImGuiKey.L,
        [SDL.SDL_Keycode.SDLK_c] = ImGuiKey.C,
        [SDL.SDL_Keycode.SDLK_o] = ImGuiKey.O,
        [SDL.SDL_Keycode.SDLK_s] = ImGuiKey.S,
        [SDL.SDL_Keycode.SDLK_v] = ImGuiKey.V,
        [SDL.SDL_Keycode.SDLK_x] = ImGuiKey.X,
        [SDL.SDL_Keycode.SDLK_y] = ImGuiKey.Y,
        [SDL.SDL_Keycode.SDLK_z] = ImGuiKey.Z,
    };

    /// <summary>Igaz, ha az esemény miatt újra kell rajzolni (a főciklus ebből tudja, mikor alhat).</summary>
    public bool ProcessEvent(in SDL.SDL_Event e)
    {
        var io = ImGui.GetIO();
        switch (e.type)
        {
            case SDL.SDL_EventType.SDL_MOUSEMOTION:
                io.AddMousePosEvent(e.motion.x, e.motion.y);
                return true;

            case SDL.SDL_EventType.SDL_MOUSEWHEEL:
                io.AddMouseWheelEvent(e.wheel.x, e.wheel.y);
                return true;

            case SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN:
            case SDL.SDL_EventType.SDL_MOUSEBUTTONUP:
            {
                var button = e.button.button switch
                {
                    (byte)SDL.SDL_BUTTON_LEFT => 0,
                    (byte)SDL.SDL_BUTTON_RIGHT => 1,
                    (byte)SDL.SDL_BUTTON_MIDDLE => 2,
                    _ => -1,
                };
                if (button < 0) return false;
                io.AddMouseButtonEvent(button, e.type == SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN);
                return true;
            }

            case SDL.SDL_EventType.SDL_TEXTINPUT:
            {
                unsafe
                {
                    // A text mező NUL-terminált UTF-8 (32 bájt).
                    fixed (byte* text = e.text.text)
                    {
                        io.AddInputCharactersUTF8(Marshal.PtrToStringUTF8((IntPtr)text) ?? string.Empty);
                    }
                }
                return true;
            }

            case SDL.SDL_EventType.SDL_KEYDOWN:
            case SDL.SDL_EventType.SDL_KEYUP:
            {
                var mod = e.key.keysym.mod;
                io.AddKeyEvent(ImGuiKey.ModCtrl, (mod & SDL.SDL_Keymod.KMOD_CTRL) != 0);
                io.AddKeyEvent(ImGuiKey.ModShift, (mod & SDL.SDL_Keymod.KMOD_SHIFT) != 0);
                io.AddKeyEvent(ImGuiKey.ModAlt, (mod & SDL.SDL_Keymod.KMOD_ALT) != 0);

                if (!KeyMap.TryGetValue(e.key.keysym.sym, out var key)) return true;
                io.AddKeyEvent(key, e.type == SDL.SDL_EventType.SDL_KEYDOWN);
                return true;
            }

            case SDL.SDL_EventType.SDL_WINDOWEVENT:
                return true;
        }
        return false;
    }

    /// <summary>Képkockánként egyszer: kijelzőméret és eltelt idő.</summary>
    public void NewFrame(IntPtr window, IntPtr renderer, double deltaSeconds)
    {
        var io = ImGui.GetIO();
        SDL.SDL_GetWindowSize(window, out var w, out var h);
        SDL.SDL_GetRendererOutputSize(renderer, out var fbW, out var fbH);

        io.DisplaySize = new Vector2(w, h);
        if (w > 0 && h > 0)
            io.DisplayFramebufferScale = new Vector2((float)fbW / w, (float)fbH / h);
        io.DeltaTime = (float)Math.Max(deltaSeconds, 1.0 / 1000.0);
    }
}
