using System.Text;

namespace UmlTool.App.Platform.FileDialogs.DBus;

public sealed class DBusException(string message) : Exception(message);

/// <summary>D-Bus üzenettörzs írása (little-endian). Az igazítás az üzenet elejétől számít.</summary>
public sealed class DBusWriter
{
    private readonly List<byte> _bytes = [];

    public int Position => _bytes.Count;

    public void Align(int boundary)
    {
        while (_bytes.Count % boundary != 0) _bytes.Add(0);
    }

    public void Byte(byte value) => _bytes.Add(value);

    public void Boolean(bool value) => UInt32(value ? 1u : 0u);

    public void UInt32(uint value)
    {
        Align(4);
        _bytes.AddRange(BitConverter.GetBytes(value));
    }

    public void String(string value)
    {
        var data = Encoding.UTF8.GetBytes(value);
        UInt32((uint)data.Length);
        _bytes.AddRange(data);
        _bytes.Add(0);
    }

    public void ObjectPath(string value) => String(value);

    public void Signature(string value)
    {
        var data = Encoding.ASCII.GetBytes(value);
        _bytes.Add((byte)data.Length);
        _bytes.AddRange(data);
        _bytes.Add(0);
    }

    /// <summary>Tömb kezdete: hossz helye + az elemtípus igazítása. A <see cref="EndArray"/> tölti ki a hosszt.</summary>
    public (int LengthPosition, int Start) BeginArray(int elementAlignment)
    {
        UInt32(0);
        var lengthPosition = Position - 4;
        Align(elementAlignment);
        return (lengthPosition, Position);
    }

    public void EndArray((int LengthPosition, int Start) mark)
    {
        var length = BitConverter.GetBytes((uint)(Position - mark.Start));
        for (var i = 0; i < 4; i++) _bytes[mark.LengthPosition + i] = length[i];
    }

    /// <summary>Tömb byte-ok (ay) — pl. a portál current_folder értéke: a bájtok + lezáró nulla.</summary>
    public void ByteArray(byte[] data)
    {
        var mark = BeginArray(1);
        _bytes.AddRange(data);
        EndArray(mark);
    }

    public void Variant(string signature, Action write)
    {
        Signature(signature);
        write();
    }

    /// <summary>a{sv} elem: kulcs + variáns.</summary>
    public void DictEntry(string key, string signature, Action writeValue)
    {
        Align(8);
        String(key);
        Variant(signature, writeValue);
    }

    public byte[] ToArray() => [.. _bytes];
}

/// <summary>D-Bus üzenettörzs olvasása (little-endian). Az ismeretlen értékeket általános módon dolgozza fel.</summary>
public sealed class DBusReader(byte[] data)
{
    private int _position;

    public int Position => _position;

    private void Need(int count)
    {
        if (count < 0 || _position + count > data.Length) throw new DBusException("Csonka D-Bus üzenet");
    }

    public void Align(int boundary)
    {
        while (_position % boundary != 0) _position++;
        if (_position > data.Length) throw new DBusException("Csonka D-Bus üzenet");
    }

    public byte Byte()
    {
        Need(1);
        return data[_position++];
    }

    public ushort UInt16()
    {
        Align(2);
        Need(2);
        var value = BitConverter.ToUInt16(data, _position);
        _position += 2;
        return value;
    }

    public uint UInt32()
    {
        Align(4);
        Need(4);
        var value = BitConverter.ToUInt32(data, _position);
        _position += 4;
        return value;
    }

    public ulong UInt64()
    {
        Align(8);
        Need(8);
        var value = BitConverter.ToUInt64(data, _position);
        _position += 8;
        return value;
    }

    public string String()
    {
        var length = checked((int)UInt32());
        Need(length + 1);
        var value = Encoding.UTF8.GetString(data, _position, length);
        _position += length + 1;
        return value;
    }

