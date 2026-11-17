using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace UmlTool.App.Platform.FileDialogs.DBus;

/// <summary>
/// Minimális, külső csomag nélküli D-Bus kliens a munkamenet-buszhoz (EXTERNAL hitelesítés, Unix-socket). Csak
/// annyit tud, amennyi a portálhívásokhoz kell: üzenet küldése és olvasása.
/// </summary>
public sealed class DBusConnection : IDisposable
{
    private readonly Socket _socket;
    private int _serial;

    private DBusConnection(Socket socket) => _socket = socket;

    public string? UniqueName { get; private set; }

    [DllImport("libc", EntryPoint = "getuid")]
    private static extern uint GetUid();

    /// <summary>A D-Bus cím(ek)ből a Unix-socket útvonalát adja. Absztrakt socketnél az útvonal NUL-lal kezdődik.</summary>
    public static string? ParseSocketPath(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        foreach (var candidate in address.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!candidate.StartsWith("unix:", StringComparison.Ordinal)) continue;
            foreach (var pair in candidate["unix:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                if (eq < 0) continue;
                var key = pair[..eq];
                var value = Uri.UnescapeDataString(pair[(eq + 1)..]);
                if (key == "path" && value.Length > 0) return value;
                if (key == "abstract" && value.Length > 0) return "\0" + value;
            }
        }
        return null;
    }

    /// <summary>A munkamenet-busz socketjének útvonala: DBUS_SESSION_BUS_ADDRESS, különben $XDG_RUNTIME_DIR/bus.</summary>
    public static string? SessionBusPath(Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        var fromAddress = ParseSocketPath(environment("DBUS_SESSION_BUS_ADDRESS"));
        if (fromAddress is not null) return fromAddress;
        var runtime = environment("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(runtime) ? null : Path.Combine(runtime, "bus");
    }

    /// <summary>Gyors, hálózat nélküli ellenőrzés, hogy van-e esély a busz elérésére.</summary>
    public static bool SessionBusLikelyAvailable()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD()) return false;
        var path = SessionBusPath();
        return path is not null && (path[0] == '\0' || File.Exists(path));
    }

    public static DBusConnection ConnectSession()
    {
        var path = SessionBusPath() ?? throw new DBusException("Nincs munkamenet-busz");
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(path));
            var connection = new DBusConnection(socket);
            connection.Authenticate();
            connection.Hello();
            return connection;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private void Authenticate()
    {
        var uid = Encoding.ASCII.GetBytes(GetUid().ToString());
        var hex = Convert.ToHexString(uid).ToLowerInvariant();
        var request = Encoding.ASCII.GetBytes("\0AUTH EXTERNAL " + hex + "\r\n");
        _socket.Send(request);
        var line = ReadLine();
        if (!line.StartsWith("OK", StringComparison.Ordinal)) throw new DBusException("A D-Bus hitelesítés elutasítva: " + line);
        _socket.Send("BEGIN\r\n"u8.ToArray());
    }

    private string ReadLine()
    {
        var builder = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            if (_socket.Receive(one) == 0) throw new DBusException("A busz lezárta a kapcsolatot");
            if (one[0] == '\n') return builder.ToString().TrimEnd('\r');
            builder.Append((char)one[0]);
            if (builder.Length > 4096) throw new DBusException("Túl hosszú hitelesítési válasz");
        }
    }

    private void Hello()
    {
        var reply = Call("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "Hello", "", []);
        UniqueName = (string)reply.ReadBody()[0];
    }

    public uint Send(string destination, string path, string iface, string member, string signature, byte[] body)
    {
        var serial = (uint)Interlocked.Increment(ref _serial);
        _socket.Send(DBusMessages.BuildMethodCall(serial, destination, path, iface, member, signature, body));
        return serial;
    }

    /// <summary>Megvárja a választ egy módszerhívásra; közben érkező jeleket eldobja. Hibaválaszra kivételt dob.</summary>
    public DBusMessage Call(string destination, string path, string iface, string member, string signature, byte[] body)
    {
        var serial = Send(destination, path, iface, member, signature, body);
        while (true)
        {
            var message = ReadMessage();
            if (message.ReplySerial != serial) continue;
            if (message.Type == DBusMessageType.Error)
                throw new DBusException(message.ErrorName ?? "D-Bus hiba");
            if (message.Type == DBusMessageType.MethodReturn) return message;
        }
    }

    public DBusMessage ReadMessage()
    {
        var prefix = new byte[16];
        ReceiveExactly(prefix);
        var total = DBusMessages.TotalLength(prefix);
        var message = new byte[total];
        prefix.CopyTo(message, 0);
        ReceiveExactly(message.AsSpan(16));
        return DBusMessages.Parse(message);
    }

    private void ReceiveExactly(Span<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var read = _socket.Receive(buffer);
            if (read == 0) throw new DBusException("A busz lezárta a kapcsolatot");
            buffer = buffer[read..];
        }
    }

    /// <summary>A kapcsolat azonnali lezárása; a függő olvasás kivételt kap. Másik szálról is hívható.</summary>
    public void Abort()
    {
        try { _socket.Shutdown(SocketShutdown.Both); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* már zárva */ }
    }

    public void Dispose() => _socket.Dispose();
}
