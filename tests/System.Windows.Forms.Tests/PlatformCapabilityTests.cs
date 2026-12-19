// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The optional platform capabilities used by the native backends: the HTMAXBUTTON hit test, native window handles,
///  clipboard formats beyond text and image, drag and drop through the platform's drag loop and drop targets.
/// </summary>
public class PlatformCapabilityTests : HeadlessTest
{
    [Fact]
    public void HitTest_MaximizeButton_IsReportedForSnapLayouts()
    {
        using Form form = new() { Size = new Size(400, 300) };
        form.Show();
        IPlatformWindowSink sink = form.NTOwnWindow!;
        Rectangle maximize = NTFormChrome.GetButtons(form).First(b => b.Part == NTFormChrome.Part.Maximize).Bounds;
        Rectangle close = NTFormChrome.GetButtons(form).First(b => b.Part == NTFormChrome.Part.Close).Bounds;
        Point center = new(maximize.X + maximize.Width / 2, maximize.Y + maximize.Height / 2);

        Assert.Equal(PlatformHitTest.MaximizeButton, sink.HitTest(center));
        Assert.Equal(PlatformHitTest.Client, sink.HitTest(new Point(close.X + close.Width / 2, close.Y + close.Height / 2)));

        form.MaximizeBox = false;
        Assert.NotEqual(PlatformHitTest.MaximizeButton, sink.HitTest(center));
    }

    [Fact]
    public void GetNativeWindowHandle_IsZeroWithoutNativeWindows()
    {
        using Form form = new();
        Assert.Equal(0, form.GetNativeWindowHandle());
        form.Show();
        Button button = new();
        form.Controls.Add(button);
        Assert.Equal(0, form.GetNativeWindowHandle());
        Assert.Equal(0, button.GetNativeWindowHandle());
        Assert.Throws<ArgumentNullException>(() => NativeWindowHandles.GetNativeWindowHandle(null!));
    }

    [Fact]
    public void DropTarget_ExternalDrag_RaisesEnterOverDrop_WithThePlatformContent()
    {
        using Form form = new() { ClientSize = new Size(300, 200) };
        Panel target = new() { AllowDrop = true, Bounds = new Rectangle(0, 0, 300, 200) };
        form.Controls.Add(target);
        List<string> events = [];
        IDataObject? dropped = null;
        target.DragEnter += (s, e) =>
        {
            events.Add($"enter {e.KeyState}");
            e.Effect = DragDropEffects.Copy;
        };
        target.DragOver += (s, e) => events.Add($"over {e.Effect}");
        target.DragDrop += (s, e) =>
        {
            events.Add("drop");
            dropped = e.Data;
        };
        form.Show();
        IPlatformDropTarget sink = form.NTOwnWindow!;
        Point inside = Offset(target.NTClientOriginOnSurface, 50, 50);
        PlatformDataContent content = new() { Text = "hello", Files = ["/tmp/a.txt", "/tmp/b.txt"] };

        Assert.Equal(DragDropEffects.Copy, sink.OnDragOver(inside, content, 1, DragDropEffects.Copy | DragDropEffects.Move));
        Assert.Equal(DragDropEffects.Copy, sink.OnDragOver(inside, content, 1, DragDropEffects.Copy | DragDropEffects.Move));
        Assert.Equal(DragDropEffects.Copy, sink.OnDragDrop(inside, content, 0, DragDropEffects.Copy | DragDropEffects.Move));

        Assert.Equal(["enter 1", "over Copy", "over Copy", "drop"], events);
        Assert.Equal("hello", dropped!.GetData(DataFormats.UnicodeText));
        Assert.Equal(["/tmp/a.txt", "/tmp/b.txt"], (string[])dropped.GetData(DataFormats.FileDrop)!);
    }

    [Fact]
    public void DropTarget_Leave_RaisesDragLeave_AndRefusingTargetGetsNoDrop()
    {
        using Form form = new() { ClientSize = new Size(300, 200) };
        Panel target = new() { AllowDrop = true, Bounds = new Rectangle(0, 0, 300, 200) };
        form.Controls.Add(target);
        List<string> events = [];
        target.DragEnter += (s, e) => events.Add("enter");
        target.DragLeave += (s, e) => events.Add("leave");
        target.DragDrop += (s, e) => events.Add("drop");
        form.Show();
        IPlatformDropTarget sink = form.NTOwnWindow!;
        Point inside = Offset(target.NTClientOriginOnSurface, 10, 10);
        PlatformDataContent content = new() { Text = "x" };

        // The target does not accept the data (Effect stays None).
        Assert.Equal(DragDropEffects.None, sink.OnDragOver(inside, content, 0, DragDropEffects.Copy));
        sink.OnDragLeave();
        Assert.Equal(DragDropEffects.None, sink.OnDragOver(inside, content, 0, DragDropEffects.Copy));
        Assert.Equal(DragDropEffects.None, sink.OnDragDrop(inside, content, 0, DragDropEffects.Copy));
        Assert.Equal(["enter", "leave", "enter", "leave"], events);
    }

