// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ThemeBuilder;

/// <summary>
///  The images of the theme (the <c>"images"</c> map: a name and a base64 PNG), used by the parts as
///  <c>{ "image": "name", "imageMargins": [l, t, r, b] }</c> (9-slice stretching). Import, replace, rename, export and
///  remove them; the preview shows the selected image enlarged over a checkerboard.
/// </summary>
internal sealed class ImagesEditor : UserControl
{
    private readonly ThemeDocument _document;
    private readonly ListView _list;
    private readonly ImageList _thumbnails = new() { ImageSize = new Size(48, 48), ColorDepth = ColorDepth.Depth32Bit };
    private readonly PictureBox _picture;
    private readonly Label _details;
    private readonly Button _replace;
    private readonly Button _rename;
    private readonly Button _export;
    private readonly Button _remove;
    private Bitmap? _shown;
    private Font? _bold;

    internal ImagesEditor(ThemeDocument document)
    {
        _document = document;
        Label help = new()
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 58,
            Padding = new Padding(6, 6, 6, 0),
            ForeColor = SystemColors.GrayText,
            Text = "Images are stored in the theme file (base64 PNG). A part uses one with { \"image\": \"name\", \"imageMargins\": [4, 4, 4, 4] }: "
                + "the margins are kept and the middle is stretched (9-slice).",
        };

        _list = new ListView { Dock = DockStyle.Fill, View = View.Tile, TileSize = new Size(200, 56), LargeImageList = _thumbnails, MultiSelect = false, HideSelection = false };
        _list.Columns.AddRange([new ColumnHeader { Text = "Name" }, new ColumnHeader { Text = "Size" }]);
        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.ItemActivate += (_, _) => Replace();

        // The image enlarged by a whole factor, without smoothing, so that its pixels (and 9-slice margins) are seen.
        _picture = new PictureBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
        _picture.Paint += (_, e) =>
        {
            if (_shown is null)
            {
                TextRenderer.DrawText(e.Graphics, "No image", Font, _picture.ClientRectangle, SystemColors.GrayText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            Rectangle area = Rectangle.Inflate(_picture.ClientRectangle, -8, -8);
            int factor = Math.Max(1, Math.Min(area.Width / _shown.Width, area.Height / _shown.Height));
            Size size = new(_shown.Width * factor, _shown.Height * factor);
            if (size.Width > area.Width || size.Height > area.Height)
            {
                float fit = Math.Min((float)area.Width / _shown.Width, (float)area.Height / _shown.Height);
                size = new Size((int)(_shown.Width * fit), (int)(_shown.Height * fit));
            }

            Rectangle target = new(area.X + ((area.Width - size.Width) / 2), area.Y + ((area.Height - size.Height) / 2), size.Width, size.Height);
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            e.Graphics.DrawImage(_shown, target);
        };
        _picture.BackgroundImage = Checkerboard();
        _picture.BackgroundImageLayout = ImageLayout.Tile;
        _details = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 54, Padding = new Padding(0, 6, 0, 0) };

        Button import = new() { Text = "Import...", AutoSize = true };
        import.Click += (_, _) => Import();
        _replace = new Button { Text = "Replace...", AutoSize = true };
        _replace.Click += (_, _) => Replace();
        _rename = new Button { Text = "Rename...", AutoSize = true };
        _rename.Click += (_, _) => Rename();
        _export = new Button { Text = "Export...", AutoSize = true };
        _export.Click += (_, _) => Export();
        _remove = new Button { Text = "Remove", AutoSize = true };
        _remove.Click += (_, _) =>
        {
            if (Selected is { } name)
            {
                _document.Set(ThemeSection.Images, name, null);
            }
        };
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
        buttons.Controls.AddRange([import, _replace, _rename, _export, _remove]);

        Panel right = new() { Dock = DockStyle.Fill, Padding = new Padding(6) };
        right.Controls.AddRange([_picture, _details, buttons]);
        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        split.Panel1.Padding = new Padding(6, 0, 6, 0);
        split.Panel1.Controls.Add(_list);
        split.Panel2.Controls.Add(right);
        HandleCreated += (_, _) => BeginInvoke(() => split.SplitterDistance = Math.Max(100, split.Height / 2 - 40));
        Controls.Add(split);
        Controls.Add(help);
        Populate();
    }

    /// <summary>The number of images listed, for the self-test.</summary>
    internal int Count => _list.Items.Count;

    private string? Selected => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Name : null;

    internal void OnDocumentChanged(ThemeSection? section)
    {
        if (section is null or ThemeSection.Images or ThemeSection.Parts)
        {
            Populate();
        }
    }

    private void Populate()
    {
        string? selected = Selected;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (Image image in _thumbnails.Images.Cast<Image>().ToArray())
        {
            image.Dispose();
        }

        _thumbnails.Images.Clear();
        foreach (string name in _document.Keys(ThemeSection.Images))
        {
            using Bitmap? bitmap = Decode(_document.Get(ThemeSection.Images, name));
            _thumbnails.Images.Add(name, Thumbnail(bitmap));
            ListViewItem item = new(name, name) { Name = name };
            item.SubItems.Add(bitmap is null ? "not an image" : $"{bitmap.Width} x {bitmap.Height}");
            if (_document.IsOverridden(ThemeSection.Images, name))
            {
                item.Font = _bold ??= new Font(_list.Font, FontStyle.Bold);
            }

            _list.Items.Add(item);
        }

        _list.EndUpdate();
        if (selected is not null && _list.Items[selected] is { } again)
        {
            again.Selected = true;
        }
        else if (_list.Items.Count > 0)
        {
            _list.Items[0].Selected = true;
        }

        ShowSelected();
    }

