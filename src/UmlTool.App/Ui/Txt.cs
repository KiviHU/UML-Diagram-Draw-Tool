using Hexa.NET.ImGui;

namespace UmlTool.App.Ui;

/// <summary>
/// Szövegkiíró segédek. A Hexa.NET.ImGui Text/TextWrapped/BulletText hívásai printf-formátumként kezelik a szöveget,
/// így egy "%" jel (például "Nagyítás: 100%" vagy egy elem neve) elveszne vagy hibát okozna. Ezek a változatok a
/// szöveget változtatás nélkül jelenítik meg, ezért a felhasználónak látható szöveghez mindig ezeket használjuk.
/// </summary>
internal static class Txt
{
    public static void Text(string text) => ImGui.TextUnformatted(text);

    public static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    public static void Disabled(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    public static void Bullet(string text)
    {
        ImGui.Bullet();
        ImGui.SameLine();
        ImGui.TextUnformatted(text);
    }
}
