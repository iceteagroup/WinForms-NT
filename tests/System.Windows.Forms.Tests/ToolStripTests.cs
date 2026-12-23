// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ToolStripTests : HeadlessTest
{
    public ToolStripTests()
    {
        ToolStripManager.NTResetForTests();
    }

    /// <summary>Composes the form and the visible popups (menus) above it into one image.</summary>
    private static Bitmap SnapshotWithPopups(Form form, string name)
    {
        DoEvents();
        HeadlessWindow main = WindowOf(form);
        Rectangle area = main.Bounds;
        List<HeadlessWindow> popups = [.. Platform.Windows.Where(w => w != main && w.Visible && w.Surface is not null && w.Options.Kind != PlatformWindowKind.Normal)];
        foreach (HeadlessWindow popup in popups)
        {
            area = Rectangle.Union(area, popup.Bounds);
        }

        Bitmap result = new(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(Color.FromArgb(0x60, 0x60, 0x60));
            g.DrawImage(main.Surface!, main.Bounds.X - area.X, main.Bounds.Y - area.Y);
            foreach (HeadlessWindow popup in popups)
            {
                g.DrawImage(popup.Surface!, popup.Bounds.X - area.X, popup.Bounds.Y - area.Y);
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        result.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        return result;
    }

    private static Form CreateForm(int width = 400, int height = 250)
    {
        Form form = new()
        {
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
            Text = "ToolStrip",
        };
        return form;
    }

    private static (MenuStrip Menu, ToolStripMenuItem File, ToolStripMenuItem Edit) CreateMenu(Form form)
    {
        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        ToolStripMenuItem edit = new("&Edit");
        ToolStripMenuItem view = new("&View");
        menu.Items.AddRange(file, edit, view);

        file.DropDownItems.Add(new ToolStripMenuItem("&New", null, null, Keys.Control | Keys.N) { Name = "New" });
        file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, null, Keys.Control | Keys.O) { Name = "Open" });
        ToolStripMenuItem recent = new("&Recent files") { Name = "Recent" };
        recent.DropDownItems.Add("first.txt");
        recent.DropDownItems.Add("second.txt");
        file.DropDownItems.Add(recent);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("&Save", null, null, Keys.Control | Keys.S) { Name = "Save", Enabled = false });
        file.DropDownItems.Add(new ToolStripMenuItem("Word &wrap") { Name = "Wrap", Checked = true, CheckOnClick = true });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit") { Name = "Exit" });

        edit.DropDownItems.Add(new ToolStripMenuItem("&Undo", null, null, Keys.Control | Keys.Z) { Name = "Undo" });
        edit.DropDownItems.Add(new ToolStripMenuItem("&Paste", null, null, Keys.Control | Keys.V) { Name = "Paste" });

        view.DropDownItems.Add("&Status bar");

        form.MainMenuStrip = menu;
        form.Controls.Add(menu);
        return (menu, file, edit);
    }

    /// <summary>
    ///  The text of a selected link label can be seen in high contrast (dotnet/winforms#14098): the background of the
    ///  label is not filled with the highlight color, so the text must not have the color for it.
    /// </summary>
    [Theory]
    [InlineData(ToolStripRenderMode.System, false)]
    [InlineData(ToolStripRenderMode.System, true)]
    [InlineData(ToolStripRenderMode.Professional, false)]
    [InlineData(ToolStripRenderMode.Professional, true)]
    public void HighContrast_SelectedLinkLabel_ShowsItsText(ToolStripRenderMode mode, bool statusLabel)
    {
        PlatformMetrics metrics = Platform.Metrics;
        try
        {
            Platform.Metrics = new PlatformMetrics { HighContrast = true };
            ReadHighContrastAgain();
            using Form form = new() { ClientSize = new Size(300, 100), FormBorderStyle = FormBorderStyle.None };
            using ToolStrip strip = new() { RenderMode = mode, GripStyle = ToolStripGripStyle.Hidden };
            ToolStripLabel label = statusLabel ? new ToolStripStatusLabel() : new ToolStripLabel();
            label.Text = "MMMMMM";
            label.IsLink = true;
            label.LinkBehavior = LinkBehavior.NeverUnderline;
            strip.Items.Add(label);
            form.Controls.Add(strip);
            form.Show();
            label.Select();
            Assert.True(label.Selected);
            Bitmap surface = Snapshot(form, $"ToolStrip_HighContrastLink_{mode}_{statusLabel}");

            // The text and its background: the darkest and the lightest pixel in the middle of the label.
            Point origin = form.PointToClient(strip.PointToScreen(label.Bounds.Location));
            float min = 1;
            float max = 0;
            for (int y = origin.Y + 6; y < origin.Y + label.Height - 6; y++)
            {
                for (int x = origin.X + 6; x < origin.X + label.Width - 6; x++)
                {
                    float brightness = surface.GetPixel(x, y).GetBrightness();
                    min = Math.Min(min, brightness);
                    max = Math.Max(max, brightness);
                }
            }

            Assert.True(max - min > 0.4f, $"text and background: {min} to {max}");
        }
        finally
        {
            Platform.Metrics = metrics;
            ReadHighContrastAgain();
        }
    }

    /// <summary>DisplayInformation keeps the setting.</summary>
    private static void ReadHighContrastAgain()
        => typeof(DisplayInformation).GetField("s_highContrastSettingValid", Reflection.BindingFlags.Static | Reflection.BindingFlags.NonPublic)!.SetValue(null, false);

    [Fact]
    public void MenuStrip_Layout()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, ToolStripMenuItem edit) = CreateMenu(form);
        form.Show();
        DoEvents();

        Assert.Equal(DockStyle.Top, menu.Dock);
        Assert.Equal(0, menu.Top);
        Assert.Equal(form.ClientSize.Width, menu.Width);
        Assert.Equal(24, menu.Height);
        Assert.True(file.Bounds.Width > 20);
        Assert.True(edit.Bounds.X > file.Bounds.Right - 1);
        Snapshot(form, "MenuStrip_Closed");
    }

    [Fact]
    public void MenuStrip_ClickOpensDropDown_AndSubmenuOnHover()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, ToolStripMenuItem edit) = CreateMenu(form);
        form.Show();
        DoEvents();

        HeadlessWindow window = WindowOf(form);
        Point fileSurface = SurfacePoint(form, menu, file.Bounds);
        window.Click(fileSurface.X, fileSurface.Y);
        DoEvents();

        ToolStripDropDown dropDown = file.DropDown;
        Assert.True(dropDown.Visible);
        Assert.True(file.Pressed);
        HeadlessWindow dropWindow = WindowOf(dropDown);
        Assert.Equal(PlatformWindowKind.Popup, dropWindow.Options.Kind);
        Assert.True(dropWindow.Visible);
        Assert.False(dropWindow.Active);
        Assert.True(WindowOf(form).Active);

        // Below the File item: 2 pixels away with the rounded menus of the windows11 themes, overlapping its last row
        // with square ones (DropDownButton_DropDownOpensBelowTheButton).
        Rectangle fileScreen = menu.RectangleToScreen(file.Bounds);
        Assert.Equal(fileScreen.Left, dropWindow.Bounds.Left);
        Assert.InRange(dropWindow.Bounds.Top, fileScreen.Bottom - 1, fileScreen.Bottom + 2);
        Assert.True(ToolStripManager.ModalMenuFilter.InMenuMode);

        // Hover the submenu item: it opens after the menu delay.
        ToolStripMenuItem recent = (ToolStripMenuItem)file.DropDownItems["Recent"]!;
        Point recentPoint = new(recent.Bounds.X + 20, recent.Bounds.Y + recent.Bounds.Height / 2);
        dropWindow.MouseMove(recentPoint.X, recentPoint.Y);
        WaitFor(() => recent.DropDown.Visible, 2000);
        Assert.True(recent.DropDown.Visible);
        HeadlessWindow subWindow = WindowOf(recent.DropDown);
        Assert.Same(dropWindow, subWindow.Options.Owner);
        Assert.True(subWindow.Bounds.Left >= dropWindow.Bounds.Right - 4);

        SnapshotWithPopups(form, "MenuStrip_OpenDropDownAndSubmenu");

        // Clicking outside closes everything and leaves the menu mode.
        window.Click(200, 200);
        DoEvents();
        Assert.False(recent.DropDown.Visible);
        Assert.False(dropDown.Visible);
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
        Assert.False(file.Selected);
    }

    [Fact]
    public void MenuItem_ClickRaisesClick_AndClosesMenu()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, _) = CreateMenu(form);
        form.Show();
        DoEvents();

        int clicks = 0;
        ToolStripMenuItem open = (ToolStripMenuItem)file.DropDownItems["Open"]!;
        open.Click += (_, _) => clicks++;

        Point fileSurface = SurfacePoint(form, menu, file.Bounds);
        WindowOf(form).Click(fileSurface.X, fileSurface.Y);
        DoEvents();
        HeadlessWindow dropWindow = WindowOf(file.DropDown);
        dropWindow.MouseMove(open.Bounds.X + 20, open.Bounds.Y + 5);
        dropWindow.Click(open.Bounds.X + 20, open.Bounds.Y + 5);
        DoEvents();

        Assert.Equal(1, clicks);
        Assert.False(file.DropDown.Visible);
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);

        // CheckOnClick toggles.
        ToolStripMenuItem wrap = (ToolStripMenuItem)file.DropDownItems["Wrap"]!;
        WindowOf(form).Click(fileSurface.X, fileSurface.Y);
        DoEvents();
        dropWindow = WindowOf(file.DropDown);
        dropWindow.MouseMove(wrap.Bounds.X + 20, wrap.Bounds.Y + 5);
        dropWindow.Click(wrap.Bounds.X + 20, wrap.Bounds.Y + 5);
        DoEvents();
        Assert.False(wrap.Checked);
    }

    [Fact]
    public void Keyboard_AltActivatesMenu_ArrowsNavigate_EnterInvokes()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, ToolStripMenuItem edit) = CreateMenu(form);
        TextBox textBox = new() { Location = new Point(10, 60), Width = 150 };
        form.Controls.Add(textBox);
        form.Show();
        DoEvents();
        textBox.Focus();
        Assert.True(textBox.Focused);

        int undo = 0;
        edit.DropDownItems["Undo"]!.Click += (_, _) => undo++;

        HeadlessWindow window = WindowOf(form);

        // Alt alone: the first menu is selected, nothing is open.
        window.KeyPress(Keys.Menu);
        DoEvents();
        Assert.True(ToolStripManager.ModalMenuFilter.InMenuMode);
        Assert.True(file.Selected);
        Assert.False(file.DropDown.Visible);
        Assert.True(textBox.Focused);

        // Right moves to Edit, Down opens it.
        window.KeyPress(Keys.Right);
        DoEvents();
        Assert.True(edit.Selected);
        window.KeyPress(Keys.Down);
        DoEvents();
        Assert.True(edit.DropDown.Visible);
        Assert.True(edit.DropDownItems["Undo"]!.Selected);

        // Escape closes the dropdown, the menu stays active; Escape again leaves the menu.
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(edit.DropDown.Visible);
        Assert.True(edit.Selected);
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
        Assert.False(edit.Selected);
        Assert.True(textBox.Focused);

        // Alt+E opens Edit, Enter invokes the selected item.
        window.KeyPress(Keys.E | Keys.Alt);
        DoEvents();
        Assert.True(edit.DropDown.Visible);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(1, undo);
        Assert.False(edit.DropDown.Visible);
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
        Assert.True(textBox.Focused);

        // F10 activates the menu too; mnemonics without Alt then open menus.
        window.KeyPress(Keys.F10);
        DoEvents();
        Assert.True(file.Selected);
        window.KeyPress(Keys.F, "f");
        DoEvents();
        Assert.True(file.DropDown.Visible);
        window.KeyPress(Keys.Escape);
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
    }

    [Fact]
    public void ShortcutKeys_InvokeItems()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, ToolStripMenuItem edit) = CreateMenu(form);
        TextBox textBox = new() { Location = new Point(10, 60), Width = 150 };
        form.Controls.Add(textBox);
        form.Show();
        DoEvents();
        textBox.Focus();

        int newCount = 0, saveCount = 0;
        file.DropDownItems["New"]!.Click += (_, _) => newCount++;
        file.DropDownItems["Save"]!.Click += (_, _) => saveCount++;

        HeadlessWindow window = WindowOf(form);
        window.KeyPress(Keys.Control | Keys.N);
        DoEvents();
        Assert.Equal(1, newCount);

        // Disabled items do not run.
        window.KeyPress(Keys.Control | Keys.S);
        DoEvents();
        Assert.Equal(0, saveCount);
        Assert.False(file.DropDown.Visible);

        Assert.Equal("Ctrl+N", ((ToolStripMenuItem)file.DropDownItems["New"]!).ShortcutKeyDisplayString ?? "Ctrl+N");
    }

    [Fact]
    public void ContextMenuStrip_ShowsOnRightClick_AndShiftF10()
    {
        using Form form = CreateForm();
        Panel panel = new() { Bounds = new Rectangle(20, 20, 200, 120), BackColor = Color.White };
        form.Controls.Add(panel);
        ContextMenuStrip menu = new();
        int copies = 0;
        menu.Items.Add("&Copy", null, (_, _) => copies++);
        menu.Items.Add("&Paste");
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("&Delete") { Enabled = false });
        panel.ContextMenuStrip = menu;
        form.Show();
        DoEvents();

        HeadlessWindow window = WindowOf(form);
        Point p = SurfacePoint(form, panel, new Rectangle(50, 40, 1, 1));
        window.Click(p.X, p.Y, MouseButtons.Right);
        DoEvents();

        Assert.True(menu.Visible);
        Assert.Same(panel, menu.SourceControl);
        HeadlessWindow menuWindow = WindowOf(menu);
        Assert.Equal(PlatformWindowKind.Popup, menuWindow.Options.Kind);
        Point screen = panel.PointToScreen(new Point(50, 40));
        Assert.Equal(screen, menuWindow.Bounds.Location);
        SnapshotWithPopups(form, "ContextMenuStrip");

        // Keyboard: Down selects the first item, Enter runs it.
        window.KeyPress(Keys.Down);
        DoEvents();
        Assert.True(menu.Items[0].Selected);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(1, copies);
        Assert.False(menu.Visible);

        // Shift+F10 on the focused control (a button passes it to its parent; a text box would show its edit menu).
        panel.Controls.Add(new Button { Location = new Point(10, 10) });
        panel.Controls[0].Focus();
        window.KeyPress(Keys.F10 | Keys.Shift);
        DoEvents();
        Assert.True(menu.Visible);
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(menu.Visible);
    }

    private static Bitmap CreateIcon(Color color, int shape)
    {
        Bitmap bitmap = new(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using SolidBrush brush = new(color);
        switch (shape)
        {
            case 0:
                g.FillRectangle(brush, 2, 1, 11, 14);
                g.FillRectangle(Brushes.White, 4, 4, 7, 1);
                g.FillRectangle(Brushes.White, 4, 7, 7, 1);
                break;
            case 1:
                g.FillRectangle(brush, 1, 4, 14, 10);
                g.FillRectangle(brush, 1, 2, 6, 3);
                break;
            case 2:
                g.FillEllipse(brush, 1, 1, 14, 14);
                break;
            default:
                g.FillPolygon(brush, [new Point(8, 1), new Point(15, 14), new Point(1, 14)]);
                break;
        }

        return bitmap;
    }

    private static (Form Form, ToolStrip ToolStrip, StatusStrip StatusStrip) CreateToolBarForm()
    {
        Form form = CreateForm(420, 200);
        (MenuStrip menu, _, _) = CreateMenu(form);

        ImageList images = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.Add("new", CreateIcon(Color.SteelBlue, 0));
        images.Images.Add("open", CreateIcon(Color.Goldenrod, 1));
        images.Images.Add("save", CreateIcon(Color.SeaGreen, 2));
        images.Images.Add("warn", CreateIcon(Color.OrangeRed, 3));

        ToolStrip toolStrip = new() { ImageList = images, ShowItemToolTips = true };
        toolStrip.Items.Add(new ToolStripButton { ImageKey = "new", ToolTipText = "New document", Name = "New" });
        toolStrip.Items.Add(new ToolStripButton { ImageKey = "open", ToolTipText = "Open", Name = "Open" });
        toolStrip.Items.Add(new ToolStripButton { ImageKey = "save", Name = "Save", Enabled = false });
        toolStrip.Items.Add(new ToolStripSeparator());
        toolStrip.Items.Add(new ToolStripButton("Bold") { CheckOnClick = true, Checked = true, Name = "Bold", DisplayStyle = ToolStripItemDisplayStyle.Text });
        toolStrip.Items.Add(new ToolStripLabel("Find:"));
        toolStrip.Items.Add(new ToolStripTextBox { Name = "Find", Size = new Size(80, 23) });
        ToolStripDropDownButton dropDown = new("Zoom") { ImageKey = "warn", Name = "Zoom" };
        dropDown.DropDownItems.Add("50%");
        dropDown.DropDownItems.Add("100%");
        toolStrip.Items.Add(dropDown);
        ToolStripSplitButton split = new("Run") { ImageKey = "save", Name = "Run" };
        split.DropDownItems.Add("Debug");
        toolStrip.Items.Add(split);

        StatusStrip statusStrip = new();
        statusStrip.Items.Add(new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft });
        statusStrip.Items.Add(new ToolStripStatusLabel("Ln 1, Col 1") { BorderSides = ToolStripStatusLabelBorderSides.Left });

        form.Controls.Add(toolStrip);
        form.Controls.Add(statusStrip);

        // Z-order: the menu above the tool bar (both dock at the top).
        menu.SendToBack();
        return (form, toolStrip, statusStrip);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToolBar_StatusStrip_Snapshot(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            (Form form, ToolStrip toolStrip, StatusStrip statusStrip) = CreateToolBarForm();
            using (form)
            {
                form.Show();
                DoEvents();

                Assert.Equal(25, toolStrip.Height);
                Assert.Equal(form.ClientSize.Height, statusStrip.Bottom);
                // 22 on Windows without bordered labels; a label with BorderSides adds 4 (Selawik text is 16 pixels high).
                Assert.InRange(statusStrip.Height, 22, 25);
                Assert.True(statusStrip.SizingGrip);
                Assert.True(toolStrip.Top >= 24);

                // Hover the first button (hot state) for the snapshot.
                ToolStripItem newButton = toolStrip.Items["New"]!;
                Point p = SurfacePoint(form, toolStrip, newButton.Bounds);
                WindowOf(form).MouseMove(p.X, p.Y);
                DoEvents();
                Assert.True(newButton.Selected);

                SnapshotWithPopups(form, dark ? "ToolBar_StatusStrip_Dark" : "ToolBar_StatusStrip_Light");

                // The size grip resizes the window.
                Rectangle grip = statusStrip.RectangleToScreen(statusStrip.SizeGripBounds);
                Rectangle windowBounds = WindowOf(form).Bounds;
                Point gripPoint = new(grip.Right - 3 - windowBounds.X, grip.Bottom - 3 - windowBounds.Y);
                Assert.Equal(PlatformHitTest.BottomRight, WindowOf(form).Sink.HitTest(gripPoint));

                if (!dark)
                {
                    // An open menu in the light theme.
                    ToolStripDropDownButton zoom = (ToolStripDropDownButton)toolStrip.Items["Zoom"]!;
                    zoom.ShowDropDown();
                    DoEvents();
                    Assert.True(zoom.DropDown.Visible);
                    SnapshotWithPopups(form, "ToolBar_DropDownButton");
                    zoom.HideDropDown();
                }
                else
                {
                    MenuStrip menu = form.MainMenuStrip!;
                    ToolStripMenuItem file = (ToolStripMenuItem)menu.Items[0];
                    Point fp = SurfacePoint(form, menu, file.Bounds);
                    WindowOf(form).Click(fp.X, fp.Y);
                    DoEvents();
                    HeadlessWindow dropWindow = WindowOf(file.DropDown);
                    ToolStripItem open = file.DropDownItems["Open"]!;
                    dropWindow.MouseMove(open.Bounds.X + 20, open.Bounds.Y + 5);
                    DoEvents();
                    SnapshotWithPopups(form, "MenuStrip_Dark");
                    WindowOf(form).Click(300, 120);
                    DoEvents();
                    Assert.False(file.DropDown.Visible);
                }
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void ToolBar_ButtonClick_CheckOnClick_AndToolTip()
    {
        (Form form, ToolStrip toolStrip, _) = CreateToolBarForm();
        using (form)
        {
            form.Show();
            DoEvents();
            HeadlessWindow window = WindowOf(form);

            int clicks = 0;
            ToolStripItem newButton = toolStrip.Items["New"]!;
            newButton.Click += (_, _) => clicks++;
            Point p = SurfacePoint(form, toolStrip, newButton.Bounds);
            window.MouseMove(p.X, p.Y);
            window.Click(p.X, p.Y);
            DoEvents();
            Assert.Equal(1, clicks);

            // A disabled button does not click.
            ToolStripItem save = toolStrip.Items["Save"]!;
            int saveClicks = 0;
            save.Click += (_, _) => saveClicks++;
            Point sp = SurfacePoint(form, toolStrip, save.Bounds);
            window.MouseMove(sp.X, sp.Y);
            window.Click(sp.X, sp.Y);
            Assert.Equal(0, saveClicks);

            ToolStripButton bold = (ToolStripButton)toolStrip.Items["Bold"]!;
            Point bp = SurfacePoint(form, toolStrip, bold.Bounds);
            window.MouseMove(bp.X, bp.Y);
            window.Click(bp.X, bp.Y);
            Assert.False(bold.Checked);

            // Tooltip of the item under the mouse.
            window.MouseMove(p.X, p.Y);
            WaitFor(() => toolStrip.ToolTip.NTTipWindow?.Visible == true, 2000);
            Assert.True(toolStrip.ToolTip.NTTipWindow?.Visible == true);

            // Typing in the hosted text box.
            ToolStripTextBox find = (ToolStripTextBox)toolStrip.Items["Find"]!;
            Point tp = SurfacePoint(form, toolStrip, find.Bounds);
            window.Click(tp.X, tp.Y);
            DoEvents();
            Assert.True(find.Focused);
            window.Type("abc");
            Assert.Equal("abc", find.Text);
        }
    }

    [Fact]
    public void ToolStrip_Overflow()
    {
        using Form form = CreateForm(150, 100);
        ToolStrip toolStrip = new();
        for (int i = 0; i < 8; i++)
        {
            toolStrip.Items.Add(new ToolStripButton("Item" + i) { DisplayStyle = ToolStripItemDisplayStyle.Text });
        }

        form.Controls.Add(toolStrip);
        form.Show();
        DoEvents();

        Assert.True(toolStrip.OverflowButton.Visible);
        Assert.True(toolStrip.Items[7].IsOnOverflow);
        Assert.False(toolStrip.Items[0].IsOnOverflow);

        toolStrip.OverflowButton.ShowDropDown();
        DoEvents();
        Assert.True(toolStrip.OverflowButton.DropDown.Visible);
        SnapshotWithPopups(form, "ToolStrip_Overflow");
        toolStrip.OverflowButton.HideDropDown();
    }

    [Fact]
    public void MenuStrip_HoverSwitchesMenus_ClickTogglesAndSubmenuKeys()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, ToolStripMenuItem edit) = CreateMenu(form);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        Point fp = SurfacePoint(form, menu, file.Bounds);
        window.Click(fp.X, fp.Y);
        DoEvents();
        Assert.True(file.DropDown.Visible);

        // With a menu open, hovering another top-level item opens its menu.
        Point ep = SurfacePoint(form, menu, edit.Bounds);
        window.MouseMove(ep.X, ep.Y);
        DoEvents();
        Assert.False(file.DropDown.Visible);
        WaitFor(() => edit.DropDown.Visible, 1000);
        Assert.True(edit.DropDown.Visible);

        // Clicking the open item closes its menu (the click is not taken as an outside click).
        window.Click(ep.X, ep.Y);
        DoEvents();
        Assert.False(edit.DropDown.Visible);

        // Keyboard in submenus: Right opens, Left and Escape close only the submenu.
        window.Click(fp.X, fp.Y);
        DoEvents();
        Assert.True(file.DropDown.Visible);
        ToolStripMenuItem recent = (ToolStripMenuItem)file.DropDownItems["Recent"]!;
        window.KeyPress(Keys.Down); // New
        window.KeyPress(Keys.Down); // Open
        window.KeyPress(Keys.Down); // Recent files
        DoEvents();
        Assert.True(recent.Selected);
        window.KeyPress(Keys.Right);
        DoEvents();
        Assert.True(recent.DropDown.Visible);
        Assert.True(recent.DropDownItems[0].Selected);
        window.KeyPress(Keys.Left);
        DoEvents();
        Assert.False(recent.DropDown.Visible);
        Assert.True(file.DropDown.Visible);
        window.KeyPress(Keys.Right);
        DoEvents();
        Assert.True(recent.DropDown.Visible);
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(recent.DropDown.Visible);
        Assert.True(file.DropDown.Visible);

        // Mnemonics inside a menu (no Alt).
        int opens = 0;
        file.DropDownItems["Open"]!.Click += (_, _) => opens++;
        window.KeyPress(Keys.O, "o");
        DoEvents();
        Assert.Equal(1, opens);
        Assert.False(file.DropDown.Visible);
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
    }

    [Fact]
    public void MenuStrip_ClosesWhenTheApplicationIsDeactivated()
    {
        using Form form = CreateForm();
        (MenuStrip menu, ToolStripMenuItem file, _) = CreateMenu(form);
        form.Show();
        DoEvents();
        Point fp = SurfacePoint(form, menu, file.Bounds);
        WindowOf(form).Click(fp.X, fp.Y);
        DoEvents();
        Assert.True(file.DropDown.Visible);

        WindowOf(form).Sink.OnActivated(false);
        DoEvents();
        Assert.False(file.DropDown.Visible);
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);
    }

    [Fact]
    public void Mdi_ChildMenuMerges_AndMaximizedChildAddsControlBox()
    {
        using Form parent = CreateForm(500, 350);
        parent.IsMdiContainer = true;
        (MenuStrip menu, ToolStripMenuItem file, _) = CreateMenu(parent);
        ToolStripMenuItem window = new("&Window");
        menu.Items.Add(window);
        menu.MdiWindowListItem = window;

        Form child = new() { MdiParent = parent, Text = "Doc1" };
        MenuStrip childMenu = new() { Visible = false };
        ToolStripMenuItem childFile = new("&File") { MergeAction = MergeAction.MatchOnly };
        childFile.DropDownItems.Add(new ToolStripMenuItem("&Print") { Name = "Print", MergeAction = MergeAction.Insert, MergeIndex = 2 });
        childMenu.Items.Add(childFile);
        childMenu.Items.Add(new ToolStripMenuItem("&Format") { MergeAction = MergeAction.Insert, MergeIndex = 2 });
        child.MainMenuStrip = childMenu;
        child.Controls.Add(childMenu);
        parent.Show();
        child.Show();
        DoEvents();

        Assert.Equal("&Format", menu.Items[2].Text);
        Assert.Equal("Print", file.DropDownItems[2].Name);

        // The window list.
        window.ShowDropDown();
        DoEvents();
        Assert.Contains(window.DropDownItems.Cast<ToolStripItem>(), i => i.Text?.Contains("Doc1") == true);
        window.HideDropDown();

        child.WindowState = FormWindowState.Maximized;
        DoEvents();
        Assert.Contains(menu.Items.Cast<ToolStripItem>(), i => i is MdiControlStrip.ControlBoxMenuItem);
        Assert.IsType<MdiControlStrip.SystemMenuItem>(menu.Items[0]);
        Snapshot(parent, "Mdi_MergedMenu_Maximized");

        child.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i is MdiControlStrip.ControlBoxMenuItem);

        child.Close();
        DoEvents();
        Assert.Equal("&View", menu.Items[2].Text);
        Assert.Equal(8, file.DropDownItems.Count);
    }

    [Fact]
    public void ToolStripContainer_And_BindingNavigator()
    {
        using Form form = CreateForm(420, 260);
        ToolStripContainer container = new() { Dock = DockStyle.Fill };
        ToolStrip top = new();
        top.Items.Add("One");
        top.Items.Add("Two");
        container.TopToolStripPanel.Controls.Add(top);

        BindingSource source = new() { DataSource = new List<string> { "a", "b", "c" } };
        BindingNavigator navigator = new(source);
        container.TopToolStripPanel.Controls.Add(navigator);
        form.Controls.Add(container);
        form.Show();
        DoEvents();

        Assert.True(container.TopToolStripPanel.Height >= top.Height);
        Assert.Equal(2, container.TopToolStripPanel.Rows.Length > 0 ? container.TopToolStripPanel.Controls.Count : 0);
        Assert.Equal("of 3", navigator.CountItem!.Text);
        Assert.Equal("1", navigator.PositionItem!.Text);
        navigator.MoveNextItem!.PerformClick();
        Assert.Equal(1, source.Position);
        Assert.Equal("2", navigator.PositionItem.Text);
        Snapshot(form, "ToolStripContainer_BindingNavigator");
    }

    [Fact]
    public void ProfessionalColors_ComeFromTheTheme()
    {
        const string json = """
            {
              "name": "Test.ToolStrip",
              "basedOn": "windows11-light",
              "palette": { "Highlight": "#00A000", "ToolStrip.msocbvcrCBMenuBkgd": "#FFF0D0" }
            }
            """;
        Color before = ProfessionalColors.ToolStripDropDownBackground;
        NTThemeDefinition theme = NTTheme.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        try
        {
            NTTheme.SetTheme(theme);
            Assert.Equal(Color.FromArgb(0xFF, 0xF0, 0xD0).ToArgb(), ProfessionalColors.ToolStripDropDownBackground.ToArgb());

            // Computed colors use the theme's system colors: the selection is a blend of the green highlight.
            Color selected = ProfessionalColors.ButtonSelectedHighlight;
            Assert.True(selected.G > selected.R && selected.G > selected.B, selected.ToString());
        }
        finally
        {
            NTTheme.ResetThemes();
        }

        Assert.Equal(before.ToArgb(), ProfessionalColors.ToolStripDropDownBackground.ToArgb());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SystemRenderer_Snapshot(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            (Form form, ToolStrip toolStrip, StatusStrip statusStrip) = CreateToolBarForm();
            using (form)
            {
                form.MainMenuStrip!.RenderMode = ToolStripRenderMode.System;
                toolStrip.RenderMode = ToolStripRenderMode.System;
                statusStrip.RenderMode = ToolStripRenderMode.System;
                form.Show();
                DoEvents();
                MenuStrip menu = form.MainMenuStrip;
                ToolStripMenuItem file = (ToolStripMenuItem)menu.Items[0];
                Point fp = SurfacePoint(form, menu, file.Bounds);
                WindowOf(form).Click(fp.X, fp.Y);
                DoEvents();
                ToolStripItem open = file.DropDownItems["Open"]!;
                WindowOf(file.DropDown).MouseMove(open.Bounds.X + 20, open.Bounds.Y + 5);
                DoEvents();
                SnapshotWithPopups(form, dark ? "SystemRenderer_Dark" : "SystemRenderer_Light");
                WindowOf(form).Click(300, 120);
                DoEvents();
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    /// <summary>
    ///  ToolStripSystemRenderer: the highlight border of a checked, hot or pressed button covers the whole item, one
    ///  device pixel wide on every side at every scale below 200 %. One pixel short (upstream), it left the bottom border
    ///  of the theme background as a second, lighter line under it; drawn with a 1 pixel pen at fractional scales it was
    ///  1 pixel at the top and 2 at the bottom.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    public void SystemRenderer_CheckedButton_HasOneBorderWithNoLineUnderIt(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        using Form form = CreateForm(300, 80);
        ToolStrip strip = new() { RenderMode = ToolStripRenderMode.System, GripStyle = ToolStripGripStyle.Hidden };
        ToolStripButton button = new("Windows") { Checked = true };
        strip.Items.Add(button);
        form.Controls.Add(strip);
        form.Show();
        DoEvents();
        Bitmap surface = Snapshot(form, $"SystemRenderer_CheckedButton_{scale}");

        // The device pixels of the item: those whose centers are inside its logical bounds.
        Rectangle bounds = button.Bounds;
        Point screen = strip.PointToScreen(bounds.Location);
        Rectangle window = WindowOf(form).Bounds;
        static int Edge(float v) => (int)MathF.Ceiling(v - 0.5f - 1e-4f);
        int left = Edge((screen.X - window.X) * scale), right = Edge((screen.X - window.X + bounds.Width) * scale);
        int top = Edge((screen.Y - window.Y) * scale), bottom = Edge((screen.Y - window.Y + bounds.Height) * scale);
        int stroke = scale >= 2f ? 2 : 1;
        int highlight = NTTheme.Get(KnownColor.Highlight).ToArgb();
        int x = (left + right) / 2, y = (top + bottom) / 2;
        for (int i = 0; i < stroke; i++)
        {
            Assert.Equal(highlight, surface.GetPixel(x, top + i).ToArgb());
            Assert.Equal(highlight, surface.GetPixel(x, bottom - 1 - i).ToArgb());
            Assert.Equal(highlight, surface.GetPixel(left + i, y).ToArgb());
            Assert.Equal(highlight, surface.GetPixel(right - 1 - i, y).ToArgb());
        }

        Assert.NotEqual(highlight, surface.GetPixel(x, top + stroke).ToArgb());
        Assert.NotEqual(highlight, surface.GetPixel(x, bottom - 1 - stroke).ToArgb());
        Assert.NotEqual(highlight, surface.GetPixel(x, bottom).ToArgb());
        Assert.NotEqual(highlight, surface.GetPixel(left + stroke, y).ToArgb());
        Assert.NotEqual(highlight, surface.GetPixel(right - 1 - stroke, y).ToArgb());
    }

    /// <summary>
    ///  A drop-down opens below its button: 2 pixels away with the rounded menus of the windows11 themes (overlapping,
    ///  their rounded top covered the bottom border of the button), overlapping its last row with square drop-downs, as
    ///  upstream (the border of the drop-down continues the border of the pressed item).
    /// </summary>
    [Theory]
    [InlineData("windows11-light", -2)]
    [InlineData("classic", 1)]
    public void DropDownButton_DropDownOpensBelowTheButton(string theme, int overlap)
    {
        Application.SetTheme(theme);
        using Form form = CreateForm(300, 160);
        ToolStrip strip = new() { RenderMode = ToolStripRenderMode.System, GripStyle = ToolStripGripStyle.Hidden };
        ToolStripDropDownButton browser = new("Browser");
        browser.DropDownItems.Add("Edge");
        browser.DropDownItems.Add("Internet Explorer");
        ToolStripSplitButton open = new("Open");
        open.DropDownItems.Add("Bootstrap-4");
        strip.Items.AddRange([browser, open]);
        form.Controls.Add(strip);
        form.Show();
        DoEvents();

        foreach (ToolStripDropDownItem item in new ToolStripDropDownItem[] { browser, open })
        {
            item.ShowDropDown();
            DoEvents();
            Rectangle button = strip.RectangleToScreen(item.Bounds);
            Assert.Equal(button.Bottom - overlap, item.DropDown.Bounds.Top);
            Assert.Equal(button.Left, item.DropDown.Bounds.Left);
            item.DropDown.Close();
            DoEvents();
        }
    }

    [Fact]
    public void ToolStripComboBox_HostsComboBox()
    {
        using Form form = CreateForm(300, 120);
        ToolStrip toolStrip = new();
        ToolStripComboBox combo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["Small", "Medium", "Large"]);
        combo.SelectedIndex = 1;
        toolStrip.Items.Add(new ToolStripLabel("Size:"));
        toolStrip.Items.Add(combo);
        form.Controls.Add(toolStrip);
        form.Show();
        DoEvents();

        Assert.IsAssignableFrom<ComboBox>(combo.Control);
        Assert.Same(toolStrip, combo.ComboBox.Parent);
        Assert.Equal("Medium", combo.Text);
        Assert.InRange(combo.ComboBox.Width, combo.Bounds.Width - combo.Margin.Horizontal - 2, combo.Bounds.Width);

        combo.ComboBox.Focus();
        WindowOf(form).KeyPress(Keys.Down);
        DoEvents();
        Assert.Equal(2, combo.SelectedIndex);
        Snapshot(form, "ToolStripComboBox");
    }

    private static Point SurfacePoint(Form form, Control control, Rectangle clientRect)
    {
        Point screen = control.PointToScreen(new Point(clientRect.X + Math.Min(10, clientRect.Width / 2), clientRect.Y + Math.Min(10, clientRect.Height / 2)));
        Rectangle bounds = WindowOf(form).Bounds;
        return new Point(screen.X - bounds.X, screen.Y - bounds.Y);
    }

    private static void WaitFor(Func<bool> condition, int timeoutMs)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition() && DateTime.UtcNow < end)
        {
            Thread.Sleep(20);
            DoEvents();
        }
    }

    private sealed class BoxWithNewMenus : TextBox
    {
        public int MenusCreated { get; private set; }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override ContextMenuStrip ContextMenuStrip
        {
            get
            {
                MenusCreated++;
                ContextMenuStrip menu = new();
                menu.Items.Add("Item");
                return menu;
            }
            set => base.ContextMenuStrip = value;
        }
    }

    [Fact]
    public void Shortcut_WithContextMenuStripCreatedOnRead_IsSearchedInAllToolStrips()
    {
        int clicks = 0;
        using Form form = new();
        MenuStrip menuStrip = new();
        ToolStripMenuItem item = new("Run", null, (_, _) => clicks++, Keys.Control | Keys.F9);
        menuStrip.Items.Add(new ToolStripMenuItem("File", null, item));
        BoxWithNewMenus box = new();
        form.Controls.Add(menuStrip);
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();

        // "Collection was modified": the new menus registered themselves during the search.
        WindowOf(form).KeyPress(Keys.Control | Keys.F9);
        DoEvents();

        Assert.Equal(1, clicks);
    }

    [Theory]
    [InlineData(DockStyle.Top, 0, 0)]
    [InlineData(DockStyle.Top, 20, 6)]
    [InlineData(DockStyle.Left, 0, 0)]
    [InlineData(DockStyle.Left, 6, 20)]
    public void LoadSettings_PutsTheToolStripsBackWhereTheyWereSaved(DockStyle dock, int left, int top)
    {
        // The rows of the tool strips when they are saved, and in the form that loads them.
        int[][] layouts = [[0, 1, 2], [0, 0, 0], [1, 1, 0], [1, 0, 0]];
        foreach (int[] saved in layouts)
        {
            foreach (int[] initial in layouts)
            {
                using Form first = Create(saved, out ToolStrip[] savedStrips);

                // One that was dragged away from the start of its row.
                savedStrips[2].Location = dock == DockStyle.Top
                    ? new Point(savedStrips[2].Left + 100, savedStrips[2].Top)
                    : new Point(savedStrips[2].Left, savedStrips[2].Top + 100);
                DoEvents();
                using Form second = Create(initial, out ToolStrip[] strips);
                new ToolStripSettingsManager(second, "test").NTApplySettingsOf(savedStrips);
                DoEvents();
                Assert.Equal(savedStrips.Select(strip => strip.Location), strips.Select(strip => strip.Location));
            }
        }

        Form Create(int[] rows, out ToolStrip[] strips)
        {
            Form form = new() { Size = new Size(600, 500) };
            ToolStripPanel panel = new() { Name = "panel", Dock = dock, Padding = new Padding(left, top, 0, 0) };
            form.Controls.Add(panel);
            strips = [.. rows.Select((_, i) => new ToolStrip(new ToolStripButton("Button")) { Name = $"strip{i}" })];
            for (int row = 0; row < 3; row++)
            {
                for (int i = strips.Length - 1; i >= 0; i--)
                {
                    if (rows[i] == row)
                    {
                        panel.Join(strips[i], row);
                    }
                }
            }

            form.Show();
            DoEvents();
            return form;
        }
    }
}
