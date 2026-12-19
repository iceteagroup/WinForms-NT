// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;

namespace Gallery;

/// <summary>
///  The "Custom title bar" demo (WindowChrome, docs/WINDOWCHROME.md): a dark title bar with the application icon, tabs
///  and a search box in the caption and the theme caption buttons drawn over it. It opens the two variants: custom
///  caption buttons (WindowChrome.SetHitTest + SystemCommands) and a borderless splash with a draggable logo.
/// </summary>
internal sealed class CustomTitleBarDemo : Form
{
    internal static readonly Color TitleBack = Color.FromArgb(0x20, 0x20, 0x20);
    internal static readonly Color TitleBackInactive = Color.FromArgb(0x2B, 0x2B, 0x2B);
    private static readonly Color s_tabSelected = Color.FromArgb(0x38, 0x38, 0x38);
    private static readonly Color s_content = Color.FromArgb(0x38, 0x38, 0x38);

    private readonly Panel _titleBar;
    private readonly PictureBox _icon;
    private readonly TextBox _search;
    private readonly FlowLayoutPanel _tabs;
    private readonly Label _page;

    public CustomTitleBarDemo()
    {
        Text = "Custom title bar";
        Icon = CreateAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(900, 500);
        MinimumSize = new Size(420, 240);
        BackColor = s_content;
        ForeColor = Color.White;

        // The content extends over the caption; the theme caption buttons are drawn over the dark title bar in white.
        WindowChrome = new WindowChrome { CaptionHeight = 40, CaptionButtonForeColor = Color.White };

        _titleBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = TitleBack };
        PictureBox icon = _icon = new()
        {
            Image = Icon.ToBitmap(),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Bounds = new Rectangle(8, 0, 32, 40),
            AccessibleName = "Application icon",
        };

        // The icon opens the system menu, as the caption icon of a normal window.
        WindowChrome.SetIsHitTestVisibleInChrome(icon, true);
        icon.MouseDown += (s, e) => SystemCommands.ShowSystemMenu(this, icon.PointToScreen(new Point(0, icon.Height)));

        _tabs = new FlowLayoutPanel
        {
            Location = new Point(44, 6),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = TitleBack,
            WrapContents = false,
            Margin = Padding.Empty,
        };
        foreach (string name in new[] { "Overview", "Orders", "Customers" })
        {
            _tabs.Controls.Add(new TitleBarTab(name, this));
        }

        // The tabs and the search box take the mouse; the rest of the title bar drags the window.
        WindowChrome.SetIsHitTestVisibleInChrome(_tabs, true);
        _search = new TextBox
        {
            PlaceholderText = "Search",
            Width = SearchPreferredWidth,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(0x2D, 0x2D, 0x2D),
            ForeColor = Color.White,
            AccessibleName = "Search",
        };
        WindowChrome.SetIsHitTestVisibleInChrome(_search, true);
        _titleBar.Controls.AddRange([icon, _tabs, _search]);

