// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The platform-neutral part of drag and drop on Android and iOS (<see cref="MobileDragData"/>): formats announced by a
///  drag, the pending content the drop targets see before the drop, conversions of dropped data, effects and operations,
///  and the drag image of the platform's drag.
/// </summary>
public class MobileDragDropTests : HeadlessTest
{
    [Fact]
    public void FromMimeTypes_MapsAndroidClipDescriptions()
    {
        Assert.Equal(MobileDragData.Kinds.Text, MobileDragData.FromMimeTypes(["text/plain"]));
        Assert.Equal(MobileDragData.Kinds.Html | MobileDragData.Kinds.Text, MobileDragData.FromMimeTypes(["text/html"]));
        Assert.Equal(MobileDragData.Kinds.Image | MobileDragData.Kinds.File, MobileDragData.FromMimeTypes(["image/jpeg"]));
        Assert.Equal(MobileDragData.Kinds.Url, MobileDragData.FromMimeTypes(["text/uri-list"]));
        Assert.Equal(MobileDragData.Kinds.Rtf, MobileDragData.FromMimeTypes(["application/rtf"]));

        // A content URI of a document: a file; an intent: nothing.
        Assert.Equal(MobileDragData.Kinds.File, MobileDragData.FromMimeTypes(["application/pdf"]));
        Assert.Equal(MobileDragData.Kinds.None, MobileDragData.FromMimeTypes(["text/vnd.android.intent"]));
        Assert.Equal(MobileDragData.Kinds.Text | MobileDragData.Kinds.File, MobileDragData.FromMimeTypes(["TEXT/PLAIN; charset=utf-8", "text/csv"]));
    }

    [Fact]
    public void FromTypeIdentifiers_MapsIOSItemProviders()
    {
        Assert.Equal(MobileDragData.Kinds.Text, MobileDragData.FromTypeIdentifiers(["public.utf8-plain-text", "com.apple.uikit.attributedstring"]));
        Assert.Equal(MobileDragData.Kinds.Html | MobileDragData.Kinds.Text | MobileDragData.Kinds.Rtf, MobileDragData.FromTypeIdentifiers(["public.html", "public.rtf"]));
        Assert.Equal(MobileDragData.Kinds.Image, MobileDragData.FromTypeIdentifiers(["public.jpeg", "public.png"]));
        Assert.Equal(MobileDragData.Kinds.Url, MobileDragData.FromTypeIdentifiers(["public.url"]));
        Assert.Equal(MobileDragData.Kinds.File, MobileDragData.FromTypeIdentifiers(["com.adobe.pdf"]));
        Assert.Equal(MobileDragData.Kinds.File, MobileDragData.FromTypeIdentifiers(["dyn.ah62d4rv4ge80k5pxsy"]));
        Assert.Equal(MobileDragData.Kinds.None, MobileDragData.FromTypeIdentifiers([]));

        Assert.Equal("public.png", MobileDragData.PickTypeIdentifier(["public.jpeg", "public.png"], MobileDragData.Kinds.Image));
        Assert.Equal("public.plain-text", MobileDragData.PickTypeIdentifier(["public.html", "public.plain-text"], MobileDragData.Kinds.Text));
        Assert.Null(MobileDragData.PickTypeIdentifier(["public.png"], MobileDragData.Kinds.Text));
    }

    [Fact]
    public void PendingContent_AnnouncesTheFormats_WithEmptyValues()
    {
        PlatformDataContent content = MobileDragData.PendingContent(MobileDragData.Kinds.Html | MobileDragData.Kinds.Text | MobileDragData.Kinds.Image | MobileDragData.Kinds.File);
        Assert.True(content.IsPending);
        Assert.False(content.IsEmpty);
        Assert.Equal(string.Empty, content.Text);
        Assert.Equal(string.Empty, content.Html);
        Assert.Null(content.Rtf);

        DataObject data = NTDragDrop.ToDataObject(content);
        Assert.True(data.GetDataPresent(DataFormats.UnicodeText));
        Assert.True(data.GetDataPresent(DataFormats.Html));
        Assert.True(data.GetDataPresent(DataFormats.Bitmap));
        Assert.True(data.GetDataPresent(DataFormats.FileDrop));
        Assert.False(data.GetDataPresent(DataFormats.Rtf));
        Assert.Empty((string[])data.GetData(DataFormats.FileDrop)!);

        // A link is text.
        Assert.Equal(string.Empty, MobileDragData.PendingContent(MobileDragData.Kinds.Url).Text);
        Assert.True(MobileDragData.PendingContent(MobileDragData.Kinds.None).IsEmpty);
    }

