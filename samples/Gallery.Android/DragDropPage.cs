// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GalleryMobile;

/// <summary>
///  Drag and drop with other apps (shared by Gallery.Android and Gallery.iOS): a text card and a picture to drag out of
///  the page (into another app in split screen, or onto the drop zone), and a drop zone that shows what was dropped
///  (text, HTML, an image, files) from this app or another one.
/// </summary>
internal sealed class DragDropPage : Form
{
    /// <summary>The text of the text card.</summary>
    internal const string CardText = "Hello from WinForms-NT!";

    private readonly Label _zone = new();
    private readonly PictureBox _dropped = new();
    private readonly Label _status = new();
    private Point _pressed;
    private bool _down;

    public DragDropPage()
    {
        Text = "Drag and drop";
        FormBorderStyle = FormBorderStyle.None;

        Font headerFont = new(Font.FontFamily, 12f, FontStyle.Bold);
        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        Button back = new() { Text = "‹ Back", Dock = DockStyle.Left, Width = 80, FlatStyle = FlatStyle.Flat, ForeColor = Color.White };
        back.FlatAppearance.BorderSize = 0;
        back.Click += (s, e) => Close();
        Label title = new() { Text = "Drag and drop", Dock = DockStyle.Fill, ForeColor = Color.White, Font = headerFont, TextAlign = ContentAlignment.MiddleLeft };
        header.Controls.Add(title);
        header.Controls.Add(back);

        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(8) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Label hint = new() { Text = "Drag a card (hold, then move) onto the drop zone or into another app.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        table.Controls.Add(hint, 0, 0);
        table.SetColumnSpan(hint, 2);

        // A text card: plain text and HTML.
        Label text = new()
        {
            Name = "TextCard",
            Text = CardText,
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(255, 244, 206),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
        };
        StartDragOnMove(text, () =>
        {
            DataObject data = new();
            data.SetData(DataFormats.UnicodeText, CardText);
            data.SetData(DataFormats.Html, ClipboardHtml("<b>Hello</b> from <i>WinForms-NT</i>!"));
            return data;
        });
        table.Controls.Add(text, 0, 1);

        // A picture card: the image (PNG for other apps).
        Bitmap image = CreateImage();
        PictureBox picture = new() { Name = "ImageCard", Image = image, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, Margin = new Padding(6), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White };
        StartDragOnMove(picture, () => new DataObject(DataFormats.Bitmap, image));
        table.Controls.Add(picture, 1, 1);

        // The drop zone.
        Panel zonePanel = new() { Name = "DropZone", Dock = DockStyle.Fill, Margin = new Padding(6), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(235, 242, 250), AllowDrop = true };
        _zone.Dock = DockStyle.Fill;
        _zone.TextAlign = ContentAlignment.TopLeft;
        _zone.Padding = new Padding(6);
        _zone.Text = "Drop zone: drop text, an image or files here.";
        _dropped.Dock = DockStyle.Right;
        _dropped.Width = 140;
        _dropped.SizeMode = PictureBoxSizeMode.Zoom;
        zonePanel.Controls.Add(_zone);
        zonePanel.Controls.Add(_dropped);
        zonePanel.DragEnter += (s, e) =>
        {
            bool known = e.Data is { } data && (data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Bitmap) || data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Html));
            e.Effect = known ? DragDropEffects.Copy & e.AllowedEffect : DragDropEffects.None;
            zonePanel.BackColor = known ? Color.FromArgb(200, 230, 201) : Color.FromArgb(255, 205, 210);
        };
        zonePanel.DragLeave += (s, e) => zonePanel.BackColor = Color.FromArgb(235, 242, 250);
        zonePanel.DragDrop += (s, e) =>
        {
            zonePanel.BackColor = Color.FromArgb(235, 242, 250);
            ShowDropped(e.Data!);
        };
        table.Controls.Add(zonePanel, 0, 2);
        table.SetColumnSpan(zonePanel, 2);

        _status.Dock = DockStyle.Bottom;
        _status.Height = 32;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(8, 0, 0, 0);
        _status.Text = "Nothing dragged yet";

