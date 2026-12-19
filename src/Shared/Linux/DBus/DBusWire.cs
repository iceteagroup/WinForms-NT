// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace System.Windows.Forms.Platform.Linux.DBus;

/// <summary>
///  The D-Bus wire format (https://dbus.freedesktop.org/doc/dbus-specification.html, "Message Format"): the alignment
///  and the complete types of signatures. Only what the AT-SPI2 bridge needs: no file descriptors, no reflection.
/// </summary>
internal static class DBusSignature
{
    /// <summary>The alignment of the type that starts with <paramref name="code"/>.</summary>
    public static int Alignment(char code) => code switch
    {
        'y' or 'g' or 'v' => 1,
        'n' or 'q' => 2,
        'b' or 'i' or 'u' or 's' or 'o' or 'a' or 'h' => 4,
        'x' or 't' or 'd' or '(' or '{' => 8,
        _ => throw new FormatException($"Invalid D-Bus type code '{code}'."),
    };

    /// <summary>The length of the complete type that starts at <paramref name="index"/> of <paramref name="signature"/>.</summary>
    public static int CompleteTypeLength(string signature, int index)
    {
        if (index >= signature.Length)
        {
            throw new FormatException($"Incomplete D-Bus signature \"{signature}\".");
        }

        char code = signature[index];
        switch (code)
        {
            case 'a':
                return 1 + CompleteTypeLength(signature, index + 1);
            case '(':
            case '{':
                char close = code == '(' ? ')' : '}';
                int i = index + 1;
                while (i < signature.Length && signature[i] != close)
                {
                    i += CompleteTypeLength(signature, i);
                }

                if (i >= signature.Length)
                {
                    throw new FormatException($"Unbalanced D-Bus signature \"{signature}\".");
                }

                return i + 1 - index;
            default:
                Alignment(code);
                return 1;
        }
    }

    /// <summary>Splits <paramref name="signature"/> into its complete types.</summary>
    public static List<string> Split(string signature)
    {
        List<string> types = [];
        for (int i = 0; i < signature.Length;)
        {
            int length = CompleteTypeLength(signature, i);
            types.Add(signature.Substring(i, length));
            i += length;
        }

        return types;
    }
}

/// <summary>Writes D-Bus values (little endian) with the alignment of the wire format.</summary>
internal sealed class DBusWriter
{
    private byte[] _buffer = new byte[256];
    private int _length;

    /// <summary>The number of bytes written.</summary>
    public int Length => _length;

    /// <summary>The bytes written.</summary>
    public ReadOnlySpan<byte> Data => _buffer.AsSpan(0, _length);

    public byte[] ToArray() => Data.ToArray();

