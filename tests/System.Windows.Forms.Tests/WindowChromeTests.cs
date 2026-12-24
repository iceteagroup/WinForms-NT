// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  WindowChrome (docs/WINDOWCHROME.md): the client area over the caption and borders, the hit test rules, the input
///  routing, the theme caption buttons drawn over the content, SystemCommands, designer serialization, MDI children.
/// </summary>
public class WindowChromeTests : HeadlessTest
{
    private static Form CreateForm(WindowChrome? chrome = null, FormBorderStyle style = FormBorderStyle.Sizable, string theme = "windows11-light")
    {
        Application.SetTheme(theme);
        Form form = new()
        {
            // The border style first: changing it keeps ClientSize (as Windows Forms), the size is set after.
            FormBorderStyle = style,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(100, 100, 400, 300),
            Text = "Chrome",
            BackColor = Color.White,
            WindowChrome = chrome,
        };
        return form;
    }

    private static Form Show(Form form)
    {
        form.Show();
        DoEvents();
        return form;
    }

    private static PlatformHitTest Hit(Form form, int x, int y) => WindowOf(form).Sink.HitTest(new Point(x, y));

    // -----------------------------------------------------------------------------------------------------------------
    // Client area
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Chrome_ExtendsTheClientArea_OverTheCaptionAndBorders_AndKeepsTheSize()
    {
        using Form form = Show(CreateForm());
        Size size = form.Size;
        Assert.Equal(new Padding(8, 31, 8, 8), NTFormChrome.GetPadding(form));
        Size before = form.ClientSize;

        form.WindowChrome = new WindowChrome();
        DoEvents();
        int margin = NTFormChrome.GetInvisibleMargin(form);
        Assert.Equal(7, margin);
        Assert.Equal(size, form.Size);
        Assert.Equal(new Padding(margin, 0, margin, margin), NTFormChrome.GetPadding(form));
        Assert.Equal(new Size(400 - 2 * margin, 300 - margin), form.ClientSize);
        Assert.True(form.ClientSize.Height > before.Height);
        Assert.Equal(new Rectangle(Point.Empty, form.ClientSize), form.ClientRectangle);
        Assert.Equal(form.ClientRectangle, form.DisplayRectangle);

        // The client area is the visible window: its screen rectangle is the frame.
        Rectangle frame = NTFormChrome.GetFrame(form);
        Assert.Equal(new Rectangle(form.Left + frame.X, form.Top + frame.Y, frame.Width, frame.Height), form.RectangleToScreen(form.ClientRectangle));

        // Back to the themed frame: the same size, the caption is non-client again.
        form.WindowChrome = null;
        DoEvents();
        Assert.Equal(size, form.Size);
        Assert.Equal(before, form.ClientSize);
    }

    [Theory]
    [InlineData(NonClientFrameEdges.None, 7, 0, 7, 7)]
    [InlineData(NonClientFrameEdges.Left, 8, 0, 7, 7)]
    [InlineData(NonClientFrameEdges.Top, 7, 1, 7, 7)]
    [InlineData(NonClientFrameEdges.Left | NonClientFrameEdges.Right | NonClientFrameEdges.Bottom, 8, 0, 8, 8)]
    [InlineData(NonClientFrameEdges.Left | NonClientFrameEdges.Top | NonClientFrameEdges.Right | NonClientFrameEdges.Bottom, 8, 1, 8, 8)]
    public void NonClientFrameEdges_KeepTheThemeBorder(NonClientFrameEdges edges, int left, int top, int right, int bottom)
    {
        using Form form = Show(CreateForm(new WindowChrome { NonClientFrameEdges = edges }));
        Assert.Equal(new Padding(left, top, right, bottom), NTFormChrome.GetPadding(form));
        Assert.Equal(new Size(400 - left - right, 300 - top - bottom), form.ClientSize);
    }

    [Fact]
    public void GlassFrameThickness_PaintsTheCaptionColorUnderTheContent_WithoutChangingTheClientArea()
    {
        WindowChrome chrome = new();
        using Form form = Show(CreateForm(chrome));
        Size client = form.ClientSize;
        Color caption = NTFormChrome.CaptionBackColor(active: form.Active);

        chrome.GlassFrameThickness = new Padding(0, 40, 0, 0);
        DoEvents();
        Assert.Equal(client, form.ClientSize);
        Bitmap surface = Snapshot(form, "windowchrome-glass");
        Assert.Equal(caption.ToArgb(), surface.GetPixel(200, 20).ToArgb());
        Assert.Equal(Color.White.ToArgb(), surface.GetPixel(200, 60).ToArgb());

        chrome.GlassFrameThickness = WindowChrome.GlassFrameCompleteThickness;
        DoEvents();
        Assert.Equal(client, form.ClientSize);
        surface = Snapshot(form, "windowchrome-glass-complete");
        Assert.Equal(caption.ToArgb(), surface.GetPixel(200, 200).ToArgb());
    }

