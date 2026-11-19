using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.App.Platform.FileDialogs;

namespace UmlTool.App.Ui;

/// <summary>
/// A fájlmegnyitás/-mentés/import/export belépési pontja a felületnek: natív választót nyit háttérszálon, közben
/// egy várakozó ablakot mutat, az eredményt a főszálon adja át, a legutóbbi mappát megjegyzi, és ha nincs
/// használható natív választó, az ImGui-s <see cref="PathPrompt"/>-ra esik vissza.
/// </summary>
public sealed class FileDialogCoordinator
{
    private readonly AppState _state;
    private readonly UserSettings _settings;
    private readonly FileDialogService _service;
    private readonly PathPrompt _prompt = new();
    private string _waitingTitleKey = "dialog.open.title";
    private bool _openWaitingPopup;

    public FileDialogCoordinator(AppState state, UserSettings settings, IReadOnlyList<IFileDialog>? chain = null)
    {
        _state = state;
        _settings = settings;
        _service = new FileDialogService(chain ?? FileDialogFactory.CreateDefault(), SdlWake.Push);
    }

    /// <param name="suggestedName">A javasolt fájlnév alapja (a képexportnál a diagram neve); null: a projekt vagy a modell neve.</param>
    public void Request(PromptKind kind, string titleKey, string? suggestedName = null)
    {
        if (_service.IsBusy) return;

        var context = new FileDialogContext(
            _state.FilePath, _state.Model.Name, _settings.LastDirectory, Directory.Exists, FallbackDirectory(), suggestedName);
        var request = FileDialogRequestFactory.Create(kind, Loc.T(titleKey), context, Loc.T);
        _waitingTitleKey = titleKey;
        if (_service.Begin(request)) _openWaitingPopup = true;
    }

    /// <summary>Képkockánként egyszer hívandó; csak a választás/megerősítés képkockájában ad vissza eredményt.</summary>
    public PromptResult? Draw()
    {
        PromptResult? result = null;
        if (_service.Poll() is { } completion)
        {
            switch (completion.Result.Status)
            {
                case FileDialogStatus.Selected when completion.Result.Path is { } path:
                    result = Remember(new PromptResult(completion.Request.Kind, path));
                    break;
                case FileDialogStatus.Unavailable:
                    _prompt.Open(completion.Request.Kind, _waitingTitleKey, FileDialogRequestFactory.FallbackPromptPath(completion.Request));
                    break;
                // Cancelled: nem történik semmi.
            }
        }

        DrawWaitingPopup();

        if (_prompt.Draw() is { } typed) result = Remember(typed);
        return result;
    }

    private void DrawWaitingPopup()
    {
        var id = Loc.Id("dialog.native.title", "native_dialog_wait");
        if (_openWaitingPopup)
        {
            ImGui.OpenPopup(id);
            _openWaitingPopup = false;
        }

        var open = true;
        if (!ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize)) return;
        if (!_service.IsBusy)
        {
            ImGui.CloseCurrentPopup();
        }
        else
        {
            Txt.Text(Loc.T("dialog.native.waiting", Loc.T(_waitingTitleKey)));
            Txt.Disabled(Loc.T("dialog.native.hint"));
            if (ImGui.Button(Loc.Id("dialog.cancel", "native_wait_cancel")))
            {
                _service.Cancel();
                ImGui.CloseCurrentPopup();
            }
        }
        ImGui.EndPopup();
    }

    /// <summary>A kiválasztott fájl mappáját elmenti a beállításokba, hogy a következő párbeszéd onnan nyíljon.</summary>
    private PromptResult Remember(PromptResult result)
    {
        if (FileDialogRequestFactory.DirectoryOf(result.Path) is { } directory && directory != _settings.LastDirectory)
        {
            _settings.LastDirectory = directory;
            _settings.Save();
        }
        return result;
    }

    private static string FallbackDirectory()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.UserProfile })
        {
            var path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) return path;
        }
        return Directory.GetCurrentDirectory();
    }
}
