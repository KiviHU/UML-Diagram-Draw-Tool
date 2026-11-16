using System.Numerics;
using ImGuiNET;
using SDL2;
using UmlTool.App.Platform;

namespace UmlTool.App;

internal static unsafe class Program
{
    private static int Main(string[] args)
    {
        // Linuxon a Wayland-hibák ellen: UMLTOOL_VIDEODRIVER=x11 kényszeríti az X11-et.
        var videoDriver = Environment.GetEnvironmentVariable("UMLTOOL_VIDEODRIVER");
        if (!string.IsNullOrEmpty(videoDriver))
            SDL.SDL_SetHint("SDL_VIDEODRIVER", videoDriver);

        SDL.SDL_SetHint(SDL.SDL_HINT_WINDOWS_DISABLE_THREAD_NAMING, "1");
        SDL.SDL_SetHint(SDL.SDL_HINT_RENDER_SCALE_QUALITY, "1");

        if (SDL.SDL_Init(SDL.SDL_INIT_VIDEO | SDL.SDL_INIT_EVENTS) != 0)
        {
            Console.Error.WriteLine("SDL_Init hiba: " + SDL.SDL_GetError());
            return 1;
        }

        var window = SDL.SDL_CreateWindow(
            "UML Diagram Draw Tool",
            SDL.SDL_WINDOWPOS_CENTERED, SDL.SDL_WINDOWPOS_CENTERED, 1280, 800,
            SDL.SDL_WindowFlags.SDL_WINDOW_RESIZABLE |
            SDL.SDL_WindowFlags.SDL_WINDOW_ALLOW_HIGHDPI |
            SDL.SDL_WindowFlags.SDL_WINDOW_SHOWN);
        if (window == IntPtr.Zero)
        {
            Console.Error.WriteLine("SDL_CreateWindow hiba: " + SDL.SDL_GetError());
            SDL.SDL_Quit();
            return 1;
        }

        var renderer = SDL.SDL_CreateRenderer(
            window, -1,
            SDL.SDL_RendererFlags.SDL_RENDERER_ACCELERATED |
            SDL.SDL_RendererFlags.SDL_RENDERER_PRESENTVSYNC);
        if (renderer == IntPtr.Zero)
        {
            Console.Error.WriteLine("SDL_CreateRenderer hiba: " + SDL.SDL_GetError());
            SDL.SDL_DestroyWindow(window);
            SDL.SDL_Quit();
            return 1;
        }

        ImGui.CreateContext();
        var io = ImGui.GetIO();
        // A dokkolás (ImGuiConfigFlags.DockingEnable) a hivatalos ImGui.NET csomagban nincs benne;
        // az A szál a 2. napon dönt: docking-ág csomag vagy saját panelelrendezés.
        io.NativePtr->IniFilename = (byte*)System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi("imgui.ini");
        FontSetup.Load(io, window, renderer);
        ImGui.StyleColorsLight();

        using var imguiRenderer = new ImGuiSdlRenderer(renderer);
        var input = new ImGuiSdlInput();

        var running = true;
        var frequency = (double)SDL.SDL_GetPerformanceFrequency();
        var last = SDL.SDL_GetPerformanceCounter();
        var dirtyFrames = 2; // az első két képkockát mindig kirajzoljuk

        while (running)
        {
            // Tétlenül nem pörgetjük a CPU-t: ha nincs esemény vagy animáció, várunk.
            // Az ImGui kurzorvillogása miatt legfeljebb 500 ms-ig.
            var hasEvent = dirtyFrames > 0
                ? SDL.SDL_PollEvent(out var ev) == 1
                : SDL.SDL_WaitEventTimeout(out ev, 500) == 1;

            while (hasEvent)
            {
                if (ev.type == SDL.SDL_EventType.SDL_QUIT) running = false;
                if (input.ProcessEvent(in ev)) dirtyFrames = 2;
                hasEvent = SDL.SDL_PollEvent(out ev) == 1;
            }
            if (!running) break;

            var now = SDL.SDL_GetPerformanceCounter();
            input.NewFrame(window, renderer, (now - last) / frequency);
            last = now;

            ImGui.NewFrame();
            DrawPlaceholderUi();
            ImGui.Render();

            SDL.SDL_SetRenderDrawColor(renderer, 236, 236, 236, 255);
            SDL.SDL_RenderClear(renderer);
            imguiRenderer.Render(ImGui.GetDrawData());
            SDL.SDL_RenderPresent(renderer);

            if (dirtyFrames > 0) dirtyFrames--;
        }

        ImGui.DestroyContext();
        SDL.SDL_DestroyRenderer(renderer);
        SDL.SDL_DestroyWindow(window);
        SDL.SDL_Quit();
        return 0;
    }

    /// <summary>
    /// 1. napi ideiglenes felület: üres panelek és a magyar ékezetek ellenőrzése.
    /// Az A szál 2. napon váltja le a dokkolt panelekkel.
    /// </summary>
    private static void DrawPlaceholderUi()
    {
        if (ImGui.BeginMainMenuBar())
        {
            if (ImGui.BeginMenu("Fájl")) { ImGui.MenuItem("Új"); ImGui.MenuItem("Megnyitás…"); ImGui.EndMenu(); }
            if (ImGui.BeginMenu("Szerkesztés")) { ImGui.MenuItem("Visszavonás"); ImGui.MenuItem("Újra"); ImGui.EndMenu(); }
            ImGui.EndMainMenuBar();
        }

        ImGui.Begin("Modellböngésző");
        ImGui.Text("Üres modell");
        ImGui.End();

        ImGui.Begin("Tulajdonságok");
        ImGui.Text("Nincs kijelölt elem");
        ImGui.Separator();
        ImGui.TextWrapped("Ékezettesztelés: árvíztűrő tükörfúrógép, ÁRVÍZTŰRŐ TÜKÖRFÚRÓGÉP (ő, ű, Ő, Ű)");
        ImGui.End();

        ImGui.Begin("Vászon");
        ImGui.Text("Itt lesz a diagram.");
        ImGui.End();
    }
}
