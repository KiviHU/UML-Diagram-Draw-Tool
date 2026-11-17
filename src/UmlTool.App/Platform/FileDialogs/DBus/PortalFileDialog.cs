using System.Net.Sockets;
using System.Security.Cryptography;

namespace UmlTool.App.Platform.FileDialogs.DBus;

/// <summary>
/// XDG Desktop Portal (<c>org.freedesktop.portal.FileChooser</c>) — a KDE-n és GNOME-on is a rendszer saját
/// fájlválasztóját nyitja meg. A hívás aszinkron: az <c>OpenFile</c>/<c>SaveFile</c> egy Request objektumot ad, az
/// eredmény a <c>Response</c> jelben érkezik.
/// </summary>
public sealed class PortalFileDialog : IFileDialog
{
    private const string PortalName = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string FileChooser = "org.freedesktop.portal.FileChooser";
    private const string RequestInterface = "org.freedesktop.portal.Request";

    public string Name => "portal";

    public bool IsSupported => DBusConnection.SessionBusLikelyAvailable();

    /// <summary>A Request objektum útvonala, amelyet a portál a hívó egyedi neve és a handle_token alapján képez.</summary>
    public static string RequestPath(string uniqueName, string token) =>
        "/org/freedesktop/portal/desktop/request/" + uniqueName.TrimStart(':').Replace('.', '_') + "/" + token;

    /// <summary>A kérés <c>options</c> (a{sv}) törzse a portál FileChooser felületéhez.</summary>
    public static byte[] BuildBody(FileDialogRequest request, string token)
    {
        var w = new DBusWriter();
        w.String("");               // parent_window: ismeretlen
        w.String(request.Title);

        var options = w.BeginArray(8);
        w.DictEntry("handle_token", "s", () => w.String(token));
        w.DictEntry("modal", "b", () => w.Boolean(true));
        if (request.Filters.Count > 0)
        {
            w.DictEntry("filters", "a(sa(us))", () =>
            {
                var list = w.BeginArray(8);
                foreach (var filter in request.Filters) WriteFilter(w, filter);
                w.EndArray(list);
            });
            w.DictEntry("current_filter", "(sa(us))", () => WriteFilter(w, request.Filters[0]));
        }
        if (!string.IsNullOrEmpty(request.InitialDirectory))
            w.DictEntry("current_folder", "ay", () => w.ByteArray([.. System.Text.Encoding.UTF8.GetBytes(request.InitialDirectory), 0]));
        if (request.IsSave && !string.IsNullOrEmpty(request.DefaultFileName))
            w.DictEntry("current_name", "s", () => w.String(request.DefaultFileName));
        w.EndArray(options);
        return w.ToArray();
    }

    private static void WriteFilter(DBusWriter w, FileFilter filter)
    {
        w.Align(8);
        w.String(filter.Label);
        var patterns = w.BeginArray(8);
        foreach (var pattern in ExternalToolCommands.ExpandCase(filter.Patterns))
        {
            w.Align(8);
            w.UInt32(0); // 0 = glob, 1 = MIME
            w.String(pattern);
        }
        w.EndArray(patterns);
    }

    /// <summary>A <c>Response</c> jel törzséből (u, a{sv}) az eredmény: 0 = siker, 1 = Mégse, egyéb = hiba.</summary>
    public static FileDialogResult InterpretResponse(IReadOnlyList<object> body)
    {
        var code = (uint)body[0];
        if (code == 1) return FileDialogResult.Cancelled;
        if (code != 0) return FileDialogResult.Unavailable;

        foreach (var entry in (List<object>)body[1])
        {
            var pair = (KeyValuePair<object, object>)entry;
            if ((string)pair.Key != "uris" || pair.Value is not List<object> uris) continue;
            foreach (var uri in uris)
                if (UriToPath((string)uri) is { } path) return FileDialogResult.Selected(path);
        }
        return FileDialogResult.Cancelled;
    }

    public static string? UriToPath(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile) return parsed.LocalPath;
        return null;
    }

    public FileDialogResult Show(FileDialogRequest request, CancellationToken cancellation)
    {
        DBusConnection? connection = null;
        string? handle = null;
        try
        {
            connection = DBusConnection.ConnectSession();
            var unique = connection.UniqueName ?? throw new DBusException("Nincs egyedi busznév");
            var token = "umltool" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
            var expected = RequestPath(unique, token);

            // A jelre előbb iratkozunk fel, mint ahogy a hívás elindulna, hogy ne maradjon le a gyors válaszról.
            var match = new DBusWriter();
            match.String($"type='signal',sender='{PortalName}',interface='{RequestInterface}',member='Response'");
            connection.Call("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "AddMatch", "s", match.ToArray());

            using var registration = cancellation.Register(() =>
            {
                // Mégse: a portál ablakát is bezárjuk (Request.Close), majd megszakítjuk a várakozást.
                try { connection.Send(PortalName, handle ?? expected, RequestInterface, "Close", "", []); }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException or DBusException) { /* nincs mit zárni */ }
                connection.Abort();
            });

            var method = request.IsSave ? "SaveFile" : "OpenFile";
            var serial = connection.Send(PortalName, PortalPath, FileChooser, method, "ssa{sv}", BuildBody(request, token));

            var early = new List<DBusMessage>();
            while (true)
            {
                var message = connection.ReadMessage();
                if (message.ReplySerial == serial && message.Type == DBusMessageType.Error)
                    return FileDialogResult.Unavailable; // nincs portál / nincs FileChooser felület
                if (message.ReplySerial == serial && message.Type == DBusMessageType.MethodReturn)
                {
                    handle = (string)message.ReadBody()[0];
                    var buffered = early.FirstOrDefault(m => m.Path == handle);
                    if (buffered is not null) return InterpretResponse(buffered.ReadBody());
                    continue;
                }
                if (message.Type == DBusMessageType.Signal && message.Member == "Response")
                {
                    if (handle is null) early.Add(message);
                    else if (message.Path == handle) return InterpretResponse(message.ReadBody());
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or DBusException or InvalidCastException)
        {
            return cancellation.IsCancellationRequested ? FileDialogResult.Cancelled : FileDialogResult.Unavailable;
        }
        finally
        {
            connection?.Dispose();
        }
    }
}
