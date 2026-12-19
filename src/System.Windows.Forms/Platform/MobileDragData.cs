// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The platform-neutral part of drag and drop on the mobile backends (Android <c>View.startDragAndDrop</c> and
///  <c>OnDragListener</c>, iOS <c>UIDragInteraction</c> and <c>UIDropInteraction</c>): the formats a drag announces
///  (MIME types on Android, uniform type identifiers on iOS), the content shown to the drop targets while the data is
///  not available yet (both platforms give it only when it is dropped), the conversions of the dropped data and the
///  effects. Pure functions, unit tested.
/// </summary>
internal static class MobileDragData
{
    /// <summary>The MIME type of plain text.</summary>
    internal const string TextMime = "text/plain";

    /// <summary>The MIME type of HTML.</summary>
    internal const string HtmlMime = "text/html";

    /// <summary>The MIME type of PNG images.</summary>
    internal const string PngMime = "image/png";

    /// <summary>The uniform type identifier of UTF-8 text.</summary>
    internal const string TextType = "public.utf8-plain-text";

    /// <summary>The uniform type identifier of HTML.</summary>
    internal const string HtmlType = "public.html";

    /// <summary>The uniform type identifier of RTF.</summary>
    internal const string RtfType = "public.rtf";

    /// <summary>The uniform type identifier of PNG images.</summary>
    internal const string PngType = "public.png";

    /// <summary>The formats WinForms-NT reads from a drag.</summary>
    [Flags]
    internal enum Kinds
    {
        None = 0,
        Text = 1,
        Html = 2,
        Rtf = 4,
        Image = 8,
        File = 16,
        Url = 32,
    }

    private static readonly string[] s_textTypes =
    [
        "public.utf8-plain-text", "public.plain-text", "public.text", "public.utf16-plain-text",
        "public.utf16-external-plain-text",
    ];

    private static readonly string[] s_imageTypes =
    [
        "public.png", "public.jpeg", "public.heic", "public.heif", "public.tiff", "com.compuserve.gif",
        "com.microsoft.bmp", "org.webmproject.webp", "public.image", "public.camera-raw-image",
    ];

    /// <summary>The formats of an Android drag announced by the MIME types of its <c>ClipDescription</c>.</summary>
    internal static Kinds FromMimeTypes(IEnumerable<string> mimeTypes)
    {
        Kinds kinds = Kinds.None;
        bool other = false;
        foreach (string mime in mimeTypes)
        {
            string type = mime.Split(';')[0].Trim().ToLowerInvariant();
            switch (type)
            {
                case TextMime:
                    kinds |= Kinds.Text;
                    break;
                case HtmlMime:
                    kinds |= Kinds.Html | Kinds.Text;
                    break;
                case "text/rtf" or "application/rtf":
                    kinds |= Kinds.Rtf;
                    break;
                case "text/uri-list":
                    kinds |= Kinds.Url;
                    break;
                case "text/vnd.android.intent" or "":
                    break;
                default:
                    if (type.StartsWith("image/", StringComparison.Ordinal))
                    {
                        kinds |= Kinds.Image | Kinds.File;
                    }
                    else
                    {
                        // A content URI of any other type (a document, a CSV file...): a file once dropped.
                        other = true;
                    }

                    break;
            }
        }

        return other ? kinds | Kinds.File : kinds;
    }

    /// <summary>
    ///  The formats of one iOS drag item (an <c>NSItemProvider</c>) announced by its registered type identifiers. An item
    ///  with none of the known types (a PDF document, a type private to an app, the dynamic type of an unknown file
    ///  extension...) is a file.
    /// </summary>
    internal static Kinds FromTypeIdentifiers(IEnumerable<string> typeIdentifiers)
    {
        Kinds kinds = Kinds.None;
        bool other = false;
        foreach (string type in typeIdentifiers)
        {
            if (Array.IndexOf(s_textTypes, type) >= 0)
            {
                kinds |= Kinds.Text;
            }
            else if (type == HtmlType)
            {
                kinds |= Kinds.Html | Kinds.Text;
            }
            else if (type == RtfType)
            {
                kinds |= Kinds.Rtf;
            }
            else if (Array.IndexOf(s_imageTypes, type) >= 0)
            {
                kinds |= Kinds.Image;
            }
            else if (type == "public.file-url")
            {
                kinds |= Kinds.File;
            }
            else if (type == "public.url")
            {
                kinds |= Kinds.Url;
            }
            else
            {
                other = true;
            }
        }

        return kinds == Kinds.None && other ? Kinds.File : kinds;
    }