    [Fact]
    public void DoDragDrop_UsesThePlatformDragLoop_AndOwnTargetsGetTheOriginalData()
    {
        DragPlatform platform = new(Platform);
        NTPlatform.Reset(platform);
        using Form form = new() { ClientSize = new Size(300, 200) };
        Panel source = new() { Bounds = new Rectangle(0, 0, 100, 200) };
        Panel target = new() { AllowDrop = true, Bounds = new Rectangle(150, 0, 150, 200) };
        form.Controls.AddRange([source, target]);
        object? received = null;
        target.DragEnter += (s, e) => e.Effect = e.AllowedEffect & DragDropEffects.Move;
        target.DragDrop += (s, e) => received = e.Data!.GetData("Custom.Format");
        int feedback = 0;
        source.GiveFeedback += (s, e) => feedback++;
        form.Show();

        DataObject data = new();
        data.SetData("Custom.Format", new List<int> { 1, 2, 3 });
        data.SetData(DataFormats.UnicodeText, "visible to other applications");
        platform.Target = form.NTOwnWindow!;
        platform.Location = Offset(target.NTClientOriginOnSurface, 20, 20);

        DragDropEffects result = source.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);

        Assert.Equal(DragDropEffects.Move, result);
        Assert.Equal("visible to other applications", platform.Content!.Text);
        Assert.Equal([1, 2, 3], (List<int>)received!);
        Assert.Equal(1, feedback);
    }

    [Fact]
    public void Clipboard_PublishesAllFormats_AndReadsThoseOfOtherApplications()
    {
        RecordingClipboard clipboard = new();
        NTPlatform.Reset(new DragPlatform(Platform) { ClipboardOverride = clipboard });

        DataObject data = new();
        data.SetData(DataFormats.FileDrop, new[] { "/tmp/x.png" });
        data.SetData(DataFormats.Html, "<b>bold</b>");
        data.SetData(DataFormats.UnicodeText, "plain");
        Clipboard.SetDataObject(data);
        Assert.Equal("plain", clipboard.Published!.Text);
        Assert.Equal(["/tmp/x.png"], clipboard.Published.Files!);
        Assert.Equal("<b>bold</b>", clipboard.Published.Html);

        // Still ours: the application's data object comes back (with every format).
        clipboard.Owned = true;
        Assert.Same(data, Clipboard.GetDataObject());

        // Another application replaced it.
        clipboard.Owned = false;
        clipboard.Published = new PlatformDataContent { Text = "theirs", Files = ["C:\\a.txt"], Rtf = "{\\rtf1 x}" };
        IDataObject other = Clipboard.GetDataObject()!;
        Assert.Equal("theirs", other.GetData(DataFormats.UnicodeText));
        Assert.Equal(["C:\\a.txt"], (string[])other.GetData(DataFormats.FileDrop)!);
        Assert.Equal("{\\rtf1 x}", other.GetData(DataFormats.Rtf));
        Assert.True(Clipboard.ContainsFileDropList());
    }

    private static Point Offset(Point origin, int x, int y) => new(origin.X + x, origin.Y + y);

    /// <summary>The headless platform with a drag loop that drops on one window, and an optional clipboard.</summary>
    private sealed class DragPlatform(HeadlessPlatform inner) : IPlatform, IPlatformDragSource
    {
        public IPlatformDropTarget? Target { get; set; }

        public Point Location { get; set; }

        public PlatformDataContent? Content { get; private set; }

        public IPlatformClipboard? ClipboardOverride { get; init; }

        public string Name => "Drag";

        public IPlatformClipboard Clipboard => ClipboardOverride ?? inner.Clipboard;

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
            Content = data;
            DragDropEffects effect = Target!.OnDragOver(Location, data, 1, allowedEffects);
            giveFeedback?.Invoke(effect);
            return effect == DragDropEffects.None ? DragDropEffects.None : Target.OnDragDrop(Location, data, 0, allowedEffects);
        }
    }

    private sealed class RecordingClipboard : IPlatformClipboard
    {
        public PlatformDataContent? Published { get; set; }

        public bool Owned { get; set; }

        public bool? IsOwnedByApplication => Owned;

        public void SetContent(PlatformDataContent content) => Published = content;

        public string? GetText() => Published?.Text;

        public void SetText(string text) => Published = new PlatformDataContent { Text = text };

        public bool ContainsText() => Published?.Text is not null;

        public byte[]? GetImage() => Published?.Png;

        public void SetImage(byte[] png) => Published = new PlatformDataContent { Png = png };

        public IReadOnlyList<string>? GetFileDropList() => Published?.Files;

        public string? GetHtml() => Published?.Html;

        public string? GetRtf() => Published?.Rtf;

        public void Clear() => Published = null;
    }
}
