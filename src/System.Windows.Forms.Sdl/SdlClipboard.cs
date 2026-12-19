// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The system clipboard through SDL's clipboard data API (X11 selections, Wayland data devices, and the clipboards of
///  Windows and macOS when SDL runs there): <see cref="SetContent"/> publishes every format at once as MIME types
///  (<see cref="SdlDataFormats"/>), and SDL asks for the bytes of a type when another application pastes it. Reading
///  takes the types the owner offers: text, <c>image/png</c> (or another image type, converted to PNG), <c>text/html</c>
///  (given the CF_HTML header of <see cref="DataFormats.Html"/>), <c>text/rtf</c> and <c>text/uri-list</c>.
/// </summary>
internal sealed unsafe class SdlClipboard : IPlatformClipboard
{
    // A type only WinForms-NT knows, published by Clear (data that only this application understands): other
    // applications see an empty clipboard, and SDL still tells when one of them takes the clipboard over.
    private const string PrivateType = "application/x-winforms-nt-private";

    // What this application published last, until SDL cancels it (another application took the clipboard).
    private static Published? s_published;

    public bool? IsOwnedByApplication => s_published is not null;

    public void SetContent(PlatformDataContent content)
    {
        List<string> types = SdlDataFormats.MimeTypes(content);
        if (types.Count == 0)
        {
            types.Add(PrivateType);
        }

        Published published = new(content);
        GCHandle handle = GCHandle.Alloc(published);
        published.Handle = handle;
        s_published = published;
        if (!SDL_SetClipboardData(&DataCallback, &Cleanup, GCHandle.ToIntPtr(handle), [.. types]))
        {
            if (s_published == published)
            {
                s_published = null;
            }

            published.Free();
        }
    }

    public string? GetText()
    {
        if (s_published is { } own)
        {
            return own.Content.Text;
        }

        return SDL_HasClipboardText() ? SDL_GetClipboardText() : null;
    }

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText() => s_published is { } own ? own.Content.Text is not null : SDL_HasClipboardText();

    public byte[]? GetImage()
    {
        if (s_published is { } own)
        {
            return own.Content.Png;
        }

        if (SdlDataFormats.Pick(MimeTypes(), SdlDataFormats.ImageTypes) is not { } type || GetData(type) is not { Length: > 0 } data)
        {
            return null;
        }

        return type == SdlDataFormats.Png ? data : SdlDataFormats.ToPng(data);
    }

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public string? GetHtml()
    {
        if (s_published is { } own)
        {
            return own.Content.Html;
        }

        return MimeTypes().Contains(SdlDataFormats.Html) && GetData(SdlDataFormats.Html) is { } data
            ? SdlDataFormats.HtmlToClipboardFormat(SdlDataFormats.DecodeText(data, SdlDataFormats.Html))
            : null;
    }

    public string? GetRtf()
    {
        if (s_published is { } own)
        {
            return own.Content.Rtf;
        }

        return SdlDataFormats.Pick(MimeTypes(), [SdlDataFormats.Rtf, SdlDataFormats.RtfApplication, SdlDataFormats.RichText]) is { } type
            && GetData(type) is { } data
            ? SdlDataFormats.DecodeText(data, type)
            : null;
    }

    public IReadOnlyList<string>? GetFileDropList()
    {
        if (s_published is { } own)
        {
            return own.Content.Files;
        }

        List<string> types = MimeTypes();
        if (types.Contains(SdlDataFormats.UriList) && GetData(SdlDataFormats.UriList) is { } list)
        {
            List<string> files = SdlDataFormats.ParseUriList(SdlDataFormats.DecodeText(list, SdlDataFormats.UriList)).Files;
            if (files.Count > 0)
            {
                return files;
            }
        }

        return types.Contains(SdlDataFormats.GnomeCopiedFiles) && GetData(SdlDataFormats.GnomeCopiedFiles) is { } gnome
            ? SdlDataFormats.ParseGnomeCopiedFiles(SdlDataFormats.DecodeText(gnome, SdlDataFormats.GnomeCopiedFiles))
            : null;
    }

    public void Clear() => SetContent(new PlatformDataContent());

    /// <summary>The MIME types the clipboard offers.</summary>
    private static List<string> MimeTypes()
    {
        List<string> types = [];
        nuint count;
        byte** list = SDL_GetClipboardMimeTypes(&count);
        if (list is null)
        {
            return types;
        }

        for (nuint i = 0; i < count; i++)
        {
            if (list[i] is not null)
            {
                types.Add(SdlPlatform.Utf8(list[i]));
            }
        }

        SDL_free(list);
        return types;
    }

    private static byte[]? GetData(string mimeType)
    {
        nuint size;
        nint data = SDL_GetClipboardData(mimeType, &size);
        if (data == 0)
        {
            return null;
        }

        try
        {
            return new ReadOnlySpan<byte>((void*)data, (int)size).ToArray();
        }
        finally
        {
            SDL_free(data);
        }
    }

    // SDL calls these on the UI thread while it pumps events (another application pastes) or from SDL_GetClipboardData.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint DataCallback(nint userdata, byte* mimeType, nuint* size)
    {
        *size = 0;
        try
        {
            if (mimeType is null || GCHandle.FromIntPtr(userdata).Target is not Published published)
            {
                return 0;
            }

            return published.Get(SdlPlatform.Utf8(mimeType), size);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"WinForms-NT: clipboard: {ex}");
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Cleanup(nint userdata)
    {
        try
        {
            if (GCHandle.FromIntPtr(userdata).Target is Published published)
            {
                if (s_published == published)
                {
                    s_published = null;
                }

                published.Free();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"WinForms-NT: clipboard: {ex}");
        }
    }

    /// <summary>Published content and the native copies of its formats (alive until SDL cancels the content).</summary>
    private sealed class Published(PlatformDataContent content)
    {
        private readonly Dictionary<string, (nint Data, nuint Size)> _buffers = [];
        private bool _freed;

        internal PlatformDataContent Content { get; } = content;

        internal GCHandle Handle { get; set; }

        internal nint Get(string mimeType, nuint* size)
        {
            if (!_buffers.TryGetValue(mimeType, out (nint Data, nuint Size) buffer))
            {
                if (SdlDataFormats.Encode(Content, mimeType) is not { } bytes)
                {
                    return 0;
                }

                buffer = ((nint)NativeMemory.Alloc((nuint)Math.Max(1, bytes.Length)), (nuint)bytes.Length);
                bytes.CopyTo(new Span<byte>((void*)buffer.Data, bytes.Length));
                _buffers[mimeType] = buffer;
            }

            *size = buffer.Size;
            return buffer.Data;
        }

        internal void Free()
        {
            if (_freed)
            {
                return;
            }

            _freed = true;
            foreach ((nint data, _) in _buffers.Values)
            {
                NativeMemory.Free((void*)data);
            }

            _buffers.Clear();
            if (Handle.IsAllocated)
            {
                Handle.Free();
            }
        }
    }
}
