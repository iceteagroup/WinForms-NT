// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.VisualStyles;

namespace Gallery;

/// <summary>A form exercising the controls ported so far.</summary>
internal sealed class MainForm : Form
{
    private readonly Panel _status = new();
    private readonly System.Drawing.Printing.PrintDocument _document = new();
    private int _clicks;

    public MainForm()
    {
        Text = $"WinForms-NT Gallery — {Application.Platform.Name}";
        ClientSize = new Size(960, 480);
        StartPosition = FormStartPosition.CenterScreen;

        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 120, 215) };
        header.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, "WinForms-NT: Windows Forms on Linux, macOS and Windows", new Font("Arial", 12f, FontStyle.Bold), header.ClientRectangle, Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.LeftAndRightPadding);

        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, Padding = new Padding(12), AutoScroll = true };

        // A context menu with a submenu on the tiles (popup placement, HiDPI checks) and a custom (.cur) cursor on the last tile.
        ContextMenuStrip tileMenu = new();
        ToolStripMenuItem border = new("Border style");
        foreach (BorderStyle style in Enum.GetValues<BorderStyle>())
        {
            border.DropDownItems.Add(style.ToString(), null, (s, e) =>
            {
                if (tileMenu.SourceControl is Panel source)
                {
                    source.BorderStyle = style;
                    source.Invalidate();
                }
            });
        }

        tileMenu.Items.Add("Click", null, (s, e) => _status.Text = $"Menu clicked on {tileMenu.SourceControl?.Tag}");
        tileMenu.Items.Add(new ToolStripSeparator());
        tileMenu.Items.Add(border);
        for (int i = 0; i < 12; i++)
        {
            Color color = Color.FromArgb(255, 40 + i * 17, 160 - i * 9, 90 + i * 12);
            Panel tile = new() { Size = new Size(140, 90), BackColor = color, BorderStyle = i % 3 == 0 ? BorderStyle.FixedSingle : i % 3 == 1 ? BorderStyle.Fixed3D : BorderStyle.None, Margin = new Padding(6) };
            int index = i;
            tile.Tag = $"panel {i + 1}";
            tile.ContextMenuStrip = tileMenu;
            if (i == 11)
            {
                tile.Cursor = Cursors.NoMove2D;
            }

            tile.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, $"Panel {index + 1}\n{tile.BorderStyle}", tile.Font, tile.ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            tile.Click += (s, e) => _status.Text = $"Clicked panel {index + 1} ({++_clicks} clicks)";
            tile.MouseEnter += (s, e) => tile.BackColor = ControlPaint.Light(color);
            tile.MouseLeave += (s, e) => tile.BackColor = color;
            flow.Controls.Add(tile);
        }

        // Theme switcher: one button per built-in theme (F2 cycles through them).
        FlowLayoutPanel themes = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 5, 8, 5) };
        foreach (string theme in Application.BuiltInThemes)
        {
            Panel button = new() { Size = new Size(98, 25), Margin = new Padding(3, 2, 3, 2), Tag = theme };
            bool hot = false, pressed = false;
            button.Paint += (s, e) =>
            {
                PushButtonState state = pressed ? PushButtonState.Pressed
                    : hot ? PushButtonState.Hot
                    : Application.ThemeName == theme ? PushButtonState.Default
                    : PushButtonState.Normal;
                ButtonRenderer.DrawButton(e.Graphics, button.ClientRectangle, theme, button.Font, focused: false, state);
            };
            button.MouseEnter += (s, e) => { hot = true; button.Invalidate(); };
            button.MouseLeave += (s, e) => { hot = pressed = false; button.Invalidate(); };
            button.MouseDown += (s, e) => { pressed = true; button.Invalidate(); };
            button.MouseUp += (s, e) => { pressed = false; button.Invalidate(); };
            button.Click += (s, e) => Application.SetTheme(theme);
            themes.Controls.Add(button);
        }

        KeyPreview = true;
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.F2)
            {
                int next = (Application.BuiltInThemes.ToList().IndexOf(Application.ThemeName) + 1) % Application.BuiltInThemes.Count;
                Application.SetTheme(Application.BuiltInThemes[next]);
            }
        };

        Application.ThemeChanged += (s, e) => _status.Text = $"Theme: {Application.ThemeName}";

        TextBox text = new() { Text = "A text box — type here", Width = 300, Margin = new Padding(6) };
        _status.Dock = DockStyle.Bottom;
        _status.Height = 24;
        _status.Text = "Ready";
        _status.TextChanged += (s, e) => _status.Invalidate();
        _status.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, _status.Text, _status.Font, _status.ClientRectangle, _status.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);

        flow.Controls.Add(text);
        flow.Controls.Add(new NumericUpDown { Width = 80, Margin = new Padding(6), Value = 7 });
        flow.Controls.Add(new HScrollBar { Width = 250, Margin = new Padding(6), Maximum = 100, Value = 40 });

        // Printing: the form printed with DrawToBitmap (System.Drawing.Printing of System.Drawing.Managed; "Print to PDF" works everywhere).
        Button preview = new() { Text = "Print preview...", AutoSize = true, Margin = new Padding(6) };
        preview.Click += (s, e) => ShowPrintPreview();
        Button pageSetup = new() { Text = "Page setup...", AutoSize = true, Margin = new Padding(6) };
        pageSetup.Click += async (s, e) =>
        {
            using PageSetupDialog dialog = new() { Document = _document };
            await dialog.ShowDialogAsync(this);
        };
        Button print = new() { Text = "Print...", AutoSize = true, Margin = new Padding(6) };
        print.Click += async (s, e) =>
        {
            using PrintDialog dialog = new() { Document = _document, UseEXDialog = true };
            if (await dialog.ShowDialogAsync(this) == DialogResult.OK)
            {
                _document.Print();
                _status.Text = $"Printed on {_document.PrinterSettings.PrinterName}";
            }
        };
        // The rich text box with its formatting toolbar.
        Button richText = new() { Text = "Rich text editor...", AutoSize = true, Margin = new Padding(6) };
        richText.Click += (s, e) => ShowRichTextDemo();
        flow.Controls.Add(richText);

        // MDI with the children as windows or tabs (Form.MdiDisplayMode).
        Button mdi = new() { Text = "MDI (windows or tabs)...", AutoSize = true, Margin = new Padding(6) };
        mdi.Click += (s, e) => ShowMdiDemo();
        flow.Controls.Add(mdi);

        // A custom title bar (WindowChrome, docs/WINDOWCHROME.md).
        Button titleBar = new() { Text = "Custom title bar...", AutoSize = true, Margin = new Padding(6) };
        titleBar.Click += (s, e) => ShowCustomTitleBarDemo();
        flow.Controls.Add(titleBar);

        // Audio and video (MediaPlayer, MediaPlayerView).
        Button media = new() { Text = "Media player...", AutoSize = true, Margin = new Padding(6) };
        media.Click += (s, e) => ShowMediaDemo();
        flow.Controls.Add(media);

        // CSS-style animations (docs/ANIMATIONS.md).
        Button animations = new() { Text = "Animations...", AutoSize = true, Margin = new Padding(6) };
        animations.Click += (s, e) => ShowAnimationsDemo();
        flow.Controls.Add(animations);
        flow.Controls.Add(preview);
        flow.Controls.Add(pageSetup);
        flow.Controls.Add(print);
        _document.DocumentName = "WinForms-NT Gallery";
        _document.PrintPage += PrintForm;

        // A menu bar (the smoke test opens the File menu).
        MenuStrip menu = new();
        FileMenu = new ToolStripMenuItem("&File");
        FileMenu.DropDownItems.Add("&Rich text editor...", null, (s, e) => ShowRichTextDemo());
        FileMenu.DropDownItems.Add("&MDI (windows or tabs)...", null, (s, e) => ShowMdiDemo());
        FileMenu.DropDownItems.Add("Custom &title bar...", null, (s, e) => ShowCustomTitleBarDemo());
        FileMenu.DropDownItems.Add("M&edia player...", null, (s, e) => ShowMediaDemo());
        FileMenu.DropDownItems.Add("&Animations...", null, (s, e) => ShowAnimationsDemo());
        FileMenu.DropDownItems.Add("Print pre&view...", null, (s, e) => ShowPrintPreview());
        FileMenu.DropDownItems.Add(new ToolStripSeparator());
        FileMenu.DropDownItems.Add("E&xit", null, (s, e) => Close());
        ToolStripMenuItem themeMenu = new("&Theme");
        foreach (string theme in Application.BuiltInThemes)
        {
            themeMenu.DropDownItems.Add(theme, null, (s, e) => Application.SetTheme(theme));
        }

        ToolStripMenuItem help = new("&Help");
        help.DropDownItems.Add("&About", null, async (s, e) => await MessageBox.ShowAsync(this, $"WinForms-NT Gallery\nPlatform: {Application.Platform.Name}", "About"));
        menu.Items.AddRange([FileMenu, themeMenu, help]);
        MainMenuStrip = menu;

        Controls.Add(flow);
        Controls.Add(themes);
        Controls.Add(header);
        Controls.Add(_status);
        Controls.Add(menu);
    }

    /// <summary>The File menu (opened by the smoke test).</summary>
    internal ToolStripMenuItem FileMenu { get; }

    /// <summary>Shows the RichTextBox demo.</summary>
    internal void ShowRichTextDemo()
    {
        RichTextDemo demo = new();
        demo.Show(this);
    }

    /// <summary>Shows the MDI demo (children as windows or tabs).</summary>
    internal void ShowMdiDemo(bool tabs = false)
    {
        MdiDemo demo = new();
        if (tabs)
        {
            demo.MdiDisplayMode = MdiDisplayMode.Tabs;
        }

        demo.Show(this);
    }

    /// <summary>Shows the custom title bar demo (WindowChrome), or its "buttons" or "splash" variant.</summary>
    internal Form ShowCustomTitleBarDemo(string variant = "")
    {
        Form demo = variant switch
        {
            "buttons" => new CustomCaptionButtonsDemo(),
            "splash" => new SplashDemo(),
            _ => new CustomTitleBarDemo(),
        };
        demo.Show(this);
        return demo;
    }

    /// <summary>Shows the media demo (video and audio).</summary>
    internal MediaDemo ShowMediaDemo()
    {
        MediaDemo demo = new();
        demo.Show(this);
        return demo;
    }

    /// <summary>Shows the animations demo (the page shared with the mobile galleries).</summary>
    internal GalleryMobile.AnimationsPage ShowAnimationsDemo()
    {
        GalleryMobile.AnimationsPage demo = new(mobile: false);
        demo.Show(this);
        return demo;
    }

    /// <summary>Shows the print preview of the form.</summary>
    internal async void ShowPrintPreview()
    {
        using PrintPreviewDialog dialog = new() { Document = _document, ClientSize = new Size(800, 600), UseAntiAlias = true };
        await dialog.ShowDialogAsync(this);
    }

    /// <summary>Prints a title and the image of the form, scaled to fit the margins (1/100 inch units).</summary>
    private void PrintForm(object? sender, System.Drawing.Printing.PrintPageEventArgs e)
    {
        Graphics g = e.Graphics!;
        Rectangle bounds = e.MarginBounds;
        using Font title = new("Arial", 18, FontStyle.Bold);
        using Font small = new("Arial", 9);
        g.DrawString(Text, title, Brushes.Black, bounds.Left, bounds.Top);
        g.DrawString($"Printed {DateTime.Now:g} on {e.PageSettings.PrinterSettings.PrinterName}", small, Brushes.Gray, bounds.Left, bounds.Top + 36);

        using Bitmap image = new(Width, Height);
        DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
        RectangleF area = new(bounds.Left, bounds.Top + 70, bounds.Width, bounds.Height - 70);
        float scale = Math.Min(area.Width / (Width * 100f / 96), area.Height / (Height * 100f / 96));
        scale = Math.Min(scale, 1f);
        SizeF size = new(Width * 100f / 96 * scale, Height * 100f / 96 * scale);
        g.DrawImage(image, area.Left, area.Top, size.Width, size.Height);
        g.DrawRectangle(Pens.Gray, area.Left, area.Top, size.Width, size.Height);
        e.HasMorePages = false;
    }
}
