using System.Runtime.InteropServices;
using System.Text;

namespace UmlTool.App.Platform.FileDialogs;

/// <summary>A Windows közös fájlpárbeszéde (comdlg32 <c>GetOpenFileNameW</c> / <c>GetSaveFileNameW</c>), külső csomag nélkül.</summary>
public sealed class WindowsFileDialog : IFileDialog
{
    private const int BufferChars = 32768;

    private const uint OFN_HIDEREADONLY = 0x00000004;
    private const uint OFN_NOCHANGEDIR = 0x00000008;
    private const uint OFN_OVERWRITEPROMPT = 0x00000002;
    private const uint OFN_PATHMUSTEXIST = 0x00000800;
    private const uint OFN_FILEMUSTEXIST = 0x00001000;
    private const uint OFN_EXPLORER = 0x00080000;

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenFileName
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public IntPtr lpstrFilter;
        public IntPtr lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public IntPtr lpstrFile;
        public uint nMaxFile;
        public IntPtr lpstrFileTitle;
        public uint nMaxFileTitle;
        public IntPtr lpstrInitialDir;
        public IntPtr lpstrTitle;
        public uint Flags;
        public ushort nFileOffset;
        public ushort nFileExtension;
        public IntPtr lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public IntPtr lpTemplateName;
        public IntPtr pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName(ref OpenFileName ofn);

    [DllImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSaveFileName(ref OpenFileName ofn);

    [DllImport("comdlg32.dll")]
    private static extern uint CommDlgExtendedError();

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public string Name => "windows";

    public bool IsSupported => OperatingSystem.IsWindows();

    /// <summary>
    /// A szűrők a Windows formátumában: <c>Név\0*.a;*.b\0Név2\0*.*\0\0</c> (a mintákat pontosvessző választja el;
    /// a Windows kis- és nagybetűre nem érzékeny, ezért itt nincs nagybetűs változat).
    /// </summary>
    public static string BuildFilterString(IReadOnlyList<FileFilter> filters)
    {
        var builder = new StringBuilder();
        foreach (var filter in filters)
        {
            builder.Append(filter.Label.Replace('\0', ' ')).Append('\0');
            builder.Append(string.Join(';', filter.Patterns)).Append('\0');
        }
        builder.Append('\0');
        return builder.ToString();
    }

    /// <summary>A mentés alapértelmezett kiterjesztése a Windows formátumában (pont nélkül), vagy null.</summary>
    public static string? DefaultExtensionWithoutDot(FileDialogRequest request) =>
        request.DefaultExtension?.TrimStart('.');

    public FileDialogResult Show(FileDialogRequest request, CancellationToken cancellation)
    {
        if (!OperatingSystem.IsWindows()) return FileDialogResult.Unavailable;

        var allocations = new List<IntPtr>();
        IntPtr Alloc(string text)
        {
            var pointer = Marshal.StringToHGlobalUni(text);
            allocations.Add(pointer);
            return pointer;
        }

        try
        {
            var fileBuffer = Marshal.AllocHGlobal(BufferChars * 2);
            allocations.Add(fileBuffer);
            for (var i = 0; i < BufferChars; i++) Marshal.WriteInt16(fileBuffer, i * 2, 0);
            if (!string.IsNullOrEmpty(request.DefaultFileName))
            {
                var name = request.DefaultFileName.Length < BufferChars - 1 ? request.DefaultFileName : request.DefaultFileName[..(BufferChars - 1)];
                var data = Encoding.Unicode.GetBytes(name);
                Marshal.Copy(data, 0, fileBuffer, data.Length);
            }

            // A filter-sztring beágyazott NUL-jai miatt kézzel másoljuk, a StringToHGlobalUni úgy is átviszi őket.
            var filter = BuildFilterString(request.Filters);
            var filterPointer = Marshal.AllocHGlobal((filter.Length + 1) * 2);
            allocations.Add(filterPointer);
            var filterBytes = Encoding.Unicode.GetBytes(filter);
            Marshal.Copy(filterBytes, 0, filterPointer, filterBytes.Length);
            Marshal.WriteInt16(filterPointer, filterBytes.Length, 0);

            var ofn = new OpenFileName
            {
                hwndOwner = OwnForegroundWindow(),
                lpstrFilter = filterPointer,
                nFilterIndex = 1,
                lpstrFile = fileBuffer,
                nMaxFile = BufferChars,
                lpstrInitialDir = string.IsNullOrEmpty(request.InitialDirectory) ? IntPtr.Zero : Alloc(request.InitialDirectory),
                lpstrTitle = Alloc(request.Title),
                lpstrDefExt = DefaultExtensionWithoutDot(request) is { } ext ? Alloc(ext) : IntPtr.Zero,
                Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_HIDEREADONLY | OFN_PATHMUSTEXIST
                        | (request.IsSave ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
            };
            ofn.lStructSize = (uint)Marshal.SizeOf<OpenFileName>();

            var ok = request.IsSave ? GetSaveFileName(ref ofn) : GetOpenFileName(ref ofn);
            if (ok)
            {
                var path = Marshal.PtrToStringUni(fileBuffer);
                return string.IsNullOrWhiteSpace(path) ? FileDialogResult.Cancelled : FileDialogResult.Selected(path);
            }
            // CommDlgExtendedError() == 0: a felhasználó a Mégse gombot nyomta; egyéb: valódi hiba.
            return CommDlgExtendedError() == 0 ? FileDialogResult.Cancelled : FileDialogResult.Unavailable;
        }
        finally
        {
            foreach (var pointer in allocations) Marshal.FreeHGlobal(pointer);
        }
    }

    /// <summary>A párbeszéd tulajdonosa az előtérben lévő ablak, ha az a mi folyamatunké; így az ablak fölött marad.</summary>
    private static IntPtr OwnForegroundWindow()
    {
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero) return IntPtr.Zero;
            GetWindowThreadProcessId(window, out var processId);
            return processId == (uint)Environment.ProcessId ? window : IntPtr.Zero;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return IntPtr.Zero;
        }
    }
}
