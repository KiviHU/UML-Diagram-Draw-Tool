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
    }
}
