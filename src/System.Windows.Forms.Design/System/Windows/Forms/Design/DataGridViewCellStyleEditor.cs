// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a <see cref="DataGridViewCellStyle"/> in the Cell Style dialog: the properties of a copy of the style in a
///  property grid, and a preview of a cell with it, normal and selected. OK returns the copy; Cancel keeps the style.
///  WinForms-NT: written for this assembly.
/// </summary>
internal sealed class DataGridViewCellStyleEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (value is not (null or DataGridViewCellStyle))
        {
            return value;
        }

        using CellStyleDialog dialog = new(value as DataGridViewCellStyle);
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        return result == DialogResult.OK ? dialog.Style : value;
    }
}

/// <summary>The Cell Style dialog of <see cref="DataGridViewCellStyleEditor"/>.</summary>
internal sealed class CellStyleDialog : Form
{
    private readonly PropertyGrid _grid;
    private readonly GroupBox _preview;
    private readonly Label _normalLabel;
    private readonly Label _selectedLabel;
    private readonly Sample _normal;
    private readonly Sample _selected;

    public CellStyleDialog(DataGridViewCellStyle? style)
    {
        const int M = NTEditorUI.Margin;
        const int PreviewHeight = 84;
        Style = style is null ? new DataGridViewCellStyle() : style.Clone();
        NTEditorUI.Dialog(this, SR.NTCellStyleEditor_Title, new Size(440, 480), sizable: true);
        int width = ClientSize.Width - 2 * M;
        int gridHeight = ClientSize.Height - 3 * M - PreviewHeight - NTEditorUI.ButtonHeight - NTEditorUI.Gap;
        _grid = new PropertyGrid
        {
            Name = "properties",
            Bounds = new Rectangle(M, M, width, gridHeight),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            ToolbarVisible = false,
            HelpVisible = false,
            SelectedObject = Style,
        };
        _preview = new NTDialogGroup
        {
            Name = "preview",
            Text = SR.NTCellStyleEditor_Preview,
            Bounds = new Rectangle(M, _grid.Bottom + NTEditorUI.Gap, width, PreviewHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };
        _normalLabel = NTEditorUI.Label(SR.NTCellStyleEditor_Normal, 0, 0, 10);
        _selectedLabel = NTEditorUI.Label(SR.NTCellStyleEditor_Selected, 0, 0, 10);
        _normal = new Sample(Style, selected: false) { Name = "normal" };
        _selected = new Sample(Style, selected: true) { Name = "selected" };
        _preview.Controls.AddRange([_normalLabel, _normal, _selectedLabel, _selected]);
        // The group is anchored to both sides; its labels and samples have to follow, or the extra width stays empty.
        _preview.SizeChanged += (_, _) => LayoutPreview();
        _preview.ClientSizeChanged += (_, _) => LayoutPreview();
        LayoutPreview();
        Controls.AddRange([_grid, _preview]);
        NTEditorUI.OkCancel(this);
        _grid.PropertyValueChanged += (_, _) => RefreshPreview();
    }

    /// <summary>The two samples split the preview, with the same inset they have at the dialog's first size.</summary>
    private void LayoutPreview()
    {
        const int M = NTEditorUI.Margin;
        int inner = _preview.ClientSize.Width;
        if (inner <= 3 * M)
        {
            return;
        }

        int half = (inner - 3 * M) / 2;
        int right = 2 * M + half;
        int rightWidth = inner - right - M;
        _normalLabel.Bounds = new Rectangle(M, 20, half, NTEditorUI.LabelHeight);
        _selectedLabel.Bounds = new Rectangle(right, 20, rightWidth, NTEditorUI.LabelHeight);
        _normal.Bounds = new Rectangle(M, 42, half, 30);
        _selected.Bounds = new Rectangle(right, 42, rightWidth, 30);
    }

    /// <summary>The copy edited (taken after OK).</summary>
    public DataGridViewCellStyle Style { get; }

    /// <summary>
    ///  The text of the preview for a format: a date and time for a date format (so that "d" shows a date, not an
    ///  error), a number for another format, and a word without a format or with one that formats neither.
    /// </summary>
    internal static string SampleText(string? format, IFormatProvider? provider)
    {
        if (!string.IsNullOrEmpty(format))
        {
            try
            {
                return IsDateFormat(format)
                    ? new DateTime(2026, 11, 17, 13, 45, 30).ToString(format, provider)
                    : 1234.5.ToString(format, provider);
            }
            catch (FormatException)
            {
            }
        }

        return SR.NTCellStyleEditor_Sample;
    }

    /// <summary>A standard date and time format of the Format String dialog, or a custom one of date and time letters without digit placeholders.</summary>
    internal static bool IsDateFormat(string format)
        => FormatStringDialog.DateFormats.Contains(format)
            || (format.Length > 1 && format.IndexOfAny(['y', 'M', 'd', 'H', 'h', 'm', 's']) >= 0 && format.IndexOfAny(['0', '#']) < 0);

    /// <summary>Redraws the preview after a change of the style.</summary>
    internal void RefreshPreview()
    {
        _normal.Invalidate();
        _selected.Invalidate();
    }

    /// <summary>A cell drawn with the style: its colors (those of a grid where the style has none), font, alignment and padding.</summary>
    private sealed class Sample : Control
    {
        private readonly DataGridViewCellStyle _style;
        private readonly bool _selected;

        public Sample(DataGridViewCellStyle style, bool selected)
        {
            _style = style;
            _selected = selected;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = _selected
                ? _style.SelectionBackColor.IsEmpty ? SystemColors.Highlight : _style.SelectionBackColor
                : _style.BackColor.IsEmpty ? SystemColors.Window : _style.BackColor;
            Color fore = _selected
                ? _style.SelectionForeColor.IsEmpty ? SystemColors.HighlightText : _style.SelectionForeColor
                : _style.ForeColor.IsEmpty ? SystemColors.ControlText : _style.ForeColor;
            Rectangle bounds = ClientRectangle;
            using (SolidBrush brush = new(back))
            {
                e.Graphics.FillRectangle(brush, bounds);
            }

            using (Pen frame = new(SystemColors.ControlDark))
            {
                e.Graphics.DrawRectangle(frame, 0, 0, bounds.Width - 1, bounds.Height - 1);
            }

            Padding padding = _style.Padding;
            Rectangle text = Rectangle.FromLTRB(bounds.Left + 3 + padding.Left, bounds.Top + 1 + padding.Top, bounds.Right - 3 - padding.Right, bounds.Bottom - 1 - padding.Bottom);
            if (text.Width <= 0 || text.Height <= 0)
            {
                return;
            }

            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | Flags(_style.Alignment);
            flags |= _style.WrapMode == DataGridViewTriState.True ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, SampleText(_style), _style.Font ?? Font, text, fore, flags);
        }

        /// <summary>The sample: a date and time with a date format, a number with another format, else a word.</summary>
        private static string SampleText(DataGridViewCellStyle style) => CellStyleDialog.SampleText(style.Format, style.FormatProvider);

        private static TextFormatFlags Flags(DataGridViewContentAlignment alignment) => alignment switch
        {
            DataGridViewContentAlignment.TopLeft => TextFormatFlags.Top | TextFormatFlags.Left,
            DataGridViewContentAlignment.TopCenter => TextFormatFlags.Top | TextFormatFlags.HorizontalCenter,
            DataGridViewContentAlignment.TopRight => TextFormatFlags.Top | TextFormatFlags.Right,
            DataGridViewContentAlignment.MiddleCenter => TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter,
            DataGridViewContentAlignment.MiddleRight => TextFormatFlags.VerticalCenter | TextFormatFlags.Right,
            DataGridViewContentAlignment.BottomLeft => TextFormatFlags.Bottom | TextFormatFlags.Left,
            DataGridViewContentAlignment.BottomCenter => TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter,
            DataGridViewContentAlignment.BottomRight => TextFormatFlags.Bottom | TextFormatFlags.Right,
            _ => TextFormatFlags.VerticalCenter | TextFormatFlags.Left,
        };
    }
}
