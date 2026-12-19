// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The MIME types WinForms-NT exchanges with other applications on Linux (the clipboard through SDL, X11 drag and
///  drop) and the conversions between them and <see cref="PlatformDataContent"/>: UTF-8 text, HTML (the Windows
///  CF_HTML header that <see cref="DataFormats.Html"/> carries is removed on the way out and added on the way in), RTF,
///  PNG images (other image types are converted to PNG when read) and file lists (<c>text/uri-list</c>). No native code.
/// </summary>
internal static class SdlDataFormats
{
    internal const string TextUtf8 = "text/plain;charset=utf-8";
    internal const string TextPlain = "text/plain";
    internal const string Utf8String = "UTF8_STRING";
    internal const string String = "STRING";
    internal const string Text = "TEXT";
    internal const string Html = "text/html";
    internal const string Rtf = "text/rtf";
    internal const string RtfApplication = "application/rtf";
    internal const string RichText = "text/richtext";
    internal const string Png = "image/png";
    internal const string UriList = "text/uri-list";
    internal const string GnomeCopiedFiles = "x-special/gnome-copied-files";

    /// <summary>The text types, best first (the X11 names too: SDL and other toolkits offer both).</summary>
    internal static readonly string[] TextTypes = [TextUtf8, Utf8String, TextPlain, Text, String];

    /// <summary>The image types read (and converted to PNG) when no PNG is offered, best first.</summary>
    internal static readonly string[] ImageTypes =
        [Png, "image/bmp", "image/x-bmp", "image/x-MS-bmp", "image/jpeg", "image/jpg", "image/gif", "image/tiff", "image/webp"];

    /// <summary>The MIME types offered for <paramref name="content"/>, in the order of preference.</summary>
    internal static List<string> MimeTypes(PlatformDataContent content)
    {
        List<string> types = [];
        if (content.Files is { Count: > 0 })
        {
            types.Add(UriList);
            types.Add(GnomeCopiedFiles);
        }

        if (content.Html is not null)
        {
            types.Add(Html);
        }

        if (content.Rtf is not null)
        {
            types.Add(Rtf);
            types.Add(RtfApplication);
        }

        if (content.Png is not null)
        {
            types.Add(Png);
        }

        if (content.Text is not null)
        {
            types.AddRange(TextTypes);
        }

        return types;
    }

