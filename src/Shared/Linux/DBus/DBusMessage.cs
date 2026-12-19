// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;

namespace System.Windows.Forms.Platform.Linux.DBus;

internal enum DBusMessageType : byte
{
    Invalid = 0,
    MethodCall = 1,
    MethodReturn = 2,
    Error = 3,
    Signal = 4,
}

/// <summary>A D-Bus message: the header fields and the marshalled body (see <see cref="DBusWriter"/>, <see cref="DBusReader"/>).</summary>
internal sealed class DBusMessage
{
    public const byte NoReplyExpectedFlag = 0x1;

    // Header field codes.
    private const byte FieldPath = 1;
    private const byte FieldInterface = 2;
    private const byte FieldMember = 3;
    private const byte FieldErrorName = 4;
    private const byte FieldReplySerial = 5;
    private const byte FieldDestination = 6;
    private const byte FieldSender = 7;
    private const byte FieldSignature = 8;

    /// <summary>The largest message accepted (the reference implementation's limit is 128 MiB).</summary>
    public const int MaxMessageLength = 128 * 1024 * 1024;

    public DBusMessageType Type { get; init; }

    public byte Flags { get; set; }

    public uint Serial { get; set; }

    public string? Path { get; init; }

    public string? Interface { get; init; }

    public string? Member { get; init; }

    public string? ErrorName { get; init; }

    public uint ReplySerial { get; init; }

    public string? Destination { get; init; }

    public string? Sender { get; init; }

    /// <summary>The signature of the body ("" when there is none).</summary>
    public string Signature { get; init; } = string.Empty;

    public byte[] Body { get; init; } = [];

    /// <summary>Whether the body was written in big-endian order (the sender's choice).</summary>
    public bool BigEndian { get; init; }

    public bool NoReplyExpected => (Flags & NoReplyExpectedFlag) != 0;

    /// <summary>A reader of the body.</summary>
    public DBusReader BodyReader() => new(Body, 0, Body.Length, BigEndian);

    public static DBusMessage MethodCall(string destination, string path, string @interface, string member, string signature = "", DBusWriter? body = null)
        => new()
        {
            Type = DBusMessageType.MethodCall,
            Destination = destination,
            Path = path,
            Interface = @interface,
            Member = member,
            Signature = signature,
            Body = body?.ToArray() ?? [],
        };

    public static DBusMessage Signal(string path, string @interface, string member, string signature = "", DBusWriter? body = null)
        => new()
        {
            Type = DBusMessageType.Signal,
            Path = path,
            Interface = @interface,
            Member = member,
            Signature = signature,
            Body = body?.ToArray() ?? [],
        };

    /// <summary>The reply to this method call.</summary>
    public DBusMessage Reply(string signature = "", DBusWriter? body = null)
        => new()
        {
            Type = DBusMessageType.MethodReturn,
            ReplySerial = Serial,
            Destination = Sender,
            Signature = signature,
            Body = body?.ToArray() ?? [],
        };

    /// <summary>An error reply to this method call.</summary>
    public DBusMessage Error(string name, string message)
    {
        DBusWriter body = new();
        body.WriteString(message);
        return new()
        {
            Type = DBusMessageType.Error,
            ReplySerial = Serial,
            Destination = Sender,
            ErrorName = name,
            Signature = "s",
            Body = body.ToArray(),
        };
    }

    /// <summary>The text of an error reply.</summary>
    public string ErrorText()
    {
        try
        {
            return Signature.StartsWith('s') ? $"{ErrorName}: {BodyReader().ReadString()}" : ErrorName ?? "error";
        }
        catch (FormatException)
        {
            return ErrorName ?? "error";
        }
    }

