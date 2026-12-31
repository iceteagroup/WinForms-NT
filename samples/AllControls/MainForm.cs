// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using AllControls.Pages;

namespace AllControls;

/// <summary>
///  The main window: a menu bar, a toolbar (theme, right to left, command palette), a TabControl whose pages are built
///  on their first selection, a log under it (SplitContainer) and a status strip with the tab, the focused control and
///  the counts of the page.
/// </summary>
public sealed class MainForm : Form
{
    /// <summary>The tabs: title, file name of the screenshot and the factory of the page.</summary>
    public static readonly (string Title, string Slug, Func<DemoContext, DemoPage> Create)[] Tabs =
    [
        ("Buttons & Input", "input", c => new InputPage(c)),
        ("Text", "text", c => new TextPage(c)),
        ("Lists & Combos", "lists", c => new ListsPage(c)),
        ("ListView", "listview", c => new ListViewPage(c)),
        ("DataGridView", "datagridview", c => new GridPage(c)),
        ("Trees", "trees", c => new TreePage(c)),
        ("Data binding", "binding", c => new BindingPage(c)),
        ("DataRepeater", "datarepeater", c => new RepeaterPage(c)),
        ("Containers & Layout", "layout", c => new LayoutPage(c)),
        ("Menus & Toolbars", "menus", c => new MenusPage(c)),
        ("Date & Time", "datetime", c => new DateTimePage(c)),
        ("Modern: Visual", "modern-visual", c => new ModernVisualPage(c)),
        ("Modern: Workflow", "modern-workflow", c => new ModernWorkflowPage(c)),
        ("Modern: Planning", "modern-planning", c => new ModernPlanningPage(c)),
        ("Modern: Chat", "modern-chat", c => new ModernChatPage(c)),
        ("Suite: Docking", "suite-docking", c => new DockingPage(c)),
        ("Suite: Tree grid", "suite-treedatagrid", c => new TreeDataGridPage(c)),
        ("Suite: Lookup", "suite-lookupbox", c => new LookupBoxPage(c)),
        ("Media, Web & Images", "media-web", c => new MediaWebPage(c)),
        ("Dialogs & Components", "dialogs", c => new DialogsPage(c)),
        ("Printing", "printing", c => new PrintingPage(c)),
    ];

