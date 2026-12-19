// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  A seekable stream of media bytes that a backend reads from its own threads (<see cref="IPlatformMediaPlayer.OpenStream"/>,
///  docs/MEDIA.md, Streams): reads at an offset are serialized, so that the backend's threads never race on the
///  stream's position. The stream belongs to the application (the player does not dispose it).
/// </summary>
public sealed class PlatformMediaStream
{
    private readonly object _lock = new();
    private readonly Stream _stream;
    private long _bytesRead;

    /// <summary>Initializes a new instance of the <see cref="PlatformMediaStream"/> class.</summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <param name="contentType">The MIME type of the media ("video/mp4"), or null (the backend detects it).</param>
    public PlatformMediaStream(Stream stream, string? contentType)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));
        }

        _stream = stream;
        ContentType = string.IsNullOrWhiteSpace(contentType) ? null : contentType.Trim();
        Length = stream.Length;
        Start = stream.Position;
        Length -= Start;
    }

    /// <summary>Gets the MIME type of the media, or null.</summary>
    public string? ContentType { get; }

    /// <summary>Gets the length in bytes (from the stream's position when it was opened to its end).</summary>
    public long Length { get; }

    /// <summary>Gets the position of the stream where the media starts.</summary>
    public long Start { get; }

    /// <summary>Gets the number of bytes read so far (tests, diagnostics).</summary>
    public long BytesRead => Interlocked.Read(ref _bytesRead);

    /// <summary>
    ///  Reads up to <paramref name="buffer"/>'s length at <paramref name="offset"/> (from the start of the media); returns
    ///  the number of bytes read, 0 at the end. Any thread. An exception of the stream is returned as -1 (traced).
    /// </summary>
    public int ReadAt(long offset, Span<byte> buffer)
    {
        if (offset < 0 || offset >= Length || buffer.IsEmpty)
        {
            return 0;
        }

        if (buffer.Length > Length - offset)
        {
            buffer = buffer[..(int)(Length - offset)];
        }

        lock (_lock)
        {
            try
            {
                _stream.Position = Start + offset;
                int total = 0;
                while (total < buffer.Length)
                {
                    int read = _stream.Read(buffer[total..]);
                    if (read <= 0)
                    {
                        break;
                    }

                    total += read;
                }

                Interlocked.Add(ref _bytesRead, total);
                return total;
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or NotSupportedException or InvalidOperationException)
            {
                Trace.WriteLine("WinForms-NT media stream: " + e.Message);
                return -1;
            }
        }
    }

    /// <summary>A file name extension for the content type or the first bytes ("mp4"), or null (temporary files, format hints).</summary>
    public string? GuessExtension() => ExtensionOf(ContentType) ?? SniffExtension();

    /// <summary>The file name extension of a MIME type ("video/mp4": "mp4"), or null.</summary>
    public static string? ExtensionOf(string? contentType) => contentType?.Split(';')[0].Trim().ToLowerInvariant() switch
        {
            "video/mp4" or "audio/mp4" or "application/mp4" => "mp4",
            "audio/x-m4a" or "audio/m4a" => "m4a",
            "video/quicktime" => "mov",
            "video/webm" or "audio/webm" => "webm",
            "video/x-matroska" or "audio/x-matroska" => "mkv",
            "video/ogg" => "ogv",
            "audio/ogg" or "application/ogg" => "ogg",
            "audio/mpeg" or "audio/mp3" => "mp3",
            "audio/wav" or "audio/x-wav" or "audio/wave" or "audio/vnd.wave" => "wav",
            "audio/flac" or "audio/x-flac" => "flac",
            "audio/aac" => "aac",
            "audio/aiff" or "audio/x-aiff" => "aiff",
            "video/x-ms-wmv" => "wmv",
            "audio/x-ms-wma" => "wma",
            "video/x-msvideo" => "avi",
            "video/mp2t" => "ts",
            _ => null,
        };

    private string? SniffExtension()
    {
        Span<byte> head = stackalloc byte[16];
        int n = ReadAt(0, head);
        head = head[..Math.Max(0, n)];
        if (head.Length >= 12 && head[4..8].SequenceEqual("ftyp"u8))
        {
            return head[8..12].SequenceEqual("qt  "u8) ? "mov" : "mp4";
        }

        if (head.Length >= 4 && head[..4].SequenceEqual(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }))
        {
            return "webm"; // EBML: WebM or Matroska (both play as either)
        }

        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8))
        {
            return head[8..12].SequenceEqual("WAVE"u8) ? "wav" : head[8..12].SequenceEqual("AVI "u8) ? "avi" : null;
        }

        if (head.Length >= 4 && head[..4].SequenceEqual("OggS"u8))
        {
            return "ogg";
        }

        if (head.Length >= 4 && head[..4].SequenceEqual("fLaC"u8))
        {
            return "flac";
        }

        if (head.Length >= 3 && (head[..3].SequenceEqual("ID3"u8) || (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)))
        {
            return "mp3";
        }

        if (head.Length >= 4 && head[..4].SequenceEqual("FORM"u8))
        {
            return "aiff";
        }

        return null;
    }

    /// <summary>The MIME type: <see cref="ContentType"/>, or the type of the guessed extension, or null.</summary>
    public string? GuessContentType() => ContentType ?? GuessExtension() switch
    {
        "mp4" => "video/mp4",
        "m4a" => "audio/mp4",
        "mov" => "video/quicktime",
        "webm" => "video/webm",
        "mkv" => "video/x-matroska",
        "ogg" => "audio/ogg",
        "ogv" => "video/ogg",
        "mp3" => "audio/mpeg",
        "wav" => "audio/wav",
        "flac" => "audio/flac",
        "aiff" => "audio/aiff",
        "avi" => "video/x-msvideo",
        _ => null,
    };
}
