// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

/// <summary>
///  The managed ChooseColor dialog: basic and custom colors on the left; when opened ("Define Custom Colors"), the
///  hue/saturation spectrum, the luminance bar, the preview and the HSL/RGB boxes on the right.
/// </summary>
internal sealed class NTColorDialogForm : Form
{
    /// <summary>The 48 basic colors of ChooseColor (COLORREF values, 6 rows of 8).</summary>
    private static readonly int[] s_basicColors =
    [
        0x8080FF, 0x80FFFF, 0x80FF80, 0x80FF00, 0xFFFF80, 0xFF8000, 0xC080FF, 0xFF80FF,
        0x0000FF, 0x00FFFF, 0x00FF80, 0x40FF00, 0xFFFF00, 0xC08000, 0xC08080, 0xFF00FF,
        0x404080, 0x4080FF, 0x00FF00, 0x808000, 0x804000, 0xFF8080, 0x400080, 0x8000FF,
        0x000080, 0x0080FF, 0x008000, 0x408000, 0xFF0000, 0xA00000, 0x800080, 0xFF0080,
        0x000040, 0x004080, 0x004000, 0x404000, 0x800000, 0x400000, 0x400040, 0x800040,
        0x000000, 0x008080, 0x408080, 0x808080, 0x808040, 0xC0C0C0, 0x400040, 0xFFFFFF,
    ];

    internal const int HlsMax = 240;