    /// <summary>The type identifier an iOS item is read as for a format, among those it registered, or <see langword="null"/>.</summary>
    internal static string? PickTypeIdentifier(IReadOnlyList<string> registered, Kinds kind)
    {
        string[] preferred = kind switch
        {
            Kinds.Text => s_textTypes,
            Kinds.Html => [HtmlType],
            Kinds.Rtf => [RtfType],
            Kinds.Image => s_imageTypes,
            Kinds.Url => ["public.url"],
            _ => [],
        };
        foreach (string type in preferred)
        {
            if (registered.Contains(type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    ///  The content the drop targets see while the data is not available yet (<see cref="PlatformDataContent.IsPending"/>):
    ///  empty values for the formats the drag announces, so that <see cref="IDataObject.GetDataPresent(string)"/> answers.
    /// </summary>
    internal static PlatformDataContent PendingContent(Kinds kinds) => new()
    {
        IsPending = true,
        Text = (kinds & (Kinds.Text | Kinds.Url)) != 0 ? string.Empty : null,
        Html = (kinds & Kinds.Html) != 0 ? string.Empty : null,
        Rtf = (kinds & Kinds.Rtf) != 0 ? string.Empty : null,
        Png = (kinds & Kinds.Image) != 0 ? [] : null,
        Files = (kinds & Kinds.File) != 0 ? [] : null,
    };

    /// <summary>The MIME types of the <c>ClipDescription</c> of a drag started by the application (Android).</summary>
    internal static string[] MimeTypes(PlatformDataContent content)
    {
        List<string> types = [];
        if (content.Html is not null)
        {
            types.Add(HtmlMime);
        }

        if (content.Text is not null || content.Html is not null)
        {
            types.Add(TextMime);
        }

        if (content.Png is not null)
        {
            types.Add(PngMime);
        }

        foreach (string file in content.Files ?? [])
        {
            types.Add(NTMimeTypes.FromFileName(file));
        }

        return [.. types.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    ///  The effects a drop target may choose for a drag of another application: a copy (Android and iOS hand the data
    ///  over and only tell the source whether it was accepted).
    /// </summary>
    internal const DragDropEffects ExternalAllowedEffects = DragDropEffects.Copy;

    /// <summary>
    ///  The effect <see cref="Control.DoDragDrop(object, DragDropEffects)"/> returns when another application ended the
    ///  drag: the copy when it accepted the data (or the first effect the source allows), else none.
    /// </summary>
    internal static DragDropEffects ExternalResult(bool accepted, DragDropEffects allowed)
    {
        if (!accepted)
        {
            return DragDropEffects.None;
        }

        foreach (DragDropEffects effect in (ReadOnlySpan<DragDropEffects>)[DragDropEffects.Copy, DragDropEffects.Move, DragDropEffects.Link])
        {
            if ((allowed & effect) != 0)
            {
                return effect;
            }
        }

        return DragDropEffects.None;
    }

    /// <summary>The iOS <c>UIDropOperation</c> values.</summary>
    internal enum DropOperation : ulong
    {
        Cancel = 0,
        Forbidden = 1,
        Copy = 2,
        Move = 3,
    }

    /// <summary>The <c>UIDropOperation</c> proposed for the effect a drop target chose (a link is a copy).</summary>
    internal static DropOperation ToDropOperation(DragDropEffects effect)
        => (effect & DragDropEffects.Copy) != 0 ? DropOperation.Copy
            : (effect & DragDropEffects.Move) != 0 ? DropOperation.Move
            : (effect & DragDropEffects.Link) != 0 ? DropOperation.Copy
            : DropOperation.Cancel;

    /// <summary>The effect of a <c>UIDropOperation</c> (the end of a drag session).</summary>
    internal static DragDropEffects FromDropOperation(DropOperation operation) => operation switch
    {
        DropOperation.Copy => DragDropEffects.Copy,
        DropOperation.Move => DragDropEffects.Move,
        _ => DragDropEffects.None,
    };

    /// <summary>
    ///  The effects a target may choose for an iOS drop session: those of the application's own drag, or a copy (and a
    ///  move when the source allows it) for another application.
    /// </summary>
    internal static DragDropEffects SessionAllowedEffects(DragDropEffects? ownDrag, bool allowsMove)
        => ownDrag ?? (ExternalAllowedEffects | (allowsMove ? DragDropEffects.Move : DragDropEffects.None));

    /// <summary>
    ///  The HTML clipboard format (<see cref="DataFormats.Html"/>, the CF_HTML header with UTF-8 offsets) of the HTML of
    ///  a drag: the body of a document, or the whole text, is the fragment.
    /// </summary>
    internal static string HtmlToClipboardFormat(string html)
    {
        if (html.StartsWith("Version:", StringComparison.Ordinal))
        {
            return html;
        }

        int body = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
        int bodyEnd = body >= 0 ? html.IndexOf('>', body) : -1;
        int close = html.LastIndexOf("</body", StringComparison.OrdinalIgnoreCase);
        string fragment = body >= 0 && bodyEnd > body && close > bodyEnd ? html[(bodyEnd + 1)..close] : html;
        return NTCfHtml.Wrap(fragment);
    }

    /// <summary>The HTML given to other applications for <see cref="DataFormats.Html"/> (the fragment of the CF_HTML text).</summary>
    internal static string HtmlFromClipboardFormat(string clipboardHtml) => NTCfHtml.Unwrap(clipboardHtml);

    /// <summary>Text from bytes: UTF-8 unless they start with a UTF-16 byte order mark or the type says UTF-16.</summary>
    internal static string DecodeText(byte[] bytes, bool utf16 = false)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).TrimEnd('\0');
        }

        return (utf16 ? Encoding.Unicode.GetString(bytes) : Encoding.UTF8.GetString(bytes)).TrimEnd('\0');
    }

    /// <summary>Converts an image (JPEG, GIF, BMP, TIFF, WebP...) to PNG, or returns <see langword="null"/> when it cannot be decoded.</summary>
    internal static byte[]? ToPng(byte[] image)
    {
        if (image.Length >= 8 && image[0] == 0x89 && image[1] == (byte)'P' && image[2] == (byte)'N' && image[3] == (byte)'G')
        {
            return image;
        }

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

    /// <summary>
    ///  A new folder for the files of one drop (under the application's temporary or cache folder), so that dropped
    ///  files keep their names.
    /// </summary>
    internal static string CreateDropDirectory(string root)
    {
        string directory = Path.Combine(root, "winformsnt-drop", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    ///  The path of a dropped file in <paramref name="directory"/>: its suggested name without folders or invalid
    ///  characters (or <c>item</c>), with the extension of its MIME type when it has none, made unique.
    /// </summary>
    internal static string DropFilePath(string directory, string? suggestedName, string? mimeType)
    {
        // Replace the characters no file system accepts before taking the file name, so that
        // "a:b.txt" does not lose "a:" as a drive on Windows; only '/' and '\\' separate folders.
        string suggested = suggestedName ?? string.Empty;
        StringBuilder clean = new(suggested.Length);
        foreach (char c in suggested)
        {
            clean.Append(c == '\\' ? '/' : c < 32 || c is ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c);
        }

        string name = clean.ToString();
        name = name[(name.LastIndexOf('/') + 1)..].Trim().TrimStart('.');
        if (name.Length == 0)
        {
            name = "item";
        }

        if (!Path.HasExtension(name) && NTMimeTypes.ToExtension(mimeType?.Split(';')[0].Trim()) is { } extension)
        {
            name += "." + extension;
        }

        string path = Path.Combine(directory, name);
        for (int i = 2; File.Exists(path) || Directory.Exists(path); i++)
        {
            path = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        }

        return path;
    }

    /// <summary>Collects the data of the items of a drop into a <see cref="PlatformDataContent"/>.</summary>
    internal sealed class ContentBuilder
    {
        private readonly List<string> _texts = [];
        private readonly List<string> _files = [];
        private readonly List<string> _links = [];
        private string? _html;
        private string? _rtf;
        private byte[]? _png;

        /// <summary>Adds the text of an item (the texts of several items are joined by new lines).</summary>
        public void AddText(string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                _texts.Add(text);
            }
        }

        /// <summary>Adds HTML (the first one is kept), as a document or a fragment.</summary>
        public void AddHtml(string? html)
        {
            if (!string.IsNullOrEmpty(html))
            {
                _html ??= HtmlToClipboardFormat(html);
            }
        }

        /// <summary>Adds rich text (the first one is kept).</summary>
        public void AddRtf(string? rtf)
        {
            if (!string.IsNullOrEmpty(rtf))
            {
                _rtf ??= rtf;
            }
        }

        /// <summary>Adds an image in any format SDM decodes (the first one is kept, as PNG).</summary>
        public void AddImage(byte[]? image)
        {
            if (_png is null && image is { Length: > 0 })
            {
                _png = ToPng(image);
            }
        }

        /// <summary>Adds a local file.</summary>
        public void AddFile(string path) => _files.Add(path);

        /// <summary>Adds a link that is not a local file: it is the text when there is no other text.</summary>
        public void AddLink(string? uri)
        {
            if (!string.IsNullOrEmpty(uri))
            {
                _links.Add(uri);
            }
        }

        /// <summary>The content of the items added.</summary>
        public PlatformDataContent Build() => new()
        {
            Text = _texts.Count > 0 ? string.Join(Environment.NewLine, _texts) : _links.Count > 0 ? string.Join(Environment.NewLine, _links) : null,
            Html = _html,
            Rtf = _rtf,
            Png = _png,
            Files = _files.Count > 0 ? [.. _files] : null,
        };
    }
}
