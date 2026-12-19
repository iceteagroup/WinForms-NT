// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

public class NotifyIconTests : HeadlessTest
{
    private sealed class FakeTray : IPlatformNotifyIcons
    {
        public List<FakeIcon> Icons { get; } = [];

        public bool SupportsClicks => true;

        public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
        {
            FakeIcon icon = new(this, state, sink);
            Icons.Add(icon);
            return icon;
        }
    }

    private sealed class FakeIcon(FakeTray tray, PlatformNotifyIconState state, IPlatformNotifyIconSink sink) : IPlatformNotifyIcon
    {
        public PlatformNotifyIconState State { get; private set; } = state;

        public IPlatformNotifyIconSink Sink { get; } = sink;

        public int Updates { get; private set; }

        public void Update(PlatformNotifyIconState state)
        {
            State = state;
            Updates++;
        }

        public void Dispose() => tray.Icons.Remove(this);
    }

    private FakeTray InstallTray()
    {
        FakeTray tray = new();
        Platform.NotifyIcons = tray;
        return tray;
    }

    public NotifyIconTests() => Platform.NotifyIcons = null;

    [Fact]
    public void WithoutPlatformSupport_IsInert()
    {
        using NotifyIcon icon = new() { Text = "Inert", Icon = SystemIcons.Application };
        icon.Visible = true;
        Assert.True(icon.Visible);
        Assert.Null(icon.NTPlatformIcon);
        Assert.Throws<ArgumentOutOfRangeException>(() => icon.Text = new string('x', 128));
    }

    [Fact]
    public void Visible_CreatesAndRemovesThePlatformIcon()
    {
        FakeTray tray = InstallTray();
        using NotifyIcon icon = new() { Text = "Tip", Icon = SystemIcons.Information };
        Assert.Empty(tray.Icons);
        icon.Visible = true;
        FakeIcon fake = Assert.Single(tray.Icons);
        Assert.Equal("Tip", fake.State.Text);
        Assert.NotNull(fake.State.Icon);
        Assert.Equal(32, fake.State.Icon!.Width);

        icon.Text = "Changed";
        Assert.Equal("Changed", fake.State.Text);

        icon.Visible = false;
        Assert.Empty(tray.Icons);
        icon.Visible = true;
        Assert.Single(tray.Icons);
        icon.Dispose();
        Assert.Empty(tray.Icons);
    }

    [Fact]
    public void Clicks_RaiseTheMouseEvents_InTheWindowsOrder()
    {
        FakeTray tray = InstallTray();
        using NotifyIcon icon = new() { Visible = true };
        List<string> events = [];
        icon.MouseDown += (s, e) => events.Add($"down{e.Clicks}");
        icon.MouseUp += (s, e) => events.Add("up");
        icon.Click += (s, e) => events.Add("click");
        icon.MouseClick += (s, e) => events.Add($"mouseclick:{e.Button}");
        icon.DoubleClick += (s, e) => events.Add("dblclick");
        icon.MouseDoubleClick += (s, e) => events.Add("mousedblclick");

        IPlatformNotifyIconSink sink = tray.Icons[0].Sink;
        sink.OnClick(MouseButtons.Left);
        sink.OnClick(MouseButtons.Left);
        Assert.Equal(["down1", "up", "click", "mouseclick:Left", "dblclick", "mousedblclick", "down2", "up"], events);

        events.Clear();
        sink.OnClick(MouseButtons.Right);
        Assert.Equal(["down1", "up", "click", "mouseclick:Right"], events);
    }

    [Fact]
    public void ContextMenuStrip_BecomesThePlatformMenu()
    {
        FakeTray tray = InstallTray();
        using ContextMenuStrip menu = new();
        int opened = 0;
        ToolStripMenuItem open = new("&Open", null, (s, e) => opened++);
        ToolStripMenuItem pinned = new("Pinned") { CheckOnClick = true, Checked = true };
        ToolStripMenuItem more = new("More");
        more.DropDownItems.Add("Sub item");
        menu.Items.AddRange([open, new ToolStripSeparator(), pinned, more]);
        using NotifyIcon icon = new() { ContextMenuStrip = menu, Visible = true };

        IReadOnlyList<PlatformMenuItem> items = tray.Icons[0].State.Menu!;
        Assert.Equal(["Open", "-", "Pinned", "More"], items.Select(i => i.Text));
        Assert.True(items[2].Checked);
        Assert.Equal("Sub item", Assert.Single(items[3].Items!).Text);

        tray.Icons[0].Sink.OnMenuItemClicked(items[0].Id);
        Assert.Equal(1, opened);

        // Item changes rebuild the menu.
        open.Enabled = false;
        DoEvents();
        Assert.False(tray.Icons[0].State.Menu![0].Enabled);
    }

    [Fact]
    public void BalloonTip_IsAToastInTheCorner()
    {
        using NotifyIcon icon = new() { Visible = true, BalloonTipTitle = "Backup", BalloonTipText = "The backup completed.", BalloonTipIcon = ToolTipIcon.Info };
        Assert.Throws<ArgumentException>(() => icon.ShowBalloonTip(1000, "t", "", ToolTipIcon.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => icon.ShowBalloonTip(-1));

        List<string> events = [];
        icon.BalloonTipShown += (s, e) => events.Add("shown");
        icon.BalloonTipClicked += (s, e) => events.Add("clicked");
        icon.BalloonTipClosed += (s, e) => events.Add("closed");
        icon.ShowBalloonTip(5000);
        Form toast = icon.NTBalloonTip!;
        Assert.True(toast.Visible);
        Rectangle area = Screen.PrimaryScreen!.WorkingArea;
        Assert.True(toast.Right <= area.Right && toast.Right > area.Right - 40, toast.Bounds.ToString());
        Assert.True(toast.Bottom <= area.Bottom && toast.Bottom > area.Bottom - 40, toast.Bounds.ToString());
        Snapshot(toast, "NotifyIcon_BalloonTip");

        // A click on the toast raises BalloonTipClicked and closes it.
        WindowOf(toast).Click(40, 30);
        DoEvents();
        Assert.Equal(["shown", "clicked"], events);
        Assert.Null(icon.NTBalloonTip);

        // A new balloon replaces the current one; closing it raises BalloonTipClosed.
        icon.ShowBalloonTip(5000, "First", "One", ToolTipIcon.None);
        icon.ShowBalloonTip(5000, "Second", "Two", ToolTipIcon.Warning);
        Assert.Equal(["shown", "clicked", "shown", "closed", "shown"], events);
        icon.NTBalloonTip!.Close();
        DoEvents();
        Assert.Equal("closed", events[^1]);
    }
}
