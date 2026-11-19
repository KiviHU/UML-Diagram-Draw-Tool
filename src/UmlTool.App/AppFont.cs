using UmlTool.Rendering;

namespace UmlTool.App;

/// <summary>
/// A mellékelt betű (Assets/NotoSans-Regular.ttf) mérőszámai a képexporthoz: az exportált kép szövege ugyanazzal a betűvel és
/// ugyanazokkal a méretekkel készül, mint amit az ImGui a képernyőn használ. Betöltés az első használatkor; ha a fájl hiányzik, null
/// (az export ilyenkor szöveg nélküli PNG-t és közelítő mérésű SVG-t ad).
/// </summary>
internal static class AppFont
{
    private static readonly Lazy<FontMetrics?> Instance = new(() =>
        FontMetrics.TryLoad(Path.Combine(AppContext.BaseDirectory, "Assets", "NotoSans-Regular.ttf")));

    public static FontMetrics? Get() => Instance.Value;
}