    [Fact]
    public void DropTarget_SeesThePendingFormats_ThenTheDroppedData()
    {
        using Form form = new() { ClientSize = new Size(300, 200) };
        Panel target = new() { AllowDrop = true, Bounds = new Rectangle(0, 0, 300, 200) };
        form.Controls.Add(target);
        List<string> events = [];
        target.DragEnter += (s, e) =>
        {
            events.Add($"enter text={e.Data!.GetDataPresent(DataFormats.UnicodeText)} files={e.Data.GetDataPresent(DataFormats.FileDrop)} value=\"{e.Data.GetData(DataFormats.UnicodeText)}\"");
            e.Effect = e.AllowedEffect & DragDropEffects.Copy;
        };
        IDataObject? dropped = null;
        target.DragDrop += (s, e) => dropped = e.Data;
        form.Show();

        IPlatformDropTarget sink = form.NTOwnWindow!;
        Point inside = Offset(target.NTClientOriginOnSurface, 30, 30);
        PlatformDataContent pending = MobileDragData.PendingContent(MobileDragData.FromMimeTypes(["text/plain", "image/png"]));
        Assert.Equal(DragDropEffects.Copy, sink.OnDragOver(inside, pending, 1, MobileDragData.ExternalAllowedEffects));
        Assert.Equal(DragDropEffects.Copy, sink.OnDragOver(inside, pending, 1, MobileDragData.ExternalAllowedEffects));

        MobileDragData.ContentBuilder builder = new();
        builder.AddText("dropped text");
        builder.AddFile("/tmp/picture.png");
        Assert.Equal(DragDropEffects.Copy, sink.OnDragDrop(inside, builder.Build(), 0, MobileDragData.ExternalAllowedEffects));

        Assert.Equal(["enter text=True files=True value=\"\""], events);
        Assert.Equal("dropped text", dropped!.GetData(DataFormats.UnicodeText));
        Assert.Equal(["/tmp/picture.png"], (string[])dropped.GetData(DataFormats.FileDrop)!);
    }