    /// <summary>The bytes of <paramref name="content"/> in <paramref name="mimeType"/>, or <see langword="null"/> when it is not offered.</summary>
    internal static byte[]? Encode(PlatformDataContent content, string mimeType)
    {
        switch (mimeType)
        {
            case TextUtf8 or Utf8String or TextPlain or Text when content.Text is not null:
                return Encoding.UTF8.GetBytes(content.Text);
            case String when content.Text is not null:
                return Encoding.Latin1.GetBytes(content.Text);
            case Html when content.Html is not null:
                return Encoding.UTF8.GetBytes(HtmlFromClipboardFormat(content.Html));
            case Rtf or RtfApplication when content.Rtf is not null:
                // RTF is 7-bit by design; characters beyond it are escaped by the writers. Keep anything else as is.
                return Encoding.UTF8.GetBytes(content.Rtf);
            case Png when content.Png is not null:
                return content.Png;
            case UriList when content.Files is { Count: > 0 } files:
                return Encoding.UTF8.GetBytes(WriteUriList(files));
            case GnomeCopiedFiles when content.Files is { Count: > 0 } files:
                return Encoding.UTF8.GetBytes("copy\n" + WriteUriList(files).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n'));
            default:
                return null;
        }
    }

    /// <summary>
    ///  Reads everything WinForms-NT understands among <paramref name="available"/> (the MIME types offered by the other
    ///  application), one type per format, through <paramref name="read"/>.
    /// </summary>
    internal static PlatformDataContent Decode(IReadOnlyCollection<string> available, Func<string, byte[]?> read)
    {
        string? text = null;
        if (Pick(available, TextTypes) is { } textType && read(textType) is { } textBytes)
        {
            text = DecodeText(textBytes, textType);
        }

        IReadOnlyList<string>? files = null;
        if (available.Contains(UriList) && read(UriList) is { } uriBytes)
        {
            (List<string> paths, List<string> others) = ParseUriList(DecodeText(uriBytes, UriList));
            files = paths.Count > 0 ? paths : null;

            // Links (a URL dragged from a browser) are text when the application offers no text.
            if (text is null && others.Count > 0)
            {
                text = string.Join("\r\n", others);
            }
        }
        else if (available.Contains(GnomeCopiedFiles) && read(GnomeCopiedFiles) is { } gnomeBytes)
        {
            files = ParseGnomeCopiedFiles(DecodeText(gnomeBytes, GnomeCopiedFiles));
        }

        string? html = null;
        if (available.Contains(Html) && read(Html) is { } htmlBytes)
        {
            html = HtmlToClipboardFormat(DecodeText(htmlBytes, Html));
        }

        string? rtf = null;
        if (Pick(available, [Rtf, RtfApplication, RichText]) is { } rtfType && read(rtfType) is { } rtfBytes)
        {
            rtf = DecodeText(rtfBytes, rtfType);
        }

        byte[]? png = null;
        if (Pick(available, ImageTypes) is { } imageType && read(imageType) is { Length: > 0 } imageBytes)
        {
            png = imageType == Png ? imageBytes : ToPng(imageBytes);
        }

        return new PlatformDataContent { Text = text, Files = files, Html = html, Rtf = rtf, Png = png };
    }

    /// <summary>The first of <paramref name="preferred"/> that is <paramref name="available"/> (MIME types compare without case).</summary>
    internal static string? Pick(IReadOnlyCollection<string> available, IEnumerable<string> preferred)
    {
        foreach (string type in preferred)
        {
            foreach (string offered in available)
            {
                if (string.Equals(offered, type, StringComparison.OrdinalIgnoreCase))
                {
                    return offered;
                }
            }
        }

        return null;
    }

    /// <summary>
    ///  Decodes text of <paramref name="mimeType"/>: UTF-8 (UTF-16 when it starts with a byte order mark or looks like
    ///  UTF-16, as some browsers publish <c>text/html</c>), Latin-1 for the X11 <c>STRING</c> type. A trailing NUL is
    ///  removed.
    /// </summary>
    internal static string DecodeText(byte[] bytes, string mimeType)
    {
        string text;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            text = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }
        else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }
        else if (bytes.Length >= 4 && bytes.Length % 2 == 0 && bytes[1] == 0 && bytes[3] == 0 && bytes[0] != 0)
        {
            text = Encoding.Unicode.GetString(bytes);
        }
        else
        {
            text = mimeType == String ? Encoding.Latin1.GetString(bytes) : Encoding.UTF8.GetString(bytes);
        }

