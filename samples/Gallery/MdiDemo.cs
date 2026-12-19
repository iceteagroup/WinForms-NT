// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Gallery;

/// <summary>
///  The MDI demo: an MDI container whose children are overlapping windows or tabs (Form.MdiDisplayMode, switchable at
///  run time), with the window list, the menu merging of the active child and LayoutMdi.
/// </summary>
internal sealed class MdiDemo : Form
{
    private readonly ToolStripButton _tabsButton;
    private readonly ToolStripMenuItem _tabsItem;
    private readonly ToolStripMenuItem _bottomItem;
    private readonly ToolStripMenuItem _closeButtonsItem;
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private int _documents;

    public MdiDemo()
    {
        Text = "MDI";
        ClientSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterParent;
        IsMdiContainer = true;

        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("&New", null, (s, e) => NewDocument(), Keys.Control | Keys.N));
        file.DropDownItems.Add(new ToolStripMenuItem("&Close", null, (s, e) => ActiveMdiChild?.Close()));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (s, e) => Close()));

        ToolStripMenuItem view = new("&View");
        _tabsItem = new ToolStripMenuItem("&Tabs", null, (s, e) => ToggleTabs()) { ShortcutKeys = Keys.Control | Keys.T };
        _bottomItem = new ToolStripMenuItem("Tabs at the &bottom", null, (s, e) =>
            MdiTabAlignment = MdiTabAlignment == TabAlignment.Top ? TabAlignment.Bottom : TabAlignment.Top);
        _closeButtonsItem = new ToolStripMenuItem("Close &buttons on the tabs", null, (s, e) => ShowMdiTabCloseButtons = !ShowMdiTabCloseButtons);
        view.DropDownItems.AddRange([_tabsItem, _bottomItem, _closeButtonsItem]);
        view.DropDownOpening += (s, e) =>
        {
            _bottomItem.Checked = MdiTabAlignment == TabAlignment.Bottom;
            _closeButtonsItem.Checked = ShowMdiTabCloseButtons;
        };

        // The window list (MdiWindowListItem) and the layout commands (ignored in the Tabs mode).
        ToolStripMenuItem window = new("&Window");
        window.DropDownItems.Add("&Cascade", null, (s, e) => LayoutMdi(MdiLayout.Cascade));
        window.DropDownItems.Add("Tile &horizontally", null, (s, e) => LayoutMdi(MdiLayout.TileHorizontal));
        window.DropDownItems.Add("Tile &vertically", null, (s, e) => LayoutMdi(MdiLayout.TileVertical));
        window.DropDownItems.Add("&Arrange icons", null, (s, e) => LayoutMdi(MdiLayout.ArrangeIcons));
        window.DropDownOpening += (s, e) =>
        {
            for (int i = 0; i < 4; i++)
            {
                window.DropDownItems[i].Enabled = MdiDisplayMode == MdiDisplayMode.Windows;
            }
        };
        menu.Items.AddRange([file, view, window]);
        menu.MdiWindowListItem = window;
        MainMenuStrip = menu;

        ToolStrip tools = new();
        tools.Items.Add(new ToolStripButton("New document", null, (s, e) => NewDocument()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
        _tabsButton = new ToolStripButton("Tabs", null, (s, e) => ToggleTabs()) { DisplayStyle = ToolStripItemDisplayStyle.Text, CheckOnClick = false };
        tools.Items.Add(_tabsButton);

        StatusStrip status = new();
        status.Items.Add(_status);

        Controls.Add(tools);
        Controls.Add(menu);
        Controls.Add(status);

        MdiChildActivate += (s, e) => UpdateStatus();
        MdiDisplayModeChanged += (s, e) => UpdateStatus();
        Load += (s, e) =>
        {
            for (int i = 0; i < 4; i++)
            {
                NewDocument();
            }

            UpdateStatus();
        };
    }

    private void ToggleTabs()
        => MdiDisplayMode = MdiDisplayMode == MdiDisplayMode.Tabs ? MdiDisplayMode.Windows : MdiDisplayMode.Tabs;

    private void UpdateStatus()
    {
        bool tabs = MdiDisplayMode == MdiDisplayMode.Tabs;
        _tabsButton.Checked = tabs;
        _tabsItem.Checked = tabs;
        _status.Text = $"{MdiDisplayMode} mode, {MdiChildren.Length} documents, active: {ActiveMdiChild?.Text ?? "none"}";
    }

    private void NewDocument()
    {
        _documents++;
        Form document = new()
        {
            MdiParent = this,
            Text = _documents % 3 == 0 ? $"A document with a long title {_documents}.txt" : $"Document {_documents}",
            Size = new Size(380, 260),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(24 * ((_documents - 1) % 8), 24 * ((_documents - 1) % 8)),
        };
        TextBox text = new()
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            Text = $"This is {document.Text}.\r\n\r\nCtrl+Tab and Ctrl+Shift+Tab switch documents, Ctrl+F4 closes one, Ctrl+T switches between windows and tabs. "
                + "Drag the tabs to reorder them; a middle click closes a tab; right click a tab for its menu.",
        };
        document.Controls.Add(text);

        // A child menu merged into the container's menu while the child is active.
        MenuStrip childMenu = new() { Visible = false };
        ToolStripMenuItem format = new("F&ormat") { MergeAction = MergeAction.Insert, MergeIndex = 2 };
        format.DropDownItems.Add("&Upper case", null, (s, e) => text.Text = text.Text.ToUpperInvariant());
        format.DropDownItems.Add("&Lower case", null, (s, e) => text.Text = text.Text.ToLowerInvariant());
        childMenu.Items.Add(format);
        document.MainMenuStrip = childMenu;
        document.Controls.Add(childMenu);
        document.FormClosed += (s, e) => BeginInvoke(UpdateStatus);
        document.Show();
    }
}
