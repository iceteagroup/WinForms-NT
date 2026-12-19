// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Tabbed MDI: <see cref="Form.MdiDisplayMode"/> and the tab strip of the MDI client.</summary>
public class MdiTabsTests : HeadlessTest
{
    public MdiTabsTests()
    {
        ToolStripManager.NTResetForTests();
    }

    private static Form CreateParent(int width = 600, int height = 360)
    {
        Form parent = new()
        {
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(60, 60),
            Text = "MDI",
            IsMdiContainer = true,
        };
        return parent;
    }

    private static Form AddChild(Form parent, string text, bool show = true)
    {
        Form child = new()
        {
            MdiParent = parent,
            Text = text,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(20, 20, 260, 180),
        };
        TextBox box = new() { Name = "Box", Text = text, Location = new Point(10, 10), Width = 150 };
        child.Controls.Add(box);
        if (show)
        {
            child.Show();
        }

        return child;
    }

    private static MdiClient ClientOf(Form parent) => parent.Controls.OfType<MdiClient>().Single();

    private static MdiTabStrip StripOf(Form parent) => ClientOf(parent).NTTabStrip ?? throw new InvalidOperationException("No tab strip.");

    /// <summary>The surface point of a point of the tab strip.</summary>
    private static Point OnStrip(Form parent, Point p)
    {
        Point origin = StripOf(parent).NTClientOriginOnSurface;
        return new Point(origin.X + p.X, origin.Y + p.Y);
    }

    private static Point Center(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    private static void ClickTab(Form parent, Form tab, MouseButtons button = MouseButtons.Left)
    {
        Point p = OnStrip(parent, Center(StripOf(parent).NTGetTabBounds(tab)) - new Size(8, 0));
        WindowOf(parent).MouseMove(p.X, p.Y);
        WindowOf(parent).MouseDown(p.X, p.Y, button);
        WindowOf(parent).MouseUp(p.X, p.Y, button);
        DoEvents();
    }

    [Fact]
    public void SwitchingModes_ChildrenFillTheClientWithoutChrome_AndComeBack()
    {
        using Form parent = CreateParent();
        int changes = 0;
        parent.MdiDisplayModeChanged += (s, e) => changes++;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        two.Bounds = new Rectangle(70, 50, 240, 170);
        DoEvents();

        Assert.Equal(MdiDisplayMode.Windows, parent.MdiDisplayMode);
        Assert.Null(ClientOf(parent).NTTabStrip);
        Rectangle oneBounds = one.Bounds;
        Rectangle twoBounds = two.Bounds;
        Assert.NotEqual(one.Size, one.ClientSize);

        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        DoEvents();
        Assert.Equal(1, changes);
        MdiClient client = ClientOf(parent);
        MdiTabStrip strip = StripOf(parent);
        Rectangle content = client.NTTabContentBounds;
        Assert.Equal(new Rectangle(0, strip.NTStripHeight, client.ClientSize.Width, client.ClientSize.Height - strip.NTStripHeight), content);
        Assert.Equal(new Rectangle(0, 0, client.ClientSize.Width, strip.NTStripHeight), strip.Bounds);
        foreach (Form child in new[] { one, two })
        {
            Assert.Equal(content, child.Bounds);
            Assert.Equal(child.Size, child.ClientSize);
            Assert.True(child.NTIsMdiTab);
        }

        Assert.Equal([one, two], strip.NTTabs);
        Assert.Same(two, parent.ActiveMdiChild);
        Assert.True(one.NTIsObscured);
        Assert.False(two.NTIsObscured);

        // Bounds set by the application while tabbed are kept for the Windows mode.
        one.Location = new Point(5, 6);
        Assert.Equal(content, one.Bounds);

        parent.MdiDisplayMode = MdiDisplayMode.Windows;
        DoEvents();
        Assert.Equal(2, changes);
        Assert.Null(client.NTTabStrip);
        Assert.Equal(new Rectangle(5, 6, oneBounds.Width, oneBounds.Height), one.Bounds);
        Assert.Equal(twoBounds, two.Bounds);
        Assert.NotEqual(one.Size, one.ClientSize);
        Assert.False(one.NTIsObscured);
    }

    [Fact]
    public void ChildAddedInTabsMode_GetsATab_AndHiddenChildHasNone()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        Form hidden = AddChild(parent, "Hidden", show: false);
        DoEvents();

        MdiTabStrip strip = StripOf(parent);
        Assert.Equal([one, two], strip.NTTabs);
        Assert.Equal(ClientOf(parent).NTTabContentBounds, one.Bounds);

        hidden.Show();
        DoEvents();
        Assert.Equal([one, two, hidden], strip.NTTabs);
        Assert.Same(hidden, parent.ActiveMdiChild);

        two.Hide();
        DoEvents();
        Assert.Equal([one, hidden], strip.NTTabs);

        // The text of a tab follows the child.
        Rectangle before = strip.NTGetTabBounds(one);
        one.Text = "A much longer title for the first child";
        DoEvents();
        Assert.True(strip.NTGetTabBounds(one).Width > before.Width);
    }