    private readonly ColorDialog _dialog;
    private readonly int[] _custom;
    private readonly bool _allowFullOpen;
    private readonly NTSwatchGrid _basic;
    private readonly NTSwatchGrid _customGrid;
    private readonly Button _define = new() { Text = SR.NTColorDialog_DefineCustomColors };
    private readonly Button _ok = new() { Text = SR.NTDialog_OK };
    private readonly Button _cancel = new() { Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
    private readonly Button? _help;
    private readonly Panel _right = new();
    private readonly NTSpectrum _spectrum;
    private readonly NTLuminanceBar _luminance;
    private readonly Panel _preview = new() { BorderStyle = NTDialogs.IsFlat ? BorderStyle.None : BorderStyle.FixedSingle };
    private readonly NumericUpDown _hue = new() { Maximum = HlsMax - 1 };
    private readonly NumericUpDown _sat = new() { Maximum = HlsMax };
    private readonly NumericUpDown _lum = new() { Maximum = HlsMax };
    private readonly NumericUpDown _red = new() { Maximum = 255 };
    private readonly NumericUpDown _green = new() { Maximum = 255 };
    private readonly NumericUpDown _blue = new() { Maximum = 255 };
    private readonly Button _add = new() { Text = SR.NTColorDialog_AddToCustomColors };
    private Color _color;
    private int _h;
    private int _s;
    private int _l;
    private bool _updating;
    private bool _fullOpen;
    private bool _compact;

    internal NTColorDialogForm(ColorDialog dialog, Color color, int[] customColors, bool fullOpen, bool allowFullOpen, bool showHelp)
    {
        _dialog = dialog;
        _custom = (int[])customColors.Clone();
        _allowFullOpen = allowFullOpen;
        _color = Color.FromArgb(color.R, color.G, color.B);

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = SR.NTColorDialog_Title;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;

        Label basicLabel = new() { Text = SR.NTColorDialog_BasicColors, AutoSize = true, Location = new Point(L(8), L(8)) };
        _basic = new NTSwatchGrid([.. s_basicColors.Select(FromColorRef)], 8) { Location = new Point(L(5), L(24)) };
        Label customLabel = new() { Text = SR.NTColorDialog_CustomColors, AutoSize = true, Location = new Point(L(8), L(170)) };
        _customGrid = new NTSwatchGrid([.. _custom.Select(FromColorRef)], 8) { Location = new Point(L(5), L(186)) };
        _basic.SelectedChanged += (s, e) => OnSwatchChosen(_basic);
        _customGrid.SelectedChanged += (s, e) => OnSwatchChosen(_customGrid);
        _define.SetBounds(L(8), L(240), L(216), L(23));
        _define.Enabled = allowFullOpen;
        _define.Click += (s, e) => OpenFull();
        // The buttons are wide enough for their (translated) texts.
        int buttonWidth = Math.Max(L(70), Math.Max(TextWidth(_ok.Text), TextWidth(_cancel.Text)) + L(16));
        _ok.SetBounds(L(8), L(274), buttonWidth, L(23));
        _cancel.SetBounds(_ok.Right + L(4), L(274), buttonWidth, L(23));
        _ok.Click += (s, e) => DialogResult = DialogResult.OK;
        Controls.AddRange(basicLabel, _basic, customLabel, _customGrid, _define, _ok, _cancel);
        if (showHelp)
        {
            _help = new Button { Text = SR.NTDialog_Help };
            _help.SetBounds(_cancel.Right + L(4), L(274), Math.Max(L(68), TextWidth(_help.Text) + L(16)), L(23));
            _help.Click += (s, e) => _dialog.NTRaiseHelpRequest();
            Controls.Add(_help);
        }

        // The custom color part.
        _right.SetBounds(L(232), 0, L(244), L(306));
        _spectrum = new NTSpectrum { Bounds = new Rectangle(L(4), L(8), L(176), L(190)) };
        _luminance = new NTLuminanceBar { Bounds = new Rectangle(L(186), L(8), L(30), L(190)) };
        _spectrum.ValueChanged += (s, e) => SetHls(_spectrum.Hue, _spectrum.Saturation, _l == 0 || _l == HlsMax ? HlsMax / 2 : _l);
        _luminance.ValueChanged += (s, e) => SetHls(_h, _s, _luminance.Luminance);
        _preview.SetBounds(L(4), L(206), L(64), L(42));
        _preview.Paint += (s, e) =>
        {
            if (NTDialogs.IsFlat)
            {
                NTDialogs.DrawSwatch(e.Graphics, _preview.ClientRectangle, _color, L(4));
            }
            else
            {
                e.Graphics.Clear(_color);
            }
        };
        Label solid = new() { Text = SR.NTColorDialog_ColorSolid, AutoSize = true, Location = new Point(L(4), L(252)) };
        _right.Controls.AddRange(_spectrum, _luminance, _preview, solid);
        // The label columns are as wide as their longest (translated) label.
        int hslWidth = Math.Max(L(32), new[] { SR.NTColorDialog_Hue, SR.NTColorDialog_Sat, SR.NTColorDialog_Lum }.Max(TextWidth) + L(2));
        int rgbX = Math.Max(L(150), L(72) + hslWidth + L(42) + L(4));
        int rgbWidth = Math.Max(L(42), new[] { SR.NTColorDialog_Red, SR.NTColorDialog_Green, SR.NTColorDialog_Blue }.Max(TextWidth) + L(2));
        AddField(SR.NTColorDialog_Hue, _hue, L(72), L(206), hslWidth);
        AddField(SR.NTColorDialog_Sat, _sat, L(72), L(228), hslWidth);
        AddField(SR.NTColorDialog_Lum, _lum, L(72), L(250), hslWidth);
        AddField(SR.NTColorDialog_Red, _red, rgbX, L(206), rgbWidth);
        AddField(SR.NTColorDialog_Green, _green, rgbX, L(228), rgbWidth);
        AddField(SR.NTColorDialog_Blue, _blue, rgbX, L(250), rgbWidth);
        foreach (NumericUpDown box in new[] { _hue, _sat, _lum })
        {
            box.ValueChanged += (s, e) =>
            {
                if (!_updating)
                {
                    SetHls((int)_hue.Value, (int)_sat.Value, (int)_lum.Value);
                }
            };
        }

        foreach (NumericUpDown box in new[] { _red, _green, _blue })
        {
            box.ValueChanged += (s, e) =>
            {
                if (!_updating)
                {
                    SetColor(Color.FromArgb((int)_red.Value, (int)_green.Value, (int)_blue.Value));
                }
            };
        }

        _add.SetBounds(L(4), L(274), L(232), L(23));
        _add.Click += (s, e) => AddToCustomColors();
        _right.Controls.Add(_add);
        _right.Visible = false;
        Controls.Add(_right);

        AcceptButton = _ok;
        CancelButton = _cancel;
        ResumeLayout(false);

        SetColor(_color);

        // The initial swatch: the color among the basic colors, else among the custom colors.
        int basicIndex = Array.FindIndex(_basic.Colors, c => c.ToArgb() == _color.ToArgb());
        if (basicIndex >= 0)
        {
            _basic.SetSelected(basicIndex, raise: false);
            ActiveControl = _basic;
        }
        else
        {
            _basic.SetSelected(0, raise: false, show: false);
            int customIndex = Array.FindIndex(_customGrid.Colors, c => c.ToArgb() == _color.ToArgb());
            _customGrid.SetSelected(Math.Max(0, customIndex), raise: false, show: customIndex >= 0);
            ActiveControl = customIndex >= 0 ? _customGrid : _basic;
        }

        _fullOpen = fullOpen;
        PerformDialogLayout();
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    // Test accessors.
    internal Color NTSelectedColor => _color;

    internal int[] NTCustomColors => _custom;

    internal bool NTFullOpen => _fullOpen;

    internal NTSwatchGrid NTBasicColors => _basic;

    internal NTSwatchGrid NTCustomGrid => _customGrid;

    internal Button NTDefineButton => _define;

    internal Button NTAddButton => _add;

    internal NumericUpDown NTRed => _red;

    internal NumericUpDown NTGreen => _green;

    internal NumericUpDown NTBlue => _blue;

    internal NumericUpDown NTHue => _hue;

    internal NTSpectrum NTSpectrumControl => _spectrum;

    /// <summary>The width of a label or button text (without its mnemonic ampersand) in the dialog's font.</summary>
    private int TextWidth(string text) => TextRenderer.MeasureText(text.Replace("&", string.Empty, StringComparison.Ordinal), Font).Width;

    private void AddField(string text, NumericUpDown box, int x, int y, int labelWidth)
    {
        Label label = new() { Text = text, AutoSize = true, Location = new Point(x, y + L(3)) };
        box.SetBounds(x + labelWidth, y, L(42), L(21));
        _right.Controls.Add(label);
        _right.Controls.Add(box);
    }

    internal static Color FromColorRef(int value) => Color.FromArgb(value & 0xFF, (value >> 8) & 0xFF, (value >> 16) & 0xFF);

    internal static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    private void OnSwatchChosen(NTSwatchGrid grid)
    {
        if (grid.SelectedIndex >= 0)
        {
            (grid == _basic ? _customGrid : _basic).HideSelection();
            SetColor(grid.Colors[grid.SelectedIndex]);
        }
    }

    private void OpenFull()
    {
        if (!_allowFullOpen || _fullOpen)
        {
            return;
        }

        _fullOpen = true;
        PerformDialogLayout();
        _spectrum.Focus();
    }

    private void AddToCustomColors()
    {
        int index = Math.Max(0, _customGrid.SelectedIndex);
        _custom[index] = ToColorRef(_color);
        _customGrid.Colors[index] = _color;
        _customGrid.SetSelected((index + 1) % _custom.Length, raise: false);
        _customGrid.Invalidate();
    }

    private void SetColor(Color color)
    {
        _color = Color.FromArgb(color.R, color.G, color.B);
        (_h, _s, _l) = RgbToHls(_color);
        UpdateParts();
    }

    private void SetHls(int h, int s, int l)
    {
        _h = Math.Clamp(h, 0, HlsMax - 1);
        _s = Math.Clamp(s, 0, HlsMax);
        _l = Math.Clamp(l, 0, HlsMax);
        _color = HlsToRgb(_h, _s, _l);
        UpdateParts();
    }

    private void UpdateParts()
    {
        _updating = true;
        try
        {
            _hue.Value = _h;
            _sat.Value = _s;
            _lum.Value = _l;
            _red.Value = _color.R;
            _green.Value = _color.G;
            _blue.Value = _color.B;
            _spectrum.SetValue(_h, _s);
            _luminance.SetValue(_h, _s, _l);
            _preview.Invalidate();
        }
        finally
        {
            _updating = false;
        }
    }

    private void PerformDialogLayout()
    {
        Rectangle workingArea = NTDialogs.GetWorkingArea(_dialog.NTOwnerControl);
        _compact = NTDialogs.IsCompact(workingArea);
        _right.Visible = _fullOpen;
        _define.Enabled = _allowFullOpen && !_fullOpen;
        int leftWidth = L(232);
        int height = L(306);
        if (_fullOpen && _compact)
        {
            // Phone: the custom color part below the color grids.
            _right.Location = new Point(0, height);
            ClientSize = new Size(Math.Max(leftWidth, _right.Width), height + _right.Height);
        }
        else
        {
            _right.Location = new Point(leftWidth, 0);
            ClientSize = new Size(_fullOpen ? leftWidth + _right.Width : leftWidth, height);
        }

        Control? owner = _dialog.NTOwnerControl;
        Rectangle area = owner is { Visible: true } ? owner.Bounds : workingArea;
        Size size = Size;
        int x = area.X + (area.Width - size.Width) / 2;
        int y = area.Y + (area.Height - size.Height) / 3;
        Location = new Point(
            Math.Max(workingArea.X, Math.Min(x, workingArea.Right - size.Width)),
            Math.Max(workingArea.Y, Math.Min(y, workingArea.Bottom - size.Height)));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // HLS (0..240) like ChooseColor
    // ---------------------------------------------------------------------------------------------------------------

    internal static (int H, int S, int L) RgbToHls(Color color)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2;
        double h = 0;
        double s = 0;
        if (max != min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r)
            {
                h = (g - b) / d + (g < b ? 6 : 0);
            }
            else if (max == g)
            {
                h = (b - r) / d + 2;
            }
            else
            {
                h = (r - g) / d + 4;
            }

            h /= 6;
        }
        else
        {
            // Achromatic: ChooseColor reports a hue of 160 (2/3).
            h = 2.0 / 3;
        }

        return ((int)Math.Round(h * HlsMax) % HlsMax, (int)Math.Round(s * HlsMax), (int)Math.Round(l * HlsMax));
    }

    internal static Color HlsToRgb(int hue, int saturation, int luminance)
    {
        double h = hue / (double)HlsMax;
        double s = saturation / (double)HlsMax;
        double l = luminance / (double)HlsMax;
        if (s == 0)
        {
            int v = (int)Math.Round(l * 255);
            return Color.FromArgb(v, v, v);
        }

        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;
        return Color.FromArgb(
            (int)Math.Round(HueToRgb(p, q, h + 1.0 / 3) * 255),
            (int)Math.Round(HueToRgb(p, q, h) * 255),
            (int)Math.Round(HueToRgb(p, q, h - 1.0 / 3) * 255));

        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0)
            {
                t += 1;
            }

            if (t > 1)
            {
                t -= 1;
            }

            return t < 1.0 / 6 ? p + (q - p) * 6 * t
                : t < 0.5 ? q
                : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6
                : p;
        }
    }

    /// <summary>The frame around a range of colors: sunken (classic), or a thin line on its edge.</summary>
    internal static void DrawFrame(Graphics g, Rectangle r)
    {
        if (NTDialogs.IsFlat)
        {
            using Pen pen = new(NTDialogs.SoftLine);
            g.DrawRectangle(pen, r.X + 2, r.Y + 2, r.Width - 5, r.Height - 5);
        }
        else
        {
            ControlPaint.DrawBorder3D(g, r, Border3DStyle.Sunken);
        }
    }

    /// <summary>A grid of color swatches (the basic or the custom colors).</summary>
    internal sealed class NTSwatchGrid : Control
    {
        private readonly int _columns;
        private int _selected = -1;
        private bool _showSelection = true;

        internal NTSwatchGrid(Color[] colors, int columns)
        {
            Colors = colors;
            _columns = columns;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(LogicalToDeviceUnits(CellWidth) * columns, LogicalToDeviceUnits(CellHeight) * Rows);
        }

        private const int CellWidth = 27;
        private const int CellHeight = 23;

        internal Color[] Colors { get; }

        internal int SelectedIndex => _showSelection ? _selected : -1;

        private int Rows => (Colors.Length + _columns - 1) / _columns;

        internal event EventHandler? SelectedChanged;

        internal Rectangle GetCellBounds(int index)
        {
            int w = LogicalToDeviceUnits(CellWidth);
            int h = LogicalToDeviceUnits(CellHeight);
            return new Rectangle(index % _columns * w, index / _columns * h, w, h);
        }

        internal void SetSelected(int index, bool raise = true, bool show = true)
        {
            _selected = Math.Clamp(index, 0, Colors.Length - 1);
            _showSelection = show;
            Invalidate();
            if (raise)
            {
                SelectedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        internal void HideSelection()
        {
            _showSelection = false;
            Invalidate();
        }

        internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

        protected override bool IsInputKey(Keys keyData)
            => (keyData & ~Keys.Shift) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int index = Math.Max(0, _selected);
            int next = e.KeyCode switch
            {
                Keys.Left => index - 1,
                Keys.Right => index + 1,
                Keys.Up => index - _columns,
                Keys.Down => index + _columns,
                Keys.Home => 0,
                Keys.End => Colors.Length - 1,
                _ => -1,
            };

            if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End)
            {
                SetSelected((next + Colors.Length) % Colors.Length);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space)
            {
                SetSelected(index);
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            for (int i = 0; i < Colors.Length; i++)
            {
                if (GetCellBounds(i).Contains(e.Location))
                {
                    SetSelected(i);
                    return;
                }
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            if (!_showSelection)
            {
                SetSelected(Math.Max(0, _selected));
            }

            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int inset = LogicalToDeviceUnits(3);
            for (int i = 0; i < Colors.Length; i++)
            {
                Rectangle cell = GetCellBounds(i);
                Rectangle swatch = Rectangle.Inflate(cell, -inset, -inset);
                if (NTDialogs.IsFlat)
                {
                    NTDialogs.DrawSwatch(g, swatch, Colors[i], LogicalToDeviceUnits(3));
                    if (i == _selected && _showSelection)
                    {
                        // The ring around the chosen color, thicker with the focus.
                        NTDialogs.DrawSwatchRing(g, cell, LogicalToDeviceUnits(5), NTTheme.Accent, LogicalToDeviceUnits(Focused ? 2 : 1));
                    }

                    continue;
                }

                using (SolidBrush brush = new(Colors[i]))
                {
                    g.FillRectangle(brush, swatch);
                }

                DrawFrame(g, swatch);
                if (i == _selected && _showSelection)
                {
                    Rectangle mark = Rectangle.Inflate(cell, -1, -1);
                    g.DrawRectangle(NTThemeBrushes.Pen(NTTheme.Get(KnownColor.ControlText)), mark.X, mark.Y, mark.Width - 1, mark.Height - 1);
                    if (Focused)
                    {
                        ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(mark, -1, -1));
                    }
                }
            }
        }
    }

    /// <summary>The hue (x) / saturation (y) spectrum at medium luminance, with a crosshair.</summary>
    internal sealed class NTSpectrum : Control
    {
        private Bitmap? _image;
        private int _hue;
        private int _saturation;

        internal NTSpectrum()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        }

        internal int Hue => _hue;

        internal int Saturation => _saturation;

        internal event EventHandler? ValueChanged;

        internal void SetValue(int hue, int saturation)
        {
            _hue = hue;
            _saturation = saturation;
            Invalidate();
        }

        private Rectangle Inner => new(2, 2, Width - 4, Height - 4);

        internal Point GetPoint(int hue, int saturation)
        {
            Rectangle r = Inner;
            return new Point(r.X + hue * (r.Width - 1) / (HlsMax - 1), r.Y + (HlsMax - saturation) * (r.Height - 1) / HlsMax);
        }

        private void SetFromPoint(Point p)
        {
            Rectangle r = Inner;
            int x = Math.Clamp(p.X - r.X, 0, r.Width - 1);
            int y = Math.Clamp(p.Y - r.Y, 0, r.Height - 1);
            _hue = x * (HlsMax - 1) / Math.Max(1, r.Width - 1);
            _saturation = HlsMax - y * HlsMax / Math.Max(1, r.Height - 1);
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Capture = true;
            SetFromPoint(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left)
            {
                SetFromPoint(e.Location);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
        }

        internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Point p = GetPoint(_hue, _saturation);
            switch (e.KeyCode)
            {
                case Keys.Left: p.X--; break;
                case Keys.Right: p.X++; break;
                case Keys.Up: p.Y--; break;
                case Keys.Down: p.Y++; break;
                default:
                    base.OnKeyDown(e);
                    return;
            }

            SetFromPoint(p);
            e.Handled = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _image?.Dispose();
            _image = null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = Inner;
            if (_image is null && r.Width > 0 && r.Height > 0)
            {
                _image = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                for (int y = 0; y < r.Height; y++)
                {
                    int s = HlsMax - y * HlsMax / Math.Max(1, r.Height - 1);
                    for (int x = 0; x < r.Width; x++)
                    {
                        int h = x * (HlsMax - 1) / Math.Max(1, r.Width - 1);
                        _image.SetPixel(x, y, HlsToRgb(h, s, HlsMax / 2));
                    }
                }
            }

            if (_image is not null)
            {
                g.DrawImageUnscaled(_image, r.X, r.Y);
            }

            DrawFrame(g, new Rectangle(0, 0, Width, Height));

            Point p = GetPoint(_hue, _saturation);
            if (NTDialogs.IsFlat)
            {
                // A ring around the point, white in black, so that it shows on every color; larger with the focus.
                int radius = LogicalToDeviceUnits(Focused ? 7 : 5);
                Rectangle ring = new(p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
                SmoothingMode smoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using Pen outside = new(Color.FromArgb(160, Color.Black), LogicalToDeviceUnits(4));
                using Pen inside = new(Color.White, LogicalToDeviceUnits(2));
                g.DrawEllipse(outside, ring);
                g.DrawEllipse(inside, ring);
                g.SmoothingMode = smoothing;
                return;
            }

            // The crosshair: four arms around the point.
            using Pen pen = new(Color.Black, 3);
            int gap = LogicalToDeviceUnits(3);
            int arm = LogicalToDeviceUnits(6);
            g.SetClip(r);
            g.DrawLine(pen, p.X - gap - arm, p.Y, p.X - gap, p.Y);
            g.DrawLine(pen, p.X + gap, p.Y, p.X + gap + arm, p.Y);
            g.DrawLine(pen, p.X, p.Y - gap - arm, p.X, p.Y - gap);
            g.DrawLine(pen, p.X, p.Y + gap, p.X, p.Y + gap + arm);
            g.ResetClip();
            if (Focused)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(p.X - gap - arm - 2, p.Y - gap - arm - 2, (gap + arm) * 2 + 5, (gap + arm) * 2 + 5));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _image?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>The luminance bar of the current hue/saturation, with the arrow on its right.</summary>
    internal sealed class NTLuminanceBar : Control
    {
        private int _hue;
        private int _saturation;
        private int _luminance;

        internal NTLuminanceBar()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        internal int Luminance => _luminance;

        internal event EventHandler? ValueChanged;

        private Rectangle Bar => new(0, 0, LogicalToDeviceUnits(14), Height);

        internal void SetValue(int hue, int saturation, int luminance)
        {
            _hue = hue;
            _saturation = saturation;
            _luminance = luminance;
            Invalidate();
        }

        private void SetFromY(int y)
        {
            Rectangle bar = Rectangle.Inflate(Bar, -2, -2);
            _luminance = HlsMax - Math.Clamp(y - bar.Y, 0, bar.Height - 1) * HlsMax / Math.Max(1, bar.Height - 1);
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Capture = true;
            SetFromY(e.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left)
            {
                SetFromY(e.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Capture = false;
        }

        internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Up or Keys.Down)
            {
                _luminance = Math.Clamp(_luminance + (e.KeyCode == Keys.Up ? 1 : -1), 0, HlsMax);
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle bar = Rectangle.Inflate(Bar, -2, -2);
            for (int y = 0; y < bar.Height; y++)
            {
                int l = HlsMax - y * HlsMax / Math.Max(1, bar.Height - 1);
                using Pen pen = new(HlsToRgb(_hue, _saturation, l));
                g.DrawLine(pen, bar.X, bar.Y + y, bar.Right - 1, bar.Y + y);
            }

            DrawFrame(g, Bar);

            // The arrow.
            int ay = bar.Y + (HlsMax - _luminance) * (bar.Height - 1) / HlsMax;
            int ax = Bar.Right + LogicalToDeviceUnits(2);
            int size = LogicalToDeviceUnits(6);
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPolygon(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.ControlText)), [new Point(ax, ay), new Point(ax + size, ay - size), new Point(ax + size, ay + size)]);
            g.SmoothingMode = smoothing;
            if (Focused)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(ax - 1, ay - size - 2, size + 4, size * 2 + 5));
            }
        }
    }
}