    /// <summary>The bytes of the message, little endian, with <paramref name="serial"/>.</summary>
    public byte[] Serialize(uint serial)
    {
        DBusWriter header = new();
        header.WriteByte((byte)'l');
        header.WriteByte((byte)Type);
        header.WriteByte(Flags);
        header.WriteByte(1);
        header.WriteUInt32((uint)Body.Length);
        header.WriteUInt32(serial);
        DBusWriter.ArrayStart fields = header.BeginArray(8);
        Field(FieldPath, "o", Path);
        Field(FieldInterface, "s", Interface);
        Field(FieldMember, "s", Member);
        Field(FieldErrorName, "s", ErrorName);
        if (ReplySerial != 0)
        {
            header.BeginStruct();
            header.WriteByte(FieldReplySerial);
            header.WriteVariantUInt32(ReplySerial);
        }

        Field(FieldDestination, "s", Destination);
        Field(FieldSender, "s", Sender);
        if (Signature.Length > 0)
        {
            header.BeginStruct();
            header.WriteByte(FieldSignature);
            header.WriteSignature("g");
            header.WriteSignature(Signature);
        }

        header.EndArray(fields);
        header.Align(8);

        byte[] message = new byte[header.Length + Body.Length];
        header.Data.CopyTo(message);
        Body.CopyTo(message, header.Length);
        return message;

        void Field(byte code, string type, string? value)
        {
            if (value is null)
            {
                return;
            }

            header.BeginStruct();
            header.WriteByte(code);
            header.WriteSignature(type);
            header.WriteString(value);
        }
    }

    /// <summary>
    ///  The total length of the message whose first 16 bytes are <paramref name="start"/> (fixed header and the length
    ///  of the header field array).
    /// </summary>
    public static int MessageLength(ReadOnlySpan<byte> start)
    {
        bool bigEndian = start[0] switch
        {
            (byte)'l' => false,
            (byte)'B' => true,
            _ => throw new FormatException("Invalid D-Bus byte order."),
        };

        uint bodyLength = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(start[4..]) : BinaryPrimitives.ReadUInt32LittleEndian(start[4..]);
        uint fieldsLength = bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(start[12..]) : BinaryPrimitives.ReadUInt32LittleEndian(start[12..]);
        long headerLength = 16 + fieldsLength;
        headerLength = (headerLength + 7) & ~7L;
        long total = headerLength + bodyLength;
        if (total > MaxMessageLength)
        {
            throw new FormatException("D-Bus message too long.");
        }

        return (int)total;
    }

    /// <summary>Parses a complete message (<see cref="MessageLength"/> bytes).</summary>
    public static DBusMessage Parse(byte[] data)
    {
        int total = MessageLength(data);
        bool bigEndian = data[0] == (byte)'B';
        DBusReader header = new(data, 0, total, bigEndian);
        header.ReadByte();
        DBusMessageType type = (DBusMessageType)header.ReadByte();
        byte flags = header.ReadByte();
        header.ReadByte();
        int bodyLength = (int)header.ReadUInt32();
        uint serial = header.ReadUInt32();

        string? path = null, @interface = null, member = null, errorName = null, destination = null, sender = null;
        string signature = string.Empty;
        uint replySerial = 0;
        int end = header.BeginArray(8);
        while (header.Position < end)
        {
            header.BeginStruct();
            byte code = header.ReadByte();
            object? value = header.ReadVariant();
            switch (code)
            {
                case FieldPath:
                    path = value?.ToString();
                    break;
                case FieldInterface:
                    @interface = value as string;
                    break;
                case FieldMember:
                    member = value as string;
                    break;
                case FieldErrorName:
                    errorName = value as string;
                    break;
                case FieldReplySerial:
                    replySerial = value is uint u ? u : 0;
                    break;
                case FieldDestination:
                    destination = value as string;
                    break;
                case FieldSender:
                    sender = value as string;
                    break;
                case FieldSignature:
                    signature = value as string ?? string.Empty;
                    break;
            }
        }

        header.Align(8);
        int bodyStart = header.Position;
        if (bodyStart + bodyLength != total)
        {
            throw new FormatException("Invalid D-Bus message length.");
        }

        return new DBusMessage
        {
            Type = type,
            Flags = flags,
            Serial = serial,
            Path = path,
            Interface = @interface,
            Member = member,
            ErrorName = errorName,
            ReplySerial = replySerial,
            Destination = destination,
            Sender = sender,
            Signature = signature,
            Body = data.AsSpan(bodyStart, bodyLength).ToArray(),
            BigEndian = bigEndian,
        };
    }

    public override string ToString() => $"{Type} {Interface}.{Member}{ErrorName} {Path} ({Signature})";
}
