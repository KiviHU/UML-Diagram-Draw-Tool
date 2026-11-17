using UmlTool.App.Platform.FileDialogs;
using UmlTool.App.Platform.FileDialogs.DBus;
using UmlTool.App.Ui;
using Xunit;

namespace UmlTool.Tests;

public class FileDialogTests
{
    private static string T(string key) => key;

    private static FileDialogContext Context(
        string? current = null, string? model = null, string? last = null, params string[] existing) =>
        new(current, model, last, existing.Contains, "/home/user/Documents");

    // ---- szűrők ----

    [Fact]
    public void Filters_PerOperation()
    {
        var open = FileDialogRequestFactory.FiltersFor(PromptKind.Open, T);
        Assert.Equal(["*.umlproj"], open[0].Patterns);
        Assert.Equal("*", open[^1].Patterns[0]);

        var save = FileDialogRequestFactory.FiltersFor(PromptKind.Save, T);
        Assert.Single(save);
        Assert.Equal(["*.umlproj"], save[0].Patterns);

        var import = FileDialogRequestFactory.FiltersFor(PromptKind.ImportXmi, T);
        Assert.Equal(["*.xmi", "*.uml"], import[0].Patterns);

        var export = FileDialogRequestFactory.FiltersFor(PromptKind.ExportXmi, T);
        Assert.Single(export);
        Assert.Equal(["*.xmi"], export[0].Patterns);
    }

    // ---- alapértelmezett név ----

    [Fact]
    public void DefaultName_Save_PrefersProjectFileThenModelName()
    {
        Assert.Equal("rajz.umlproj", FileDialogRequestFactory.DefaultFileName(PromptKind.Save, Context("/p/rajz.umlproj", "Modell")));
        Assert.Equal("Modell.umlproj", FileDialogRequestFactory.DefaultFileName(PromptKind.Save, Context(null, "Modell")));
        Assert.Equal("project.umlproj", FileDialogRequestFactory.DefaultFileName(PromptKind.Save, Context(null, "  ")));
    }

    [Fact]
    public void DefaultName_Export_UsesXmiExtension()
    {
        Assert.Equal("rajz.xmi", FileDialogRequestFactory.DefaultFileName(PromptKind.ExportXmi, Context("/p/rajz.umlproj", "M")));
        Assert.Equal("M.xmi", FileDialogRequestFactory.DefaultFileName(PromptKind.ExportXmi, Context(null, "M")));
        Assert.Equal("model.xmi", FileDialogRequestFactory.DefaultFileName(PromptKind.ExportXmi, Context(null, null)));
    }

    [Fact]
    public void DefaultName_OpenAndImport_AreNull()
    {
        Assert.Null(FileDialogRequestFactory.DefaultFileName(PromptKind.Open, Context("/p/a.umlproj", "M")));
        Assert.Null(FileDialogRequestFactory.DefaultFileName(PromptKind.ImportXmi, Context("/p/a.umlproj", "M")));
    }

    [Fact]
    public void SafeBaseName_ReplacesInvalidCharacters()
    {
        Assert.Equal("a_b_c", FileDialogRequestFactory.SafeBaseName("a/b:c", "x"));
        Assert.Equal("x", FileDialogRequestFactory.SafeBaseName("...", "x"));
    }

    // ---- kezdőmappa ----

