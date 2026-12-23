// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits the images of an <see cref="ImageList"/> in the Images Collection Editor: the images with their index and
///  name, Add (image files, several at once), Remove and the order, and for the selected image a larger picture and
///  its name (the key it is found by). OK replaces the images of the list when something changed, with the images
///  as they were added where the list still has them (not its scaled copies); OK without a change and Cancel leave
///  the list untouched. WinForms-NT: written for this assembly.
/// </summary>
internal sealed class ImageCollectionEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (value is not ImageList.ImageCollection images)
        {
            return value;
        }

        // The images as they were added, where the list still has them; a copy in the list's image size elsewhere
        // (reading one makes the list give up what it has left, so the sources are taken first).
        ImageList list = images.NTOwner;
        Image?[] sources = list.NTSourceImages();
        StringCollection keys = images.Keys;
        List<ImageCollectionDialog.Entry> entries = [];
        for (int i = 0; i < sources.Length; i++)
        {
            string name = i < keys.Count ? keys[i] ?? "" : "";
            entries.Add(sources[i] is { } source
                ? new ImageCollectionDialog.Entry(source, name, owned: false)
                : new ImageCollectionDialog.Entry(images[i], name, owned: true));
        }

        using ImageCollectionDialog dialog = new(entries);
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        if (result != DialogResult.OK || !dialog.Changed)
        {
            dialog.DisposeOwned(keep: []);
            return value;
        }

        context?.OnComponentChanging();
        images.Clear();
        foreach (ImageCollectionDialog.Entry entry in dialog.Entries)
        {
            images.Add(entry.Name, entry.Image);
        }

        context?.OnComponentChanged();

        // A list that draws has its own scaled copies; one that does not yet keeps the images it was given.
        dialog.DisposeOwned(keep: list.HandleCreated ? [] : dialog.Entries);
        return value;
    }
}

/// <summary>The Images Collection Editor dialog of <see cref="ImageCollectionEditor"/>.</summary>
internal sealed class ImageCollectionDialog : Form
{
    /// <summary>An image of the dialog with its name; <see cref="Owned"/>: a copy or a loaded file, which the editor disposes unless the list takes it.</summary>
    internal sealed class Entry(Image image, string name, bool owned)
    {
        public Image Image { get; } = image;

        public string Name { get; set; } = name;

        public bool Owned { get; } = owned;

        /// <summary>The name the entry came with: a changed name is a change of the list.</summary>
        public string InitialName { get; } = name;
    }

    private const int Thumb = 32;
    private readonly List<Entry> _entries;
    private readonly Entry[] _initial;
    private readonly List<Entry> _all;
    private readonly ListBox _list;
    private readonly Picture _picture;
    private readonly TextBox _name;
    private readonly Label _info;
    private readonly Button _remove;
    private readonly Button _up;
    private readonly Button _down;
    private bool _showing;