    private void ShowSelected()
    {
        _shown?.Dispose();
        _shown = null;
        string? name = Selected;
        _replace.Enabled = _rename.Enabled = _export.Enabled = name is not null;
        _remove.Enabled = name is not null && _document.IsOverridden(ThemeSection.Images, name);
        _remove.Text = name is not null && _document.Base.Images.ContainsKey(name) ? "Reset to base" : "Remove";
        if (name is null)
        {
            _picture.Invalidate();
            _details.Text = _list.Items.Count == 0 ? "The theme has no images. Import a PNG to add one." : string.Empty;
            return;
        }

        string data = _document.Get(ThemeSection.Images, name) ?? string.Empty;
        _shown = Decode(data);
        _picture.Invalidate();
        string origin = _document.IsOverridden(ThemeSection.Images, name) ? "this theme" : _document.Base.Images.TryGetValue(name, out BaseValue b) ? b.Origin : "?";
        string[] users = _document.UsedBy(ThemeSection.Images, name).ToArray();
        _details.Text = $"{name}: {(_shown is null ? "not a valid image" : $"{_shown.Width} x {_shown.Height}")}, {data.Length * 3 / 4 / 1024.0:0.0} KB, from {origin}"
            + Environment.NewLine + (users.Length == 0 ? "Not used by any part." : "Used by " + string.Join(", ", users.Take(6)) + (users.Length > 6 ? "..." : "."));
    }

    private void Import()
    {
        if (PickPng() is not { } data)
        {
            return;
        }

        string suggested = Path.GetFileNameWithoutExtension(data.Path);
        if (Pickers.EditText(this, "Image name", suggested, null, "Name of the image (parts reference it)") is not { Length: > 0 } name)
        {
            return;
        }

        _document.Set(ThemeSection.Images, name.Trim(), data.Base64);
        BeginInvoke(() =>
        {
            if (_list.Items[name.Trim()] is { } item)
            {
                item.Selected = true;
                item.EnsureVisible();
            }
        });
    }

    private void Replace()
    {
        if (Selected is { } name && PickPng() is { } data)
        {
            _document.Set(ThemeSection.Images, name, data.Base64);
        }
    }

    private void Rename()
    {
        if (Selected is not { } name || Pickers.EditText(this, "Rename image", name, null, "New name (the parts are not changed)") is not { Length: > 0 } newName)
        {
            return;
        }

        newName = newName.Trim();
        string data = _document.Get(ThemeSection.Images, name)!;
        _document.Set(ThemeSection.Images, newName, data);
        if (_document.IsOverridden(ThemeSection.Images, name))
        {
            _document.Set(ThemeSection.Images, name, null);
        }
    }

    private void Export()
    {
        if (Selected is not { } name || Decode(_document.Get(ThemeSection.Images, name)) is not { } bitmap)
        {
            return;
        }

        using (bitmap)
        {
            using SaveFileDialog dialog = new() { Filter = "PNG images (*.png)|*.png", FileName = name + ".png" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                bitmap.Save(dialog.FileName, ImageFormat.Png);
            }
        }
    }

    private (string Path, string Base64)? PickPng()
    {
        using OpenFileDialog dialog = new() { Filter = "Images (*.png;*.bmp;*.jpg)|*.png;*.bmp;*.jpg;*.jpeg|All files (*.*)|*.*", Title = "Import an image" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return null;
        }

        try
        {
            // Stored as PNG whatever the file was.
            using Bitmap bitmap = new(dialog.FileName);
            using MemoryStream png = new();
            bitmap.Save(png, ImageFormat.Png);
            return (dialog.FileName, Convert.ToBase64String(png.ToArray()));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or ExternalException)
        {
            MessageBox.Show(this, $"{dialog.FileName} is not an image:\n\n{ex.Message}", "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
    }

    /// <summary>Decodes an image of the theme (base64, optionally a data URL), or <see langword="null"/>.</summary>
    internal static Bitmap? Decode(string? data)
    {
        if (string.IsNullOrEmpty(data))
        {
            return null;
        }

        try
        {
            string base64 = data.StartsWith("data:", StringComparison.Ordinal) ? data[(data.IndexOf(',') + 1)..] : data;
            using MemoryStream stream = new(Convert.FromBase64String(base64));
            using Bitmap decoded = new(stream);
            return new Bitmap(decoded);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or IOException)
        {
            return null;
        }
    }

    private static Bitmap Thumbnail(Bitmap? image)
    {
        Bitmap thumbnail = new(48, 48, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(thumbnail);
        if (image is null)
        {
            using Pen pen = new(Color.Firebrick, 2);
            g.DrawLine(pen, 12, 12, 36, 36);
            g.DrawLine(pen, 36, 12, 12, 36);
            return thumbnail;
        }

        float scale = Math.Min(1f, Math.Min(44f / image.Width, 44f / image.Height));
        Size size = new(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        g.InterpolationMode = scale < 1 ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic : System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.DrawImage(image, new Rectangle((48 - size.Width) / 2, (48 - size.Height) / 2, size.Width, size.Height));
        return thumbnail;
    }

    private static Bitmap Checkerboard()
    {
        Bitmap tile = new(16, 16);
        using Graphics g = Graphics.FromImage(tile);
        g.Clear(Color.White);
        using SolidBrush gray = new(Color.FromArgb(220, 220, 220));
        g.FillRectangle(gray, 0, 0, 8, 8);
        g.FillRectangle(gray, 8, 8, 8, 8);
        return tile;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _shown?.Dispose();
            _thumbnails.Dispose();
            _bold?.Dispose();
        }

        base.Dispose(disposing);
    }
}
