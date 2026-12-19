// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Media from a <see cref="Stream"/> (docs/MEDIA.md, Streams).</summary>
public partial class MediaPlayer
{
    private Stream? _sourceStream;
    private string? _tempFile;

    /// <summary>Gets the stream of the open media (<see cref="Open(Stream, string?)"/>), or <see langword="null"/>.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Stream? SourceStream => _sourceStream;

    /// <summary>
    ///  Opens media from a stream (asynchronous, as <see cref="Open(string)"/>). A seekable stream is read by the backend
    ///  while the media plays (from the stream's current position); a stream that cannot seek (a network stream) is first
    ///  copied to a temporary file, deleted when the media closes. The stream belongs to the caller: keep it open until
    ///  other media is opened or the player is closed or disposed, then dispose it.
    /// </summary>
    /// <param name="stream">A readable stream of a media file (MP4, WebM, MP3, WAV...).</param>
    /// <param name="contentType">The MIME type ("video/mp4"), or <see langword="null"/>: the format is detected from the bytes.</param>
    public void Open(Stream stream, string? contentType = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        OpenCore(null, null, stream, contentType);
    }

    /// <summary>Whether the media comes from a stream copied to a temporary file (tests).</summary>
    internal string? NTTemporaryFile => _tempFile;

    /// <summary>Opens <paramref name="stream"/> on the player: directly when the backend reads streams, else through a temporary file.</summary>
    private void OpenStream(IPlatformMediaPlayer player, Stream stream, string? contentType)
    {
        if (stream.CanSeek && player.CanOpenStream)
        {
            player.OpenStream(new PlatformMediaStream(stream, contentType));
            return;
        }

        int generation = _shared.Generation;
        string? extension = contentType is null ? null : PlatformMediaStream.ExtensionOf(contentType);
        _ = Task.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), "winforms-nt-media-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    stream.CopyTo(file);
                }

                // The extension tells the format to the backends that go by it (Media Foundation, AVFoundation).
                if (extension is null)
                {
                    using FileStream sniff = File.OpenRead(path);
                    extension = new PlatformMediaStream(sniff, null).GuessExtension();
                }

                string named = path + "." + (extension ?? "bin");
                File.Move(path, named);
                path = named;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or NotSupportedException)
            {
                TryDelete(path);
                Post(generation, () => HandleFailed(PlatformMediaFailure.Other, "WinForms-NT: the media stream could not be copied to a temporary file: " + ex.Message));
                return;
            }

            Post(generation, () =>
            {
                if (_player is not { } current || !ReferenceEquals(_sourceStream, stream))
                {
                    TryDelete(path);
                    return;
                }

                _tempFile = path;
                current.Open(new Uri(path));
            });
        });
    }

    /// <summary>Forgets the stream and deletes the temporary file of the previous media.</summary>
    private void ReleaseStreamSource()
    {
        _sourceStream = null;
        if (_tempFile is { } file)
        {
            _tempFile = null;
            TryDelete(file);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still open by the backend (Windows): deleted when the process exits.
            AppDomain.CurrentDomain.ProcessExit += (s, e) =>
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            };
        }
    }
}