    public ImageCollectionDialog(List<Entry> entries)
    {
        const int M = NTEditorUI.Margin;
        const int Gap = NTEditorUI.Gap;
        const int Arrow = 24;
        _entries = entries;
        _initial = [.. entries];
        _all = [.. entries];

        // The list is as wide as the buttons below it need in the language shown.
        int addWidth = NTEditorUI.ButtonWidthFor(SR.NTImageCollectionEditor_Add, 80);
        int removeWidth = NTEditorUI.ButtonWidthFor(SR.NTCollectionEditor_Remove, 80);
        int listWidth = Math.Max(250, addWidth + Gap + removeWidth);
        NTEditorUI.Dialog(this, SR.NTImageCollectionEditor_Title, new Size(330 + listWidth, 400), sizable: true);
        Size client = ClientSize;
        int bottom = client.Height - M - NTEditorUI.ButtonHeight;
        int listTop = M + NTEditorUI.LabelHeight;
        int listBottom = bottom - Gap - NTEditorUI.ButtonHeight - Gap;

        Label members = NTEditorUI.Label(SR.NTImageCollectionEditor_Images, M, M, listWidth);
        _list = new ListBox
        {
            Name = "images",
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = Thumb + 8,
            IntegralHeight = false,
            Bounds = new Rectangle(M, listTop, listWidth, listBottom - listTop),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
        };
        _list.DrawItem += DrawEntry;
        _up = NTEditorUI.GlyphButton("up", NTEditorUI.Glyph.Up, SR.NTCollectionEditor_MoveUp, new Rectangle(_list.Right + Gap, listTop, Arrow, Arrow), () => MoveSelected(-1));
        _down = NTEditorUI.GlyphButton("down", NTEditorUI.Glyph.Down, SR.NTCollectionEditor_MoveDown, new Rectangle(_list.Right + Gap, listTop + Arrow + Gap, Arrow, Arrow), () => MoveSelected(1));
        Button add = NTEditorUI.Button("add", SR.NTImageCollectionEditor_Add, new Rectangle(M, listBottom + Gap, addWidth, NTEditorUI.ButtonHeight), () => NTEditorAsync.Forget(AddFiles()));
        _remove = NTEditorUI.Button("remove", SR.NTCollectionEditor_Remove, new Rectangle(_list.Right - removeWidth, listBottom + Gap, removeWidth, NTEditorUI.ButtonHeight), RemoveSelected);
        add.Anchor = _remove.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

        int left = _up.Right + 18 + Gap;
        int width = client.Width - M - left;
        Label selected = NTEditorUI.Label(SR.NTImageCollectionEditor_Selected, left, M, width);
        int nameTop = listBottom - NTEditorUI.FieldHeight;
        int infoTop = nameTop - NTEditorUI.LabelHeight - 4;
        _picture = new Picture
        {
            Name = "picture",
            Bounds = new Rectangle(left, listTop, width, infoTop - Gap - listTop),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };
        _info = new Label
        {
            Name = "info",
            Bounds = new Rectangle(left, infoTop, width, NTEditorUI.LabelHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            ForeColor = SystemColors.GrayText,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        int nameLabelWidth = NTEditorUI.LabelWidthFor(52, SR.NTImageCollectionEditor_Name);
        Label nameLabel = NTEditorUI.FieldLabel(SR.NTImageCollectionEditor_Name, left, nameTop, nameLabelWidth);
        nameLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _name = new TextBox
        {
            Name = "name",
            Bounds = new Rectangle(left + nameLabelWidth, nameTop, width - nameLabelWidth, NTEditorUI.FieldHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };

        // Each label is followed by its field in the tab order: its access key goes there.
        Controls.AddRange([members, _list, _up, _down, add, _remove, selected, _picture, _info, nameLabel, _name]);
        NTEditorUI.OkCancel(this);

        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete)
            {
                e.Handled = true;
                RemoveSelected();
            }
        };
        _name.TextChanged += (_, _) => NameChanged();
        Refill(_entries.Count > 0 ? 0 : -1);
    }

    /// <summary>The images and their names, in order (read after OK).</summary>
    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>Whether the images, their order or a name differ from what the dialog was opened with.</summary>
    public bool Changed => !_entries.SequenceEqual(_initial) || _entries.Any(entry => entry.Name != entry.InitialName);

    /// <summary>
    ///  Disposes the images the dialog made (copies of the list's images, loaded files), those removed again too,
    ///  except the ones in <paramref name="keep"/>, which the list took.
    /// </summary>
    public void DisposeOwned(IReadOnlyList<Entry> keep)
    {
        _picture.Image = null;
        foreach (Entry entry in _all)
        {
            if (entry.Owned && !keep.Contains(entry))
            {
                entry.Image.Dispose();
            }
        }

        _all.Clear();
    }

    /// <summary>Adds an image under a name, as Add does for each file chosen; the dialog owns the image.</summary>
    internal void AddImage(Image image, string name)
    {
        Entry entry = new(image, name, owned: true);
        _all.Add(entry);
        _entries.Add(entry);
        Refill(_entries.Count - 1);
    }

    /// <summary>Add: the image files chosen in an Open dialog join the list, each under its file name.</summary>
    private async Task AddFiles()
    {
        using OpenFileDialog dialog = new()
        {
            Title = SR.NTImageCollectionEditor_AddTitle,
            Filter = $"{SR.NTImageEditor_Images} (*.png;*.bmp;*.gif;*.jpg;*.jpeg;*.ico)|*.png;*.bmp;*.gif;*.jpg;*.jpeg;*.ico|{SR.GenericFileFilter}",
            Multiselect = true,
        };
        DialogResult result = await NTEditorAsync.ShowDialog(dialog, this, nonBlocking: !Application.CanBlock).ConfigureAwait(true);

        // The dialog may have been closed while the Open dialog was up (the platform does not block).
        if (IsDisposed || result != DialogResult.OK)
        {
            return;
        }

        AddFiles(dialog.FileNames);
    }

    /// <summary>Loads the files and adds their images; a file that cannot be loaded is reported and skipped.</summary>
    internal void AddFiles(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            try
            {
                // A copy in memory: the file is not kept open.
                using MemoryStream stream = new(File.ReadAllBytes(file));
                using Image loaded = Image.FromStream(stream);
                AddImage(new Bitmap(loaded), Path.GetFileName(file));
            }
            catch (Exception ex) when (NTImageFile.IsLoadError(ex))
            {
                MessageBox.NTShowOrBegin(this, string.Format(CultureInfo.CurrentCulture, SR.NTImageEditor_CannotLoad, file, ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void RemoveSelected()
    {
        int index = _list.SelectedIndex;
        if (index >= 0)
        {
            _entries.RemoveAt(index);
            Refill(Math.Min(index, _entries.Count - 1));
        }
    }

    private void MoveSelected(int by)
    {
        int index = _list.SelectedIndex;
        int to = index + by;
        if (index >= 0 && to >= 0 && to < _entries.Count)
        {
            (_entries[index], _entries[to]) = (_entries[to], _entries[index]);
            Refill(to);
        }
    }

    private void NameChanged()
    {
        int index = _list.SelectedIndex;
        if (!_showing && index >= 0)
        {
            _entries[index].Name = _name.Text;
            _list.Invalidate();
        }
    }

    private void Refill(int select)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        for (int i = 0; i < _entries.Count; i++)
        {
            _list.Items.Add(i);
        }

        _list.EndUpdate();
        _list.SelectedIndex = select;
        ShowSelected();
    }

    private void ShowSelected()
    {
        int index = _list.SelectedIndex;
        bool any = index >= 0 && index < _entries.Count;
        _showing = true;
        try
        {
            _picture.Image = any ? _entries[index].Image : null;
            _name.Text = any ? _entries[index].Name : "";

            // The size of the image as it was added, where the list still has it.
            _info.Text = any
                ? string.Format(CultureInfo.CurrentCulture, SR.NTImageCollectionEditor_Info, index, _entries[index].Image.Width, _entries[index].Image.Height)
                : SR.NTImageCollectionEditor_Empty;
        }
        finally
        {
            _showing = false;
        }

        _name.Enabled = _remove.Enabled = any;
        _up.Enabled = index > 0;
        _down.Enabled = any && index < _entries.Count - 1;
    }

    /// <summary>A row of the list: the image fitted in a square, then its index and its name.</summary>
    private void DrawEntry(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _entries.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = (selected ? SystemColors.Highlight : _list.BackColor).GetCachedSolidBrushScope())
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        Entry entry = _entries[e.Index];
        Rectangle square = new(e.Bounds.X + 4, e.Bounds.Y + 4, Thumb, Thumb);
        e.Graphics.DrawImage(entry.Image, Fit(entry.Image.Size, square));
        Rectangle text = Rectangle.FromLTRB(square.Right + 8, e.Bounds.Top, e.Bounds.Right - 4, e.Bounds.Bottom);
        string label = entry.Name.Length > 0 ? $"{e.Index}   {entry.Name}" : e.Index.ToString(CultureInfo.CurrentCulture);
        TextRenderer.DrawText(
            e.Graphics,
            label,
            e.Font ?? _list.Font,
            text,
            selected ? SystemColors.HighlightText : _list.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    /// <summary>
    ///  The picture of the selected image: enlarged by a whole factor (up to 8) with its pixels kept sharp, so that a
    ///  16 x 16 icon can be judged; an image larger than the space is fitted into it.
    /// </summary>
    private sealed class Picture : Control
    {
        private Image? _image;

        public Picture()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = SystemColors.Window;
        }

        public Image? Image
        {
            get => _image;
            set
            {
                _image = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle inner = Rectangle.Inflate(ClientRectangle, -8, -8);
            if (_image is { Width: > 0, Height: > 0 } image && inner.Width > 0 && inner.Height > 0)
            {
                int factor = Math.Min(8, Math.Min(inner.Width / image.Width, inner.Height / image.Height));
                if (factor >= 1)
                {
                    Size size = new(image.Width * factor, image.Height * factor);
                    g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.Half;
                    g.DrawImage(image, new Rectangle(inner.X + (inner.Width - size.Width) / 2, inner.Y + (inner.Height - size.Height) / 2, size.Width, size.Height));
                }
                else
                {
                    g.DrawImage(image, Fit(image.Size, inner));
                }
            }

            using Pen frame = new(SystemColors.ControlDark);
            g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>The largest rectangle of the proportions of <paramref name="size"/> centered in <paramref name="bounds"/>, never enlarged.</summary>
    internal static Rectangle Fit(Size size, Rectangle bounds)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return bounds;
        }

        float scale = Math.Min(1f, Math.Min((float)bounds.Width / size.Width, (float)bounds.Height / size.Height));
        int width = Math.Max(1, (int)(size.Width * scale));
        int height = Math.Max(1, (int)(size.Height * scale));
        return new Rectangle(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
    }
}
