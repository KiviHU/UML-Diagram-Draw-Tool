using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using SDL2;
using UmlTool.App.Localization;
using UmlTool.App.Platform;
using UmlTool.App.Ui;

namespace UmlTool.App;

internal static unsafe class Program
{
    private static int Main(string[] args)
    {
        ParentConsole.Attach();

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

        WindowIcon.Apply(window);

        // A gyorsított megjelenítés a kívánatos; GPU nélküli környezetben (virtuális gép, xvfb, CI) szoftveres a tartalék.
        var renderer = IntPtr.Zero;
        foreach (var flags in new[]
                 {
                     SDL.SDL_RendererFlags.SDL_RENDERER_ACCELERATED | SDL.SDL_RendererFlags.SDL_RENDERER_PRESENTVSYNC,
                     SDL.SDL_RendererFlags.SDL_RENDERER_ACCELERATED,
                     SDL.SDL_RendererFlags.SDL_RENDERER_SOFTWARE,
                 })
        {
            renderer = SDL.SDL_CreateRenderer(window, -1, flags);
            if (renderer != IntPtr.Zero) break;
        }
        if (renderer == IntPtr.Zero)
        {
            Console.Error.WriteLine("SDL_CreateRenderer hiba: " + SDL.SDL_GetError());
            SDL.SDL_DestroyWindow(window);
            SDL.SDL_Quit();
            return 1;
        }

        ImGui.CreateContext();
        var io = ImGui.GetIO();
        // Dokkolás: a panelek egymáshoz és az ablakkerethez tapadnak, fülekbe rendezhetők és áthúzhatók.
        // Önálló OS-ablakok (ViewportsEnable) nincsenek bekapcsolva: az ablakok az alkalmazáson belül maradnak.
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
        // Az elrendezés (imgui.ini) a felhasználói adatmappába kerül, nem az aktuális munkamappába: így nem szemetel
        // a megnyitott fájlok mellett, és az indítás helyétől függetlenül ugyanaz az elrendezés töltődik be.
        // Az ImGui az útvonalat a környezet élettartamáig használja, ezért natív memóriába másoljuk.
        // Az önteszt (--smoke) nem ír elrendezést: a CI-n és a felhasználó gépén sem módosíthatja a mentett nézetet.
        var iniPath = IntPtr.Zero;
        io.IniFilename = null; // az ImGui alapértelmezése a munkamappa imgui.ini-je volna
        if (!args.Contains("--smoke"))
        {
            try
            {
                Directory.CreateDirectory(UserSettings.DataDirectory);
                iniPath = Marshal.StringToCoTaskMemUTF8(Path.Combine(UserSettings.DataDirectory, "imgui.ini"));
                io.IniFilename = (byte*)iniPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // az elrendezés nem menthető, de az alkalmazás fut
            }
        }
        FontSetup.Load(io);

        using var imguiRenderer = new ImGuiSdlRenderer(renderer);
        var input = new ImGuiSdlInput();

        var settings = UserSettings.Load();
        UmlTool.App.Ui.ThemeStyle.Apply(UmlTool.Rendering.Themes.ById(settings.Theme));
        foreach (var broken in Loc.Initialize(settings.Language))
            Console.Error.WriteLine("Hibás nyelvi csomag: " + broken);
        // Az előző munkamenet helyreállítási mentését még a megnyitás előtt megjegyezzük, és amíg a felhasználó nem dönt róla,
        // érintetlen marad (a megnyitás és az automatikus mentés sem írja felül).
        var recovery = new UmlTool.Persistence.RecoveryStore(UserSettings.RecoveryDirectory);
        var pendingRecovery = recovery.TryRead();
        var smoke = args.Contains("--smoke");
        if (smoke) args = args.Where(a => a != "--smoke").ToArray();

        var state = new AppState(recovery) { RecoveryHold = pendingRecovery is not null };
        if (args.Length > 0) state.OpenFromPath(args[0]); // fájl megnyitása parancssorból (pl. "Megnyitás ezzel")
        var ui = new MainUi(state, settings, pendingRecovery);
        // Első indításkor (a csomagból, parancsikon nélkül) felajánljuk a parancsikont; az önteszt nem kérdez.
        if (!smoke && Shortcuts.ShouldOffer(settings.ShortcutOffered, AppContext.BaseDirectory, Shortcuts.DefaultLocations()))
            ui.OfferShortcut();
        string? lastTitle = null;
        var smokeTest = smoke ? new SmokeTest(state) : null;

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
                if (ev.type == SDL.SDL_EventType.SDL_QUIT)
                {
                    ui.RequestQuit(); // mentetlen változtatásoknál a felület megerősítést kér
                    dirtyFrames = 2;
                }
                if (input.ProcessEvent(in ev)) dirtyFrames = 2;
                hasEvent = SDL.SDL_PollEvent(out ev) == 1;
            }
            if (!running) break;

            var now = SDL.SDL_GetPerformanceCounter();
            input.NewFrame(window, renderer, (now - last) / frequency);
            last = now;

            ImGui.NewFrame();
            ui.Draw();
            if (smokeTest is not null)
            {
                dirtyFrames = 2; // az önteszt képkockánként halad
                if (smokeTest.Step()) running = false;
            }
            if (ui.QuitRequested) running = false;
            if (ui.WindowTitle != lastTitle)
            {
                lastTitle = ui.WindowTitle;
                SDL.SDL_SetWindowTitle(window, lastTitle);
            }
            if (ui.WantsFrame) dirtyFrames = 2;
            ImGui.Render();

            var clear = UmlTool.Rendering.NotationStyle.Current.UiWindow;
            SDL.SDL_SetRenderDrawColor(renderer, clear.R, clear.G, clear.B, 255);
            SDL.SDL_RenderClear(renderer);
            imguiRenderer.Render(ImGui.GetDrawData());
            SDL.SDL_RenderPresent(renderer);

            if (dirtyFrames > 0) dirtyFrames--;
        }

        // Szándékos kilépés (tiszta munka vagy megerősített elvetés): a helyreállítási mentésre nincs szükség. Összeomláskor ez a
        // sor nem fut le, így a mentés megmarad.
        if (!state.RecoveryHold) state.DiscardRecovery(); // a még el nem döntött helyreállítást nem töröljük

        ImGui.DestroyContext(); // itt menti az ImGui az elrendezést
        if (iniPath != IntPtr.Zero) Marshal.FreeCoTaskMem(iniPath);
        SDL.SDL_DestroyRenderer(renderer);
        SDL.SDL_DestroyWindow(window);
        SDL.SDL_Quit();

        if (smokeTest is not null)
        {
            Console.WriteLine(smokeTest.Report);
            return smokeTest.Passed ? 0 : 1;
        }
        return 0;
    }
}