    public string Signature()
    {
        var length = Byte();
        Need(length + 1);
        var value = Encoding.ASCII.GetString(data, _position, length);
        _position += length + 1;
        return value;
    }

    public static int AlignmentOf(char type) => type switch
    {
        'y' or 'g' or 'v' => 1,
        'n' or 'q' => 2,
        'b' or 'i' or 'u' or 's' or 'o' or 'a' => 4,
        'x' or 't' or 'd' or '(' or '{' => 8,
        _ => throw new DBusException("Ismeretlen D-Bus típus: " + type),
    };

    /// <summary>A következő teljes típus végét adja vissza a szignatúrában (a <paramref name="index"/>-től).</summary>
    public static int EndOfType(string signature, int index)
    {
        if (index >= signature.Length) throw new DBusException("Hibás szignatúra: " + signature);
        switch (signature[index])
        {
            case 'a':
                return EndOfType(signature, index + 1);
            case '(':
            {
                var i = index + 1;
                while (i < signature.Length && signature[i] != ')') i = EndOfType(signature, i);
                return i + 1;
            }
            case '{':
            {
                var i = index + 1;
                while (i < signature.Length && signature[i] != '}') i = EndOfType(signature, i);
                return i + 1;
            }
            default:
                return index + 1;
        }
    }

    /// <summary>
    /// Egy értéket olvas a megadott típusból. Eredmény: byte/ushort/uint/ulong/bool/string, variáns esetén a belső
    /// érték, tömb esetén <c>List&lt;object&gt;</c>, struktúra esetén <c>object[]</c>, dict-elem esetén <c>KeyValuePair&lt;object, object&gt;</c>.
    /// </summary>
    public object ReadValue(string signature, ref int index)
    {
        var type = signature[index];
        switch (type)
        {
            case 'y': index++; return Byte();
            case 'b': index++; return UInt32() != 0;
            case 'n': case 'q': index++; return UInt16();
            case 'i': case 'u': index++; return UInt32();
            case 'x': case 't': case 'd': index++; return UInt64();
            case 's': case 'o': index++; return String();
            case 'g': index++; return Signature();
            case 'v':
            {
                index++;
                var inner = Signature();
                var innerIndex = 0;
                return ReadValue(inner, ref innerIndex);
            }
            case 'a':
            {
                var elementStart = index + 1;
                var end = EndOfType(signature, elementStart);
                var byteLength = checked((int)UInt32());
                Align(AlignmentOf(signature[elementStart]));
                var limit = _position + byteLength;
                if (limit > data.Length) throw new DBusException("Csonka D-Bus tömb");
                var items = new List<object>();
                while (_position < limit)
                {
                    var elementIndex = elementStart;
                    items.Add(ReadValue(signature, ref elementIndex));
                }
                index = end;
                return items;
            }
            case '(':
            {
                Align(8);
                index++;
                var fields = new List<object>();
                while (signature[index] != ')') fields.Add(ReadValue(signature, ref index));
                index++;
                return fields.ToArray();
            }
            case '{':
            {
                Align(8);
                index++;
                var key = ReadValue(signature, ref index);
                var value = ReadValue(signature, ref index);
                if (signature[index] != '}') throw new DBusException("Hibás dict-szignatúra");
                index++;
                return new KeyValuePair<object, object>(key, value);
            }
            default:
                throw new DBusException("Ismeretlen D-Bus típus: " + type);
        }
    }

    public List<object> ReadBody(string signature)
    {
        var values = new List<object>();
        var index = 0;
        while (index < signature.Length) values.Add(ReadValue(signature, ref index));
        return values;
    }
}

public enum DBusMessageType : byte { MethodCall = 1, MethodReturn = 2, Error = 3, Signal = 4 }

public sealed record DBusMessage(
    DBusMessageType Type,
    uint Serial,
    uint ReplySerial,
    string? Path,
    string? Interface,
    string? Member,
    string? ErrorName,
    string? Destination,
    string? Sender,
    string Signature,
    byte[] Body)
{
    public List<object> ReadBody() => new DBusReader(Body).ReadBody(Signature);
}