        Controls.Add(table);
        Controls.Add(header);
        Controls.Add(_status);
    }

    /// <summary>What the last drop brought (for the smoke runs).</summary>
    internal string LastDrop { get; private set; } = string.Empty;

    /// <summary>The result of the last drag started from a card (for the smoke runs).</summary>
    internal DragDropEffects? LastDragResult { get; private set; }

    /// <summary>The image of the last drop.</summary>
    internal Image? DroppedImage => _dropped.Image;

    /// <summary>
    ///  Simulates a drop of another app on the drop zone (automation; Android: through the platform's drag listener path,
    ///  with text, HTML and a content URI read through the ContentResolver).
    /// </summary>
    internal void SimulateExternalDrop()
    {
#if ANDROID
        if (Application.Platform is not System.Windows.Forms.Platform.Android.AndroidPlatform platform)
        {
            return;
        }

        // A file shared through the app's content provider stands for another app's content:// URI.
        string path = Path.Combine(Path.GetTempPath(), "dropped-picture.png");
        using (Bitmap image = CreateImage())
        {
            image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        string uri = System.Windows.Forms.Platform.Android.WinFormsFileProvider.GetUriForFile(global::Android.App.Application.Context, path).ToString()!;

        // Once the page has its final layout.
        Timer timer = new() { Interval = 1500 };
        timer.Tick += (s, e) =>
        {
            timer.Dispose();
            Control zone = Controls.Find("DropZone", searchAllChildren: true)[0];
            Point to = zone.PointToScreen(new Point(zone.Width / 2, zone.Height / 2));
            Point from = new(to.X, 0);
            System.Threading.Tasks.Task.Run(() =>
            {
                bool accepted = platform.SimulateDrop(from, to, "Dropped text from another app", "<p>Dropped <b>HTML</b></p>", [uri]);
                global::Android.Util.Log.Info("GalleryDragDrop", $"simulated drop accepted: {accepted}");
            });
        };
        timer.Start();
#endif
    }

    private void StartDragOnMove(Control card, Func<DataObject> data)
    {
        card.MouseDown += (s, e) =>
        {
            _down = e.Button == MouseButtons.Left;
            _pressed = e.Location;
        };
        card.MouseUp += (s, e) => _down = false;
        card.MouseMove += (s, e) =>
        {
            Size drag = SystemInformation.DragSize;
            if (!_down || (Math.Abs(e.X - _pressed.X) <= drag.Width && Math.Abs(e.Y - _pressed.Y) <= drag.Height))
            {
                return;
            }

            _down = false;
            _status.Text = $"Dragging {card.Name}...";
            DragDropEffects result = card.DoDragDrop(data(), DragDropEffects.Copy);
            LastDragResult = result;
            _status.Text = $"{card.Name}: DoDragDrop returned {result}";
        };
    }

    private void ShowDropped(IDataObject data)
    {
        string text = data.GetData(DataFormats.UnicodeText, autoConvert: true) as string ?? string.Empty;
        string html = data.GetData(DataFormats.Html) as string ?? string.Empty;
        string[] files = data.GetData(DataFormats.FileDrop) as string[] ?? [];
        Image? image = data.GetData(DataFormats.Bitmap, autoConvert: true) as Image;
        string summary = $"Formats: {string.Join(", ", data.GetFormats().Where(f => f is "UnicodeText" or "Bitmap" or "FileDrop" or "HTML Format" or "Rich Text Format"))}";
        if (text.Length > 0)
        {
            summary += $"\nText: {(text.Length > 120 ? text[..120] + "…" : text)}";
        }

        if (html.Length > 0)
        {
            summary += $"\nHTML: {html.Length} characters";
        }

        foreach (string file in files.Take(4))
        {
            summary += $"\nFile: {Path.GetFileName(file)} ({(File.Exists(file) ? new FileInfo(file).Length : 0)} bytes)";
        }

        if (image is not null)
        {
            summary += $"\nImage: {image.Width}×{image.Height}";
        }

        _dropped.Image = image is null ? null : new Bitmap(image);
        _zone.Text = summary;
        LastDrop = summary;
        _status.Text = "Dropped";
#if ANDROID
        global::Android.Util.Log.Info("GalleryDragDrop", summary.Replace('\n', ' '));
#else
        Console.WriteLine($"GalleryDragDrop: {summary.Replace('\n', ' ')}");
#endif
    }

    /// <summary>The HTML clipboard format (CF_HTML: a header of UTF-8 offsets) of an HTML fragment.</summary>
    private static string ClipboardHtml(string fragment)
    {
        const string Header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        string prefix = "<html><body><!--StartFragment-->";
        string suffix = "<!--EndFragment--></body></html>";
        int start = string.Format(System.Globalization.CultureInfo.InvariantCulture, Header, 0, 0, 0, 0).Length;
        int fragmentStart = start + System.Text.Encoding.UTF8.GetByteCount(prefix);
        int fragmentEnd = fragmentStart + System.Text.Encoding.UTF8.GetByteCount(fragment);
        int end = fragmentEnd + System.Text.Encoding.UTF8.GetByteCount(suffix);
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, Header, start, end, fragmentStart, fragmentEnd) + prefix + fragment + suffix;
    }

    private static Bitmap CreateImage()
    {
        Bitmap bitmap = new(160, 100);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using LinearGradientBrush brush = new(new Rectangle(0, 0, 160, 100), Color.FromArgb(0, 120, 215), Color.FromArgb(0, 178, 148), 30f);
        g.FillRectangle(brush, 0, 0, 160, 100);
        g.FillEllipse(Brushes.Gold, 104, 12, 40, 40);
        g.FillPolygon(Brushes.White, [new Point(10, 90), new Point(60, 40), new Point(100, 90)]);
        TextRenderer.DrawText(g, "WinForms-NT", new Font(FontFamily.GenericSansSerif, 10f, FontStyle.Bold), new Point(8, 8), Color.White);
        return bitmap;
    }
}
