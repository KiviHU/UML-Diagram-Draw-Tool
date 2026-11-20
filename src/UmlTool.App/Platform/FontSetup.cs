using Hexa.NET.ImGui;

namespace UmlTool.App.Platform;

/// <summary>
/// Betűtípus betöltése magyar ékezetekkel. Az alapértelmezett ImGui-betű nem tartalmazza
/// az ő és ű karaktereket (Latin Extended-A), ezért a mellékelt Noto Sans kell.
/// A fájl: Assets/NotoSans-Regular.ttf (SIL OFL 1.1). Ha hiányzik, az alapbetű marad,
/// és az ő/ű kérdőjelként jelenik meg.
/// </summary>
/// <remarks>
/// Az ImGui 1.92-től a glyphek igény szerint kerülnek az atlaszba (a backend kezeli a textúrákat), ezért nem
/// kell karaktertartományt megadni. A HiDPI élességet az ImGui a DisplayFramebufferScale alapján maga adja.
/// </remarks>
internal static class FontSetup
{
    private const float BaseSize = 16f;

    public static unsafe void Load(ImGuiIOPtr io)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "NotoSans-Regular.ttf");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("Figyelem: hiányzik az Assets/NotoSans-Regular.ttf, az ő/ű nem fog látszani.");
            io.Fonts.AddFontDefault();
            return;
        }

        io.Fonts.AddFontFromFileTTF(path, BaseSize);
        MergeIcons(io);
    }

    /// <summary>
    /// A Lucide ikonfontot az alapbetűbe olvasztja (a privát használatú Unicode-tartományban vannak a jelei), így az ikon
    /// és a szöveg egyetlen karakterláncban keverhető. Hiányzó fájlnál az ikonok üres négyzetként látszanak, de az app működik.
    /// </summary>
    private static unsafe void MergeIcons(ImGuiIOPtr io)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "lucide.ttf");
        if (!File.Exists(path))
        {
            Console.Error.WriteLine("Figyelem: hiányzik az Assets/lucide.ttf, az ikonok nem fognak látszani.");
            return;
        }

        var config = ImGui.ImFontConfig();
        config.MergeMode = true;
        config.PixelSnapH = true;
        io.Fonts.AddFontFromFileTTF(path, BaseSize * IconScale, config);
    }

    /// <summary>Az ikonok mérete az alapbetűhöz képest (a Lucide jelei kicsit kisebbek, mint a szöveg magassága).</summary>
    private const float IconScale = 1.0f;
}