    // A GetFullPath miatt a mappákat platformfüggetlenül, teljes útvonalként képezzük.
    private static readonly string Proj = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "umltool-proj"));
    private static readonly string Last = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "umltool-last"));
    private static readonly string Gone = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "umltool-gone"));

    [Fact]
    public void InitialDirectory_Save_PrefersCurrentProjectDirectory()
    {
        var context = Context(Path.Combine(Proj, "a.umlproj"), null, Last, Proj, Last);
        Assert.Equal(Proj, FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.Save, context));
        Assert.Equal(Proj, FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.ExportXmi, context));
    }

    [Fact]
    public void InitialDirectory_Open_PrefersLastDirectory()
    {
        var context = Context(Path.Combine(Proj, "a.umlproj"), null, Last, Proj, Last);
        Assert.Equal(Last, FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.Open, context));
        Assert.Equal(Last, FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.ImportXmi, context));
    }

    [Fact]
    public void InitialDirectory_SkipsMissingDirectories_AndFallsBack()
    {
        Assert.Equal(Proj, FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.Open, Context(Path.Combine(Proj, "a.umlproj"), null, Gone, Proj)));
        Assert.Equal("/home/user/Documents", FileDialogRequestFactory.ResolveInitialDirectory(PromptKind.Open, Context(null, null, Gone)));
    }

    // ---- kiterjesztés, mappa, tartalék útvonal ----

    [Theory]
    [InlineData(PromptKind.Save, "/a/b", "/a/b.umlproj")]
    [InlineData(PromptKind.Save, "/a/b.umlproj", "/a/b.umlproj")]
    [InlineData(PromptKind.ExportXmi, "/a/b", "/a/b.xmi")]
    [InlineData(PromptKind.ExportXmi, "/a/b.uml", "/a/b.uml")]
    [InlineData(PromptKind.Open, "/a/b", "/a/b")]
    [InlineData(PromptKind.ImportXmi, "/a/b", "/a/b")]
    public void EnsureExtension_OnlyForSaves(PromptKind kind, string path, string expected) =>
        Assert.Equal(expected, FileDialogRequestFactory.EnsureExtension(kind, path));

    [Fact]
    public void DirectoryOf_ReturnsFullDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "x", "a.umlproj");
        Assert.Equal(Path.GetDirectoryName(path), FileDialogRequestFactory.DirectoryOf(path));
        Assert.Null(FileDialogRequestFactory.DirectoryOf(""));
        Assert.Null(FileDialogRequestFactory.DirectoryOf(null));
    }

    [Fact]
    public void FallbackPromptPath_CombinesDirectoryAndDefaultName()
    {
        var save = FileDialogRequestFactory.Create(PromptKind.Save, "t", Context(null, "M", null), T);
        Assert.Equal(Path.Combine("/home/user/Documents", "M.umlproj"), FileDialogRequestFactory.FallbackPromptPath(save));
        var open = FileDialogRequestFactory.Create(PromptKind.Open, "t", Context(null, "M", null), T);
        Assert.Equal("/home/user/Documents" + Path.DirectorySeparatorChar, FileDialogRequestFactory.FallbackPromptPath(open));
    }

    // ---- kdialog / zenity parancssor ----

    private static FileDialogRequest SaveRequest() => new(
        PromptKind.Save, "Mentés", "/home/u/Dok", "rajz.umlproj",
        [new FileFilter("UML-projekt (*.umlproj)", ["*.umlproj"])]);

    private static FileDialogRequest OpenRequest() => new(
        PromptKind.ImportXmi, "Import", "/home/u/Dok", null,
        [new FileFilter("XMI", ["*.xmi", "*.uml"]), new FileFilter("Minden", ["*"])]);

    [Fact]
    public void KDialog_Save_CommandLine()
    {
        var args = ExternalToolCommands.KDialogArguments(SaveRequest());
        Assert.Equal(
            ["--title", "Mentés", "--getsavefilename", Path.Combine("/home/u/Dok", "rajz.umlproj"), "*.umlproj *.UMLPROJ|UML-projekt (*.umlproj)"],
            args);
    }

    [Fact]
    public void KDialog_Open_UsesDirectoryAndMultipleFilters()
    {
        var args = ExternalToolCommands.KDialogArguments(OpenRequest());
        Assert.Equal("--getopenfilename", args[2]);
        Assert.Equal("/home/u/Dok" + Path.DirectorySeparatorChar, args[3]);
        Assert.Equal("*.xmi *.XMI *.uml *.UML|XMI\n*|Minden", args[4]);
    }

    [Fact]
    public void Zenity_Save_CommandLine()
    {
        var args = ExternalToolCommands.ZenityArguments(SaveRequest());
        Assert.Equal(
            [
                "--file-selection", "--save", "--confirm-overwrite", "--title=Mentés",
                "--filename=" + Path.Combine("/home/u/Dok", "rajz.umlproj"),
                "--file-filter=UML-projekt (*.umlproj) | *.umlproj *.UMLPROJ",
            ],
            args);
    }

    [Fact]
    public void Zenity_Open_HasNoSaveFlags()
    {
        var args = ExternalToolCommands.ZenityArguments(OpenRequest());
        Assert.DoesNotContain("--save", args);
        Assert.Equal("--file-selection", args[0]);
        Assert.Contains("--file-filter=Minden | *", args);
    }

    [Fact]
    public void Filter_LabelPipeIsSanitised()
    {
        var request = new FileDialogRequest(PromptKind.Open, "t", null, null, [new FileFilter("A|B", ["*.x"])]);
        Assert.Equal("*.x *.X|A/B", ExternalToolCommands.KDialogArguments(request)[4]);
        Assert.Contains("--file-filter=A/B | *.x *.X", ExternalToolCommands.ZenityArguments(request));
    }

    [Theory]
    [InlineData(0, "/tmp/a.umlproj\n", "", FileDialogStatus.Selected, "/tmp/a.umlproj")]
    [InlineData(0, "/tmp/a b.umlproj\r\n", "", FileDialogStatus.Selected, "/tmp/a b.umlproj")]
    [InlineData(0, "", "", FileDialogStatus.Cancelled, null)]
    [InlineData(1, "", "", FileDialogStatus.Cancelled, null)]
    [InlineData(1, "", "Gtk-WARNING **: Locale not supported by C library", FileDialogStatus.Cancelled, null)]
    [InlineData(1, "", "Gtk-WARNING **: cannot open display: ", FileDialogStatus.Unavailable, null)]
    [InlineData(127, "", "", FileDialogStatus.Unavailable, null)]
    [InlineData(-1, "", "", FileDialogStatus.Unavailable, null)]
    public void Interpret_ExitCodes(int exit, string stdout, string stderr, FileDialogStatus status, string? path)
    {
        var result = ExternalToolCommands.Interpret(new ProcessOutput(exit, stdout, stderr));
        Assert.Equal(status, result.Status);
        Assert.Equal(path, result.Path);
    }

    private sealed class FakeRunner(params ProcessOutput[] outputs) : IProcessRunner
    {
        public string? File { get; private set; }
        public IReadOnlyList<string>? Args { get; private set; }
        public List<IReadOnlyDictionary<string, string>?> Environments { get; } = [];

        public ProcessOutput Run(
            string fileName, IReadOnlyList<string> arguments, CancellationToken cancellation,
            IReadOnlyDictionary<string, string>? environment = null)
        {
            File = fileName;
            Args = arguments;
            Environments.Add(environment);
            return outputs[Math.Min(Environments.Count, outputs.Length) - 1];
        }
    }

    [Fact]
    public void ProcessDialog_RetriesWithUtf8Locale_WhenNonAsciiArgumentsAreRejected()
    {
        var runner = new FakeRunner(new ProcessOutput(255, "", "This option is not available"), new ProcessOutput(0, "/tmp/x.umlproj\n", ""));
        var dialog = ProcessFileDialog.Zenity(runner, name => "/usr/bin/" + name);
        var result = dialog.Show(SaveRequest(), CancellationToken.None); // a cím ékezetes: "Mentés"

        Assert.Equal(FileDialogResult.Selected("/tmp/x.umlproj"), result);
        Assert.Equal(2, runner.Environments.Count);
        Assert.Null(runner.Environments[0]);
        Assert.Equal("C.UTF-8", runner.Environments[1]!["LC_ALL"]);
    }

    [Fact]
    public void ProcessDialog_NoRetryForAsciiArguments()
    {
        var runner = new FakeRunner(new ProcessOutput(255, "", ""));
        var request = new FileDialogRequest(PromptKind.Open, "Open", "/tmp", null, [new FileFilter("All", ["*"])]);
        var result = ProcessFileDialog.Zenity(runner, name => "/usr/bin/" + name).Show(request, CancellationToken.None);

        Assert.Equal(FileDialogStatus.Unavailable, result.Status);
        Assert.Single(runner.Environments);
    }

    [Fact]
    public void ProcessDialog_RunsLocatedToolWithBuiltArguments()
    {
        var runner = new FakeRunner(new ProcessOutput(0, "/tmp/x.umlproj\n", ""));
        var dialog = ProcessFileDialog.KDialog(runner, name => "/usr/bin/" + name);
        Assert.True(dialog.IsSupported || OperatingSystem.IsWindows());
        var result = dialog.Show(SaveRequest(), CancellationToken.None);
        Assert.Equal(FileDialogResult.Selected("/tmp/x.umlproj"), result);
        Assert.Equal("/usr/bin/kdialog", runner.File);
        Assert.Equal(ExternalToolCommands.KDialogArguments(SaveRequest()), runner.Args);
    }

    [Fact]
    public void ProcessDialog_MissingTool_IsUnavailable()
    {
        var dialog = ProcessFileDialog.Zenity(new FakeRunner(default), _ => null);
        Assert.False(dialog.IsSupported);
        Assert.Equal(FileDialogStatus.Unavailable, dialog.Show(SaveRequest(), CancellationToken.None).Status);
    }

    [Fact]
    public void ToolLocator_FindsToolOnPath()
    {
        var path = string.Join(Path.PathSeparator, "/opt/a", "/usr/bin");
        var found = ToolLocator.Find("kdialog", path, p => p == Path.Combine("/usr/bin", "kdialog"));
        Assert.Equal(Path.Combine("/usr/bin", "kdialog"), found);
        Assert.Null(ToolLocator.Find("kdialog", path, _ => false));
        Assert.Null(ToolLocator.Find("kdialog", "", _ => true));
    }

    // ---- tartalék sorrend ----

    [Fact]
    public void LinuxOrder_KdeTriesKdialogBeforeZenity()
    {
        Assert.Equal(["portal", "kdialog", "zenity"], FileDialogFactory.LinuxOrder("KDE", null));
        Assert.Equal(["portal", "kdialog", "zenity"], FileDialogFactory.LinuxOrder("ubuntu:KDE", null));
        Assert.Equal(["portal", "kdialog", "zenity"], FileDialogFactory.LinuxOrder(null, "true"));
        Assert.Equal(["portal", "zenity", "kdialog"], FileDialogFactory.LinuxOrder("GNOME", null));
        Assert.Equal(["portal", "zenity", "kdialog"], FileDialogFactory.LinuxOrder(null, null));
    }

    [Fact]
    public void DefaultOrder_WindowsUsesCommonDialog()
    {
        Assert.Equal(["windows"], FileDialogFactory.DefaultOrder(_ => null, isWindows: true));
        Assert.Equal(["portal", "kdialog", "zenity"], FileDialogFactory.DefaultOrder(n => n == "XDG_CURRENT_DESKTOP" ? "KDE" : null, isWindows: false));
    }

    [Fact]
    public void Override_SelectsAndOrdersBackends_PromptDisablesAll()
    {
        var def = new[] { "portal", "kdialog", "zenity" };
        Assert.Equal(def, FileDialogFactory.ApplyOverride(def, null));
        Assert.Equal(["zenity", "portal"], FileDialogFactory.ApplyOverride(def, "Zenity, portal"));
        Assert.Empty(FileDialogFactory.ApplyOverride(def, "prompt"));
    }

    // ---- lánc ----

    private sealed class FakeDialog(string name, bool supported, Func<FileDialogResult> show) : IFileDialog
    {
        public int Calls { get; private set; }
        public string Name => name;
        public bool IsSupported => supported;

        public FileDialogResult Show(FileDialogRequest request, CancellationToken cancellation)
        {
            Calls++;
            return show();
        }
    }

    [Fact]
    public void Chain_SkipsUnsupportedAndUnavailable_UntilFirstAnswer()
    {
        var unsupported = new FakeDialog("a", false, () => FileDialogResult.Selected("/x"));
        var unavailable = new FakeDialog("b", true, () => FileDialogResult.Unavailable);
        var throwing = new FakeDialog("c", true, () => throw new InvalidOperationException("boom"));
        var works = new FakeDialog("d", true, () => FileDialogResult.Selected("/ok"));
        var never = new FakeDialog("e", true, () => FileDialogResult.Selected("/no"));

        var result = FileDialogChain.Run([unsupported, unavailable, throwing, works, never], SaveRequest(), CancellationToken.None);

        Assert.Equal(FileDialogResult.Selected("/ok"), result);
        Assert.Equal(0, unsupported.Calls);
        Assert.Equal(1, unavailable.Calls);
        Assert.Equal(1, throwing.Calls);
        Assert.Equal(0, never.Calls);
    }

    [Fact]
    public void Chain_CancelStopsTheChain()
    {
        var cancelled = new FakeDialog("a", true, () => FileDialogResult.Cancelled);
        var next = new FakeDialog("b", true, () => FileDialogResult.Selected("/x"));
        Assert.Equal(FileDialogStatus.Cancelled, FileDialogChain.Run([cancelled, next], SaveRequest(), CancellationToken.None).Status);
        Assert.Equal(0, next.Calls);
    }

    [Fact]
    public void Chain_NothingAvailable_ReportsUnavailable()
    {
        var result = FileDialogChain.Run([new FakeDialog("a", false, () => default)], SaveRequest(), CancellationToken.None);
        Assert.Equal(FileDialogStatus.Unavailable, result.Status);
        Assert.Equal(FileDialogStatus.Unavailable, FileDialogChain.Run([], SaveRequest(), CancellationToken.None).Status);
    }

    // ---- háttérszálas szolgáltatás ----

    private static FileDialogCompletion? WaitForCompletion(FileDialogService service)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (service.Poll() is { } completion) return completion;
            Thread.Sleep(5);
        }
        return null;
    }

    [Fact]
    public void Service_DeliversResultToPollingThread_AndAddsExtension()
    {
        var woken = new ManualResetEventSlim();
        var service = new FileDialogService([new FakeDialog("a", true, () => FileDialogResult.Selected("/tmp/projekt"))], woken.Set);

        Assert.True(service.Begin(SaveRequest()));
        var completion = WaitForCompletion(service);

        Assert.NotNull(completion);
        Assert.Equal(FileDialogResult.Selected("/tmp/projekt.umlproj"), completion!.Result);
        Assert.True(woken.IsSet);
        Assert.False(service.IsBusy);
        Assert.Null(service.Poll());
    }

    [Fact]
    public void Service_AllowsOnlyOneDialogAtATime_AndRunsOffThread()
    {
        var release = new ManualResetEventSlim();
        var callerThread = Environment.CurrentManagedThreadId;
        var dialogThread = -1;
        var service = new FileDialogService([new FakeDialog("a", true, () =>
        {
            dialogThread = Environment.CurrentManagedThreadId;
            release.Wait(5000);
            return FileDialogResult.Cancelled;
        })]);

        Assert.True(service.Begin(SaveRequest()));
        Assert.True(service.IsBusy);
        Assert.False(service.Begin(SaveRequest()));
        Assert.Null(service.Poll());

        release.Set();
        var completion = WaitForCompletion(service);
        Assert.Equal(FileDialogStatus.Cancelled, completion!.Result.Status);
        Assert.NotEqual(callerThread, dialogThread);
    }

    [Fact]
    public void Service_CancelDiscardsLateResult()
    {
        var release = new ManualResetEventSlim();
        var finished = new ManualResetEventSlim();
        var service = new FileDialogService(
            [new FakeDialog("a", true, () => { release.Wait(5000); return FileDialogResult.Selected("/late"); })], finished.Set);

        service.Begin(SaveRequest());
        service.Cancel();
        Assert.False(service.IsBusy);
        release.Set();
        Thread.Sleep(100);

        Assert.Null(service.Poll());
        Assert.False(finished.IsSet);
        Assert.True(service.Begin(SaveRequest())); // újra indítható
    }

    [Fact]
    public void Service_NoBackends_CompletesAsUnavailableSoUiFallsBackToPrompt()
    {
        var service = new FileDialogService([]);
        service.Begin(OpenRequest());
        Assert.Equal(FileDialogStatus.Unavailable, WaitForCompletion(service)!.Result.Status);
    }

    // ---- Windows szűrősztring ----

    [Fact]
    public void WindowsFilterString_IsNulSeparatedAndDoubleTerminated()
    {
        var filters = new[] { new FileFilter("XMI", ["*.xmi", "*.uml"]), new FileFilter("Minden", ["*"]) };
        Assert.Equal("XMI\0*.xmi;*.uml\0Minden\0*\0\0", WindowsFileDialog.BuildFilterString(filters));
        Assert.Equal("umlproj", WindowsFileDialog.DefaultExtensionWithoutDot(SaveRequest()));
        Assert.Null(WindowsFileDialog.DefaultExtensionWithoutDot(OpenRequest()));
    }

    // ---- D-Bus kódolás ----

    [Fact]
    public void DBusWriter_StringAndAlignment()
    {
        var w = new DBusWriter();
        w.Byte(7);
        w.String("abc");
        Assert.Equal(new byte[] { 7, 0, 0, 0, 3, 0, 0, 0, (byte)'a', (byte)'b', (byte)'c', 0 }, w.ToArray());
    }

    [Fact]
    public void DBus_BodyRoundTrip_DictOfVariants()
    {
        var w = new DBusWriter();
        var array = w.BeginArray(8);
        w.DictEntry("uris", "as", () =>
        {
            var strings = w.BeginArray(4);
            w.String("file:///tmp/a%20b.umlproj");
            w.EndArray(strings);
        });
        w.DictEntry("flag", "b", () => w.Boolean(true));
        w.EndArray(array);

        var values = new DBusReader(w.ToArray()).ReadBody("a{sv}");
        var entries = Assert.IsType<List<object>>(Assert.Single(values));
        Assert.Equal(2, entries.Count);
        var first = (KeyValuePair<object, object>)entries[0];
        Assert.Equal("uris", first.Key);
        Assert.Equal(["file:///tmp/a%20b.umlproj"], ((List<object>)first.Value).Cast<string>());
        Assert.Equal(true, ((KeyValuePair<object, object>)entries[1]).Value);
    }

    [Fact]
    public void DBus_MethodCallRoundTrip()
    {
        var body = new DBusWriter();
        body.String("hello");
        var bytes = DBusMessages.BuildMethodCall(5, "org.example.Dest", "/org/example", "org.example.Iface", "Method", "s", body.ToArray());

        Assert.Equal(bytes.Length, DBusMessages.TotalLength(bytes.AsSpan(0, 16)));
        var message = DBusMessages.Parse(bytes);
        Assert.Equal(DBusMessageType.MethodCall, message.Type);
        Assert.Equal(5u, message.Serial);
        Assert.Equal("/org/example", message.Path);
        Assert.Equal("org.example.Iface", message.Interface);
        Assert.Equal("Method", message.Member);
        Assert.Equal("org.example.Dest", message.Destination);
        Assert.Equal("s", message.Signature);
        Assert.Equal("hello", message.ReadBody()[0]);
    }

    [Fact]
    public void Portal_RequestBody_ParsesBackWithFiltersFolderAndName()
    {
        var request = new FileDialogRequest(
            PromptKind.Save, "Mentés", "/home/u/Dok", "rajz.umlproj",
            [new FileFilter("UML", ["*.umlproj"]), new FileFilter("Minden", ["*"])]);

        var body = PortalFileDialog.BuildBody(request, "tok123");
        var values = new DBusReader(body).ReadBody("ssa{sv}");

        Assert.Equal("", values[0]);
        Assert.Equal("Mentés", values[1]);
        var options = ((List<object>)values[2]).Cast<KeyValuePair<object, object>>().ToDictionary(p => (string)p.Key, p => p.Value);
        Assert.Equal("tok123", options["handle_token"]);
        Assert.Equal(true, options["modal"]);
        Assert.Equal("rajz.umlproj", options["current_name"]);
        var folder = ((List<object>)options["current_folder"]).Cast<byte>().ToArray();
        Assert.Equal("/home/u/Dok\0", System.Text.Encoding.UTF8.GetString(folder));

        var filters = (List<object>)options["filters"];
        Assert.Equal(2, filters.Count);
        var first = (object[])filters[0];
        Assert.Equal("UML", first[0]);
        var patterns = ((List<object>)first[1]).Cast<object[]>().Select(p => ((uint)p[0], (string)p[1])).ToList();
        Assert.Equal([(0u, "*.umlproj"), (0u, "*.UMLPROJ")], patterns);
        Assert.Equal("UML", ((object[])options["current_filter"])[0]);
    }

    [Fact]
    public void Portal_OpenBodyOmitsCurrentName()
    {
        var body = PortalFileDialog.BuildBody(OpenRequest(), "t");
        var options = ((List<object>)new DBusReader(body).ReadBody("ssa{sv}")[2]).Cast<KeyValuePair<object, object>>().Select(p => (string)p.Key).ToList();
        Assert.DoesNotContain("current_name", options);
        Assert.Contains("current_folder", options);
    }

    [Fact]
    public void Portal_RequestPath_FollowsUniqueNameConvention()
    {
        Assert.Equal("/org/freedesktop/portal/desktop/request/1_42/tok", PortalFileDialog.RequestPath(":1.42", "tok"));
    }

    private static List<object> Response(uint code, params string[] uris)
    {
        var w = new DBusWriter();
        w.UInt32(code);
        var array = w.BeginArray(8);
        if (uris.Length > 0)
            w.DictEntry("uris", "as", () =>
            {
                var strings = w.BeginArray(4);
                foreach (var uri in uris) w.String(uri);
                w.EndArray(strings);
            });
        w.EndArray(array);
        return new DBusReader(w.ToArray()).ReadBody("ua{sv}");
    }

    [Fact]
    public void Portal_Response_Interpretation()
    {
        var selected = PortalFileDialog.InterpretResponse(Response(0, "file:///tmp/a%20b.umlproj"));
        Assert.Equal(FileDialogStatus.Selected, selected.Status);
        Assert.Equal("/tmp/a b.umlproj", selected.Path);
        Assert.Equal(FileDialogStatus.Cancelled, PortalFileDialog.InterpretResponse(Response(1)).Status);
        Assert.Equal(FileDialogStatus.Unavailable, PortalFileDialog.InterpretResponse(Response(2)).Status);
        Assert.Equal(FileDialogStatus.Cancelled, PortalFileDialog.InterpretResponse(Response(0)).Status);
    }

    [Theory]
    [InlineData("unix:path=/run/user/1000/bus", "/run/user/1000/bus")]
    [InlineData("unix:guid=abc,path=/tmp/my%20bus", "/tmp/my bus")]
    [InlineData("unix:abstract=/tmp/dbus-X", "\0/tmp/dbus-X")]
    [InlineData("tcp:host=localhost;unix:path=/x", "/x")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void DBus_ParseSocketPath(string? address, string? expected) =>
        Assert.Equal(expected, DBusConnection.ParseSocketPath(address));

    [Fact]
    public void DBus_SessionBusPath_FallsBackToRuntimeDir()
    {
        Assert.Equal(Path.Combine("/run/user/1000", "bus"), DBusConnection.SessionBusPath(n => n == "XDG_RUNTIME_DIR" ? "/run/user/1000" : null));
        Assert.Null(DBusConnection.SessionBusPath(_ => null));
    }
}