        _page = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24),
            Font = new Font(Font.FontFamily, 11f),
            ForeColor = Color.Gainsboro,
        };

        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(18, 8, 18, 8), BackColor = s_content };
        Button buttons = new() { Text = "Custom caption buttons...", AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Color.White };
        buttons.Click += (s, e) => new CustomCaptionButtonsDemo().Show(this);
        Button splash = new() { Text = "Borderless splash...", AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Color.White };
        splash.Click += (s, e) => new SplashDemo().Show(this);
        actions.Controls.AddRange([buttons, splash]);

        Controls.Add(_page);
        Controls.Add(actions);
        Controls.Add(_titleBar);
        Select((TitleBarTab)_tabs.Controls[0]);
        Activated += (s, e) => _titleBar.BackColor = _tabs.BackColor = TitleBack;
        Deactivate += (s, e) => _titleBar.BackColor = _tabs.BackColor = TitleBackInactive;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_search is null || WindowChrome is not { } chrome)
        {
            return;
        }

        // The title bar content stays clear of the caption buttons (WindowChrome.CaptionButtonsBounds, client
        // coordinates): at the top right in most themes, the traffic lights at the top left in the macOS themes.
        Rectangle buttons = chrome.CaptionButtonsBounds;
        bool buttonsLeft = !buttons.IsEmpty && buttons.Left < ClientSize.Width / 2;
        _icon.Left = buttonsLeft ? buttons.Right + 8 : 8;
        _tabs.Left = _icon.Right + 4;
        int right = buttons.IsEmpty || buttonsLeft ? _titleBar.Width - 8 : buttons.Left - 12;

        // The search box takes what is left between the tabs and the caption buttons, up to its preferred width;
        // below its minimum it is hidden rather than drawn under the buttons.
        int available = right - (_tabs.Right + 8);
        _search.Visible = available >= SearchMinimumWidth;
        _search.Width = Math.Clamp(available, SearchMinimumWidth, SearchPreferredWidth);
        _search.Location = new Point(right - _search.Width, (_titleBar.Height - _search.Height) / 2);

        // The window cannot be made narrower than the icon, the tabs and the caption buttons (the search box goes
        // first). The non-client part of the width (the invisible resize margins) is added to the client width.
        int buttonsWidth = buttons.IsEmpty ? 0 : buttons.Width + 12;
        int minimumClient = _tabs.Right + 8 + (buttonsLeft ? 0 : buttonsWidth);
        int minimumWidth = minimumClient + (Width - ClientSize.Width);
        if (MinimumSize.Width != minimumWidth)
        {
            MinimumSize = new Size(minimumWidth, MinimumSize.Height);
        }
    }

    private const int SearchMinimumWidth = 120;
    private const int SearchPreferredWidth = 200;

    internal void Select(TitleBarTab tab)
    {
        foreach (TitleBarTab other in _tabs.Controls)
        {
            other.Selected = other == tab;
        }

        _page.Text = $"{tab.Text}\n\nThe title bar is client area: the icon, the tabs and the search box are controls " +
            "(WindowChrome.SetIsHitTestVisibleInChrome), the empty part drags the window, a double click maximizes it and " +
            "a right click opens the system menu. The minimize, maximize and close buttons are the theme's, drawn over " +
            "the content in white (WindowChrome.CaptionButtonForeColor).";
    }

    /// <summary>A 32x32 application icon: a blue rounded square with a white window.</summary>
    internal static Icon CreateAppIcon()
    {
        using Bitmap bitmap = new(32, 32);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using GraphicsPath path = new();
            path.AddArc(2, 2, 10, 10, 180, 90);
            path.AddArc(20, 2, 10, 10, 270, 90);
            path.AddArc(20, 20, 10, 10, 0, 90);
            path.AddArc(2, 20, 10, 10, 90, 90);
            path.CloseFigure();
            using (LinearGradientBrush brush = new(new Rectangle(0, 0, 32, 32), Color.FromArgb(0x3A, 0x96, 0xDD), Color.FromArgb(0x00, 0x5F, 0xB8), 45f))
            {
                g.FillPath(brush, path);
            }

            g.FillRectangle(Brushes.White, 8, 9, 16, 14);
            using SolidBrush bar = new(Color.FromArgb(0x00, 0x5F, 0xB8));
            g.FillRectangle(bar, 9, 12, 14, 10);
        }

        // An .ico with the PNG as its one image (icon handles only exist on Windows).
        using MemoryStream png = new();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        byte[] data = png.ToArray();
        MemoryStream ico = new();
        using (BinaryWriter writer = new(ico, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write((byte)32);
            writer.Write((byte)32);
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(data.Length);
            writer.Write(22);
            writer.Write(data);
        }

        ico.Position = 0;
        return new Icon(ico);
    }

    /// <summary>A tab of the title bar: the selected one is the color of the content below it.</summary>
    internal sealed class TitleBarTab : Control
    {
        private readonly CustomTitleBarDemo _owner;
        private bool _selected;
        private bool _hot;

        public TitleBarTab(string text, CustomTitleBarDemo owner)
        {
            _owner = owner;
            Text = text;
            Size = new Size(110, 34);
            Margin = new Padding(0, 0, 2, 0);
            AccessibleRole = AccessibleRole.PageTab;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public bool Selected
        {
            get => _selected;
            set
            {
                _selected = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hot = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _owner.Select(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (_selected || _hot)
            {
                using GraphicsPath path = new();
                path.AddArc(0, 0, 12, 12, 180, 90);
                path.AddArc(Width - 13, 0, 12, 12, 270, 90);
                path.AddLine(Width - 1, Height, 0, Height);
                path.CloseFigure();
                using SolidBrush brush = new(_selected ? s_tabSelected : Color.FromArgb(0x2D, 0x2D, 0x2D));
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(g, Text, Font, new Rectangle(12, 0, Width - 16, Height), _selected ? Color.White : Color.Silver,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}

/// <summary>
///  A title bar with the application's own caption buttons: WindowChrome.SetHitTest marks them as minimize, maximize
///  and close (Windows 11 shows its snap layouts over the maximize button), their clicks run SystemCommands.
/// </summary>
internal sealed class CustomCaptionButtonsDemo : Form
{
    private readonly Button _maximize;

    public CustomCaptionButtonsDemo()
    {
        Text = "Custom caption buttons";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 320);
        BackColor = Color.FromArgb(0xF3, 0xF0, 0xFA);
        WindowChrome = new WindowChrome { CaptionHeight = 44, UseAeroCaptionButtons = false };

        Panel title = new() { Dock = DockStyle.Top, Height = 44, BackColor = Color.FromArgb(0x67, 0x50, 0xA4) };
        Label caption = new()
        {
            Text = "Custom caption buttons",
            AutoSize = false,
            Bounds = new Rectangle(14, 0, 260, 44),
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.White,
            Font = new Font(Font.FontFamily, 10f, FontStyle.Bold),
        };

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Right,
            Width = 3 * 44 + 12,
            Padding = new Padding(6, 6, 6, 6),
            BackColor = title.BackColor,
            WrapContents = false,
        };
        Button minimize = CaptionButton("–", "Minimize", WindowChromeHitTest.Minimize, () => SystemCommands.MinimizeWindow(this));
        _maximize = CaptionButton("□", "Maximize", WindowChromeHitTest.Maximize, () =>
        {
            if (WindowState == FormWindowState.Maximized)
            {
                SystemCommands.RestoreWindow(this);
            }
            else
            {
                SystemCommands.MaximizeWindow(this);
            }
        });
        Button close = CaptionButton("✕", "Close", WindowChromeHitTest.Close, () => SystemCommands.CloseWindow(this));
        buttons.Controls.AddRange([minimize, _maximize, close]);
        title.Controls.AddRange([caption, buttons]);

        Label body = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text = "The three caption buttons are Buttons: WindowChrome.SetHitTest(button, WindowChromeHitTest.Minimize / Maximize / Close) " +
                "tells the platform what they are (HTMINBUTTON, HTMAXBUTTON, HTCLOSE on Windows) and their Click handlers call " +
                "SystemCommands. The grip at the bottom right resizes the window (WindowChrome.SetResizeGripDirection).",
        };

        Label grip = new()
        {
            Text = "◢",
            AutoSize = false,
            Size = new Size(18, 18),
            TextAlign = ContentAlignment.BottomRight,
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            ForeColor = Color.FromArgb(0x67, 0x50, 0xA4),
            Cursor = Cursors.SizeNWSE,
        };
        WindowChrome.SetResizeGripDirection(grip, ResizeGripDirection.BottomRight);

        Controls.Add(grip);
        Controls.Add(body);
        Controls.Add(title);
        grip.Location = new Point(ClientSize.Width - grip.Width - 2, ClientSize.Height - grip.Height - 2);
        grip.BringToFront();
        Resize += (s, e) => _maximize.Text = WindowState == FormWindowState.Maximized ? "❐" : "□";
    }

    private Button CaptionButton(string glyph, string name, WindowChromeHitTest hitTest, Action command)
    {
        Button button = new()
        {
            Text = glyph,
            AccessibleName = name,
            Size = new Size(40, 32),
            Margin = new Padding(2, 0, 2, 0),
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(0x7F, 0x67, 0xBE),
            TabStop = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hitTest == WindowChromeHitTest.Close ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Color.FromArgb(0x95, 0x80, 0xD0);
        WindowChrome.SetHitTest(button, hitTest);
        button.Click += (s, e) => command();
        return button;
    }
}

/// <summary>A borderless splash window: rounded corners from the chrome, the logo drags it (WindowChromeHitTest.Caption).</summary>
internal sealed class SplashDemo : Form
{
    public SplashDemo()
    {
        FormBorderStyle = FormBorderStyle.None;
        Text = "Splash";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 260);
        BackColor = Color.FromArgb(0x10, 0x3A, 0x5E);
        ShowInTaskbar = false;
        WindowChrome = new WindowChrome
        {
            CaptionHeight = 0,
            UseAeroCaptionButtons = false,
            ResizeBorderThickness = Padding.Empty,
            CornerRadius = new CornerRadius(14),
        };

        PictureBox logo = new()
        {
            Image = CustomTitleBarDemo.CreateAppIcon().ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Bounds = new Rectangle(170, 40, 80, 80),
            Cursor = Cursors.SizeAll,
            AccessibleName = "Logo (drag to move)",
        };
        WindowChrome.SetHitTest(logo, WindowChromeHitTest.Caption);

        Label title = new()
        {
            Text = "WinForms-NT",
            AutoSize = false,
            Bounds = new Rectangle(0, 130, 420, 36),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.White,
            Font = new Font(Font.FontFamily, 16f, FontStyle.Bold),
        };
        Label hint = new()
        {
            Text = "Drag the logo to move the window",
            AutoSize = false,
            Bounds = new Rectangle(0, 166, 420, 24),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(0xB4, 0xD2, 0xEE),
        };
        LinkLabel close = new()
        {
            Text = "Close",
            AutoSize = true,
            Location = new Point(190, 214),
            LinkColor = Color.White,
            ActiveLinkColor = Color.White,
        };
        close.LinkClicked += (s, e) => Close();
        Controls.AddRange([logo, title, hint, close]);
    }
}