    private Span<byte> Reserve(int count)
    {
        if (_length + count > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + count));
        }

        Span<byte> span = _buffer.AsSpan(_length, count);
        _length += count;
        return span;
    }

    /// <summary>Pads with zeros to a multiple of <paramref name="alignment"/>.</summary>
    public void Align(int alignment)
    {
        int padding = (alignment - (_length % alignment)) % alignment;
        Reserve(padding).Clear();
    }

    public void WriteByte(byte value) => Reserve(1)[0] = value;

    public void WriteBoolean(bool value) => WriteUInt32(value ? 1u : 0u);

    public void WriteInt16(short value)
    {
        Align(2);
        BinaryPrimitives.WriteInt16LittleEndian(Reserve(2), value);
    }

    public void WriteUInt16(ushort value)
    {
        Align(2);
        BinaryPrimitives.WriteUInt16LittleEndian(Reserve(2), value);
    }

    public void WriteInt32(int value)
    {
        Align(4);
        BinaryPrimitives.WriteInt32LittleEndian(Reserve(4), value);
    }

    public void WriteUInt32(uint value)
    {
        Align(4);
        BinaryPrimitives.WriteUInt32LittleEndian(Reserve(4), value);
    }

    public void WriteInt64(long value)
    {
        Align(8);
        BinaryPrimitives.WriteInt64LittleEndian(Reserve(8), value);
    }

    public void WriteUInt64(ulong value)
    {
        Align(8);
        BinaryPrimitives.WriteUInt64LittleEndian(Reserve(8), value);
    }

    public void WriteDouble(double value)
    {
        Align(8);
        BinaryPrimitives.WriteDoubleLittleEndian(Reserve(8), value);
    }

    /// <summary>A string (type <c>s</c>): its UTF-8 length, the bytes and a terminating zero.</summary>
    public void WriteString(string? value)
    {
        value ??= string.Empty;
        int count = Encoding.UTF8.GetByteCount(value);
        WriteUInt32((uint)count);
        Span<byte> span = Reserve(count + 1);
        Encoding.UTF8.GetBytes(value, span);
        span[count] = 0;
    }

    /// <summary>An object path (type <c>o</c>).</summary>
    public void WriteObjectPath(string value) => WriteString(value);

    /// <summary>A signature (type <c>g</c>): a one-byte length, the ASCII codes and a terminating zero.</summary>
    public void WriteSignature(string value)
    {
        if (value.Length > 255)
        {
            throw new ArgumentException("A D-Bus signature is at most 255 bytes long.", nameof(value));
        }

        WriteByte((byte)value.Length);
        Span<byte> span = Reserve(value.Length + 1);
        Encoding.ASCII.GetBytes(value, span);
        span[value.Length] = 0;
    }

    /// <summary>Starts a struct or a dict entry (aligned to 8).</summary>
    public void BeginStruct() => Align(8);

    /// <summary>
    ///  Starts an array whose elements have <paramref name="elementAlignment"/>: the length is written by
    ///  <see cref="EndArray"/> (the padding to the first element is not counted, even when the array is empty).
    /// </summary>
    public ArrayStart BeginArray(int elementAlignment)
    {
        Align(4);
        int lengthOffset = _length;
        Reserve(4);
        Align(elementAlignment);
        return new ArrayStart(lengthOffset, _length);
    }

    public void EndArray(ArrayStart start)
        => BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(start.LengthOffset, 4), (uint)(_length - start.ContentOffset));

    /// <summary>A variant: the signature of its value, then the value written by <paramref name="value"/>.</summary>
    public void WriteVariant(string signature, Action<DBusWriter> value)
    {
        WriteSignature(signature);
        value(this);
    }

    public void WriteVariantString(string? value)
    {
        WriteSignature("s");
        WriteString(value);
    }

    public void WriteVariantInt32(int value)
    {
        WriteSignature("i");
        WriteInt32(value);
    }

    public void WriteVariantUInt32(uint value)
    {
        WriteSignature("u");
        WriteUInt32(value);
    }

    public void WriteVariantDouble(double value)
    {
        WriteSignature("d");
        WriteDouble(value);
    }

    public void WriteVariantBoolean(bool value)
    {
        WriteSignature("b");
        WriteBoolean(value);
    }

    /// <summary>An object reference of AT-SPI (type <c>(so)</c>): a bus name and an object path.</summary>
    public void WriteObjectReference(string busName, string path)
    {
        BeginStruct();
        WriteString(busName);
        WriteObjectPath(path);
    }

    /// <summary>A dictionary of strings (type <c>a{ss}</c>).</summary>
    public void WriteStringDictionary(IEnumerable<KeyValuePair<string, string>> values)
    {
        ArrayStart array = BeginArray(8);
        foreach (KeyValuePair<string, string> pair in values)
        {
            BeginStruct();
            WriteString(pair.Key);
            WriteString(pair.Value);
        }

        EndArray(array);
    }

    /// <summary>An array of strings (type <c>as</c>).</summary>
    public void WriteStringArray(IEnumerable<string> values)
    {
        ArrayStart array = BeginArray(4);
        foreach (string value in values)
        {
            WriteString(value);
        }

        EndArray(array);
    }

    public readonly record struct ArrayStart(int LengthOffset, int ContentOffset);
}

/// <summary>A D-Bus object path read from a message (to tell it from a string in a variant).</summary>
internal readonly record struct DBusObjectPath(string Value)
{
    public override string ToString() => Value;
}

/// <summary>Reads D-Bus values of either byte order with the alignment of the wire format.</summary>
internal sealed class DBusReader
{
    private readonly byte[] _data;
    private readonly int _origin;
    private readonly int _end;
    private readonly bool _bigEndian;
    private int _position;

    /// <param name="data">The message bytes.</param>
    /// <param name="origin">Where the aligned block (header or body) starts: alignment is relative to it.</param>
    /// <param name="end">Where the block ends.</param>
    public DBusReader(byte[] data, int origin, int end, bool bigEndian)
    {
        _data = data;
        _origin = origin;
        _end = end;
        _bigEndian = bigEndian;
        _position = origin;
    }

    public DBusReader(byte[] body)
        : this(body, 0, body.Length, bigEndian: false)
    {
    }

    /// <summary>The position relative to the start of the block.</summary>
    public int Position => _position - _origin;

    public bool AtEnd => _position >= _end;

    public void Align(int alignment)
    {
        int offset = _position - _origin;
        _position += (alignment - (offset % alignment)) % alignment;
        if (_position > _end)
        {
            throw new FormatException("D-Bus message truncated.");
        }
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || _position + count > _end)
        {
            throw new FormatException("D-Bus message truncated.");
        }