    private readonly DemoContext _context;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "MainTabs", Multiline = true };
    private readonly ListBox _log = new() { Dock = DockStyle.Fill, IntegralHeight = false, Name = "Log", HorizontalScrollbar = true };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Name = "MainSplit", FixedPanel = FixedPanel.Panel2 };
    private readonly ToolStripStatusLabel _tabLabel = new() { Name = "TabStatus" };
    private readonly ToolStripStatusLabel _focusLabel = new() { Name = "FocusStatus", BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _countsLabel = new() { Name = "CountsStatus", Spring = true, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _themeLabel = new() { Name = "ThemeStatus", BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripComboBox _theme = new() { Name = "ThemeBox", DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 150, ToolTipText = "Theme (F2: next)" };
    private readonly ToolStripButton _rtl = new("Right to left") { Name = "RightToLeftButton", CheckOnClick = true, ToolTipText = "RightToLeft and RightToLeftLayout of the window" };
    private readonly ToolStripMenuItem _rtlMenu = new("&Right to left") { CheckOnClick = true };
    private readonly System.Windows.Forms.Timer _focusTimer = new() { Interval = 300 };
    private readonly Dictionary<TabPage, DemoPage> _pages = [];
    private readonly CommandPalette _palette = new() { PlaceholderText = "Go to a tab or run a command", Shortcut = Keys.Control | Keys.K };
    private Control? _lastFocus;

    public MainForm() : this(new DemoContext())
    {
    }

    public MainForm(DemoContext context)
    {
        _context = context;
        _context.Log = Log;
        Text = $"WinForms-NT — All controls ({Application.Platform.Name})";
        Name = "AllControlsMain";
        ClientSize = new Size(1180, 760);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        foreach ((string title, string slug, _) in Tabs)
        {
            // An empty page: the content is created on the first selection (fast start).
            _tabs.TabPages.Add(new TabPage(title) { Name = "tab-" + slug, Padding = new Padding(0), UseVisualStyleBackColor = true });
        }

        _tabs.SelectedIndexChanged += (s, e) => OnTabChanged();

        _split.Panel1.Controls.Add(_tabs);
        _split.Panel2.Controls.Add(_log);
        _split.Panel2MinSize = 40;

        StatusStrip status = new() { Name = "MainStatus", ShowItemToolTips = true };
        status.Items.AddRange([_tabLabel, _focusLabel, _countsLabel, _themeLabel]);

        MenuStrip menu = CreateMenu();
        ToolStrip tools = CreateToolStrip();

        Controls.Add(_split);
        Controls.Add(tools);
        Controls.Add(menu);
        Controls.Add(status);
        MainMenuStrip = menu;

        foreach (((string title, string slug, _), int index) in Tabs.Select((t, i) => (t, i)))
        {
            _palette.Commands.Add(new PaletteCommand { Text = title, Category = "Tabs", Description = "Show the " + title + " tab", Tag = index, Keywords = slug });
        }

        _palette.Commands.Add(new PaletteCommand { Text = "Toggle right to left", Category = "View", Tag = "rtl", Shortcut = "Ctrl+R" });
        _palette.Commands.Add(new PaletteCommand { Text = "Next theme", Category = "View", Tag = "theme", Shortcut = "F2" });
        _palette.Commands.Add(new PaletteCommand { Text = "Clear the log", Category = "View", Tag = "log" });
        _palette.CommandExecuted += (s, e) =>
        {
            switch (e.Command.Tag)
            {
                case int index: _tabs.SelectedIndex = index; break;
                case "rtl": _rtl.PerformClick(); break;
                case "theme": NextTheme(); break;
                case "log": _log.Items.Clear(); break;
            }
        };

        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.F2)
            {
                NextTheme();
                e.Handled = true;
            }
        };

        Application.ThemeChanged += OnThemeChanged;
        _focusTimer.Tick += (s, e) => UpdateFocus();
        if (_context.Live)
        {
            _focusTimer.Start();
        }

        OnThemeChanged(this, EventArgs.Empty);
        OnTabChanged();
    }

    /// <summary>The main tab control.</summary>
    public TabControl TabControl => _tabs;

    /// <summary>The log under the tabs.</summary>
    public ListBox LogList => _log;

    /// <summary>The counts label of the status strip.</summary>
    public string StatusCounts => _countsLabel.Text ?? string.Empty;

    /// <summary>The pages created so far.</summary>
    public IReadOnlyDictionary<TabPage, DemoPage> CreatedPages => _pages;

    /// <summary>Selects a tab (creating its page) and returns its page.</summary>
    public DemoPage ShowTab(int index)
    {
        _tabs.SelectedIndex = index;
        return EnsurePage(_tabs.TabPages[index]);
    }

    /// <summary>Writes a line to the log (newest last, at most 500 lines).</summary>
    public void Log(string text)
    {
        if (_log.IsDisposed)
        {
            return;
        }

        _log.BeginUpdate();
        if (_log.Items.Count > 500)
        {
            _log.Items.RemoveAt(0);
        }

        _log.Items.Add($"{_log.Items.Count + 1:000}  {text}");
        _log.TopIndex = Math.Max(0, _log.Items.Count - 1);
        _log.EndUpdate();
    }

    /// <summary>Right to left on or off for the whole window.</summary>
    public void SetRightToLeft(bool on)
    {
        RightToLeft = on ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = on;
        _tabs.RightToLeftLayout = on;
        _rtl.Checked = _rtlMenu.Checked = on;
        Log($"RightToLeft = {RightToLeft}");
    }

    public void NextTheme()
    {
        IReadOnlyList<string> themes = Application.BuiltInThemes;
        int next = (themes.ToList().IndexOf(Application.ThemeName) + 1) % themes.Count;
        Application.SetTheme(themes[next]);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        int height = ClientSize.Height - 200;
        if (height > _split.Panel1MinSize)
        {
            _split.SplitterDistance = Math.Max(_split.Panel1MinSize, _split.Height - 96);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.ThemeChanged -= OnThemeChanged;
            _focusTimer.Dispose();
            _palette.Dispose();
        }

        base.Dispose(disposing);
    }

    private MenuStrip CreateMenu()
    {
        MenuStrip menu = new() { Name = "MainMenu" };
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("&MDI demo (windows)...", Icons.Small.Images["doc"], (s, e) => DemoForms.ShowMdi(this, tabs: false)));
        file.DropDownItems.Add(new ToolStripMenuItem("MDI demo (&tabs)...", Icons.Small.Images["sheet"], (s, e) => DemoForms.ShowMdi(this, tabs: true)));
        file.DropDownItems.Add(new ToolStripMenuItem("Custom title &bar (WindowChrome)...", Icons.Small.Images["gear"], (s, e) => DemoForms.ShowWindowChrome(this)));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (s, e) => Close(), Keys.Alt | Keys.F4));

        ToolStripMenuItem view = new("&View");
        ToolStripMenuItem themes = new("&Theme");
        foreach (string theme in Application.BuiltInThemes)
        {
            themes.DropDownItems.Add(new ToolStripMenuItem(theme, null, (s, e) => Application.SetTheme(theme)) { Name = "theme-" + theme });
        }

        themes.DropDownOpening += (s, e) =>
        {
            foreach (ToolStripMenuItem item in themes.DropDownItems.OfType<ToolStripMenuItem>())
            {
                item.Checked = item.Text == Application.ThemeName;
            }
        };

        _rtlMenu.ShortcutKeys = Keys.Control | Keys.R;
        _rtlMenu.Click += (s, e) => SetRightToLeft(_rtlMenu.Checked);
        ToolStripMenuItem log = new("Show the &log") { Checked = true, CheckOnClick = true };
        log.CheckedChanged += (s, e) => _split.Panel2Collapsed = !log.Checked;
        view.DropDownItems.AddRange([themes, _rtlMenu, log, new ToolStripSeparator(),
            new ToolStripMenuItem("&Next tab", null, (s, e) => _tabs.SelectedIndex = (_tabs.SelectedIndex + 1) % _tabs.TabCount, Keys.Control | Keys.PageDown),
            new ToolStripMenuItem("&Previous tab", null, (s, e) => _tabs.SelectedIndex = (_tabs.SelectedIndex + _tabs.TabCount - 1) % _tabs.TabCount, Keys.Control | Keys.PageUp),
            new ToolStripMenuItem("&Command palette...", null, (s, e) => _palette.Show()) { ShortcutKeyDisplayString = "Ctrl+K" }]);

        ToolStripMenuItem tabsMenu = new("T&abs");
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            tabsMenu.DropDownItems.Add(new ToolStripMenuItem(Tabs[i].Title, null, (s, e) => _tabs.SelectedIndex = index));
        }

        ToolStripMenuItem help = new("&Help");
        help.DropDownItems.Add("&About", null, (s, e) => MessageBox.Show(this,
            $"WinForms-NT — All controls\n\nPlatform: {Application.Platform.Name}\nTheme: {Application.ThemeName}\nTabs: {Tabs.Length}",
            "About", MessageBoxButtons.OK, MessageBoxIcon.Information));
        menu.Items.AddRange([file, view, tabsMenu, help]);
        return menu;
    }

    private ToolStrip CreateToolStrip()
    {
        ToolStrip tools = new() { Name = "MainTools", GripStyle = ToolStripGripStyle.Hidden };
        foreach (string theme in Application.BuiltInThemes)
        {
            _theme.Items.Add(theme);
        }

        _theme.SelectedIndexChanged += (s, e) =>
        {
            if (_theme.SelectedItem is string theme && theme != Application.ThemeName)
            {
                Application.SetTheme(theme);
            }
        };
        _rtl.Image = Icons.Small.Images["flag"];
        _rtl.Click += (s, e) => SetRightToLeft(_rtl.Checked);
        ToolStripButton palette = new("Commands (Ctrl+K)", Icons.Small.Images["star"], (s, e) => _palette.Show()) { Name = "PaletteButton" };
        ToolStripButton prev = new("◀") { ToolTipText = "Previous tab (Ctrl+PgUp)" };
        prev.Click += (s, e) => _tabs.SelectedIndex = (_tabs.SelectedIndex + _tabs.TabCount - 1) % _tabs.TabCount;
        ToolStripButton next = new("▶") { ToolTipText = "Next tab (Ctrl+PgDn)" };
        next.Click += (s, e) => _tabs.SelectedIndex = (_tabs.SelectedIndex + 1) % _tabs.TabCount;
        tools.Items.AddRange([new ToolStripLabel("Theme:"), _theme, new ToolStripSeparator(), _rtl, new ToolStripSeparator(), prev, next, new ToolStripSeparator(), palette]);
        return tools;
    }

    private DemoPage EnsurePage(TabPage tab)
    {
        if (_pages.TryGetValue(tab, out DemoPage? page))
        {
            return page;
        }

        int index = _tabs.TabPages.IndexOf(tab);
        long start = Environment.TickCount64;
        tab.SuspendLayout();
        try
        {
            page = Tabs[index].Create(_context);
            page.Name = "page-" + Tabs[index].Slug;
            page.CountsChanged += (s, e) =>
            {
                if (_tabs.SelectedTab == tab)
                {
                    _countsLabel.Text = page.Counts;
                }
            };
            tab.Controls.Add(page);
        }
        finally
        {
            tab.ResumeLayout(true);
        }

        _pages[tab] = page;
        Log($"Created the \"{Tabs[index].Title}\" page{(_context.Live ? $" in {Environment.TickCount64 - start} ms" : string.Empty)}");
        return page;
    }

    private void OnTabChanged()
    {
        // Before the tab control is shown, SelectedTab is null (as in Windows Forms): the first tab is the one shown.
        TabPage tab = _tabs.SelectedTab ?? _tabs.TabPages[0];

        DemoPage page = EnsurePage(tab);
        _tabLabel.Text = $"Tab {_tabs.TabPages.IndexOf(tab) + 1}/{_tabs.TabCount}: {tab.Text.Replace("&", "&&", StringComparison.Ordinal)}";
        _countsLabel.Text = page.Counts;
    }

    private void UpdateFocus()
    {
        Control? focus = ActiveControl;
        while (focus is ContainerControl { ActiveControl: { } inner })
        {
            focus = inner;
        }

        if (focus != _lastFocus)
        {
            _lastFocus = focus;
            _focusLabel.Text = focus is null ? "No focus" : $"Focus: {focus.GetType().Name}{(string.IsNullOrEmpty(focus.Name) ? string.Empty : " \"" + focus.Name + "\"")}";
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        _theme.SelectedItem = Application.ThemeName;
        _themeLabel.Text = "Theme: " + Application.ThemeName;
    }
}
