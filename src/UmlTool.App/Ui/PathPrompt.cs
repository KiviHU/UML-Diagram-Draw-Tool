using Hexa.NET.ImGui;
using UmlTool.App.Localization;

namespace UmlTool.App.Ui;

public enum PromptKind { Open, Save, ImportXmi, ExportXmi, ExportImage }

public readonly record struct PromptResult(PromptKind Kind, string Path);

/// <summary>
/// Kézi fájlútvonal-bekérő: tartalék, amely akkor jelenik meg, ha nincs használható natív fájlválasztó
/// (lásd <see cref="FileDialogCoordinator"/>).
/// </summary>
public sealed class PathPrompt
{
    private const string PopupId = "path_prompt";

    private PromptKind _kind;
    private string _titleKey = "dialog.open.title";
    private string _path = "";
    private bool _openRequested;

    public void Open(PromptKind kind, string titleKey, string initialPath)
    {
        _kind = kind;
        _titleKey = titleKey;
        _path = initialPath;
        _openRequested = true;
    }

    /// <summary>Képkockánként egyszer hívandó; az eredményt csak a megerősítés képkockájában adja vissza.</summary>
    public PromptResult? Draw()
    {
        if (_openRequested)
        {
            ImGui.OpenPopup(Loc.Id(_titleKey, PopupId));
            _openRequested = false;
        }

        PromptResult? result = null;
        var open = true;
        if (ImGui.BeginPopupModal(Loc.Id(_titleKey, PopupId), ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            Txt.Text(Loc.T("dialog.path"));
            ImGui.SetNextItemWidth(520);
            var confirmed = ImGui.InputText("###path_input", ref _path, 1024, ImGuiInputTextFlags.EnterReturnsTrue);

            if (ImGui.Button(Loc.Id("dialog.ok", "prompt_ok")) || confirmed)
            {
                if (_path.Trim().Length > 0) result = new PromptResult(_kind, _path.Trim());
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button(Loc.Id("dialog.cancel", "prompt_cancel"))) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        return result;
    }
}