        ReadOnlySpan<byte> span = _data.AsSpan(_position, count);
        _position += count;
        return span;
    }

    public byte ReadByte() => Take(1)[0];

    public bool ReadBoolean() => ReadUInt32() != 0;

    public short ReadInt16()
    {
        Align(2);
        ReadOnlySpan<byte> s = Take(2);
        return _bigEndian ? BinaryPrimitives.ReadInt16BigEndian(s) : BinaryPrimitives.ReadInt16LittleEndian(s);
    }

    public ushort ReadUInt16()
    {
        Align(2);
        ReadOnlySpan<byte> s = Take(2);
        return _bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(s) : BinaryPrimitives.ReadUInt16LittleEndian(s);
    }

    public int ReadInt32()
    {
        Align(4);
        ReadOnlySpan<byte> s = Take(4);
        return _bigEndian ? BinaryPrimitives.ReadInt32BigEndian(s) : BinaryPrimitives.ReadInt32LittleEndian(s);
    }

    public uint ReadUInt32()
    {
        Align(4);
        ReadOnlySpan<byte> s = Take(4);
        return _bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(s) : BinaryPrimitives.ReadUInt32LittleEndian(s);
    }

    public long ReadInt64()
    {
        Align(8);
        ReadOnlySpan<byte> s = Take(8);
        return _bigEndian ? BinaryPrimitives.ReadInt64BigEndian(s) : BinaryPrimitives.ReadInt64LittleEndian(s);
    }

    public ulong ReadUInt64()
    {
        Align(8);
        ReadOnlySpan<byte> s = Take(8);
        return _bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(s) : BinaryPrimitives.ReadUInt64LittleEndian(s);
    }

    public double ReadDouble()
    {
        Align(8);
        ReadOnlySpan<byte> s = Take(8);
        return _bigEndian ? BinaryPrimitives.ReadDoubleBigEndian(s) : BinaryPrimitives.ReadDoubleLittleEndian(s);
    }

    public string ReadString()
    {
        int length = (int)ReadUInt32();
        string value = Encoding.UTF8.GetString(Take(length));
        Take(1);
        return value;
    }

    public string ReadObjectPath() => ReadString();

    public string ReadSignature()
    {
        int length = ReadByte();
        string value = Encoding.ASCII.GetString(Take(length));
        Take(1);
        return value;
    }

    /// <summary>Starts an array: returns the end of its content (loop while <see cref="Position"/> is before it).</summary>
    public int BeginArray(int elementAlignment)
    {
        int length = (int)ReadUInt32();
        Align(elementAlignment);
        int end = _position - _origin + length;
        if (length < 0 || _position + length > _end)
        {
            throw new FormatException("D-Bus array truncated.");
        }

        return end;
    }

    public void BeginStruct() => Align(8);

    /// <summary>Reads a variant: the value as <see cref="ReadValue"/> returns it.</summary>
    public object? ReadVariant()
    {
        string signature = ReadSignature();
        return ReadValue(signature);
    }

    /// <summary>
    ///  Reads a value of the complete type <paramref name="signature"/>: the .NET value of a basic type
    ///  (<see cref="DBusObjectPath"/> for an object path), <c>object?[]</c> for a struct or dict entry,
    ///  <c>List&lt;object?&gt;</c> for an array, the inner value of a variant.
    /// </summary>
    public object? ReadValue(string signature)
    {
        switch (signature[0])
        {
            case 'y': return ReadByte();
            case 'b': return ReadBoolean();
            case 'n': return ReadInt16();
            case 'q': return ReadUInt16();
            case 'i': return ReadInt32();
            case 'u': return ReadUInt32();
            case 'h': return ReadUInt32();
            case 'x': return ReadInt64();
            case 't': return ReadUInt64();
            case 'd': return ReadDouble();
            case 's': return ReadString();
            case 'o': return new DBusObjectPath(ReadObjectPath());
            case 'g': return ReadSignature();
            case 'v': return ReadVariant();
            case 'a':
            {
                string element = signature.Substring(1, DBusSignature.CompleteTypeLength(signature, 1));
                int end = BeginArray(DBusSignature.Alignment(element[0]));
                List<object?> items = [];
                while (Position < end)
                {
                    items.Add(ReadValue(element));
                }

                return items;
            }

            case '(':
            case '{':
            {
                BeginStruct();
                List<string> fields = DBusSignature.Split(signature[1..^1]);
                object?[] values = new object?[fields.Count];
                for (int i = 0; i < fields.Count; i++)
                {
                    values[i] = ReadValue(fields[i]);
                }

                return values;
            }

            default:
                throw new FormatException($"Unsupported D-Bus type \"{signature}\".");
        }
    }
}
