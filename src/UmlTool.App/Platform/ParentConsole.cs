using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace UmlTool.App.Platform;

/// <summary>
/// Windowson az alkalmazás ablakos (WinExe), ezért indításkor nem nyit parancssori ablakot. Ha viszont parancssorból indítják
/// (például <c>UmlTool --smoke</c>), a kimenetét a szülő konzolra kell irányítani, különben a hibaüzenetek és az önteszt
/// jelentése sehol sem jelenne meg. Átirányított kimenetnél (cső, fájl) a meglévő csatornát hagyja.
/// </summary>
internal static class ParentConsole
{
    private const int AttachParentProcess = -1;
    private const int StdOutputHandle = -11;
    private const int StdErrorHandle = -12;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int standardHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetStdHandle(int standardHandle, IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    public static void Attach()
    {
        if (!OperatingSystem.IsWindows()) return;

        var needsOut = !IsUsable(GetStdHandle(StdOutputHandle));
        var needsError = !IsUsable(GetStdHandle(StdErrorHandle));
        if (!needsOut && !needsError) return;
        if (!AttachConsole(AttachParentProcess)) return; // nincs szülő konzol (például parancsikonról indult): csendben fut

        const uint genericWrite = 0x40000000, shareReadWrite = 3, openExisting = 3;
        if (needsOut) Redirect(StdOutputHandle, CreateFile("CONOUT$", genericWrite, shareReadWrite, IntPtr.Zero, openExisting, 0, IntPtr.Zero), isError: false);
        if (needsError) Redirect(StdErrorHandle, CreateFile("CONOUT$", genericWrite, shareReadWrite, IntPtr.Zero, openExisting, 0, IntPtr.Zero), isError: true);
    }

    private static bool IsUsable(IntPtr handle) => handle != IntPtr.Zero && handle != new IntPtr(-1);

    private static void Redirect(int standardHandle, IntPtr handle, bool isError)
    {
        if (!IsUsable(handle)) return;
        SetStdHandle(standardHandle, handle);
        var writer = new StreamWriter(new FileStream(new SafeFileHandle(handle, ownsHandle: false), FileAccess.Write), System.Text.Encoding.UTF8) { AutoFlush = true };
        if (isError) Console.SetError(writer); else Console.SetOut(writer);
    }
}