    [Fact]
    public void Maximized_KeepsTheContentInsideTheWorkingArea()
    {
        using Form form = Show(CreateForm(new WindowChrome()));
        form.WindowState = FormWindowState.Maximized;
        DoEvents();
        Rectangle area = Screen.FromControl(form).WorkingArea;
        Assert.Equal(area, form.RectangleToScreen(form.ClientRectangle));

        // No resize border; the caption band starts at the top of the working area.
        Point origin = new(area.X - form.Left, area.Y - form.Top);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, origin.X + 200, origin.Y + 2));
        Assert.Equal(PlatformHitTest.Client, Hit(form, origin.X + 1, origin.Y + 200));
        Assert.Equal(PlatformHitTest.Transparent, Hit(form, origin.X - 3, origin.Y + 200));
    }

    [Fact]
    public void Borderless_ClientIsTheWholeWindow()
    {
        using Form form = Show(CreateForm(new WindowChrome { CaptionHeight = 0, UseAeroCaptionButtons = false, ResizeBorderThickness = Padding.Empty }, FormBorderStyle.None));
        Assert.Equal(new Size(400, 300), form.ClientSize);
        Assert.Equal(PlatformHitTest.Client, Hit(form, 1, 1));
        Assert.Empty(NTFormChrome.GetButtons(form));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Hit testing
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void HitTest_CaptionButtons_ThenResizeBorder_ThenCaptionBand_ThenClient()
    {
        using Form form = Show(CreateForm(new WindowChrome()));
        List<(NTFormChrome.Part Part, Rectangle Bounds)> buttons = NTFormChrome.GetButtons(form);
        Assert.Equal([NTFormChrome.Part.Close, NTFormChrome.Part.Maximize, NTFormChrome.Part.Minimize], buttons.Select(b => b.Part));
        Point Center(NTFormChrome.Part part) => buttons.Single(b => b.Part == part).Bounds is var r ? new Point(r.X + r.Width / 2, r.Y + r.Height / 2) : default;

        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, Center(NTFormChrome.Part.Close).X, Center(NTFormChrome.Part.Close).Y));
        Assert.Equal(PlatformHitTest.MaximizeButton, Hit(form, Center(NTFormChrome.Part.Maximize).X, Center(NTFormChrome.Part.Maximize).Y));
        Assert.Equal(PlatformHitTest.MinimizeButton, Hit(form, Center(NTFormChrome.Part.Minimize).X, Center(NTFormChrome.Part.Minimize).Y));

        // The caption buttons win over the resize border at the top edge.
        Rectangle close = buttons[0].Bounds;
        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, close.X + 10, close.Y + 1));

        // The resize border from the window edges (theme default: the margin and a pixel, 4 at the top).
        Assert.Equal(PlatformHitTest.Left, Hit(form, 3, 150));
        Assert.Equal(PlatformHitTest.Left, Hit(form, 7, 150));
        Assert.Equal(PlatformHitTest.Right, Hit(form, 396, 150));
        Assert.Equal(PlatformHitTest.Bottom, Hit(form, 200, 296));
        Assert.Equal(PlatformHitTest.Top, Hit(form, 200, 2));
        Assert.Equal(PlatformHitTest.TopLeft, Hit(form, 10, 1));
        Assert.Equal(PlatformHitTest.BottomRight, Hit(form, 395, 297));
        Assert.Equal(PlatformHitTest.BottomLeft, Hit(form, 2, 296));

        // The caption band (the theme caption and border: 31 pixels from the top of the client area).
        int band = NTFormChrome.GetThemeCaptionHeight(form) + NTFormChrome.GetBorderWidth(form);
        Assert.Equal(31, band);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 200, 10));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 200, band - 1));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 200, band));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 20, 150));
    }

    [Fact]
    public void HitTest_CustomThicknessAndCaptionHeight()
    {
        using Form form = Show(CreateForm(new WindowChrome { ResizeBorderThickness = new Padding(20), CaptionHeight = 60, UseAeroCaptionButtons = false }));
        Assert.Empty(NTFormChrome.GetButtons(form));
        Assert.Equal(PlatformHitTest.Left, Hit(form, 18, 150));
        Assert.Equal(PlatformHitTest.Top, Hit(form, 200, 15));
        Assert.Equal(PlatformHitTest.TopRight, Hit(form, 390, 15));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 200, 50));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 200, 61));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 370, 40));
        Assert.Equal(PlatformHitTest.Right, Hit(form, 390, 40));
    }

    [Fact]
    public void HitTest_GripsAndChromeHitTestControls()
    {
        Panel grip = new() { Bounds = new Rectangle(360, 260, 20, 20) };
        Panel logo = new() { Bounds = new Rectangle(150, 120, 60, 60) };
        Label inLogo = new() { Bounds = new Rectangle(10, 10, 20, 20) };
        logo.Controls.Add(inLogo);
        Button minimize = new() { Bounds = new Rectangle(10, 100, 40, 30) };
        Button maximize = new() { Bounds = new Rectangle(60, 100, 40, 30) };
        Button close = new() { Bounds = new Rectangle(110, 100, 40, 30) };
        WindowChrome.SetResizeGripDirection(grip, ResizeGripDirection.BottomRight);
        WindowChrome.SetHitTest(logo, WindowChromeHitTest.Caption);
        WindowChrome.SetHitTest(minimize, WindowChromeHitTest.Minimize);
        WindowChrome.SetHitTest(maximize, WindowChromeHitTest.Maximize);
        WindowChrome.SetHitTest(close, WindowChromeHitTest.Close);
        Assert.Equal(ResizeGripDirection.BottomRight, WindowChrome.GetResizeGripDirection(grip));
        Assert.Equal(WindowChromeHitTest.Caption, WindowChrome.GetHitTest(logo));
        Assert.Equal(WindowChromeHitTest.Default, WindowChrome.GetHitTest(inLogo));

        using Form form = CreateForm(new WindowChrome());
        form.Controls.AddRange([grip, logo, minimize, maximize, close]);
        Show(form);
        Point Surface(Control c, int x, int y) => new(c.Left + x + 7, c.Top + y);

        Point p = Surface(grip, 5, 5);
        Assert.Equal(PlatformHitTest.BottomRight, Hit(form, p.X, p.Y));
        p = Surface(logo, 50, 50);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, p.X, p.Y));
        p = Surface(logo, 15, 15);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, p.X, p.Y));
        p = Surface(minimize, 5, 5);
        Assert.Equal(PlatformHitTest.MinimizeButton, Hit(form, p.X, p.Y));
        p = Surface(maximize, 5, 5);
        Assert.Equal(PlatformHitTest.MaximizeButton, Hit(form, p.X, p.Y));
        p = Surface(close, 5, 5);
        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, p.X, p.Y));

        // A grip does not resize a maximized window.
        form.WindowState = FormWindowState.Maximized;
        DoEvents();
        p = new Point(grip.Left + 5 + NTFormChrome.GetPadding(form).Left, grip.Top + 5 + NTFormChrome.GetPadding(form).Top);
        Assert.Equal(PlatformHitTest.Client, Hit(form, p.X, p.Y));
    }

    [Fact]
    public void HitTest_HitTestVisibleControlsInTheCaptionBand_AreClient_Inherited()
    {
        TextBox search = new() { Bounds = new Rectangle(100, 4, 120, 22) };
        Panel tabs = new() { Bounds = new Rectangle(230, 0, 100, 30) };
        Button tab = new() { Bounds = new Rectangle(0, 0, 50, 30) };
        tabs.Controls.Add(tab);
        Label title = new() { Bounds = new Rectangle(10, 5, 60, 20), Text = "Title" };
        using Form form = CreateForm(new WindowChrome());
        form.Controls.AddRange([search, tabs, title]);
        Show(form);

        // Not hit-test visible: the caption.
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 7 + 110, 10));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 7 + 240, 10));
        Assert.False(WindowChrome.GetIsHitTestVisibleInChrome(tab));

        WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        WindowChrome.SetIsHitTestVisibleInChrome(tabs, true);
        Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(tab));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 7 + 110, 10));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 7 + 240, 10));

        // A child can opt out again; SetHitTest(Client) is the same as visible.
        WindowChrome.SetIsHitTestVisibleInChrome(tab, false);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 7 + 240, 10));
        WindowChrome.SetHitTest(title, WindowChromeHitTest.Client);
        Assert.Equal(PlatformHitTest.Client, Hit(form, 7 + 20, 10));
    }

    [Fact]
    public void HitTest_RightToLeftLayout_MirrorsTheButtonsAndTheEdges()
    {
        using Form form = CreateForm(new WindowChrome());
        form.RightToLeft = RightToLeft.Yes;
        form.RightToLeftLayout = true;
        Show(form);

        // The buttons are on the left of the surface, the caption on the right.
        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, 7 + 20, 15));
        Assert.Equal(PlatformHitTest.MaximizeButton, Hit(form, 7 + 46 + 20, 15));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 380, 15));
        Assert.Equal(PlatformHitTest.Left, Hit(form, 3, 150));
        Assert.Equal(PlatformHitTest.Right, Hit(form, 396, 150));
        Assert.Equal(PlatformHitTest.TopRight, Hit(form, 390, 1));

        // The caption buttons bounds are in client coordinates (mirrored): at the client's leading edge.
        Rectangle bounds = form.WindowChrome!.CaptionButtonsBounds;
        int border = NTFormChrome.GetBorderWidth(form);
        Assert.Equal(new Rectangle(form.ClientSize.Width - border - 3 * 46, border, 3 * 46, NTFormChrome.GetThemeCaptionHeight(form)), bounds);

        // Painted on the left.
        Bitmap surface = Snapshot(form, "windowchrome-rtl");
        Assert.NotEqual(Color.White.ToArgb(), DarkestIn(surface, new Rectangle(7 + 10, 1, 30, 28)).ToArgb());
    }

    [Fact]
    public void HitTest_AtScale150_IsInLogicalPixels()
    {
        Platform.WindowScale = 1.5f;
        TextBox box = new() { Bounds = new Rectangle(100, 4, 120, 22) };
        WindowChrome.SetIsHitTestVisibleInChrome(box, true);
        using Form form = CreateForm(new WindowChrome());
        form.Controls.Add(box);
        Show(form);
        Assert.Equal(1.5f, WindowOf(form).Scale);
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 60, 10));
        Assert.Equal(PlatformHitTest.Client, Hit(form, 7 + 110, 10));
        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, 380, 10));
        Assert.Equal(PlatformHitTest.Left, Hit(form, 3, 150));
        Bitmap surface = Snapshot(form, "windowchrome-150");
        Assert.Equal(600, surface.Width);
    }

    [Fact]
    public void HitTest_FixedBorder_HasNoResizeBorder()
    {
        using Form form = Show(CreateForm(new WindowChrome(), FormBorderStyle.FixedSingle));
        int margin = NTFormChrome.GetInvisibleMargin(form);
        Assert.Equal(PlatformHitTest.Transparent, Hit(form, margin - 1, 150));
        Assert.Equal(PlatformHitTest.Client, Hit(form, margin + 1, 150));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 150, 1));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Input routing
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ControlsInTheCaptionBand_GetNoMouse_UnlessHitTestVisible()
    {
        int boxPresses = 0, buttonClicks = 0;
        TextBox box = new() { Bounds = new Rectangle(60, 4, 100, 22) };
        box.MouseDown += (s, e) => boxPresses++;
        Button button = new() { Bounds = new Rectangle(170, 2, 60, 26) };
        button.Click += (s, e) => buttonClicks++;
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        using Form form = CreateForm(new WindowChrome());
        form.Controls.AddRange([box, button]);
        Show(form);
        HeadlessWindow window = WindowOf(form);

        window.Click(7 + 70, 10);
        DoEvents();
        Assert.Equal(0, boxPresses);
        Assert.Equal(PlatformHitTest.Client, Hit(form, 7 + 190, 10));
        Assert.Same(button, WindowOf(form).Sink is NTTopLevelWindow top ? top.HitTest(new Point(7 + 190, 10), out bool inClient) : null);
        window.Click(7 + 190, 10);
        DoEvents();
        Assert.Equal(1, buttonClicks);

        // Below the band the text box gets the mouse.
        box.Top = 60;
        DoEvents();
        window.Click(7 + 70, 66);
        DoEvents();
        Assert.Equal(1, boxPresses);

        WindowChrome.SetIsHitTestVisibleInChrome(box, true);
        box.Top = 4;
        DoEvents();
        window.Click(7 + 70, 10);
        DoEvents();
        Assert.Equal(2, boxPresses);
    }

    [Fact]
    public void Caption_DoubleClickMaximizesAndRestores_RightClickShowsTheSystemMenu()
    {
        Panel title = new() { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(32, 32, 32) };
        using Form form = CreateForm(new WindowChrome { CaptionHeight = 40 });
        form.Controls.Add(title);
        Show(form);
        HeadlessWindow window = WindowOf(form);

        window.DoubleClick(150, 20);
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
        Rectangle client = form.RectangleToScreen(form.ClientRectangle);
        Point onCaption = new(client.X - form.Left + 150, client.Y - form.Top + 20);
        window.DoubleClick(onCaption.X, onCaption.Y);
        DoEvents();
        Assert.Equal(FormWindowState.Normal, form.WindowState);

        window.MouseDown(150, 20, MouseButtons.Right);
        window.MouseUp(150, 20, MouseButtons.Right);
        DoEvents();
        ToolStripDropDownMenu menu = Assert.IsType<ToolStripDropDownMenu>(NTSystemMenu.OpenMenu);
        Assert.Contains(menu.Items.Cast<ToolStripItem>(), i => i.Text == "Ma&ximize");
        menu.Close();
        DoEvents();
    }

    [Fact]
    public void CaptionButtons_HoverPressAndClick()
    {
        WindowChrome chrome = new();
        Panel title = new() { Dock = DockStyle.Top, Height = 32, BackColor = Color.White };
        using Form form = CreateForm(chrome);
        form.Controls.Add(title);
        Show(form);
        HeadlessWindow window = WindowOf(form);
        Rectangle maximize = NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Maximize).Bounds;
        Rectangle close = NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Close).Bounds;

        // Painted over the content: the glyph of the maximize button.
        Bitmap surface = Snapshot(form, "windowchrome-buttons");
        Assert.True(DarkestIn(surface, maximize).GetBrightness() < 0.5f);
        Color face = surface.GetPixel(maximize.X + 3, maximize.Y + 3);
        Assert.Equal(Color.White.ToArgb(), face.ToArgb());

        // Hover: the hot face of the theme over the content.
        window.MouseMove(maximize.X + 3, maximize.Y + 3);
        surface = Snapshot(form, "windowchrome-buttons-hot");
        Assert.NotEqual(Color.White.ToArgb(), surface.GetPixel(maximize.X + 3, maximize.Y + 3).ToArgb());

        // Leaving for the content clears it.
        window.MouseMove(200, 150);
        surface = Snapshot(form, "windowchrome-buttons-left");
        Assert.Equal(Color.White.ToArgb(), surface.GetPixel(maximize.X + 3, maximize.Y + 3).ToArgb());

        // A click maximizes; then restores.
        window.Click(maximize.X + 10, maximize.Y + 10);
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
        maximize = NTFormChrome.GetButtons(form).Single(b => b.Part == NTFormChrome.Part.Maximize).Bounds;
        window.Click(maximize.X + 10, maximize.Y + 10);
        DoEvents();
        Assert.Equal(FormWindowState.Normal, form.WindowState);

        // The caption button glyph color of the chrome.
        chrome.CaptionButtonForeColor = Color.Red;
        surface = Snapshot(form, "windowchrome-buttons-fore");
        Color reddest = PixelsIn(surface, close).OrderByDescending(c => c.R - c.G).First();
        Assert.True(reddest.R > 200 && reddest.G < 80, reddest.ToString());

        // Close: a user close.
        CloseReason reason = CloseReason.None;
        form.FormClosed += (s, e) => reason = e.CloseReason;
        window.Click(close.X + 10, close.Y + 10);
        DoEvents();
        Assert.Equal(CloseReason.UserClosing, reason);
        Assert.True(form.IsDisposed);
    }

    [Fact]
    public void MacTheme_TrafficLightsAtTheTopLeft()
    {
        using Form form = Show(CreateForm(new WindowChrome(), theme: "macos-light"));
        List<(NTFormChrome.Part Part, Rectangle Bounds)> buttons = NTFormChrome.GetButtons(form);
        Assert.Equal(NTFormChrome.Part.Close, buttons[0].Part);
        Assert.True(buttons[0].Bounds.X < 40);
        Assert.Equal(PlatformHitTest.CloseButton, Hit(form, buttons[0].Bounds.X + 10, buttons[0].Bounds.Y + 10));
        Assert.Equal(PlatformHitTest.Caption, Hit(form, 380, 10));
        Assert.True(form.WindowChrome!.CaptionButtonsBounds.X < 40);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // SystemCommands
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SystemCommands_MinimizeMaximizeRestoreCloseAndSystemMenu()
    {
        Form form = Show(CreateForm(new WindowChrome()));
        SystemCommands.MaximizeWindow(form);
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
        SystemCommands.RestoreWindow(form);
        Assert.Equal(FormWindowState.Normal, form.WindowState);
        SystemCommands.MinimizeWindow(form);
        Assert.Equal(FormWindowState.Minimized, form.WindowState);
        SystemCommands.RestoreWindow(form);
        DoEvents();

        SystemCommands.ShowSystemMenu(form, new Point(form.Left + 50, form.Top + 30));
        DoEvents();
        ToolStripDropDownMenu menu = Assert.IsType<ToolStripDropDownMenu>(NTSystemMenu.OpenMenu);
        Assert.Equal(form.Left + 50, menu.Bounds.X);
        menu.Close();
        DoEvents();

        CloseReason reason = CloseReason.None;
        form.FormClosing += (s, e) => reason = e.CloseReason;
        SystemCommands.CloseWindow(form);
        DoEvents();
        Assert.Equal(CloseReason.UserClosing, reason);
        Assert.True(form.IsDisposed);
        Assert.Throws<ArgumentNullException>(() => SystemCommands.CloseWindow(null!));
    }

    [Fact]
    public void CustomCaptionButtons_SetHitTestAndSystemCommands()
    {
        Button maximize = new() { Text = "[]", Bounds = new Rectangle(300, 0, 40, 30) };
        WindowChrome.SetHitTest(maximize, WindowChromeHitTest.Maximize);
        using Form form = CreateForm(new WindowChrome { UseAeroCaptionButtons = false });
        maximize.Click += (s, e) =>
        {
            if (form.WindowState == FormWindowState.Maximized)
            {
                SystemCommands.RestoreWindow(form);
            }
            else
            {
                SystemCommands.MaximizeWindow(form);
            }
        };
        form.Controls.Add(maximize);
        Show(form);
        Assert.Equal(PlatformHitTest.MaximizeButton, Hit(form, 7 + 310, 10));

        // The control gets the mouse (it is not the caption), the application runs the command.
        WindowOf(form).Click(7 + 310, 10);
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Designer serialization, API
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Designer_SerializesWindowChrome_OnlyWhenSet()
    {
        using Form form = new();
        PropertyDescriptor property = TypeDescriptor.GetProperties(form)[nameof(Form.WindowChrome)]!;
        Assert.False(property.ShouldSerializeValue(form));
        Assert.True(property.Converter is WindowChromeConverter);
        Assert.Equal("(none)", property.Converter.ConvertToString(null));

        WindowChrome chrome = new();
        form.WindowChrome = chrome;
        Assert.True(property.ShouldSerializeValue(form));
        Assert.Equal("(WindowChrome)", property.Converter.ConvertToString(chrome));

        // new WindowChrome(), then the properties that differ from their defaults.
        InstanceDescriptor descriptor = Assert.IsType<InstanceDescriptor>(property.Converter.ConvertTo(chrome, typeof(InstanceDescriptor)));
        Assert.False(descriptor.IsComplete);
        Assert.IsType<WindowChrome>(descriptor.Invoke());
        Assert.True(property.Converter.GetPropertiesSupported());
        PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(chrome);
        string[] serialized() => [.. properties.Cast<PropertyDescriptor>().Where(p => !p.IsReadOnly && p.ShouldSerializeValue(chrome)).Select(p => p.Name).Order()];
        Assert.Empty(serialized());

        chrome.CaptionHeight = 40;
        chrome.ResizeBorderThickness = new Padding(6);
        chrome.CornerRadius = new CornerRadius(8, 8, 0, 0);
        chrome.GlassFrameThickness = WindowChrome.GlassFrameCompleteThickness;
        chrome.UseAeroCaptionButtons = false;
        chrome.NonClientFrameEdges = NonClientFrameEdges.Bottom;
        chrome.CaptionButtonForeColor = Color.White;
        Assert.Equal(
            ["CaptionButtonForeColor", "CaptionHeight", "CornerRadius", "GlassFrameThickness", "NonClientFrameEdges", "ResizeBorderThickness", "UseAeroCaptionButtons"],
            serialized());
        foreach (PropertyDescriptor p in properties)
        {
            if (p.CanResetValue(chrome))
            {
                p.ResetValue(chrome);
            }
        }

        Assert.Empty(serialized());
        Assert.Equal(-1, chrome.CaptionHeight);
        Assert.Equal(new Padding(-1), chrome.ResizeBorderThickness);
        Assert.Equal(new CornerRadius(-1), chrome.CornerRadius);

        property.ResetValue(form);
        Assert.Null(form.WindowChrome);
        Assert.False(property.ShouldSerializeValue(form));
    }

    [Fact]
    public void CornerRadius_ConvertsFromAndToStrings_AndInstanceDescriptors()
    {
        TypeConverter converter = TypeDescriptor.GetConverter(typeof(CornerRadius));
        Assert.Equal(new CornerRadius(8, 8, 0, 0), converter.ConvertFromInvariantString("8, 8, 0, 0"));
        Assert.Equal(new CornerRadius(4), converter.ConvertFromInvariantString("4"));
        Assert.Equal("1, 2, 3, 4", converter.ConvertToInvariantString(new CornerRadius(1, 2, 3, 4)));
        InstanceDescriptor descriptor = Assert.IsType<InstanceDescriptor>(converter.ConvertTo(new CornerRadius(1, 2, 3, 4), typeof(InstanceDescriptor)));
        Assert.Equal(new CornerRadius(1, 2, 3, 4), descriptor.Invoke());
        Assert.Throws<ArgumentException>(() => converter.ConvertFromInvariantString("1, 2"));
        Assert.True(new CornerRadius(3).IsUniform);
    }

    [Fact]
    public void Api_StaticAccessorsAndValidation()
    {
        using Form form = new();
        WindowChrome chrome = new();
        WindowChrome.SetWindowChrome(form, chrome);
        Assert.Same(chrome, WindowChrome.GetWindowChrome(form));
        Assert.Same(chrome, form.WindowChrome);
        WindowChrome.SetWindowChrome(form, null);
        Assert.Null(form.WindowChrome);
        Assert.Throws<ArgumentOutOfRangeException>(() => chrome.CaptionHeight = -2);
        Assert.Throws<InvalidEnumArgumentException>(() => chrome.NonClientFrameEdges = (NonClientFrameEdges)16);
        Assert.Throws<InvalidEnumArgumentException>(() => WindowChrome.SetResizeGripDirection(form, (ResizeGripDirection)42));
        Assert.Throws<ArgumentNullException>(() => WindowChrome.SetHitTest(null!, WindowChromeHitTest.Caption));
        Assert.Equal(new Padding(-1), WindowChrome.GlassFrameCompleteThickness);
        Assert.Equal(Rectangle.Empty, chrome.CaptionButtonsBounds);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // MDI, themes, accessibility
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void MdiChild_WithChrome_ExtendsItsClientArea_AndIsDraggedByItsCaptionBand()
    {
        Application.SetTheme("windows11-light");
        using Form parent = new()
        {
            ClientSize = new Size(640, 420),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(60, 60),
            Text = "MDI",
            IsMdiContainer = true,
        };
        parent.Show();
        Form child = new()
        {
            MdiParent = parent,
            Text = "Child",
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(40, 40, 260, 180),
            WindowChrome = new WindowChrome(),
        };
        int boxPresses = 0;
        TextBox box = new() { Bounds = new Rectangle(60, 4, 100, 22) };
        box.MouseDown += (s, e) => boxPresses++;
        child.Controls.Add(box);
        child.Show();
        DoEvents();
        int margin = NTFormChrome.GetInvisibleMargin(child);
        Assert.Equal(new Size(260 - 2 * margin, 180 - margin), child.ClientSize);

        // The caption band: a press on it (also over the text box) moves the child in process.
        Point screen = child.RectangleToScreen(child.ClientRectangle).Location;
        Point from = new(screen.X - parent.Left + 70, screen.Y - parent.Top + 10);
        HeadlessWindow window = WindowOf(parent);
        Point location = child.Location;
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X + 10, from.Y + 5);
        window.MouseMove(from.X + 30, from.Y + 20);
        window.MouseUp(from.X + 30, from.Y + 20);
        DoEvents();
        Assert.Equal(new Point(location.X + 30, location.Y + 20), child.Location);
        Assert.Equal(0, boxPresses);

        // Its close button, drawn over its content.
        Rectangle close = NTFormChrome.GetButtons(child).Single(b => b.Part == NTFormChrome.Part.Close).Bounds;
        Point closeScreen = NTSystemMenu.WindowToScreen(child, new Point(close.X + 10, close.Y + 10));
        Bitmap surface = Snapshot(parent, "windowchrome-mdi");
        Assert.True(DarkestIn(surface, new Rectangle(closeScreen.X - parent.Left - 10, closeScreen.Y - parent.Top - 10, close.Width, close.Height)).GetBrightness() < 0.5f);
        window.Click(closeScreen.X - parent.Left, closeScreen.Y - parent.Top);
        DoEvents();
        Assert.True(child.IsDisposed);
    }

    [Fact]
    public void ThemeSwitch_KeepsTheChromeSemantics()
    {
        TextBox box = new() { Bounds = new Rectangle(120, 4, 60, 22) };
        WindowChrome.SetIsHitTestVisibleInChrome(box, true);
        using Form form = CreateForm(new WindowChrome());
        form.Controls.Add(box);
        Show(form);
        foreach (string theme in new[] { "classic", "macos-dark", "react-light", "windows11-dark", "gnome-light" })
        {
            Application.SetTheme(theme);
            DoEvents();
            Padding padding = NTFormChrome.GetPadding(form);
            Assert.Equal(0, padding.Top);
            Point boxOnSurface = new(box.Left + padding.Left + 5, box.Top + 5);
            Assert.Equal(PlatformHitTest.Client, Hit(form, boxOnSurface.X, boxOnSurface.Y));
            Assert.Equal(PlatformHitTest.Caption, Hit(form, 220, 12));
            Assert.Equal(PlatformHitTest.Client, Hit(form, form.Width / 2, form.Height / 2));
            Assert.Equal(3, NTFormChrome.GetButtons(form).Count);
            Snapshot(form, "windowchrome-theme-" + theme);
        }
    }

    [Fact]
    public void Accessibility_CaptionButtonsArePushButtons()
    {
        Button custom = new() { Text = "Custom", AccessibleName = "Close window", Bounds = new Rectangle(300, 0, 40, 30) };
        WindowChrome.SetHitTest(custom, WindowChromeHitTest.Close);
        using Form form = CreateForm(new WindowChrome());
        form.Controls.Add(custom);
        Show(form);
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();

        AccessibleObject root = form.AccessibilityObject;
        Assert.Equal(4, root.GetChildCount());
        string?[] names = [.. Enumerable.Range(1, 3).Select(i => root.GetChild(i)!.Name)];
        Assert.Equal(["Close", "Maximize", "Minimize"], names);
        Assert.All(Enumerable.Range(1, 3), i => Assert.Equal(AccessibleRole.PushButton, root.GetChild(i)!.Role));
        Assert.Contains(tree.Nodes, n => n.Name == "Close window" && n.Role == AccessibleRole.PushButton);
        Assert.Contains(tree.Nodes, n => n.Name == "Maximize" && n.Role == AccessibleRole.PushButton);

        Rectangle close = NTFormChrome.GetButtons(form)[0].Bounds;
        Assert.Equal(new Rectangle(form.Left + close.X, form.Top + close.Y, close.Width, close.Height), root.GetChild(1)!.Bounds);

        root.GetChild(2)!.DoDefaultAction();
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
        Assert.Equal("Restore", root.GetChild(2)!.Name);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The Gallery demo
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void GalleryDemo_DarkTitleBarWithTabsSearchAndThemeButtons(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        using Gallery.CustomTitleBarDemo demo = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        demo.Show();
        DoEvents();
        Bitmap surface = Snapshot(demo, $"windowchrome-demo-{(int)(scale * 100)}");
        Assert.Equal((int)Math.Round(demo.Width * scale), surface.Width);
        Point origin = demo.RectangleToScreen(demo.ClientRectangle).Location;
        origin.Offset(-demo.Left, -demo.Top);
        Color Pixel(int x, int y) => surface.GetPixel((int)((origin.X + x) * scale), (int)((origin.Y + y) * scale));

        // The title bar is the content's, its empty part drags the window; the tabs, the search box and the icon are client.
        Assert.Equal(Gallery.CustomTitleBarDemo.TitleBack.ToArgb(), Pixel(450, 20).ToArgb());
        Assert.Equal(PlatformHitTest.Caption, Hit(demo, origin.X + 450, origin.Y + 20));
        Assert.Equal(PlatformHitTest.Client, Hit(demo, origin.X + 60, origin.Y + 20));
        Assert.Equal(PlatformHitTest.Client, Hit(demo, origin.X + 20, origin.Y + 20));
        Rectangle buttons = demo.WindowChrome!.CaptionButtonsBounds;
        Assert.Equal(3 * 46, buttons.Width);
        Assert.Equal(PlatformHitTest.Client, Hit(demo, origin.X + buttons.Left - 30, origin.Y + 20));
        Assert.Equal(PlatformHitTest.CloseButton, Hit(demo, origin.X + buttons.Right - 20, origin.Y + 15));

        // The theme caption buttons over the dark title bar, with white glyphs.
        Rectangle close = new((int)((origin.X + buttons.Right - 46) * scale), (int)((origin.Y + buttons.Top) * scale), (int)(46 * scale), (int)(30 * scale));
        Assert.True(PixelsIn(surface, close).Max(c => c.GetBrightness()) > 0.9f);
        Assert.Equal(Gallery.CustomTitleBarDemo.TitleBack.ToArgb(), surface.GetPixel(close.X + 2, close.Y + 2).ToArgb());

        // The variants: custom caption buttons and the splash.
        using Gallery.CustomCaptionButtonsDemo custom = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 60) };
        custom.Show();
        DoEvents();
        Snapshot(custom, $"windowchrome-buttons-demo-{(int)(scale * 100)}");
        Point customOrigin = custom.RectangleToScreen(custom.ClientRectangle).Location;
        customOrigin.Offset(-custom.Left, -custom.Top);
        Assert.Equal(PlatformHitTest.CloseButton, Hit(custom, customOrigin.X + custom.ClientSize.Width - 30, customOrigin.Y + 20));
        Assert.Equal(PlatformHitTest.MaximizeButton, Hit(custom, customOrigin.X + custom.ClientSize.Width - 74, customOrigin.Y + 20));
        Assert.Equal(PlatformHitTest.Caption, Hit(custom, customOrigin.X + 300, customOrigin.Y + 20));
        Assert.Equal(PlatformHitTest.BottomRight, Hit(custom, customOrigin.X + custom.ClientSize.Width - 8, customOrigin.Y + custom.ClientSize.Height - 8));

        using Gallery.SplashDemo splash = new() { StartPosition = FormStartPosition.Manual, Location = new Point(80, 80) };
        splash.Show();
        DoEvents();
        Bitmap splashSurface = Snapshot(splash, $"windowchrome-splash-{(int)(scale * 100)}");
        Assert.Equal(0, splashSurface.GetPixel(0, 0).A);
        Assert.Equal(255, splashSurface.GetPixel((int)(200 * scale), (int)(20 * scale)).A);
        Assert.Equal(PlatformHitTest.Caption, Hit(splash, 210, 80));
        Assert.Equal(PlatformHitTest.Client, Hit(splash, 210, 20));
    }

    /// <summary>
    ///  The selected tab reaches the content below it. Its FlowLayoutPanel, which does not scroll, was painted as a
    ///  scrolled one: at 175 % its tabs were half a device pixel higher and a row of the title bar showed under them.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(2.25f)]
    public void GalleryDemo_NoLineBetweenTheSelectedTabAndTheContent(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        using Gallery.CustomTitleBarDemo demo = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        demo.Show();
        DoEvents();
        Bitmap surface = Snapshot(demo, $"windowchrome-demo-tab-{(int)(scale * 100)}");
        Control tab = demo.Controls[^1].Controls.OfType<FlowLayoutPanel>().Single().Controls[0];
        Point bottom = tab.PointToScreen(new Point(tab.Width - 20, tab.Height));
        int x = (int)((bottom.X - demo.Left) * scale);
        int y = (int)Math.Round((bottom.Y - demo.Top) * scale);
        for (int row = y - 4; row < y + 4; row++)
        {
            Assert.Equal(demo.BackColor.ToArgb(), surface.GetPixel(x, row).ToArgb());
        }
    }

    [Theory]
    [InlineData("macos-light")]
    [InlineData("classic")]
    [InlineData("gnome-dark")]
    public void GalleryDemo_OtherThemes_KeepTheTitleBarClearOfTheButtons(string theme)
    {
        Application.SetTheme(theme);
        using Gallery.CustomTitleBarDemo demo = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        demo.Show();
        DoEvents();
        Snapshot(demo, $"windowchrome-demo-{theme}");
        Rectangle buttons = demo.WindowChrome!.CaptionButtonsBounds;
        Assert.False(buttons.IsEmpty);
        foreach (Control control in demo.Controls[^1].Controls)
        {
            Assert.False(control.Bounds.IntersectsWith(buttons), $"{control} {control.Bounds} {buttons}");
        }
    }

    [Theory]
    [InlineData("windows11-light", 1f)]
    [InlineData("windows11-light", 1.5f)]
    [InlineData("macos-light", 1f)]
    public void GalleryDemo_Narrowed_NothingOverlapsTheButtons_AndTheWindowKeepsItsMinimum(string theme, float scale)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        using Gallery.CustomTitleBarDemo demo = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        demo.Show();
        DoEvents();
        int full = demo.Width;
        foreach (int width in new[] { full, 700, 560, 300 })
        {
            demo.Width = width;
            DoEvents();
            Assert.True(demo.Width >= demo.MinimumSize.Width, $"{demo.Width} < {demo.MinimumSize.Width}");
            Rectangle buttons = demo.WindowChrome!.CaptionButtonsBounds;
            foreach (Control control in demo.Controls[^1].Controls)
            {
                if (control.Visible)
                {
                    Assert.False(control.Bounds.IntersectsWith(buttons), $"width {width}: {control} {control.Bounds} {buttons}");
                }
            }
        }

        // At the minimum width the icon and the tabs still fit (the search box is hidden first).
        demo.Width = 1;
        DoEvents();
        Assert.Equal(demo.MinimumSize.Width, demo.Width);
        Control tabs = demo.Controls[^1].Controls.OfType<FlowLayoutPanel>().Single();
        Assert.False(tabs.Bounds.IntersectsWith(demo.WindowChrome!.CaptionButtonsBounds));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The frame over the content at every scale
    // -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<float, bool, bool, bool> FrameCases()
    {
        TheoryData<float, bool, bool, bool> cases = [];
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
        {
            foreach (bool rtl in new[] { false, true })
            {
                // Normal at an even and an odd size (the right and bottom edges of the frame at a half device pixel
                // at 1.25, 1.5 and 1.75, the left edge at 10.5 at 1.5), and maximized.
                cases.Add(scale, false, rtl, false);
                cases.Add(scale, false, rtl, true);
                cases.Add(scale, true, rtl, false);
            }
        }

        return cases;
    }

    /// <summary>
    ///  The content of a chrome (a title bar and a page) never paints outside the visible frame: the client clip and
    ///  the border are snapped to the same device pixels, the margin is transparent, the border is whole opaque pixels
    ///  of the theme color over the content on the four sides, and the rounded corners cut the content at the border
    ///  (transparent outside, no content color past the center line of the anti-aliased border). Before, at 1.5 the
    ///  frame's left edge at 10.5 device pixels was rounded to 11 while the client clip covered pixel 10: a column of
    ///  the title bar color outside the border, in the invisible margin.
    /// </summary>
    [Theory]
    [MemberData(nameof(FrameCases))]
    public void Frame_ClipsTheContent_AndDrawsACrispBorderOverIt(float scale, bool maximized, bool rtl, bool odd)
    {
        Color title = Color.FromArgb(255, 0, 0);
        Color page = Color.FromArgb(0, 0, 255);
        Platform.WindowScale = scale;
        using Form form = CreateForm(new WindowChrome { CaptionHeight = 40 });
        form.Size = new Size(odd ? 401 : 400, odd ? 301 : 300);
        form.BackColor = page;
        form.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = page });
        form.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 40, BackColor = title });
        if (rtl)
        {
            form.RightToLeft = RightToLeft.Yes;
            form.RightToLeftLayout = true;
        }

        Show(form);
        if (maximized)
        {
            form.WindowState = FormWindowState.Maximized;
            DoEvents();
        }

        string name = $"windowchrome-frame-{(int)(scale * 100)}{(maximized ? "-max" : odd ? "-odd" : "")}{(rtl ? "-rtl" : "")}";
        Bitmap surface = Snapshot(form, name);
        int width = surface.Width, height = surface.Height;
        int[] pixels = Argb(surface);
        int At(int x, int y) => pixels[y * width + x];

        // The frame in device pixels: the pixels whose centers are inside it (as the clip of the client area).
        Rectangle logical = NTFormChrome.GetFrame(form);
        static int Edge(float v) => (int)Math.Ceiling(v - 0.5f - 1e-4f);
        Rectangle frame = Rectangle.FromLTRB(Edge(logical.Left * scale), Edge(logical.Top * scale), Edge(logical.Right * scale), Edge(logical.Bottom * scale));
        Assert.Equal(form.ClientSize, logical.Size);
        int borderWidth = NTFormChrome.GetBorderWidth(form);
        int stroke = borderWidth > 0 ? Math.Max(1, (int)Math.Floor(borderWidth * scale + 0.25f)) : 0;

        // A maximized form is square, except on macOS, where a zoomed window keeps its rounded corners.
        int radius = NTFormChrome.SquareWhenMaximized(form) ? 0 : NTTheme.GetMetric("Window.CornerRadius", 0);
        Assert.Equal(maximized && !OperatingSystem.IsMacOS(), radius == 0);
        float r = radius * scale;
        int corner = (int)Math.Ceiling(r) + 2;
        int border = NTTheme.Get(form.Active ? "Window.Border.Active" : "Window.Border.Inactive").ToArgb();
        int titleBottom = (int)Math.Round((logical.Top + 40) * scale);
        Rectangle buttons = ButtonsDevice();

        bool InCornerSquare(int x, int y)
            => radius > 0 && (x < frame.Left + corner || x >= frame.Right - corner) && (y < frame.Top + corner || y >= frame.Bottom - corner);

        int Content(int y) => y < titleBottom ? title.ToArgb() : page.ToArgb();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int p = At(x, y);
                if (!frame.Contains(x, y))
                {
                    // The invisible margin (outside the monitor when maximized): nothing of the content.
                    Assert.True((p >>> 24) == 0, $"{name}: pixel ({x}, {y}) outside the frame {frame} is {p:X8}");
                    continue;
                }

                if (InCornerSquare(x, y))
                {
                    continue;
                }

                int inside = Math.Min(Math.Min(x - frame.Left, frame.Right - 1 - x), Math.Min(y - frame.Top, frame.Bottom - 1 - y));
                if (inside < stroke)
                {
                    Assert.True(p == border, $"{name}: border pixel ({x}, {y}) is {p:X8}, not {border:X8}");
                }
                else if (inside == stroke && Math.Abs(y - titleBottom) > 1 && !buttons.Contains(x, y))
                {
                    // Right inside the border: the content, up to the border (no seam, no theme color).
                    Assert.True(p == Content(y), $"{name}: pixel ({x}, {y}) inside the border is {p:X8}, not {Content(y):X8}");
                }
            }
        }

        if (radius == 0)
        {
            return;
        }

        // The rounded corners: transparent outside the outline, no content color past the center line of the border,
        // the content (opaque) inside the border.
        foreach ((float cx, float cy) in new[]
        {
            (frame.Left + r, frame.Top + r), (frame.Right - r, frame.Top + r),
            (frame.Left + r, frame.Bottom - r), (frame.Right - r, frame.Bottom - r),
        })
        {
            for (int y = (int)(cy - r) - 1; y <= (int)(cy + r) + 1; y++)
            {
                for (int x = (int)(cx - r) - 1; x <= (int)(cx + r) + 1; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    bool outward = (cx < frame.Left + frame.Width / 2 ? dx < 0 : dx > 0) && (cy < frame.Top + frame.Height / 2 ? dy < 0 : dy > 0);
                    if (!outward || !frame.Contains(x, y))
                    {
                        continue;
                    }

                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    int p = At(x, y);
                    Color c = Color.FromArgb(p);
                    if (d > r + 0.75f)
                    {
                        Assert.True(c.A == 0, $"{name}: pixel ({x}, {y}) outside the rounded corner is {p:X8}");
                    }
                    else if (d > r - stroke / 2f + 0.25f && c.A > 0)
                    {
                        // The border (gray) or transparent: no title or page color mixed in.
                        int tint = y < titleBottom ? c.R - Math.Max(c.G, c.B) : c.B - Math.Max(c.R, c.G);
                        Assert.True(tint <= 24, $"{name}: pixel ({x}, {y}) on the rounded border shows the content: {p:X8}");
                    }
                    else if (d < r - stroke - 1.5f)
                    {
                        Assert.True(p == Content(y), $"{name}: pixel ({x}, {y}) inside the rounded corner is {p:X8}, not {Content(y):X8}");
                    }
                }
            }
        }

        // The theme caption buttons (drawn over the title bar), in device pixels with a pixel of slack.
        Rectangle ButtonsDevice()
        {
            Rectangle bounds = form.WindowChrome!.CaptionButtonsBounds;
            Rectangle client = form.RectangleToScreen(form.ClientRectangle);
            int left = client.X - form.Left + (rtl ? form.ClientSize.Width - bounds.Right : bounds.Left);
            int top = client.Y - form.Top + bounds.Top;
            return Rectangle.FromLTRB((int)(left * scale) - 1, (int)(top * scale) - 1, (int)((left + bounds.Width) * scale) + 2, (int)((top + bounds.Height) * scale) + 2);
        }
    }

    /// <summary>The pixels of a bitmap as ARGB values (straight alpha), row by row.</summary>
    private static int[] Argb(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int[] pixels = new int[bitmap.Width * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * bitmap.Width, bitmap.Width);
            }

            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------

    private static IEnumerable<Color> PixelsIn(Bitmap bitmap, Rectangle r)
    {
        r.Intersect(new Rectangle(Point.Empty, bitmap.Size));
        for (int y = r.Top; y < r.Bottom; y++)
        {
            for (int x = r.Left; x < r.Right; x++)
            {
                yield return bitmap.GetPixel(x, y);
            }
        }
    }

    private static Color DarkestIn(Bitmap bitmap, Rectangle r) => PixelsIn(bitmap, r).Where(c => c.A == 255).OrderBy(c => c.GetBrightness()).First();
}
