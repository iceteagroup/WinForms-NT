// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Windows.Forms;

namespace GalleryMobile;

/// <summary>A small gallery for a phone or a tablet (shared by Gallery.Android and Gallery.iOS): tiles (tap, long-press menu), text input, a list, a grid and dialogs.</summary>
internal sealed class MainForm : Form
{
    private readonly Label _status = new();
    private int _clicks;

    public MainForm()
    {
        Text = "WinForms-NT Gallery";
        FormBorderStyle = FormBorderStyle.None;

        Font headerFont = new(Font.FontFamily, 13f, FontStyle.Bold);
        Panel header = new() { Dock = DockStyle.Top, Height = 64, BackColor = Color.FromArgb(0, 120, 215) };
        header.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, $"WinForms-NT on {System.Windows.Forms.Application.Platform.Name}\nWindows Forms, drawn in managed code", headerFont, header.ClientRectangle, Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.LeftAndRightPadding);

        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, Padding = new Padding(10), AutoScroll = true };

        // Text input: the soft keyboard opens when a text box gets the focus.
        Label nameLabel = new() { Text = "Your name:", AutoSize = true, Margin = new Padding(6, 12, 6, 0) };
        TextBox name = new() { Width = 230, Margin = new Padding(6), PlaceholderText = "Tap to type" };
        Button hello = new() { Text = "Say hello", AutoSize = true, Margin = new Padding(6) };
        hello.Click += (s, e) => MessageBox.Show(this, $"Hello, {(name.TextLength > 0 ? name.Text : "world")}!", "Greeting", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        AcceptButton = hello;

        ComboBox city = new() { Width = 230, Margin = new Padding(6) };
        city.Items.AddRange(["Seattle", "London", "Paris", "Tokyo", "Sydney", "São Paulo", "Nairobi", "Toronto"]);
        city.SelectedIndex = 0;
        NumericUpDown quantity = new() { Width = 100, Margin = new Padding(6), Maximum = 1000, Value = 3 };

        LinkLabel link = new() { Text = "Open github.com/dotnet/winforms", AutoSize = true, Margin = new Padding(6, 10, 6, 6) };
        link.LinkClicked += (s, e) => Help.ShowHelp(this, "https://github.com/dotnet/winforms");

        ContextMenuStrip tileMenu = new();
        tileMenu.Items.Add("Copy name", null, (s, e) => { Clipboard.SetText(tileMenu.SourceControl?.Tag as string ?? ""); _status.Text = "Copied to the clipboard"; });
        tileMenu.Items.Add("Paste into the text box", null, (s, e) => name.Text = Clipboard.GetText());
        tileMenu.Items.Add(new ToolStripSeparator());
        tileMenu.Items.Add("Properties...", null, (s, e) => MessageBox.Show(this, $"{tileMenu.SourceControl?.Tag}", "Properties"));

        // The native features of the device (also opened by the deep link winformsnt://gallery/device).
        Button device = new() { Text = "Device features ›", AutoSize = true, Margin = new Padding(6), BackColor = Color.FromArgb(0, 120, 215), ForeColor = Color.White };
        device.Click += (s, e) => ShowDevicePage();

        // A WebBrowser: the system web view of the phone (also opened by winformsnt://gallery/web).
        Button web = new() { Text = "Web page ›", AutoSize = true, Margin = new Padding(6), BackColor = Color.FromArgb(0, 99, 177), ForeColor = Color.White };
        web.Click += (s, e) => ShowWebPage();
        System.Windows.Forms.Devices.Device.AppLinks.LinkReceived += (s, e) => OnLink(e.Uri);
        Load += (s, e) =>
        {
            // Launched with a link: once the main form is shown.
            if (System.Windows.Forms.Devices.Device.AppLinks.LaunchUri is { } launch)
            {
                BeginInvoke(() => OnLink(launch));
            }
        };

        // Drag and drop with other apps (split screen, tablets).
        Button dragDrop = new() { Text = "Drag and drop ›", AutoSize = true, Margin = new Padding(6) };
        dragDrop.Click += (s, e) => new DragDropPage().Show(this);

        // Audio and video with the system's decoders (also opened by winformsnt://gallery/media).
        Button media = new() { Text = "Media ›", AutoSize = true, Margin = new Padding(6) };
        media.Click += (s, e) => ShowMediaPage();

        // CSS-style animations (also opened by winformsnt://gallery/animations).
        Button animations = new() { Text = "Animations ›", AutoSize = true, Margin = new Padding(6) };
        animations.Click += (s, e) => new AnimationsPage(mobile: true).Show(this);

        flow.Controls.AddRange([device, web, dragDrop, media, animations, nameLabel, name, hello, city, quantity, link]);
        flow.SetFlowBreak(animations, true);
        flow.SetFlowBreak(name, true);
        flow.SetFlowBreak(hello, true);
        flow.SetFlowBreak(city, true);
        flow.SetFlowBreak(quantity, true);
        flow.SetFlowBreak(link, true);

        Font tileFont = new(Font.FontFamily, 10f, FontStyle.Regular);
        for (int i = 0; i < 12; i++)
        {
            Color color = Color.FromArgb(255, 40 + i * 17, 160 - i * 9, 90 + i * 12);
            Panel tile = new() { Size = new Size(170, 92), BackColor = color, BorderStyle = i % 3 == 0 ? BorderStyle.FixedSingle : i % 3 == 1 ? BorderStyle.Fixed3D : BorderStyle.None, Margin = new Padding(6), ContextMenuStrip = tileMenu, Tag = $"Panel {i + 1}" };
            int index = i;
            tile.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, $"Panel {index + 1}\n{tile.BorderStyle}\nlong-press for a menu", tileFont, tile.ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            tile.Click += (s, e) => _status.Text = $"Tapped panel {index + 1} ({++_clicks} taps)";
            tile.MouseDown += (s, e) => tile.BackColor = ControlPaint.Light(color);
            tile.MouseUp += (s, e) => tile.BackColor = color;
            tile.MouseLeave += (s, e) => tile.BackColor = color;
            flow.Controls.Add(tile);
        }

        TextBox notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Size = new Size(360, 120), Margin = new Padding(6), Text = string.Join(Environment.NewLine, Array.ConvertAll(new int[30], _ => "")).Insert(0, "Notes (multiline): drag to scroll.") };
        flow.Controls.Add(notes);

        // A grid: its cells are read by row and column (accessibility).
        DataGridView people = new() { Name = "peopleGrid", Size = new Size(360, 130), Margin = new Padding(6), AllowUserToAddRows = false, RowHeadersVisible = false };
        people.Columns.Add("name", "Name");
        people.Columns.Add("city", "City");
        people.Rows.Add("Ada", "London");
        people.Rows.Add("Grace", "New York");
        people.Rows.Add("Alan", "Wilmslow");
        flow.Controls.Add(people);

        _status.Dock = DockStyle.Bottom;
        _status.Height = 40;
        _status.Font = new Font(Font.FontFamily, 11f, FontStyle.Regular);
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(8, 0, 0, 0);
        _status.Text = "Ready: tap a panel, long-press for its menu";

        Controls.Add(flow);
        Controls.Add(header);
        Controls.Add(_status);
    }

    private DevicePage? _devicePage;

    private void ShowDevicePage()
    {
        if (_devicePage is { IsDisposed: false })
        {
            _devicePage.Activate();
            return;
        }

        _devicePage = new DevicePage();
        _devicePage.Show(this);
    }

    private WebPage? _webPage;

    internal WebPage ShowWebPage()
    {
        if (_webPage is { IsDisposed: false })
        {
            _webPage.Activate();
            return _webPage;
        }

        _webPage = new WebPage();
        _webPage.Show(this);
        return _webPage;
    }

    private MediaPage? _mediaPage;

    internal MediaPage ShowMediaPage()
    {
        if (_mediaPage is { IsDisposed: false })
        {
            _mediaPage.Activate();
            return _mediaPage;
        }

        _mediaPage = new MediaPage();
        _mediaPage.Show(this);
        return _mediaPage;
    }

    private void OnLink(Uri uri)
    {
        _status.Text = $"Link: {uri}";
        if (uri.Host == "gallery" && uri.AbsolutePath.StartsWith("/device", StringComparison.Ordinal))
        {
            ShowDevicePage();
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath.StartsWith("/dragdrop", StringComparison.Ordinal))
        {
            // winformsnt://gallery/dragdrop?simulate=1 also simulates a drop of another app (automation).
            DragDropPage page = new();
            page.Show(this);
            if (uri.Query.Contains("simulate", StringComparison.Ordinal))
            {
                page.SimulateExternalDrop();
            }
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath == "/media-test")
        {
            // The self-test of the media page (logged as MEDIATEST PASSED/FAILED).
            _ = ShowMediaPage().RunSelfTestAsync(Delay);
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath.StartsWith("/media", StringComparison.Ordinal))
        {
            ShowMediaPage();
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath.StartsWith("/animations", StringComparison.Ordinal))
        {
            new AnimationsPage(mobile: true).Show(this);
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath == "/web-test")
        {
            // The self-test of the web view (logged as WEBTEST PASSED/FAILED).
            _ = ShowWebPage().RunSelfTestAsync(Delay);
        }
        else if (uri.Host == "gallery" && uri.AbsolutePath.StartsWith("/web", StringComparison.Ordinal))
        {
            ShowWebPage();
        }
    }

    /// <summary>Waits while the message loop runs (a WinForms timer).</summary>
    internal static System.Threading.Tasks.Task Delay(int milliseconds)
    {
        System.Threading.Tasks.TaskCompletionSource completion = new();
        Timer timer = new() { Interval = Math.Max(1, milliseconds) };
        timer.Tick += (s, e) =>
        {
            timer.Dispose();
            completion.TrySetResult();
        };
        timer.Start();
        return completion.Task;
    }
}
