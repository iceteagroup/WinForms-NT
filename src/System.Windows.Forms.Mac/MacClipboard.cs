// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>The general pasteboard: text, PNG/TIFF images, file URLs, HTML and RTF.</summary>
internal sealed class MacClipboard : IPlatformClipboard
{
    private const string TextType = "public.utf8-plain-text";
    private const string PngType = "public.png";
    private const string TiffType = "public.tiff";
    private const string HtmlType = "public.html";
    private const string RtfType = "public.rtf";
    private const string FileUrlType = "public.file-url";

    private nint _ownChangeCount = -1;

    private static nint Pasteboard => ObjC.Send(ObjC.Class("NSPasteboard"), "generalPasteboard");

    public bool? IsOwnedByApplication => ObjC.Send(Pasteboard, "changeCount") == _ownChangeCount;

    public void SetContent(PlatformDataContent content)
    {
        using AutoreleasePool pool = new();
        nint pasteboard = Pasteboard;
        ObjC.Send(pasteboard, "clearContents");
        ObjC.SendReturnBool(pasteboard, "writeObjects:", Writers(content));
        _ownChangeCount = ObjC.Send(pasteboard, "changeCount");
    }

    /// <summary>
    ///  The pasteboard writers (autoreleased) of a content: one <c>NSPasteboardItem</c> with the text, HTML, RTF and PNG
    ///  representations, then one <c>NSURL</c> per file.
    /// </summary>
    internal static nint Writers(PlatformDataContent content)
    {
        nint writers = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        if (content.Text is not null || content.Html is not null || content.Rtf is not null || content.Png is not null)
        {
            nint item = ObjC.Send(ObjC.New("NSPasteboardItem"), "autorelease");
            if (content.Text is not null)
            {
                ObjC.SendReturnBool(item, "setString:forType:", ObjC.NSString(content.Text), ObjC.NSString(TextType));
            }

            if (content.Html is not null)
            {
                ObjC.SendReturnBool(item, "setString:forType:", ObjC.NSString(MacGeometry.HtmlFromClipboardFormat(content.Html)), ObjC.NSString(HtmlType));
            }

            if (content.Rtf is not null)
            {
                ObjC.SendReturnBool(item, "setString:forType:", ObjC.NSString(content.Rtf), ObjC.NSString(RtfType));
            }

            if (content.Png is not null)
            {
                ObjC.SendReturnBool(item, "setData:forType:", ObjC.NSData(content.Png), ObjC.NSString(PngType));
            }

            ObjC.Send(writers, "addObject:", item);
        }

        if (content.Files is { Count: > 0 } files)
        {
            foreach (string file in files)
            {
                ObjC.Send(writers, "addObject:", ObjC.Send(ObjC.Class("NSURL"), "fileURLWithPath:", ObjC.NSString(file)));
            }
        }

        return writers;
    }

    /// <summary>Everything WinForms-NT understands on a pasteboard (the clipboard or a drag).</summary>
    internal static PlatformDataContent ReadContent(nint pasteboard)
    {
        string? html = ReadString(pasteboard, HtmlType);
        return new PlatformDataContent
        {
            Text = ReadString(pasteboard, TextType),
            Html = html is null ? null : MacGeometry.HtmlToClipboardFormat(html),
            Rtf = ReadString(pasteboard, RtfType),
            Png = ReadImage(pasteboard),
            Files = ReadFileUrls(pasteboard),
        };
    }

    private static string? ReadString(nint pasteboard, string type)
        => ObjC.ToManagedString(ObjC.Send(pasteboard, "stringForType:", ObjC.NSString(type)));

    private static void SetString(nint pasteboard, string text, string type)
        => ObjC.SendReturnBool(pasteboard, "setString:forType:", ObjC.NSString(text), ObjC.NSString(type));

    private static string? GetString(string type)
    {
        using AutoreleasePool pool = new();
        return ObjC.ToManagedString(ObjC.Send(Pasteboard, "stringForType:", ObjC.NSString(type)));
    }

    public string? GetText() => GetString(TextType);

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText()
    {
        using AutoreleasePool pool = new();
        nint types = ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", ObjC.NSString(TextType));
        return ObjC.Send(Pasteboard, "availableTypeFromArray:", types) != 0;
    }

    public string? GetHtml() => GetString(HtmlType) is { } html ? MacGeometry.HtmlToClipboardFormat(html) : null;

    public string? GetRtf() => GetString(RtfType);

    public IReadOnlyList<string>? GetFileDropList()
    {
        using AutoreleasePool pool = new();
        return ReadFileUrls(Pasteboard);
    }

    /// <summary>The paths of the file URLs on a pasteboard (the clipboard or a drag), or <see langword="null"/>.</summary>
    internal static List<string>? ReadFileUrls(nint pasteboard)
    {
        nint items = ObjC.Send(pasteboard, "pasteboardItems");
        nint count = items == 0 ? 0 : ObjC.Send(items, "count");
        List<string> files = [];
        for (nint i = 0; i < count; i++)
        {
            string? url = ObjC.ToManagedString(ObjC.Send(ObjC.Send(items, "objectAtIndex:", i), "stringForType:", ObjC.NSString(FileUrlType)));
            if (url is not null)
            {
                string? path = ObjC.ToManagedString(ObjC.Send(ObjC.Send(ObjC.Class("NSURL"), "URLWithString:", ObjC.NSString(url)), "path"));
                if (!string.IsNullOrEmpty(path))
                {
                    files.Add(path);
                }
            }
        }

        return files.Count > 0 ? files : null;
    }

    public byte[]? GetImage()
    {
        using AutoreleasePool pool = new();
        return ReadImage(Pasteboard);
    }

    private static byte[]? ReadImage(nint pasteboard)
    {
        nint data = ObjC.Send(pasteboard, "dataForType:", ObjC.NSString(PngType));
        if (data == 0)
        {
            // Screenshots and most applications publish TIFF: convert it to PNG.
            nint tiff = ObjC.Send(pasteboard, "dataForType:", ObjC.NSString(TiffType));
            nint rep = tiff == 0 ? 0 : ObjC.Send(ObjC.Class("NSBitmapImageRep"), "imageRepWithData:", tiff);
            data = rep == 0 ? 0 : ObjC.Send(rep, "representationUsingType:properties:", 4 /* NSBitmapImageFileTypePNG */, ObjC.Send(ObjC.Class("NSDictionary"), "dictionary"));
        }

        return data == 0 ? null : ToBytes(data);
    }

    private static unsafe byte[] ToBytes(nint data)
    {
        int length = (int)ObjC.Send(data, "length");
        byte[] bytes = new byte[length];
        if (length > 0)
        {
            new ReadOnlySpan<byte>((void*)ObjC.Send(data, "bytes"), length).CopyTo(bytes);
        }

        return bytes;
    }

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public void Clear()
    {
        using AutoreleasePool pool = new();
        ObjC.Send(Pasteboard, "clearContents");
        _ownChangeCount = ObjC.Send(Pasteboard, "changeCount");
    }
}
