// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ErrorProviderTests : HeadlessTest
{
    private static Form CreateForm()
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(320, 160),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
            BackColor = Color.White,
        };

    private static void Pump(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            Thread.Sleep(10);
            DoEvents();
        }
    }

    private static int CountRed(Bitmap s, Rectangle area)
    {
        int count = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                Color c = s.GetPixel(x, y);
                if (c.R > 180 && c.G < 120 && c.B < 120)
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void SetError_ShowsTheIcon_NextToTheControl_WithItsTooltip()
    {
        using Form form = CreateForm();
        TextBox box = new() { Bounds = new Rectangle(20, 20, 120, 23) };
        TextBox other = new() { Bounds = new Rectangle(20, 80, 120, 23) };
        form.Controls.AddRange([box, other]);
        form.Show();
        using ErrorProvider provider = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };

        provider.SetError(box, "The value is required.");
        Assert.Equal("The value is required.", provider.GetError(box));
        Assert.Equal(ErrorIconAlignment.MiddleRight, provider.GetIconAlignment(box));
        Bitmap s = Snapshot(form, "ErrorProvider_Icon");

        // The icon: 16x16 at the right of the control, vertically centered; not part of form.Controls.
        ErrorProvider.ErrorWindow window = Assert.Single(provider.NTErrorWindows);
        Assert.Same(form, window.Parent);
        Assert.Equal(2, form.Controls.Count);
        Control icon = Assert.Single(form.NTChildWindows!);
        Assert.Equal(new Rectangle(140, 23, 16, 16), icon.Bounds);
        Assert.True(CountRed(s, icon.Bounds) > 60);

        // Hovering the icon shows the error text.
        HeadlessWindow headless = WindowOf(form);
        headless.MouseMove(148, 31);
        Pump(50);
        ToolTip tip = window.ToolTip!;
        Assert.Same(icon, tip.NTCurrentTool);
        Assert.Equal("The value is required.", ((ToolTip.NTToolTipWindow)tip.NTTipWindow!).TipText);
        Snapshot(tip.NTTipWindow!, "ErrorProvider_ToolTip");

        headless.MouseMove(300, 150);
        DoEvents();
        Assert.Null(tip.NTCurrentTool);

        // Alignment and padding.
        provider.SetIconAlignment(box, ErrorIconAlignment.TopLeft);
        provider.SetIconPadding(box, 2);
        Assert.Equal(new Rectangle(20 - 16 - 2, 20, 16, 16), icon.Bounds);

        // Following the control.
        box.Location = new Point(40, 30);
        Assert.Equal(new Rectangle(40 - 16 - 2, 30, 16, 16), icon.Bounds);

        // Clearing the error removes the icon.
        provider.SetError(box, "");
        Assert.Null(form.NTChildWindows);
        Assert.Empty(window.ControlItems);
        s = Snapshot(form, "ErrorProvider_Cleared");
        Assert.Equal(0, CountRed(s, new Rectangle(0, 0, 320, 160)));
    }

    [Fact]
    public void Blinks_ThenStays()
    {
        using Form form = CreateForm();
        TextBox box = new() { Bounds = new Rectangle(20, 20, 120, 23) };
        form.Controls.Add(box);
        form.Show();
        using ErrorProvider provider = new() { BlinkRate = 20, BlinkStyle = ErrorBlinkStyle.BlinkIfDifferentError };

        provider.SetError(box, "Wrong");
        ErrorProvider.ErrorWindow window = Assert.Single(provider.NTErrorWindows);
        Assert.True(window.IsBlinking);
        ErrorProvider.NTErrorIcon icon = (ErrorProvider.NTErrorIcon)form.NTChildWindows![0];

        bool sawHidden = false;
        long end = Environment.TickCount64 + 2000;
        while (window.IsBlinking && Environment.TickCount64 < end)
        {
            Thread.Sleep(5);
            DoEvents();
            sawHidden |= !icon.IconVisible;
        }

        Assert.True(sawHidden);
        Assert.False(window.IsBlinking);
        Assert.True(icon.IconVisible);

        // AlwaysBlink keeps blinking.
        provider.BlinkStyle = ErrorBlinkStyle.AlwaysBlink;
        Assert.True(window.IsBlinking);
        provider.Clear();
        Assert.Null(form.NTChildWindows);
    }

    [Fact]
    public void Icons_InContainers_AndCustomIcon()
    {
        using Form form = CreateForm();
        Panel panel = new() { Bounds = new Rectangle(10, 10, 300, 100) };
        TextBox inner = new() { Bounds = new Rectangle(10, 10, 100, 23) };
        TextBox outer = new() { Bounds = new Rectangle(10, 120, 100, 23) };
        panel.Controls.Add(inner);
        form.Controls.AddRange([panel, outer]);
        form.Show();

        using ErrorProvider provider = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
        provider.SetError(inner, "Inner");
        provider.SetError(outer, "Outer");
        Assert.Equal(2, provider.NTErrorWindows.Count());
        Assert.Single(panel.NTChildWindows!);
        Assert.Single(form.NTChildWindows!);
        Assert.Equal(new Size(16, 16), provider.Icon.Size);

        // A custom icon (from SDM SystemIcons) replaces the default one.
        provider.Icon = SystemIcons.Warning;
        Bitmap s = Snapshot(form, "ErrorProvider_CustomIcon");
        Rectangle innerIcon = panel.NTChildWindows![0].Bounds;
        innerIcon.Offset(panel.Location);
        int painted = 0;
        for (int y = innerIcon.Top; y < innerIcon.Bottom; y++)
        {
            for (int x = innerIcon.Left; x < innerIcon.Right; x++)
            {
                if (s.GetPixel(x, y).ToArgb() != s.GetPixel(innerIcon.Right + 20, innerIcon.Top).ToArgb())
                {
                    painted++;
                }
            }
        }

        Assert.True(painted > 40, painted.ToString());

        // Hiding the control removes its icon.
        outer.Visible = false;
        Assert.Null(form.NTChildWindows);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Help and HelpProvider
    // ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void HelpProvider_F1_ShowsTheHelpStringInAPopup()
    {
        using Form form = CreateForm();
        TextBox box = new() { Bounds = new Rectangle(20, 20, 120, 23) };
        TextBox other = new() { Bounds = new Rectangle(20, 80, 120, 23) };
        form.Controls.AddRange([box, other]);
        form.Show();
        using HelpProvider help = new();
        help.SetHelpString(box, "Type your name here.");
        Assert.True(help.GetShowHelp(box));

        box.Focus();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(50, 30);
        window.KeyPress(Keys.F1);
        DoEvents();

        Control popup = Help.NTCurrentPopup!;
        Assert.NotNull(popup);
        Assert.Equal("Type your name here.", popup.Text);
        HeadlessWindow popupWindow = WindowOf(popup);
        Assert.Equal(System.Windows.Forms.Platform.PlatformWindowKind.Popup, popupWindow.Options.Kind);

        // The top center is at the mouse position.
        Rectangle bounds = popup.Bounds;
        Assert.Equal(130, bounds.Y);
        Assert.InRange(bounds.X + bounds.Width / 2, 148, 152);
        Bitmap s = Snapshot(popup, "Help_Popup");
        Assert.Equal(NTTheme.Resolve(SystemColors.WindowFrame).ToArgb(), s.GetPixel(0, 5).ToArgb());
        Assert.Equal(NTTheme.Resolve(SystemColors.Window).ToArgb(), s.GetPixel(3, 3).ToArgb());

        // Any key closes it.
        window.KeyPress(Keys.A);
        DoEvents();
        Assert.Null(Help.NTCurrentPopup);

        // A control without help: HelpRequested bubbles to the form, nothing is shown.
        int formHelp = 0;
        form.HelpRequested += (s, e) => formHelp++;
        other.Focus();
        window.KeyPress(Keys.F1);
        DoEvents();
        Assert.Equal(1, formHelp);
        Assert.Null(Help.NTCurrentPopup);
    }

    [Fact]
    public void Help_ShowPopup_ClosesOnClick()
    {
        using Form form = CreateForm();
        form.Show();
        Help.ShowPopup(form, "A popup with a rather long text that wraps on several lines because it is longer than the maximum width of a help popup.", new Point(300, 300));
        DoEvents();
        Control popup = Help.NTCurrentPopup!;
        Assert.NotNull(popup);
        Assert.True(popup.Height > 40, popup.Size.ToString());
        Assert.True(popup.Width <= 380, popup.Size.ToString());
        Snapshot(popup, "Help_Popup_Wrapped");

        WindowOf(popup).Click(5, 5);
        DoEvents();
        Assert.Null(Help.NTCurrentPopup);
    }

    [Fact]
    public void Help_ShowHelp_OpensUrls_AndIgnoresCompiledHelp()
    {
        List<string> opened = [];
        List<string?> unsupported = [];
        Help.NTOpenOverride = opened.Add;
        Action<Control?, string?, HelpNavigator, object?> handler = (c, url, n, p) => unsupported.Add(url);
        Help.NTUnsupportedHelpRequested += handler;
        try
        {
            using Form form = CreateForm();
            Help.ShowHelp(form, "https://example.com/help");
            Help.ShowHelp(form, "https://example.com/help", HelpNavigator.Topic, "intro");
            Help.ShowHelp(form, "manual.chm", HelpNavigator.Topic, "intro.htm");
            Assert.Equal(["https://example.com/help", "https://example.com/help#intro"], opened);
            Assert.Equal(["manual.chm"], unsupported);

            // HelpProvider with a namespace opens it on F1.
            TextBox box = new() { Bounds = new Rectangle(20, 20, 120, 23) };
            form.Controls.Add(box);
            form.Show();
            using HelpProvider help = new() { HelpNamespace = "https://example.com/app" };
            help.SetHelpKeyword(box, "names");
            help.SetHelpNavigator(box, HelpNavigator.Topic);
            box.Focus();
            WindowOf(form).KeyPress(Keys.F1);
            Assert.Equal("https://example.com/app#names", opened[^1]);
        }
        finally
        {
            Help.NTOpenOverride = null;
            Help.NTUnsupportedHelpRequested -= handler;
        }
    }
}
