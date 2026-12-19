// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Sdl;

namespace System.Windows.Forms.Tests;

/// <summary>The pure parts of the SDL3 backend's clipboard and X11 drag and drop (no SDL or X server needed).</summary>
public class SdlBackendTests
{
    // -------------------------------------------------------------------------------------------------------------
    // MIME types
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void MimeTypes_ListEveryFormatOfTheContent()
    {
        PlatformDataContent content = new() { Text = "t", Html = "<b>h</b>", Rtf = "{\\rtf1}", Png = [1, 2], Files = ["/a"] };
        List<string> types = SdlDataFormats.MimeTypes(content);
        Assert.Equal(
            ["text/uri-list", "x-special/gnome-copied-files", "text/html", "text/rtf", "application/rtf", "image/png",
             "text/plain;charset=utf-8", "UTF8_STRING", "text/plain", "TEXT", "STRING"],
            types);
        Assert.Empty(SdlDataFormats.MimeTypes(new PlatformDataContent()));
        Assert.Equal(SdlDataFormats.TextTypes, SdlDataFormats.MimeTypes(new PlatformDataContent { Text = "x" }));
    }

    [Fact]
    public void Encode_ConvertsEachType()
    {
        PlatformDataContent content = new()
        {
            Text = "Héllo",
            Html = SdlDataFormats.HtmlToClipboardFormat("<b>é</b>"),
            Rtf = "{\\rtf1 x}",
            Png = [137, 80],
            Files = ["/tmp/a b.txt", "/tmp/ü"],
        };
        Assert.Equal("Héllo", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "text/plain;charset=utf-8")!));
        Assert.Equal("Héllo", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "UTF8_STRING")!));
        Assert.Equal([0x48, 0xE9, 0x6C, 0x6C, 0x6F], SdlDataFormats.Encode(content, "STRING"));
        Assert.Contains("<!--StartFragment--><b>é</b><!--EndFragment-->", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "text/html")!), StringComparison.Ordinal);
        Assert.DoesNotContain("Version:", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "text/html")!), StringComparison.Ordinal);
        Assert.Equal("{\\rtf1 x}", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "application/rtf")!));
        Assert.Equal([137, 80], SdlDataFormats.Encode(content, "image/png"));
        Assert.Equal("file:///tmp/a%20b.txt\r\nfile:///tmp/%C3%BC\r\n", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "text/uri-list")!));
        Assert.Equal("copy\nfile:///tmp/a%20b.txt\nfile:///tmp/%C3%BC", Encoding.UTF8.GetString(SdlDataFormats.Encode(content, "x-special/gnome-copied-files")!));
        Assert.Null(SdlDataFormats.Encode(content, "image/jpeg"));
        Assert.Null(SdlDataFormats.Encode(new PlatformDataContent(), "text/plain"));
    }

    [Fact]
    public void Decode_ReadsOneTypePerFormat()
    {
        Dictionary<string, byte[]> offered = new()
        {
            ["TEXT"] = Encoding.UTF8.GetBytes("worse"),
            ["UTF8_STRING"] = Encoding.UTF8.GetBytes("best ü\0"),
            ["text/uri-list"] = Encoding.UTF8.GetBytes("# comment\r\nfile:///tmp/x%20y\r\nhttp://example.com/\r\n"),
            ["text/html"] = Encoding.UTF8.GetBytes("<p>p</p>"),
            ["application/rtf"] = Encoding.UTF8.GetBytes("{\\rtf1}"),
        };
        List<string> read = [];
        PlatformDataContent content = SdlDataFormats.Decode(offered.Keys, type =>
        {
            read.Add(type);
            return offered[type];
        });
        Assert.Equal("best ü", content.Text);
        Assert.Equal(["/tmp/x y"], content.Files);
        Assert.Equal("<p>p</p>", SdlDataFormats.HtmlFromClipboardFormat(content.Html!).Replace("<!--StartFragment-->", string.Empty, StringComparison.Ordinal).Replace("<!--EndFragment-->", string.Empty, StringComparison.Ordinal).Replace("<html><body>", string.Empty, StringComparison.Ordinal).Replace("</body></html>", string.Empty, StringComparison.Ordinal));
        Assert.StartsWith("Version:0.9", content.Html, StringComparison.Ordinal);
        Assert.Equal("{\\rtf1}", content.Rtf);
        Assert.Null(content.Png);
        Assert.DoesNotContain("TEXT", read);
    }

    [Fact]
    public void Decode_LinksBecomeTextWithoutText()
    {
        Dictionary<string, byte[]> offered = new() { ["text/uri-list"] = Encoding.UTF8.GetBytes("https://a.example/\r\nhttps://b.example/\r\n") };
        PlatformDataContent content = SdlDataFormats.Decode(offered.Keys, type => offered[type]);
        Assert.Null(content.Files);
        Assert.Equal("https://a.example/\r\nhttps://b.example/", content.Text);
    }

    [Fact]
    public void Decode_ConvertsOtherImageTypesToPng()
    {
        using Bitmap bitmap = new(5, 3);
        bitmap.SetPixel(1, 1, Color.Red);
        using MemoryStream bmp = new();
        bitmap.Save(bmp, ImageFormat.Bmp);
        Dictionary<string, byte[]> offered = new() { ["image/bmp"] = bmp.ToArray() };
        PlatformDataContent content = SdlDataFormats.Decode(offered.Keys, type => offered[type]);
        Assert.NotNull(content.Png);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], content.Png![..4]);
        using Bitmap decoded = new(new MemoryStream(content.Png));
        Assert.Equal(new Size(5, 3), decoded.Size);
        Assert.Equal(Color.Red.ToArgb(), decoded.GetPixel(1, 1).ToArgb());
        Assert.Null(SdlDataFormats.ToPng([1, 2, 3]));
    }

    [Fact]
    public void DecodeText_HandlesUtf16AndLatin1()
    {
        Assert.Equal("<b>x</b>", SdlDataFormats.DecodeText([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("<b>x</b>")], "text/html"));
        Assert.Equal("<b>x</b>", SdlDataFormats.DecodeText(Encoding.Unicode.GetBytes("<b>x</b>"), "text/html"));
        Assert.Equal("é", SdlDataFormats.DecodeText([0xE9], "STRING"));
        Assert.Equal("é", SdlDataFormats.DecodeText([0xEF, 0xBB, 0xBF, 0xC3, 0xA9], "text/plain"));
    }

    // -------------------------------------------------------------------------------------------------------------
    // uri-list and CF_HTML
    // -------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("file:///home/u/a%20b.txt", "/home/u/a b.txt")]
    [InlineData("file://localhost/etc/hosts", "/etc/hosts")]
    [InlineData("file:/tmp/x", "/tmp/x")]
    [InlineData("FILE:///tmp/%C3%BC", "/tmp/ü")]
    [InlineData("file://otherhost/tmp/x", null)]
    [InlineData("http://example.com/x", null)]
    [InlineData("file:relative", null)]
    public void PathFromUri(string uri, string? expected) => Assert.Equal(expected, SdlDataFormats.PathFromUri(uri));

    [Fact]
    public void UriList_RoundTrips()
    {
        string[] paths = ["/tmp/a b", "/tmp/100%", "/tmp/日本#?.txt"];
        string list = SdlDataFormats.WriteUriList(paths);
        Assert.Equal("file:///tmp/a%20b\r\nfile:///tmp/100%25\r\nfile:///tmp/%E6%97%A5%E6%9C%AC%23%3F.txt\r\n", list);
        (List<string> files, List<string> others) = SdlDataFormats.ParseUriList(list);
        Assert.Equal(paths, files);
        Assert.Empty(others);
        Assert.Equal(["/x"], SdlDataFormats.ParseGnomeCopiedFiles("cut\nfile:///x"));
        Assert.Null(SdlDataFormats.ParseGnomeCopiedFiles("copy\n"));
    }

    [Fact]
    public void Html_RoundTripsThroughTheClipboardFormat()
    {
        string wrapped = SdlDataFormats.HtmlToClipboardFormat("<b>Héllo</b>");
        Assert.StartsWith("Version:0.9", wrapped, StringComparison.Ordinal);
        byte[] bytes = Encoding.UTF8.GetBytes(wrapped);
        int start = int.Parse(wrapped.Substring(wrapped.IndexOf("StartFragment:", StringComparison.Ordinal) + 14, 10), CultureInfo.InvariantCulture);
        int end = int.Parse(wrapped.Substring(wrapped.IndexOf("EndFragment:", StringComparison.Ordinal) + 12, 10), CultureInfo.InvariantCulture);
        Assert.Equal("<b>Héllo</b>", Encoding.UTF8.GetString(bytes, start, end - start));
        Assert.Contains("<!--StartFragment--><b>Héllo</b><!--EndFragment-->", SdlDataFormats.HtmlFromClipboardFormat(wrapped), StringComparison.Ordinal);

        // A whole document keeps its body as the fragment; the format is not wrapped twice; plain HTML passes through.
        string document = SdlDataFormats.HtmlToClipboardFormat("<html><body class=x><p>a</p></body></html>");
        Assert.Contains("<body class=x><!--StartFragment--><p>a</p><!--EndFragment--></body>", document, StringComparison.Ordinal);
        Assert.Equal(wrapped, SdlDataFormats.HtmlToClipboardFormat(wrapped));
        Assert.Equal("<p>x</p>", SdlDataFormats.HtmlFromClipboardFormat("<p>x</p>"));
        Assert.Equal("<i>y</i>", SdlDataFormats.HtmlFromClipboardFormat("Version:0.9\r\nStartHTML:-1\r\nEndHTML:-1\r\n<i>y</i>"));
    }

    // -------------------------------------------------------------------------------------------------------------
    // XDND
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Xdnd_EnterCarriesVersionAndTypes()
    {
        nint[] l = Xdnd.EncodeEnter(0x1234, 5, [10, 11]);
        Assert.Equal([0x1234, 5 << 24, 10, 11, 0], l);
        Xdnd.EnterMessage enter = Xdnd.DecodeEnter(l);
        Assert.Equal((nuint)0x1234, enter.Source);
        Assert.Equal(5, enter.Version);
        Assert.False(enter.MoreTypes);
        Assert.Equal([(nuint)10, 11], enter.Types);

        // More than three types: bit 0, the first three in the message, the rest in XdndTypeList.
        l = Xdnd.EncodeEnter(1, 5, [1, 2, 3, 4]);
        Assert.Equal((5 << 24) | 1, l[1]);
        Assert.True(Xdnd.DecodeEnter(l).MoreTypes);
        Assert.Equal([(nuint)1, 2, 3], Xdnd.DecodeEnter(l).Types);
    }

    [Fact]
    public void Xdnd_PositionPacksRootCoordinates()
    {
        nint[] l = Xdnd.EncodePosition(7, 1919, 1079, 12345, 99);
        Assert.Equal((1919 << 16) | 1079, l[2]);
        Xdnd.PositionMessage position = Xdnd.DecodePosition(l);
        Assert.Equal(new Xdnd.PositionMessage(7, 1919, 1079, 12345, 99), position);

        // Coordinates left of or above the primary monitor are 16-bit signed.
        Assert.Equal(-20, Xdnd.DecodePosition(Xdnd.EncodePosition(7, -20, -5, 0, 0)).RootX);
        Assert.Equal(-5, Xdnd.DecodePosition(Xdnd.EncodePosition(7, -20, -5, 0, 0)).RootY);
    }

    [Fact]
    public void Xdnd_StatusDropAndFinished()
    {
        Assert.Equal([8, 3, 0, 0, 42], Xdnd.EncodeStatus(8, accept: true, 42));
        Assert.Equal([8, 2, 0, 0, 0], Xdnd.EncodeStatus(8, accept: false, 42));
        Assert.Equal(new Xdnd.StatusMessage(8, true, 42), Xdnd.DecodeStatus([8, 1, 0, 0, 42]));
        Assert.Equal(new Xdnd.StatusMessage(8, false, 0), Xdnd.DecodeStatus([8, 2, 0, 0, 42]));

        Assert.Equal(new Xdnd.DropMessage(3, 777), Xdnd.DecodeDrop(Xdnd.EncodeDrop(3, 777)));
        Assert.Equal([3, 0, 0, 0, 0], Xdnd.EncodeLeave(3));

        Assert.Equal(new Xdnd.FinishedMessage(9, true, 42), Xdnd.DecodeFinished(Xdnd.EncodeFinished(9, true, 42), 5));
        Assert.Equal(new Xdnd.FinishedMessage(9, false, 0), Xdnd.DecodeFinished(Xdnd.EncodeFinished(9, false, 42), 5));

        // Before version 5, XdndFinished carries no result.
        Assert.Equal(new Xdnd.FinishedMessage(9, true, 0), Xdnd.DecodeFinished([9, 0, 0, 0, 0], 4));
    }

    [Fact]
    public void Xdnd_ActionsMapToEffects()
    {
        Assert.Equal("XdndActionCopy", Xdnd.ActionName(DragDropEffects.Copy));
        Assert.Equal("XdndActionMove", Xdnd.ActionName(DragDropEffects.Move));
        Assert.Equal("XdndActionLink", Xdnd.ActionName(DragDropEffects.Link));
        Assert.Null(Xdnd.ActionName(DragDropEffects.None));
        Assert.Equal(DragDropEffects.Copy, Xdnd.EffectOf("XdndActionAsk"));
        Assert.Equal(DragDropEffects.Copy, Xdnd.EffectOf("XdndActionPrivate"));
        Assert.Equal(DragDropEffects.Move, Xdnd.EffectOf("XdndActionMove"));
        Assert.Equal(DragDropEffects.None, Xdnd.EffectOf(null));

        // The target may choose the proposed action, those of XdndActionList, and copy.
        Assert.Equal(DragDropEffects.Move | DragDropEffects.Copy, Xdnd.Allowed("XdndActionMove", null));
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, Xdnd.Allowed("XdndActionAsk", ["XdndActionMove", "XdndActionLink"]));

        Assert.Equal(DragDropEffects.Move, Xdnd.Single(DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.Move));
        Assert.Equal(DragDropEffects.Copy, Xdnd.Single(DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.Link));
        Assert.Equal(DragDropEffects.Link, Xdnd.Single(DragDropEffects.Link));
        Assert.Equal(DragDropEffects.None, Xdnd.Single(DragDropEffects.Scroll));
    }

    [Theory]
    [InlineData(0, DragDropEffects.Copy)]
    [InlineData(8, DragDropEffects.Copy)]
    [InlineData(4, DragDropEffects.Move)]
    [InlineData(12, DragDropEffects.Link)]
    [InlineData(32, DragDropEffects.Link)]
    public void Xdnd_ProposesTheModifierAction(int keyState, DragDropEffects expected)
        => Assert.Equal(expected, Xdnd.Propose(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, keyState));

    [Fact]
    public void Xdnd_ProposalFallsBackToAnAllowedEffect()
    {
        Assert.Equal(DragDropEffects.Move, Xdnd.Propose(DragDropEffects.Move, 0));
        Assert.Equal(DragDropEffects.Copy, Xdnd.Propose(DragDropEffects.Copy, 4));
    }

    [Fact]
    public void Xdnd_KeyStateFromModifierMask()
    {
        Assert.Equal(1, Xdnd.KeyState(0x100));
        Assert.Equal(2, Xdnd.KeyState(0x400));
        Assert.Equal(16, Xdnd.KeyState(0x200));
        Assert.Equal(1 | 4 | 8 | 32, Xdnd.KeyState(0x100 | 0x1 | 0x4 | 0x8));
        Assert.Equal(0, Xdnd.KeyState(0x10 /* Mod2: NumLock */));
    }
}