        return text.TrimEnd('\0');
    }

    /// <summary>Converts an image (BMP, JPEG, GIF, TIFF, WebP...) to PNG, or returns <see langword="null"/> when it cannot be decoded.</summary>
    internal static byte[]? ToPng(byte[] image)
    {
        try
        {
            using MemoryStream input = new(image);
            using Bitmap bitmap = new(input);
            using MemoryStream output = new();
            bitmap.Save(output, ImageFormat.Png);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or NotSupportedException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A <c>text/uri-list</c> (RFC 2483: one URI per line, CRLF) of file paths.</summary>
    internal static string WriteUriList(IEnumerable<string> paths)
    {
        StringBuilder builder = new();
        foreach (string path in paths)
        {
            builder.Append(FileUri(path)).Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>The <c>file://</c> URI of an absolute path, its bytes outside the unreserved characters percent-encoded (UTF-8).</summary>
    internal static string FileUri(string path)
    {
        StringBuilder builder = new("file://");
        if (!path.StartsWith('/'))
        {
            builder.Append('/');
        }

        foreach (byte b in Encoding.UTF8.GetBytes(path.Replace('\\', '/')))
        {
            char c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '~')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///  Splits a <c>text/uri-list</c> into the local file paths (<c>file:</c> URIs on this host) and the other URIs.
    ///  Comment lines (<c>#</c>) and blank lines are skipped.
    /// </summary>
    internal static (List<string> Files, List<string> Others) ParseUriList(string list)
    {
        List<string> files = [];
        List<string> others = [];
        foreach (string raw in list.Split('\n'))
        {
            string line = raw.Trim('\r', ' ', '\t', '\0');
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (PathFromUri(line) is { } path)
            {
                files.Add(path);
            }
            else
            {
                others.Add(line);
            }
        }

        return (files, others);
    }

    /// <summary>The local path of a <c>file:</c> URI (<c>file:///p</c>, <c>file://localhost/p</c>, <c>file:/p</c>), or <see langword="null"/>.</summary>
    internal static string? PathFromUri(string uri)
    {
        if (!uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string rest = uri[5..];
        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            int slash = rest.IndexOf('/', 2);
            if (slash < 0)
            {
                return null;
            }

            string host = rest[2..slash];
            if (host.Length > 0 && !host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                && !host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            rest = rest[slash..];
        }

        if (!rest.StartsWith('/'))
        {
            return null;
        }

        return PercentDecode(rest);
    }

    private static string PercentDecode(string text)
    {
        if (!text.Contains('%', StringComparison.Ordinal))
        {
            return text;
        }

        List<byte> bytes = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '%' && i + 2 < text.Length
                && byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte value))
            {
                bytes.Add(value);
                i += 2;
            }
            else
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(text[i].ToString()));
            }
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }

    /// <summary>The paths of <c>x-special/gnome-copied-files</c> (<c>copy</c> or <c>cut</c>, then one URI per line).</summary>
    internal static List<string>? ParseGnomeCopiedFiles(string text)
    {
        string[] lines = text.Split('\n');
        int start = lines.Length > 0 && lines[0].Trim() is "copy" or "cut" ? 1 : 0;
        (List<string> files, _) = ParseUriList(string.Join('\n', lines.Skip(start)));
        return files.Count > 0 ? files : null;
    }

    /// <summary>
    ///  The HTML fragment of the Windows HTML clipboard format (<c>Version:0.9 StartHTML:… EndHTML:…</c>, byte offsets in
    ///  UTF-8), which <see cref="DataFormats.Html"/> carries; plain HTML is returned as it is.
    /// </summary>
    internal static string HtmlFromClipboardFormat(string text)
    {
        if (!text.StartsWith("Version:", StringComparison.Ordinal))
        {
            return text;
        }

        int start = HeaderValue(text, "StartHTML:");
        int end = HeaderValue(text, "EndHTML:");
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (start < 0 || start > bytes.Length)
        {
            int tag = text.IndexOf('<', StringComparison.Ordinal);
            return tag >= 0 ? text[tag..] : text;
        }

        if (end < start || end > bytes.Length)
        {
            end = bytes.Length;
        }

        return Encoding.UTF8.GetString(bytes, start, end - start);
    }

    /// <summary>Wraps HTML in the Windows HTML clipboard format, the whole document being the fragment unless it has fragment markers.</summary>
    internal static string HtmlToClipboardFormat(string html)
    {
        const string StartMarker = "<!--StartFragment-->";
        const string EndMarker = "<!--EndFragment-->";
        if (html.StartsWith("Version:", StringComparison.Ordinal))
        {
            return html;
        }

        if (!html.Contains(StartMarker, StringComparison.Ordinal))
        {
            int body = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            int bodyEnd = body >= 0 ? html.IndexOf('>', body) : -1;
            int close = html.LastIndexOf("</body", StringComparison.OrdinalIgnoreCase);
            if (body >= 0 && bodyEnd > body && close > bodyEnd)
            {
                html = html[..(bodyEnd + 1)] + StartMarker + html[(bodyEnd + 1)..close] + EndMarker + html[close..];
            }
            else
            {
                html = "<html><body>" + StartMarker + html + EndMarker + "</body></html>";
            }
        }

        const string Header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        int headerLength = string.Format(CultureInfo.InvariantCulture, Header, 0, 0, 0, 0).Length;
        int startFragment = headerLength + Encoding.UTF8.GetByteCount(html[..(html.IndexOf(StartMarker, StringComparison.Ordinal) + StartMarker.Length)]);
        int endFragment = headerLength + Encoding.UTF8.GetByteCount(html[..html.IndexOf(EndMarker, StringComparison.Ordinal)]);
        int endHtml = headerLength + Encoding.UTF8.GetByteCount(html);
        return string.Format(CultureInfo.InvariantCulture, Header, headerLength, endHtml, startFragment, endFragment) + html;
    }

    private static int HeaderValue(string text, string name)
    {
        int index = text.IndexOf(name, StringComparison.Ordinal);
        if (index < 0)
        {
            return -1;
        }

        index += name.Length;
        int end = index;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        return int.TryParse(text.AsSpan(index, end - index), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;
    }
}