/// <summary>D-Bus üzenetek összeállítása és értelmezése.</summary>
public static class DBusMessages
{
    private const int MaxMessageLength = 4 * 1024 * 1024;

    public static byte[] BuildMethodCall(
        uint serial, string destination, string path, string iface, string member, string signature, byte[] body)
    {
        var fields = new DBusWriter();
        void Field(byte code, string type, Action write)
        {
            fields.Align(8);
            fields.Byte(code);
            fields.Signature(type);
            write();
        }
        Field(1, "o", () => fields.ObjectPath(path));
        Field(2, "s", () => fields.String(iface));
        Field(3, "s", () => fields.String(member));
        Field(6, "s", () => fields.String(destination));
        if (signature.Length > 0) Field(8, "g", () => fields.Signature(signature));
        var fieldBytes = fields.ToArray();

        var message = new DBusWriter();
        message.Byte((byte)'l');
        message.Byte((byte)DBusMessageType.MethodCall);
        message.Byte(0); // jelzők
        message.Byte(1); // protokollverzió
        message.UInt32((uint)body.Length);
        message.UInt32(serial);
        message.UInt32((uint)fieldBytes.Length);
        var result = new List<byte>(message.ToArray());
        result.AddRange(fieldBytes);
        while (result.Count % 8 != 0) result.Add(0);
        result.AddRange(body);
        return [.. result];
    }

    /// <summary>A fejléc első 16 bájtjából kiszámolja a teljes üzenet hosszát.</summary>
    public static int TotalLength(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length < 16) throw new DBusException("Csonka D-Bus fejléc");
        if (prefix[0] != 'l') throw new DBusException("Csak a little-endian D-Bus üzenetek támogatottak");
        var bodyLength = BitConverter.ToUInt32(prefix[4..8]);
        var fieldsLength = BitConverter.ToUInt32(prefix[12..16]);
        var headerLength = 16L + fieldsLength;
        var padded = (headerLength + 7) / 8 * 8;
        var total = padded + bodyLength;
        if (total > MaxMessageLength) throw new DBusException("Túl nagy D-Bus üzenet");
        return (int)total;
    }

    public static DBusMessage Parse(byte[] message)
    {
        var total = TotalLength(message);
        if (message.Length < total) throw new DBusException("Csonka D-Bus üzenet");
        var type = (DBusMessageType)message[1];
        var bodyLength = (int)BitConverter.ToUInt32(message, 4);
        var serial = BitConverter.ToUInt32(message, 8);
        var fieldsLength = (int)BitConverter.ToUInt32(message, 12);

        string? path = null, iface = null, member = null, error = null, destination = null, sender = null;
        var signature = "";
        uint replySerial = 0;

        var reader = new DBusReader(message[..(16 + fieldsLength)]);
        // az olvasó a 16. bájtról indul (a tömb hossza után), ezért előreléptetjük
        for (var i = 0; i < 16; i++) reader.Byte();
        while (reader.Position < 16 + fieldsLength)
        {
            reader.Align(8);
            var code = reader.Byte();
            var fieldType = reader.Signature();
            var index = 0;
            var value = reader.ReadValue(fieldType, ref index);
            switch (code)
            {
                case 1: path = (string)value; break;
                case 2: iface = (string)value; break;
                case 3: member = (string)value; break;
                case 4: error = (string)value; break;
                case 5: replySerial = (uint)value; break;
                case 6: destination = (string)value; break;
                case 7: sender = (string)value; break;
                case 8: signature = (string)value; break;
            }
        }

        var bodyStart = total - bodyLength;
        return new DBusMessage(type, serial, replySerial, path, iface, member, error, destination, sender, signature,
            message[bodyStart..total]);
    }
}
