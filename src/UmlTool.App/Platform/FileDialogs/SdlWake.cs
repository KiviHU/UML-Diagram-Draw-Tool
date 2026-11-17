using SDL2;

namespace UmlTool.App.Platform.FileDialogs;

/// <summary>A főciklus felébresztése háttérszálról: az SDL_PushEvent szálbiztos, és megszakítja a várakozást.</summary>
public static class SdlWake
{
    public static void Push()
    {
        var ev = new SDL.SDL_Event { type = SDL.SDL_EventType.SDL_USEREVENT };
        SDL.SDL_PushEvent(ref ev);
    }
}
