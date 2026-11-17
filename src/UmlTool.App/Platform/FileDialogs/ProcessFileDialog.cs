using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace UmlTool.App.Platform.FileDialogs;

public readonly record struct ProcessOutput(int ExitCode, string StdOut, string StdErr);

/// <summary>Külső folyamat futtatása; interfész mögött, hogy a kdialog/zenity logika teszthető legyen.</summary>
public interface IProcessRunner
{
    /// <summary>Elindítja a folyamatot és megvárja. Ha nem indítható, kivételt dob; megszakításkor kilövi.</summary>
    ProcessOutput Run(
        string fileName, IReadOnlyList<string> arguments, CancellationToken cancellation,
        IReadOnlyDictionary<string, string>? environment = null);
}

public sealed class SystemProcessRunner : IProcessRunner
{
    public ProcessOutput Run(
        string fileName, IReadOnlyList<string> arguments, CancellationToken cancellation,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        if (environment is not null)
            foreach (var (key, value) in environment) info.Environment[key] = value;

        using var process = Process.Start(info) ?? throw new InvalidOperationException(fileName + " nem indítható");
        process.StandardInput.Close();
        using var registration = cancellation.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* már lefutott */ }
        });

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return new ProcessOutput(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }
}

/// <summary>Futtatható fájl keresése a PATH-on; a fájlrendszer-hívás cserélhető a teszteléshez.</summary>
public static class ToolLocator
{
    public static string? Find(string tool, string? pathVariable = null, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        pathVariable ??= Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathVariable)) return null;
        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim(), tool);
            if (fileExists(candidate)) return candidate;
        }
        return null;
    }
}

/// <summary>A kdialog és zenity közös kezelése: parancssor-összeállítás, indítás, kimenet értelmezése.</summary>
public sealed class ProcessFileDialog : IFileDialog
{
    private readonly string _tool;
    private readonly Func<FileDialogRequest, IReadOnlyList<string>> _buildArguments;
    private readonly IProcessRunner _runner;
    private readonly Func<string, string?> _locate;

    public ProcessFileDialog(
        string tool,
        Func<FileDialogRequest, IReadOnlyList<string>> buildArguments,
        IProcessRunner? runner = null,
        Func<string, string?>? locate = null)
    {
        _tool = tool;
        _buildArguments = buildArguments;
        _runner = runner ?? new SystemProcessRunner();
        _locate = locate ?? (name => ToolLocator.Find(name));
    }

    public static ProcessFileDialog KDialog(IProcessRunner? runner = null, Func<string, string?>? locate = null) =>
        new("kdialog", ExternalToolCommands.KDialogArguments, runner, locate);

    public static ProcessFileDialog Zenity(IProcessRunner? runner = null, Func<string, string?>? locate = null) =>
        new("zenity", ExternalToolCommands.ZenityArguments, runner, locate);

    private const int UsageErrorExitCode = 255;
    private static readonly IReadOnlyDictionary<string, string> Utf8Environment = new Dictionary<string, string> { ["LC_ALL"] = "C.UTF-8" };

    private static bool HasNonAscii(string text) => text.Any(c => c > 127);

    public string Name => _tool;

    public bool IsSupported => !OperatingSystem.IsWindows() && _locate(_tool) is not null;

    public FileDialogResult Show(FileDialogRequest request, CancellationToken cancellation)
    {
        var executable = _locate(_tool);
        if (executable is null) return FileDialogResult.Unavailable;

        ProcessOutput output;
        try
        {
            var arguments = _buildArguments(request);
            output = _runner.Run(executable, arguments, cancellation);
            // Hiányzó/hibás területi beállításnál (pl. nem generált en_US.UTF-8) a GTK/Qt eszközök az ékezetes
            // argumentumot nem fogadják el és 255-tel lépnek ki: UTF-8-as területi beállítással egyszer újrapróbáljuk.
            if (output.ExitCode == UsageErrorExitCode && arguments.Any(HasNonAscii) && !cancellation.IsCancellationRequested)
                output = _runner.Run(executable, arguments, cancellation, Utf8Environment);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return cancellation.IsCancellationRequested ? FileDialogResult.Cancelled : FileDialogResult.Unavailable;
        }
        if (cancellation.IsCancellationRequested) return FileDialogResult.Cancelled;
        return ExternalToolCommands.Interpret(output);
    }
}

/// <summary>A kdialog és a zenity parancssorának összeállítása és a kimenet értelmezése (tiszta függvények).</summary>
public static partial class ExternalToolCommands
{
    /// <summary>A GTK/Qt mintaillesztés kis- és nagybetűre érzékeny lehet, ezért Linuxon mindkét változatot megadjuk.</summary>
    public static IEnumerable<string> ExpandCase(IEnumerable<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            yield return pattern;
            var upper = pattern.ToUpperInvariant();
            if (upper != pattern) yield return upper;
        }
    }

    private static string Clean(string label) => label.Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');

    private static string StartPath(FileDialogRequest request)
    {
        var directory = string.IsNullOrEmpty(request.InitialDirectory) ? "." : request.InitialDirectory;
        return request.DefaultFileName is { Length: > 0 } name
            ? Path.Combine(directory, name)
            : Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar;
    }

    /// <summary><c>kdialog --title T --getopenfilename|--getsavefilename KEZDŐ "*.a *.A|Név\n*|Név2"</c></summary>
    public static IReadOnlyList<string> KDialogArguments(FileDialogRequest request)
    {
        var filter = string.Join("\n", request.Filters.Select(f => string.Join(' ', ExpandCase(f.Patterns)) + "|" + Clean(f.Label)));
        return ["--title", request.Title, request.IsSave ? "--getsavefilename" : "--getopenfilename", StartPath(request), filter];
    }

    /// <summary><c>zenity --file-selection [--save --confirm-overwrite] --title=T --filename=ÚT --file-filter="Név | *.a *.A"</c></summary>
    public static IReadOnlyList<string> ZenityArguments(FileDialogRequest request)
    {
        var args = new List<string> { "--file-selection" };
        if (request.IsSave)
        {
            args.Add("--save");
            args.Add("--confirm-overwrite");
        }
        args.Add("--title=" + request.Title);
        args.Add("--filename=" + StartPath(request));
        foreach (var filter in request.Filters)
            args.Add("--file-filter=" + Clean(filter.Label) + " | " + string.Join(' ', ExpandCase(filter.Patterns)));
        return args;
    }

    [GeneratedRegex("cannot open display|can't open display|failed to connect|no display|could not connect|Wayland display|Gtk-WARNING.*display", RegexOptions.IgnoreCase)]
    private static partial Regex DisplayErrorPattern();

    /// <summary>
    /// 0 + kimenet: kiválasztva; 0 üresen vagy 1: Mégse (kivéve, ha a hibakimenet kijelző nélküli állapotot jelez);
    /// minden más: a háttér nem használható.
    /// </summary>
    public static FileDialogResult Interpret(ProcessOutput output)
    {
        var line = output.StdOut.Split('\n', 2)[0].TrimEnd('\r').Trim();
        switch (output.ExitCode)
        {
            case 0:
                return line.Length > 0 ? FileDialogResult.Selected(line) : FileDialogResult.Cancelled;
            case 1:
                return DisplayErrorPattern().IsMatch(output.StdErr) ? FileDialogResult.Unavailable : FileDialogResult.Cancelled;
            default:
                return FileDialogResult.Unavailable;
        }
    }
}
