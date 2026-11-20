using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.Rendering;

namespace UmlTool.App.Ui;

/// <summary>A téma <c>Ui*</c> színeiből és a közös méretekből összeállítja az ImGui stílusát, és beállítja az aktuális diagramtémát.</summary>
public static class ThemeStyle
{
    /// <summary>Az adott témát aktívvá teszi: a diagram színeit és az ImGui keretet is. Bármikor hívható, a következő képkockán látszik.</summary>
    public static void Apply(Theme theme)
    {
        NotationStyle.Current = theme;

        var style = ImGui.GetStyle();
        if (theme.IsDark) ImGui.StyleColorsDark(); else ImGui.StyleColorsLight();

        style.WindowRounding = 6f;
        style.ChildRounding = 4f;
        style.PopupRounding = 6f;
        style.FrameRounding = 4f;
        style.GrabRounding = 4f;
        style.TabRounding = 5f;
        style.ScrollbarRounding = 6f;
        style.WindowBorderSize = 1f;
        style.FrameBorderSize = 0f;
        style.WindowPadding = new Vector2(10f, 8f);
        style.FramePadding = new Vector2(8f, 4f);
        style.ItemSpacing = new Vector2(8f, 6f);
        style.ItemInnerSpacing = new Vector2(6f, 4f);
        style.ScrollbarSize = 13f;

        var window = V(theme.UiWindow);
        var panel = V(theme.UiPanel);
        var frame = V(theme.UiFrame);
        var text = V(theme.UiText);
        var muted = V(theme.UiTextMuted);
        var border = V(theme.UiBorder);
        var accent = V(theme.UiAccent);

        var frameHover = Mix(frame, accent, 0.18f);
        var frameActive = Mix(frame, accent, 0.32f);
        var accentSoft = WithAlpha(accent, 0.35f);
        var accentHover = WithAlpha(accent, 0.55f);
        var accentStrong = WithAlpha(accent, 0.80f);

        Set(ImGuiCol.Text, text);
        Set(ImGuiCol.TextDisabled, muted);
        Set(ImGuiCol.WindowBg, window);
        Set(ImGuiCol.ChildBg, panel);
        Set(ImGuiCol.PopupBg, panel);
        Set(ImGuiCol.Border, border);
        Set(ImGuiCol.BorderShadow, new Vector4(0, 0, 0, 0));
        Set(ImGuiCol.FrameBg, frame);
        Set(ImGuiCol.FrameBgHovered, frameHover);
        Set(ImGuiCol.FrameBgActive, frameActive);
        Set(ImGuiCol.TitleBg, window);
        Set(ImGuiCol.TitleBgActive, Mix(window, accent, 0.12f));
        Set(ImGuiCol.TitleBgCollapsed, window);
        Set(ImGuiCol.MenuBarBg, panel);
        Set(ImGuiCol.ScrollbarBg, WithAlpha(window, 0.6f));
        Set(ImGuiCol.ScrollbarGrab, border);
        Set(ImGuiCol.ScrollbarGrabHovered, muted);
        Set(ImGuiCol.ScrollbarGrabActive, accent);
        Set(ImGuiCol.CheckMark, accent);
        Set(ImGuiCol.SliderGrab, accent);
        Set(ImGuiCol.SliderGrabActive, accentStrong);
        Set(ImGuiCol.Button, frame);
        Set(ImGuiCol.ButtonHovered, frameHover);
        Set(ImGuiCol.ButtonActive, frameActive);
        Set(ImGuiCol.Header, accentSoft);
        Set(ImGuiCol.HeaderHovered, accentHover);
        Set(ImGuiCol.HeaderActive, accentStrong);
        Set(ImGuiCol.Separator, border);
        Set(ImGuiCol.SeparatorHovered, accentHover);
        Set(ImGuiCol.SeparatorActive, accent);
        Set(ImGuiCol.ResizeGrip, accentSoft);
        Set(ImGuiCol.ResizeGripHovered, accentHover);
        Set(ImGuiCol.ResizeGripActive, accentStrong);
        Set(ImGuiCol.Tab, Mix(window, frame, 0.6f));
        Set(ImGuiCol.TabHovered, accentHover);
        Set(ImGuiCol.TabSelected, Mix(panel, accent, 0.22f));
        Set(ImGuiCol.TabDimmed, window);
        Set(ImGuiCol.TabDimmedSelected, Mix(panel, accent, 0.10f));
        Set(ImGuiCol.DockingPreview, accentHover);
        Set(ImGuiCol.DockingEmptyBg, window);
        Set(ImGuiCol.TableHeaderBg, frame);
        Set(ImGuiCol.TableBorderStrong, border);
        Set(ImGuiCol.TableBorderLight, WithAlpha(border, 0.6f));
        Set(ImGuiCol.TextSelectedBg, accentHover);
        Set(ImGuiCol.NavCursor, accent);
        Set(ImGuiCol.ModalWindowDimBg, new Vector4(0f, 0f, 0f, theme.IsDark ? 0.55f : 0.35f));
    }

    private static void Set(ImGuiCol color, Vector4 value) => ImGui.GetStyle().Colors[(int)color] = value;

    private static Vector4 V(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

    private static Vector4 Mix(Vector4 a, Vector4 b, float t) => Vector4.Lerp(a, b, t);

    private static Vector4 WithAlpha(Vector4 c, float alpha) => new(c.X, c.Y, c.Z, alpha);
}