    [Fact]
    public void Effects_AndOperations()
    {
        Assert.Equal(DragDropEffects.Copy, MobileDragData.ExternalResult(true, DragDropEffects.Copy | DragDropEffects.Move));
        Assert.Equal(DragDropEffects.Move, MobileDragData.ExternalResult(true, DragDropEffects.Move));
        Assert.Equal(DragDropEffects.None, MobileDragData.ExternalResult(false, DragDropEffects.All));
        Assert.Equal(DragDropEffects.None, MobileDragData.ExternalResult(true, DragDropEffects.None));

        Assert.Equal(MobileDragData.DropOperation.Copy, MobileDragData.ToDropOperation(DragDropEffects.Copy | DragDropEffects.Move));
        Assert.Equal(MobileDragData.DropOperation.Move, MobileDragData.ToDropOperation(DragDropEffects.Move));
        Assert.Equal(MobileDragData.DropOperation.Copy, MobileDragData.ToDropOperation(DragDropEffects.Link));
        Assert.Equal(MobileDragData.DropOperation.Cancel, MobileDragData.ToDropOperation(DragDropEffects.None));
        Assert.Equal(DragDropEffects.Move, MobileDragData.FromDropOperation(MobileDragData.DropOperation.Move));
        Assert.Equal(DragDropEffects.None, MobileDragData.FromDropOperation(MobileDragData.DropOperation.Forbidden));

        Assert.Equal(DragDropEffects.Copy, MobileDragData.SessionAllowedEffects(null, allowsMove: false));
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Move, MobileDragData.SessionAllowedEffects(null, allowsMove: true));
        Assert.Equal(DragDropEffects.Move, MobileDragData.SessionAllowedEffects(DragDropEffects.Move, allowsMove: false));
    }

    [Fact]
    public void Html_GoesBetweenFragmentsAndTheClipboardFormat()
    {
        string cf = MobileDragData.HtmlToClipboardFormat("<html><head><title>t</title></head><body><p>Hi <b>there</b></p></body></html>");
        Assert.StartsWith("Version:0.9", cf, StringComparison.Ordinal);
        Assert.Equal("<p>Hi <b>there</b></p>", MobileDragData.HtmlFromClipboardFormat(cf));
        Assert.Equal("<i>x</i>", MobileDragData.HtmlFromClipboardFormat(MobileDragData.HtmlToClipboardFormat("<i>x</i>")));

        // Already in the clipboard format: kept.
        Assert.Same(cf, MobileDragData.HtmlToClipboardFormat(cf));

        // The offsets of the header are right (UTF-8).
        string withAccents = MobileDragData.HtmlToClipboardFormat("<p>àé</p>");
        int start = int.Parse(withAccents.Split("StartFragment:")[1][..10]);
        int end = int.Parse(withAccents.Split("EndFragment:")[1][..10]);
        Assert.Equal("<p>àé</p>", Text.Encoding.UTF8.GetString(Text.Encoding.UTF8.GetBytes(withAccents)[start..end]));
    }

    [Fact]
    public void DecodeText_FollowsByteOrderMarks()
    {
        Assert.Equal("héllo", MobileDragData.DecodeText(Text.Encoding.UTF8.GetBytes("héllo")));
        Assert.Equal("héllo", MobileDragData.DecodeText([0xEF, 0xBB, 0xBF, .. Text.Encoding.UTF8.GetBytes("héllo")]));
        Assert.Equal("héllo", MobileDragData.DecodeText([0xFF, 0xFE, .. Text.Encoding.Unicode.GetBytes("héllo")]));
        Assert.Equal("héllo", MobileDragData.DecodeText(Text.Encoding.Unicode.GetBytes("héllo"), utf16: true));
        Assert.Equal("x", MobileDragData.DecodeText([(byte)'x', 0]));
    }

    [Fact]
    public void ToPng_ConvertsImages()
    {
        using Bitmap bitmap = new(12, 8);
        bitmap.SetPixel(3, 2, Color.Red);
        using MemoryStream bmp = new();
        bitmap.Save(bmp, ImageFormat.Bmp);
        byte[]? png = MobileDragData.ToPng(bmp.ToArray());
        Assert.NotNull(png);
        Assert.Equal(0x89, png[0]);
        using Bitmap decoded = new(new MemoryStream(png));
        Assert.Equal(new Size(12, 8), decoded.Size);
        Assert.Equal(Color.Red.ToArgb(), decoded.GetPixel(3, 2).ToArgb());

        // PNG stays as it is; something else is not an image.
        Assert.Same(png, MobileDragData.ToPng(png));
        Assert.Null(MobileDragData.ToPng([1, 2, 3, 4]));
    }

    [Fact]
    public void DropFilePath_KeepsSafeUniqueNames()
    {
        string directory = MobileDragData.CreateDropDirectory(Path.GetTempPath());
        try
        {
            Assert.True(Directory.Exists(directory));
            Assert.Equal(Path.Combine(directory, "report.pdf"), MobileDragData.DropFilePath(directory, "report.pdf", "application/pdf"));
            Assert.Equal(Path.Combine(directory, "photo.jpg"), MobileDragData.DropFilePath(directory, "photo", "image/jpeg"));
            Assert.Equal(Path.Combine(directory, "item.png"), MobileDragData.DropFilePath(directory, null, "image/png"));
            Assert.Equal(Path.Combine(directory, "passwd"), MobileDragData.DropFilePath(directory, "../../etc/passwd", null));
            Assert.Equal(Path.Combine(directory, "a_b.txt"), MobileDragData.DropFilePath(directory, "a:b.txt", null));
            Assert.Equal(Path.Combine(directory, "item"), MobileDragData.DropFilePath(directory, "..", null));

            File.WriteAllText(Path.Combine(directory, "note.txt"), "1");
            Assert.Equal(Path.Combine(directory, "note (2).txt"), MobileDragData.DropFilePath(directory, "note.txt", "text/plain"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ContentBuilder_CollectsTheItems()
    {
        using Bitmap bitmap = new(5, 5);
        using MemoryStream png = new();
        bitmap.Save(png, ImageFormat.Png);

        MobileDragData.ContentBuilder builder = new();
        Assert.True(builder.Build().IsEmpty);
        builder.AddLink("https://example.com/");
        Assert.Equal("https://example.com/", builder.Build().Text);

        builder.AddText("one");
        builder.AddText(null);
        builder.AddText("two");
        builder.AddHtml("<b>first</b>");
        builder.AddHtml("<b>second</b>");
        builder.AddRtf(@"{\rtf1 x}");
        builder.AddImage(png.ToArray());
        builder.AddImage([9, 9, 9]);
        builder.AddFile("/tmp/a.txt");
        PlatformDataContent content = builder.Build();
        Assert.Equal($"one{Environment.NewLine}two", content.Text);
        Assert.Equal("<b>first</b>", MobileDragData.HtmlFromClipboardFormat(content.Html!));
        Assert.Equal(@"{\rtf1 x}", content.Rtf);
        Assert.NotNull(content.Png);
        Assert.Equal(["/tmp/a.txt"], content.Files!);
        Assert.False(content.IsPending);
    }

    [Fact]
    public void MimeTypes_DescribeTheDragOfTheApplication()
    {
        Assert.Equal(["text/html", "text/plain", "image/png", "application/pdf"], MobileDragData.MimeTypes(new PlatformDataContent
        {
            Html = "<b>x</b>",
            Png = [1],
            Files = ["/tmp/a.pdf"],
        }));
        Assert.Equal(["text/plain"], MobileDragData.MimeTypes(new PlatformDataContent { Text = "x" }));
    }

    [Fact]
    public void PlatformDragImage_IsTheGivenImage_OrASnapshotOfTheSource()
    {
        ImagePlatform platform = new((HeadlessPlatform)NTPlatform.Current);
        NTPlatform.Reset(platform);
        using Form form = new() { ClientSize = new Size(500, 300) };
        Panel source = new() { Bounds = new Rectangle(0, 0, 400, 100), BackColor = Color.Red };
        form.Controls.Add(source);
        form.Show();

        Assert.Null(NTDragDrop.CreatePlatformDragImage(new Size(100, 100), out _));

        source.DoDragDrop("text", DragDropEffects.Copy);
        Assert.Equal(new Size(100, 25), platform.ImageSize);
        Assert.Equal(Color.Red.ToArgb(), platform.Center.ToArgb());

        using Bitmap given = new(30, 20);
        source.DoDragDrop("text", DragDropEffects.Copy, given, new Point(5, 6), useDefaultDragImage: false);
        Assert.Equal(new Size(30, 20), platform.ImageSize);
        Assert.Equal(new Point(5, 6), platform.Offset);
    }

    private static Point Offset(Point origin, int x, int y) => new(origin.X + x, origin.Y + y);

    /// <summary>A platform whose drag source takes the drag image, as the mobile backends do.</summary>
    private sealed class ImagePlatform(HeadlessPlatform inner) : IPlatform, IPlatformDragSource
    {
        public Size ImageSize { get; private set; }

        public Color Center { get; private set; }

        public Point Offset { get; private set; }

        public string Name => "Image";

        public IPlatformClipboard Clipboard => inner.Clipboard;

        public PlatformMetrics Metrics => inner.Metrics;

        public IPlatformDragSource? DragSource => this;

        public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink) => inner.CreateWindow(options, sink);

        public void ProcessEvents(TimeSpan? timeout) => inner.ProcessEvents(timeout);

        public void Wakeup() => inner.Wakeup();

        public IReadOnlyList<PlatformScreen> GetScreens() => inner.GetScreens();

        public Point GetCursorPosition() => inner.GetCursorPosition();

        public MouseButtons GetMouseButtons() => inner.GetMouseButtons();

        public Keys GetModifierKeys() => inner.GetModifierKeys();

        public bool IsKeyLocked(Keys key) => inner.IsKeyLocked(key);

        public void Beep()
        {
        }

        public void Dispose()
        {
        }

        public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
        {
            using Bitmap? image = NTDragDrop.CreatePlatformDragImage(new Size(100, 100), out Point offset);
            ImageSize = image?.Size ?? Size.Empty;
            Center = image?.GetPixel(image.Width / 2, image.Height / 2) ?? Color.Empty;
            Offset = offset;
            return DragDropEffects.None;
        }
    }
}