    [Fact]
    public void ApplicationDefault_AndPhoneDefault()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form one = AddChild(parent, "One");
        DoEvents();
        Assert.Equal(MdiDisplayMode.Windows, Application.DefaultMdiDisplayMode);

        Application.SetDefaultMdiDisplayMode(MdiDisplayMode.Tabs);
        DoEvents();
        Assert.Equal(MdiDisplayMode.Tabs, parent.MdiDisplayMode);
        Assert.NotNull(ClientOf(parent).NTTabStrip);
        Assert.True(one.NTIsMdiTab);

        // A form's own value wins over the default.
        parent.MdiDisplayMode = MdiDisplayMode.Windows;
        Assert.Null(ClientOf(parent).NTTabStrip);
        Application.ResetDefaultMdiDisplayMode();
        Assert.Equal(MdiDisplayMode.Windows, Application.DefaultMdiDisplayMode);

        // Phones: Android and iOS with a smallest side under 600 logical pixels; tablets and desktops keep windows.
        Assert.True(Application.NTIsPhone("Android", new Size(412, 915)));
        Assert.True(Application.NTIsPhone("iOS", new Size(844, 390)));
        Assert.False(Application.NTIsPhone("Android", new Size(800, 1280)));
        Assert.False(Application.NTIsPhone("iOS", new Size(820, 1180)));
        Assert.False(Application.NTIsPhone("SDL", new Size(412, 915)));
        Assert.False(Application.NTIsPhone("Headless", new Size(1280, 800)));
    }

    [Fact]
    public void ClickingATab_ActivatesTheChild_RaisesMdiChildActivate_AndFocusesIt()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        DoEvents();
        int activations = 0;
        parent.MdiChildActivate += (s, e) => activations++;

        ClickTab(parent, one);
        Assert.Same(one, parent.ActiveMdiChild);
        Assert.Equal(1, activations);
        Assert.True(one.Controls["Box"]!.Focused);
        Assert.False(one.NTIsObscured);
        Assert.True(two.NTIsObscured);

        // The API activates tabs too.
        two.Activate();
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);
        Assert.Equal(2, activations);

        // A click on the content of the active child goes to it (the others are not hit-tested).
        Point box = two.Controls["Box"]!.NTClientOriginOnSurface;
        WindowOf(parent).Click(box.X + 5, box.Y + 5);
        DoEvents();
        Assert.True(two.Controls["Box"]!.Focused);
    }

    [Fact]
    public void CloseButton_ClosesTheChild_AndFormClosingCancelKeepsTheTab()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        DoEvents();

        bool cancel = true;
        CloseReason reason = CloseReason.None;
        int closed = 0;
        two.FormClosing += (s, e) =>
        {
            reason = e.CloseReason;
            e.Cancel = cancel;
        };
        two.FormClosed += (s, e) => closed++;

        MdiTabStrip strip = StripOf(parent);
        Point close = OnStrip(parent, Center(strip.NTGetCloseBounds(two)));
        WindowOf(parent).MouseMove(close.X, close.Y);
        WindowOf(parent).Click(close.X, close.Y);
        DoEvents();
        Assert.Equal(CloseReason.UserClosing, reason);
        Assert.False(two.IsDisposed);
        Assert.Equal([one, two], strip.NTTabs);
        Assert.Same(two, parent.ActiveMdiChild);

        cancel = false;
        WindowOf(parent).Click(close.X, close.Y);
        DoEvents();
        Assert.True(two.IsDisposed);
        Assert.Equal(1, closed);
        Assert.Equal([one], strip.NTTabs);
        Assert.Same(one, parent.ActiveMdiChild);

        // Without close buttons the tab has none.
        parent.ShowMdiTabCloseButtons = false;
        DoEvents();
        Assert.Equal(Rectangle.Empty, strip.NTGetCloseBounds(one));
    }

    [Fact]
    public void MiddleClick_ClosesTheTab()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        DoEvents();

        ClickTab(parent, one, MouseButtons.Middle);
        Assert.True(one.IsDisposed);
        Assert.Equal([two], StripOf(parent).NTTabs);
    }

    [Fact]
    public void Keyboard_CtrlTabFollowsTheTabs_AndCtrlF4Closes()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        Form three = AddChild(parent, "Three");
        DoEvents();
        ClientOf(parent).NTMoveTab(three, 0);
        Assert.Equal([three, one, two], StripOf(parent).NTTabs);

        one.Activate();
        DoEvents();
        WindowOf(parent).KeyPress(Keys.Control | Keys.Tab);
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);
        Assert.True(two.Controls["Box"]!.Focused);
        WindowOf(parent).KeyPress(Keys.Control | Keys.Tab);
        DoEvents();
        Assert.Same(three, parent.ActiveMdiChild);
        WindowOf(parent).KeyPress(Keys.Control | Keys.Shift | Keys.Tab);
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);

        WindowOf(parent).KeyPress(Keys.Control | Keys.F4);
        DoEvents();
        Assert.True(two.IsDisposed);
        Assert.Equal([three, one], StripOf(parent).NTTabs);

        // The last tab closed: the previous one is activated; another tab closed: the next one.
        Assert.Same(one, parent.ActiveMdiChild);
        Form four = AddChild(parent, "Four");
        one.Activate();
        DoEvents();
        WindowOf(parent).KeyPress(Keys.Control | Keys.F4);
        DoEvents();
        Assert.Equal([three, four], StripOf(parent).NTTabs);
        Assert.Same(four, parent.ActiveMdiChild);
    }

    [Fact]
    public void DraggingATab_ReordersTheTabs_AndTheWindowList()
    {
        using Form parent = CreateParent();
        MenuStrip menu = new();
        ToolStripMenuItem window = new("&Window");
        menu.Items.Add(window);
        menu.MdiWindowListItem = window;
        parent.MainMenuStrip = menu;
        parent.Controls.Add(menu);
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        Form three = AddChild(parent, "Three");
        DoEvents();

        MdiTabStrip strip = StripOf(parent);
        Point from = OnStrip(parent, Center(strip.NTGetTabBounds(one)) - new Size(8, 0));
        Rectangle target = strip.NTGetTabBounds(three);
        Point to = OnStrip(parent, new Point(target.Right - 4, target.Y + target.Height / 2));
        HeadlessWindow w = WindowOf(parent);
        w.MouseMove(from.X, from.Y);
        Platform.MouseButtons = MouseButtons.Left;
        w.MouseDown(from.X, from.Y);
        for (int x = from.X; x <= to.X; x += 10)
        {
            w.MouseMove(x, from.Y);
        }

        w.MouseMove(to.X, to.Y);
        Platform.MouseButtons = MouseButtons.None;
        w.MouseUp(to.X, to.Y);
        DoEvents();

        Assert.Equal([two, three, one], strip.NTTabs);
        Assert.Same(one, parent.ActiveMdiChild);
        Assert.Equal([one, two, three], parent.MdiChildren);

        window.ShowDropDown();
        DoEvents();
        string[] list = [.. window.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text ?? string.Empty)];
        Assert.Equal(["&1 Two", "&2 Three", "&3 One"], list);
        window.HideDropDown();

        // The window list activates the tab.
        ((ToolStripMenuItem)window.DropDownItems[0]).PerformClick();
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);
    }

    [Fact]
    public void ContextMenu_CloseOthers_AndCloseAll()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        Form three = AddChild(parent, "Three");
        bool keepThree = true;
        three.FormClosing += (s, e) => e.Cancel = keepThree;
        DoEvents();

        ClickTab(parent, two, MouseButtons.Right);
        MdiTabStrip strip = StripOf(parent);
        ContextMenuStrip menu = Assert.IsType<ContextMenuStrip>(strip.NTContextMenu);
        Assert.True(menu.Visible);
        Assert.Equal(["&Close", "Close &Others", "Close A&ll"], menu.Items.Cast<ToolStripItem>().Select(i => i.Text));
        SnapshotWithPopups(parent, "MdiTabs_ContextMenu");

        menu.Items["CloseOthers"]!.PerformClick();
        DoEvents();
        Assert.True(one.IsDisposed);
        Assert.False(two.IsDisposed);
        Assert.False(three.IsDisposed);
        Assert.Equal([two, three], strip.NTTabs);

        keepThree = false;
        ClickTab(parent, two, MouseButtons.Right);
        menu.Items["CloseAll"]!.PerformClick();
        DoEvents();
        Assert.Empty(strip.NTTabs);
        Assert.Null(parent.ActiveMdiChild);
        Assert.Empty(parent.MdiChildren);
    }

    [Fact]
    public void Overflow_ListsAllTheTabs_AndKeepsTheActiveOneVisible()
    {
        using Form parent = CreateParent(420, 260);
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        List<Form> children = [];
        for (int i = 1; i <= 9; i++)
        {
            children.Add(AddChild(parent, $"Document {i}"));
        }

        DoEvents();
        MdiTabStrip strip = StripOf(parent);
        Assert.True(strip.NTOverflow);
        Assert.NotEqual(Rectangle.Empty, strip.NTOverflowButtonBounds);

        // The active (last) tab is shown.
        Assert.Equal(8, strip.NTLastVisible);
        Assert.True(strip.NTFirstVisible > 0);
        Assert.Equal(Rectangle.Empty, strip.NTGetTabBounds(children[0]));

        Point button = OnStrip(parent, Center(strip.NTOverflowButtonBounds));
        WindowOf(parent).MouseMove(button.X, button.Y);
        WindowOf(parent).Click(button.X, button.Y);
        DoEvents();
        ContextMenuStrip list = Assert.IsType<ContextMenuStrip>(strip.NTOverflowMenu);
        Assert.True(list.Visible);
        Assert.Equal(9, list.Items.Count);
        Assert.True(((ToolStripMenuItem)list.Items[8]).Checked);
        SnapshotWithPopups(parent, "MdiTabs_Overflow");

        list.Items[0].PerformClick();
        DoEvents();
        Assert.Same(children[0], parent.ActiveMdiChild);
        Assert.Equal(0, strip.NTFirstVisible);
        Assert.NotEqual(Rectangle.Empty, strip.NTGetTabBounds(children[0]));
    }

    [Fact]
    public void ToolTip_ShowsTheFullTitle()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();
        Form one = AddChild(parent, "A title that is much too long to be shown entirely in the tab of the child form");
        DoEvents();

        MdiTabStrip strip = StripOf(parent);
        Rectangle tab = strip.NTGetTabBounds(one);
        Point p = OnStrip(parent, new Point(tab.X + 20, tab.Y + tab.Height / 2));
        WindowOf(parent).MouseMove(p.X, p.Y);
        strip.OnToolTipTimer();
        Assert.Equal(one.Text, strip.NTToolTipText);
    }

    [Fact]
    public void MenuMerging_WindowState_AndLayoutMdi()
    {
        using Form parent = CreateParent();
        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        menu.Items.Add(file);
        parent.MainMenuStrip = menu;
        parent.Controls.Add(menu);
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.Show();

        Form one = AddChild(parent, "One");
        MenuStrip childMenu = new() { Visible = false };
        childMenu.Items.Add(new ToolStripMenuItem("&Format") { MergeAction = MergeAction.Append });
        one.MainMenuStrip = childMenu;
        one.Controls.Add(childMenu);
        Form two = AddChild(parent, "Two");
        DoEvents();

        // The menu of the active child is merged, as in the Windows mode.
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i.Text == "&Format");
        one.Activate();
        DoEvents();
        Assert.Contains(menu.Items.Cast<ToolStripItem>(), i => i.Text == "&Format");

        // Maximizing is kept but not applied: no merged control box, the bounds stay the tab's.
        Rectangle content = ClientOf(parent).NTTabContentBounds;
        one.WindowState = FormWindowState.Maximized;
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, one.WindowState);
        Assert.Equal(content, one.Bounds);
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i is MdiControlStrip.ControlBoxMenuItem);

        // Minimizing is ignored.
        two.WindowState = FormWindowState.Minimized;
        Assert.Equal(FormWindowState.Normal, two.WindowState);
        Assert.Equal(content, two.Bounds);

        // The system menu (Alt+-) of a tab has neither Move, Size, Minimize nor Maximize.
        Assert.False(NTSystemMenu.IsEnabled(two, NTSystemMenu.SC_MOVE));
        Assert.False(NTSystemMenu.IsEnabled(two, NTSystemMenu.SC_SIZE));
        Assert.False(NTSystemMenu.IsEnabled(two, NTSystemMenu.SC_MAXIMIZE));
        Assert.True(NTSystemMenu.IsEnabled(two, NTSystemMenu.SC_CLOSE));

        // LayoutMdi does nothing.
        parent.LayoutMdi(MdiLayout.TileVertical);
        Assert.Equal(content, one.Bounds);
        Assert.Equal(content, two.Bounds);

        // Back to windows: the maximized active child fills the client (its frame outside it, as on Windows) and
        // merges its control box.
        parent.MdiDisplayMode = MdiDisplayMode.Windows;
        DoEvents();
        Assert.Equal(ClientOf(parent).RectangleToScreen(ClientOf(parent).ClientRectangle), one.RectangleToScreen(one.ClientRectangle));
        Assert.Contains(menu.Items.Cast<ToolStripItem>(), i => i is MdiControlStrip.ControlBoxMenuItem);

        // A minimized child is restored when the tabs come back.
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        DoEvents();
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i is MdiControlStrip.ControlBoxMenuItem);
        Assert.Contains(menu.Items.Cast<ToolStripItem>(), i => i.Text == "&Format");
        Assert.Equal(content, one.Bounds);

        one.Close();
        DoEvents();
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i.Text == "&Format");
    }

    [Fact]
    public void BottomAlignment_AndRightToLeft()
    {
        using Form parent = CreateParent();
        parent.MdiDisplayMode = MdiDisplayMode.Tabs;
        parent.MdiTabAlignment = TabAlignment.Bottom;
        parent.Show();
        Form one = AddChild(parent, "One");
        Form two = AddChild(parent, "Two");
        DoEvents();

        MdiClient client = ClientOf(parent);
        MdiTabStrip strip = StripOf(parent);
        Assert.Equal(client.ClientSize.Height - strip.NTStripHeight, strip.Top);
        Assert.Equal(new Rectangle(0, 0, client.ClientSize.Width, client.ClientSize.Height - strip.NTStripHeight), one.Bounds);
        Assert.True(strip.NTGetTabBounds(one).X < strip.NTGetTabBounds(two).X);
        Snapshot(parent, "MdiTabs_Bottom");
        Assert.Throws<ArgumentOutOfRangeException>(() => parent.MdiTabAlignment = TabAlignment.Left);

        parent.MdiTabAlignment = TabAlignment.Top;
        parent.RightToLeft = RightToLeft.Yes;
        parent.RightToLeftLayout = true;
        DoEvents();
        strip = StripOf(parent);
        Assert.Equal(0, strip.Top);
        Rectangle first = strip.NTGetTabBounds(one);
        Rectangle second = strip.NTGetTabBounds(two);
        Assert.True(first.X > second.X);
        Assert.True(first.Right >= strip.Width - 4);
        Assert.True(strip.NTGetCloseBounds(one).X < first.X + first.Width / 2);
        Snapshot(parent, "MdiTabs_RightToLeft");
    }

    [Fact]
    public void Snapshots_InEveryTheme_AndAtScale2()
    {
        const int Columns = 3;
        Bitmap? sheet = null;
        Graphics? sheetGraphics = null;
        try
        {
            IReadOnlyList<string> themes = Application.BuiltInThemes;
            for (int i = 0; i < themes.Count; i++)
            {
                Application.SetTheme(themes[i]);
                using Form parent = CreateParent(460, 200);
                parent.Text = themes[i];
                MenuStrip menu = new();
                menu.Items.Add("&File");
                menu.Items.Add("&Window");
                parent.MainMenuStrip = menu;
                parent.Controls.Add(menu);
                parent.MdiDisplayMode = MdiDisplayMode.Tabs;
                parent.Show();
                AddChild(parent, "Report.txt");
                AddChild(parent, "Notes");
                Form untitled = AddChild(parent, "Untitled 3");
                untitled.ShowIcon = false;
                AddChild(parent, "Budget 2026.xlsx").Activate();
                DoEvents();
                Bitmap shot = Snapshot(parent, "MdiTabs_" + themes[i]);
                if (sheet is null)
                {
                    sheet = new Bitmap(shot.Width * Columns, shot.Height * ((themes.Count + Columns - 1) / Columns), PixelFormat.Format32bppArgb);
                    sheetGraphics = Graphics.FromImage(sheet);
                    sheetGraphics.Clear(Color.FromArgb(0x60, 0x60, 0x60));
                }

                sheetGraphics!.DrawImage(shot, i % Columns * shot.Width, i / Columns * shot.Height);
            }

            string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(directory);
            sheet!.Save(Path.Combine(directory, "MdiTabs_AllThemes.png"), ImageFormat.Png);
        }
        finally
        {
            sheetGraphics?.Dispose();
            sheet?.Dispose();
            Application.ResetTheme();
        }

        // HiDPI: the strip is laid out in logical pixels and drawn at the device scale.
        Platform.WindowScale = 2f;
        using Form scaled = CreateParent(460, 200);
        scaled.MdiDisplayMode = MdiDisplayMode.Tabs;
        scaled.Show();
        Form a = AddChild(scaled, "Scaled");
        AddChild(scaled, "Tabs");
        DoEvents();
        Bitmap surface = Snapshot(scaled, "MdiTabs_Scale2");
        Assert.Equal(scaled.Width * 2, surface.Width);
        Assert.Equal(ClientOf(scaled).NTTabContentBounds, a.Bounds);
    }

    /// <summary>Composes the form and the visible popups above it into one image.</summary>
    private static void SnapshotWithPopups(Form form, string name)
    {
        DoEvents();
        HeadlessWindow main = WindowOf(form);
        Rectangle area = main.Bounds;
        List<HeadlessWindow> popups = [.. Platform.Windows.Where(w => w != main && w.Visible && w.Surface is not null && w.Options.Kind != PlatformWindowKind.Normal)];
        foreach (HeadlessWindow popup in popups)
        {
            area = Rectangle.Union(area, popup.Bounds);
        }

        using Bitmap result = new(area.Width, area.Height, PixelFormat.Format32bppArgb);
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
    }
}
