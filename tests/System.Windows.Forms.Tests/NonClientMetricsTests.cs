// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The non-client metrics of forms come from the theme (Window.CaptionHeight, Window.BorderWidth,
///  Window.ResizeMargin, Window.CaptionButtonWidth...): layout, hit testing and theme switches use them consistently.
/// </summary>
public class NonClientMetricsTests : HeadlessTest
{
    private static void SetTheme(string json) => Application.SetTheme(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    private const string Custom = """
        {
          "name": "test-metrics",
          "base": "windows11-light",
          "metrics": {
            "Window.CaptionHeight": 40,
            "Window.MaximizedCaptionHeight": 40,
            "Window.ToolCaptionHeight": 24,
            "Window.BorderWidth": 2,
            "Window.ResizeMargin": 5,
            "Window.FixedMargin": 1,
            "Window.CaptionButtonWidth": 50,
            "Window.CaptionIconSize": 20,
            "Window.CaptionIconLeft": 10
          }
        }
        """;

    [Fact]
    public void Windows10Metrics_AreTheDefaults_OfThemesWithoutWindows11Chrome()
    {
        // react-light (and every theme but windows11-*) keeps the Windows 10 metrics: 300x300 -> 284x261.
        Application.SetTheme("react-light");
        using Form form = new() { Size = new Size(300, 300) };
        form.Show();
        Assert.Equal(new Size(284, 261), form.ClientSize);
        Assert.Equal(new Padding(8, 31, 8, 8), NTFormChrome.GetPadding(form));
    }

    [Fact]
    public void Windows11_HasThe31PixelTitleBarOfWin32Windows_And46x30Buttons()
    {
        // As a Win32 window on Windows 11 at 100 %: 31 pixels from the top of the window to the client area (the border
        // and a 30 pixel caption), Height - ClientSize.Height = 39 (NativeReferenceTests compares with DWM on Windows).
        Application.SetTheme("windows11-light");
        using Form form = new() { Size = new Size(300, 300), Text = "Eleven" };
        form.Show();
        Assert.Equal(new Padding(8, 31, 8, 8), NTFormChrome.GetPadding(form));
        Assert.Equal(new Size(284, 261), form.ClientSize);
        Rectangle close = NTFormChrome.GetButtons(form)[0].Bounds;
        Assert.Equal(new Size(46, 30), close.Size);
        Assert.Equal(NTFormChrome.GetFrame(form).Right - 1, close.Right);
        Assert.Equal(8, NTTheme.GetMetric("Window.CornerRadius", 0));
    }

    [Fact]
    public void Windows11_Maximized_HasTheShorterCaptionOfWin32Windows()
    {
        // A maximized Win32 window keeps its non-client height and is placed 8 pixels above the monitor: its client area
        // starts 23 pixels below the top of the monitor (NativeReferenceTests compares with a native window on Windows).
        Application.SetTheme("windows11-light");
        using Form form = new() { Size = new Size(300, 300), Text = "Eleven" };
        form.Show();
        form.WindowState = FormWindowState.Maximized;
        DoEvents();
        Rectangle area = Screen.FromControl(form).WorkingArea;
        Assert.Equal(new Padding(8 + 1, 8 + 22 + 1, 8 + 1, 8 + 1), NTFormChrome.GetPadding(form));
        Assert.Equal(area.Top + 23, form.PointToScreen(Point.Empty).Y);
        Rectangle close = NTFormChrome.GetButtons(form)[0].Bounds;
        Assert.Equal(22, close.Height);

        form.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(new Padding(8, 31, 8, 8), NTFormChrome.GetPadding(form));
    }

    [Fact]
    public void CustomMetrics_DriveLayoutButtonsIconAndHitTesting()
    {
        SetTheme(Custom);
        using Form form = new() { Text = "Custom", StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ClientSize = new Size(300, 200), Icon = SystemIcons.Application };
        form.Show();

        // Margin 5 + border 2 on the sides and the bottom, caption 40 + border 2 at the top.
        Assert.Equal(new Padding(7, 42, 7, 7), NTFormChrome.GetPadding(form));
        Assert.Equal(new Size(314, 249), form.Size);
        Assert.Equal(new Size(300, 200), form.ClientSize);
        Assert.Equal(new Rectangle(5, 0, 304, 244), NTFormChrome.GetFrame(form));
        Assert.Equal(new Rectangle(7, 2, 300, 40), NTFormChrome.GetCaptionRectangle(form));

        List<(NTFormChrome.Part Part, Rectangle Bounds)> buttons = NTFormChrome.GetButtons(form);
        Assert.Equal(new Rectangle(307 - 50, 2, 50, 40), buttons[0].Bounds);
        Assert.Equal(new Rectangle(17, 12, 20, 20), NTFormChrome.GetIconRectangle(form));

        Assert.Equal(PlatformHitTest.Caption, NTFormChrome.HitTest(form, new Point(150, 20)));
        Assert.Equal(PlatformHitTest.Left, NTFormChrome.HitTest(form, new Point(3, 120)));
        Assert.Equal(PlatformHitTest.Right, NTFormChrome.HitTest(form, new Point(311, 120)));
        Assert.Equal(PlatformHitTest.Client, NTFormChrome.HitTest(form, new Point(150, 120)));

        // Tool windows: their own caption height.
        using Form tool = new() { FormBorderStyle = FormBorderStyle.SizableToolWindow, Text = "Tool", ClientSize = new Size(100, 100) };
        tool.Show();
        Assert.Equal(24 + 2, NTFormChrome.GetPadding(tool).Top);

        // Fixed borders: their own margin.
        using Form dialog = new() { FormBorderStyle = FormBorderStyle.FixedDialog, Text = "Dialog", ClientSize = new Size(100, 100) };
        dialog.Show();
        Assert.Equal(1 + 2, NTFormChrome.GetPadding(dialog).Left);
    }

    [Fact]
    public void ThemeSwitch_KeepsTheClientSize_AndTheSizeFollowsTheMetrics()
    {
        Application.SetTheme("react-light");
        using Form form = new() { Text = "Switch", StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ClientSize = new Size(300, 200) };
        Button button = new() { Text = "Anchored", Anchor = AnchorStyles.Right | AnchorStyles.Bottom, Bounds = new Rectangle(200, 160, 90, 30) };
        form.Controls.Add(button);
        form.Show();
        DoEvents();
        Assert.Equal(new Size(316, 239), form.Size);

        SetTheme(Custom);
        DoEvents();
        Assert.Equal(new Size(300, 200), form.ClientSize);
        Assert.Equal(new Size(314, 249), form.Size);
        Assert.Equal(new Rectangle(200, 160, 90, 30), button.Bounds);
        Assert.Equal(form.Size, WindowOf(form).Bounds.Size);

        Application.SetTheme("windows11-light");
        DoEvents();
        Assert.Equal(new Size(300, 200), form.ClientSize);
        Assert.Equal(new Size(316, 239), form.Size);
        Assert.Equal(new Rectangle(200, 160, 90, 30), button.Bounds);
    }

    [Fact]
    public void MaximizedForm_AndMdiChild_UseTheThemeMetrics()
    {
        SetTheme(Custom);
        using Form form = new() { Text = "Max", IsMdiContainer = true, ClientSize = new Size(400, 300) };
        form.Show();
        form.WindowState = FormWindowState.Maximized;
        DoEvents();

        // Maximized: the resize margin (Window.ResizeMarginMaximized, default 8) outside the screen on every side.
        Padding nc = NTFormChrome.GetPadding(form);
        Assert.Equal(new Padding(8 + 2, 8 + 40 + 2, 8 + 2, 8 + 2), nc);

        Form child = new() { MdiParent = form, Text = "Child", Bounds = new Rectangle(10, 10, 200, 150) };
        child.Show();
        DoEvents();
        Assert.Equal(new Padding(7, 42, 7, 7), NTFormChrome.GetPadding(child));
        Assert.Equal(new Size(200 - 14, 150 - 49), child.ClientSize);
    }

    [Fact]
    public void RightToLeftLayout_MirrorsTheButtons_WithTheThemeMetrics()
    {
        SetTheme(Custom);
        using Form form = new() { Text = "RTL", RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
        form.Show();
        DoEvents();

        // Mirrored: the close button (50 wide) is at the left of the surface, the right edge still resizes to the right.
        IPlatformWindowSink sink = form.NTOwnWindow!;
        Assert.Equal(PlatformHitTest.Client, sink.HitTest(new Point(7 + 25, 20)));
        Assert.Equal(PlatformHitTest.Caption, sink.HitTest(new Point(form.Width / 2, 20)));
        Assert.Equal(PlatformHitTest.Right, sink.HitTest(new Point(form.Width - 3, 120)));
        Assert.Equal(PlatformHitTest.Left, sink.HitTest(new Point(3, 120)));
    }

}
