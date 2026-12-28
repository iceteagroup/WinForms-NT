// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the DiffViewer: the layout and look of wisej.web.DiffViewer.js / DiffViewer.mixin.theme.
public partial class DiffViewer
{
    private const int FieldWidth = 112;

    private sealed class RowView
    {
        public required DiffFieldEventArgs Field { get; init; }

        public int Index { get; init; }

        public required string Label { get; init; }

        public required string OldText { get; init; }

        public required string NewText { get; init; }

        public Rectangle Row { get; set; }

        public Rectangle FieldBounds { get; set; }

        public Rectangle OldBounds { get; set; }

        public Rectangle Arrow { get; set; }

        public Rectangle NewBounds { get; set; }

        public Rectangle Revert { get; set; }
    }

    private readonly record struct PartKey(string Kind, int Index);

    private static readonly PartKey s_toggleKey = new("toggle", -1);

    private WorkflowParts _parts = null!;
    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<RowView> _rows = [];
    private Rectangle _header;
    private Rectangle _title;
    private Rectangle _count;
    private string _countText = "";
    private Rectangle _footer;
    private Rectangle _caption;
    private Rectangle _toggle;
    private string _toggleText = "";
    private bool _layoutValid;
    private bool _inLayout;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        _parts = new WorkflowParts(this);
        _scrollBar = new WorkflowScrollBar(this) { Inset = new Padding(0, 8, 4, 8) };
        _scrollBar.ValueChanged += () => _parts.ScrollOffset = _scrollBar.Value;
        _parts.FocusChanged += part => _scrollBar.EnsureVisible(part.Bounds);
        Disposed += (s, e) => _parts.Dispose();
    }

    /// <summary>The Wisej "Update()" (send the state to the browser): compare again, lay out and repaint.</summary>
    private void UpdateView()
    {
        _layoutValid = false;
        Invalidate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (DiffViewer.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    private static Color BackgroundColor => WorkflowDraw.Surface("DiffViewer.Background");

    private static Color BorderColor => WorkflowDraw.C("DiffViewer.Border", "#E1E5EF", "#3B4256");

    private static Color TextColor => WorkflowDraw.C("DiffViewer.Text", "#13213B", "#E5E9F2");

    private static Color MutedColor => WorkflowDraw.C("DiffViewer.Muted", "#8390AA", "#8D99B3");

    private static Color PrimaryColor => WorkflowDraw.C("DiffViewer.Primary", "#4946EE", "#8B8EF9");

    private static Color HoverColor => WorkflowDraw.C("DiffViewer.Hover", "#F0F1FC", WorkflowDraw.Mix(BackgroundColor, Color.White, 0.08f));

    private static Color OldColor => WorkflowDraw.C("DiffViewer.Old", "#D91D34", "#FB7185");

    private static Color OldBackColor => WorkflowDraw.C("DiffViewer.OldBackground", "#FFE7EB", "#4C1D27");

    private static Color NewColor => WorkflowDraw.C("DiffViewer.New", "#00875E", "#34D399");

    private static Color NewBackColor => WorkflowDraw.C("DiffViewer.NewBackground", "#DEF5E9", "#123D2E");

    private static Color CountColor => WorkflowDraw.C("DiffViewer.Count", "#BE6100", "#FDBA74");

    private static Color CountBackColor => WorkflowDraw.C("DiffViewer.CountBackground", "#FFF1DF", "#4A2E12");

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    private void EnsureLayout()
    {
        if (_layoutValid || _inLayout)
        {
            return;
        }

        _inLayout = true;
        try
        {
            snapshot = BuildComparison();
            int height = LayoutRows(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                height = LayoutRows(ClientSize.Width);
                _scrollBar.SetContentHeight(height);
            }

            _parts.ScrollOffset = _scrollBar.Value;
            _layoutValid = true;
        }
        finally
        {
            _inLayout = false;
        }
    }

    private int LayoutRows(int width)
    {
        _rows.Clear();
        _parts.Clear();
        Font font = Font;
        bool inline = Mode == DiffViewerMode.Inline;
        int lineHeight = font.Height + 6; // padding 3 7
        Rectangle body = new(5, 5, Math.Max(1, width - 10), 0);
        int y = body.Y;

        // Header: title and the change count (padding 9 12, bottom border).
        _countText = string.Format(CultureInfo.CurrentCulture, Localize("ChangesText"), snapshot.Count(f => f.IsChanged));
        Size count = WorkflowDraw.Measure(_countText, font) + new Size(14, 6);
        _header = new Rectangle(body.X, y, body.Width, 9 + Math.Max(lineHeight, count.Height) + 9 + 1);
        _count = new Rectangle(body.Right - 12 - count.Width, y + 9, count.Width, count.Height);
        _title = new Rectangle(body.X + 12, y + 9, Math.Max(0, _count.X - 10 - body.X - 12), lineHeight);
        y = _header.Bottom;

        int index = 0;
        foreach (DiffFieldEventArgs field in snapshot)
        {
            int i = index++;
            if (!ShowUnchanged && !field.IsChanged)
            {
                continue;
            }

            RowView row = new()
            {
                Field = field,
                Index = i,
                Label = string.IsNullOrEmpty(field.Field.Text) ? field.Field.Name : field.Field.Text,
                OldText = FormatValue(field.OldValue, field.HasOldValue, field.Field.Format),
                NewText = field.IsChanged ? FormatValue(field.NewValue, field.HasNewValue, field.Field.Format) : Localize("UnchangedText"),
            };

            Rectangle content = new(body.X + 10, y + 7, body.Width - 20, 0);
            int valuesX = content.X;
            int valuesY = content.Y;
            int valuesWidth = content.Width;
            row.FieldBounds = new Rectangle(content.X, content.Y, Math.Min(FieldWidth, content.Width), 24);
            if (inline)
            {
                valuesY = row.FieldBounds.Bottom + 6;
            }
            else
            {
                valuesX = row.FieldBounds.Right + 12;
                valuesWidth = Math.Max(0, content.Right - valuesX);
            }

            int revertWidth = AllowRevert ? 28 + 12 : 0;
            int slot = Math.Max(0, (valuesWidth - 28 - 24 - revertWidth) / 2);
            int valueTop = valuesY + (24 - lineHeight) / 2;
            row.OldBounds = new Rectangle(valuesX, valueTop, Math.Min(slot, WorkflowDraw.Measure(row.OldText, font).Width + 14), lineHeight);
            row.Arrow = new Rectangle(valuesX + slot + 12, valuesY, 28, 24);
            int newX = row.Arrow.Right + 12;
            row.NewBounds = new Rectangle(newX, valueTop, Math.Min(slot, WorkflowDraw.Measure(row.NewText, font).Width + 14), lineHeight);
            row.Revert = AllowRevert && field.IsChanged && field.Field.AllowRevert ? new Rectangle(newX + slot + 12, valuesY, 28, 24) : Rectangle.Empty;
            int bottom = valuesY + 24 + 7;
            row.Row = new Rectangle(body.X, y, body.Width, bottom - y + 1);
            y = row.Row.Bottom;
            _rows.Add(row);
            _parts.Add(new PartKey("field", i), row.FieldBounds, () => ProcessFieldClick(i), radius: 4);
            if (!row.Revert.IsEmpty)
            {
                _parts.Add(new PartKey("revert", i), row.Revert, () => ProcessRevertClick(i), toolTip: Localize("RevertText") + ": " + row.Label, radius: 4);
            }
        }

        // Footer: caption and the show/hide unchanged toggle (padding 8 10).
        int unchanged = snapshot.Count(f => !f.IsChanged);
        _toggleText = string.Format(CultureInfo.CurrentCulture, Localize(ShowUnchanged ? "HideText" : "ShowText"), unchanged);
        Size toggle = unchanged > 0 ? WorkflowDraw.Measure(_toggleText, font) + new Size(10, 0) : Size.Empty;
        _footer = new Rectangle(body.X, y, body.Width, 8 + 24 + 8);
        _toggle = unchanged > 0 ? new Rectangle(body.Right - 10 - toggle.Width, y + 8, toggle.Width, 24) : Rectangle.Empty;
        _caption = new Rectangle(body.X + 10, y + 8, Math.Max(0, (_toggle.IsEmpty ? body.Right - 10 : _toggle.X - 12) - body.X - 10), 24);
        if (!_toggle.IsEmpty)
        {
            _parts.Add(s_toggleKey, _toggle, ProcessToggleUnchanged, radius: 4);
        }

        _parts.Validate();
        return _footer.Bottom + 5;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        PaintCard(e.Graphics);
    }

    private void PaintCard(Graphics g)
    {
        WorkflowDraw.Prepare(g);
        RectangleF card = new(0, 0, Width, Height);
        WorkflowDraw.Fill(g, BackgroundColor, card, 10);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(BorderColor, Enabled), card, 10, 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        Region clip = g.Clip;
        using (Drawing.Drawing2D.GraphicsPath inside = WorkflowDraw.RoundRect(new RectangleF(1, 1, Width - 2, ClientSize.Height - 2), 9))
        {
            g.SetClip(inside, Drawing.Drawing2D.CombineMode.Intersect);
        }

        Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.TranslateTransform(0, -_scrollBar.Value);
        bool enabled = Enabled;
        Font font = Font;
        using SolidBrush line = new(WorkflowDraw.Fade(BorderColor, enabled));

        WorkflowDraw.Text(g, Text, font, _title, WorkflowDraw.Fade(TextColor, enabled), WorkflowDraw.SingleLine);
        WorkflowDraw.Fill(g, WorkflowDraw.Fade(CountBackColor, enabled), _count, 5);
        WorkflowDraw.Text(g, _countText, font, _count, WorkflowDraw.Fade(CountColor, enabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        g.FillRectangle(line, _header.X, _header.Bottom - 1, _header.Width, 1);

        foreach (RowView row in _rows)
        {
            PartKey fieldKey = new("field", row.Index);
            PaintButton(g, fieldKey, row.FieldBounds);
            WorkflowDraw.Text(g, row.Label, font, Rectangle.Inflate(row.FieldBounds, -5, 0), WorkflowDraw.Fade(MutedColor, enabled), WorkflowDraw.SingleLine);
            if (row.Field.IsChanged)
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Fade(OldBackColor, enabled), row.OldBounds, 5);
                Rectangle oldText = Rectangle.Inflate(row.OldBounds, -7, 0);
                WorkflowDraw.Text(g, row.OldText, font, oldText, WorkflowDraw.Fade(OldColor, enabled), WorkflowDraw.SingleLine);
                using (Pen strike = new(WorkflowDraw.Fade(OldColor, enabled), 1))
                {
                    // text-decoration: line-through (the font style is not rendered by every text engine).
                    int strikeWidth = Math.Min(oldText.Width, WorkflowDraw.Measure(row.OldText, font).Width);
                    float middle = oldText.Y + oldText.Height / 2f + 0.5f;
                    g.DrawLine(strike, oldText.X, middle, oldText.X + strikeWidth, middle);
                }
                WorkflowDraw.ArrowRight(g, WorkflowDraw.Fade(MutedColor, enabled), RectangleF.Inflate(row.Arrow, -8, -6), 1.3f);
                WorkflowDraw.Fill(g, WorkflowDraw.Fade(NewBackColor, enabled), row.NewBounds, 5);
                WorkflowDraw.Text(g, row.NewText, font, Rectangle.Inflate(row.NewBounds, -7, 0), WorkflowDraw.Fade(NewColor, enabled), WorkflowDraw.SingleLine);
            }
            else
            {
                WorkflowDraw.Text(g, row.OldText, font, Rectangle.Inflate(row.OldBounds, -7, 0), WorkflowDraw.Fade(TextColor, enabled), WorkflowDraw.SingleLine);
                WorkflowDraw.Text(g, row.NewText, font, Rectangle.Inflate(row.NewBounds, -7, 0), WorkflowDraw.Fade(MutedColor, enabled), WorkflowDraw.SingleLine);
            }

            if (!row.Revert.IsEmpty)
            {
                PartKey revertKey = new("revert", row.Index);
                PaintButton(g, revertKey, row.Revert);
                WorkflowDraw.Revert(g, WorkflowDraw.Fade(PrimaryColor, enabled), RectangleF.Inflate(row.Revert, -6, -5), 1.5f);
            }

            g.FillRectangle(line, row.Row.X, row.Row.Bottom - 1, row.Row.Width, 1);
        }

        WorkflowDraw.Text(g, Caption, font, _caption, WorkflowDraw.Fade(MutedColor, enabled), WorkflowDraw.SingleLine);
        if (!_toggle.IsEmpty)
        {
            PaintButton(g, s_toggleKey, _toggle);
            WorkflowDraw.Text(g, _toggleText, font, _toggle, WorkflowDraw.Fade(PrimaryColor, enabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        }

        g.Restore(saved);
        g.Clip = clip;
    }

    private void PaintButton(Graphics g, PartKey key, Rectangle bounds)
    {
        if (_parts.IsHot(key))
        {
            WorkflowDraw.Fill(g, _parts.IsPressed(key) ? WorkflowDraw.Mix(HoverColor, PrimaryColor, 0.1f) : HoverColor, bounds, 4);
        }

        if (_parts.IsFocused(key) && ShowFocusCues)
        {
            WorkflowDraw.Stroke(g, WorkflowDraw.C("DiffViewer.FocusHalo", "#D7DBFF", "#3F4290"), RectangleF.Inflate(bounds, 2, 2), 6, 2);
            WorkflowDraw.Stroke(g, PrimaryColor, bounds, 4, 1);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        _layoutValid = false;
        base.OnResize(e);
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        UpdateView();
        base.OnTextChanged(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        UpdateView();
        base.OnFontChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        UpdateView();
        base.OnEnabledChanged(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseMove(e);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _parts.OnMouseLeave();
        _scrollBar.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _parts.HitTest(e.Location) is { Focusable: true } && CanFocus)
        {
            Focus();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _parts.OnMouseUp(e);
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_scrollBar.OnMouseWheel(e))
        {
            base.OnMouseWheel(e);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _scrollBar.OnCaptureLost();
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        EnsureLayout();
        _parts.OnEnter((ModifierKeys & Keys.Shift) != 0);
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        EnsureLayout();
        if (_parts.OnKeyDown(e.KeyData))
        {
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & (Keys.KeyCode | Keys.Control | Keys.Alt)) == Keys.Tab && Focused)
        {
            EnsureLayout();
            if (_parts.ProcessTab((keyData & Keys.Shift) == 0))
            {
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    private Rectangle ToClient(Rectangle r)
    {
        if (!r.IsEmpty)
        {
            r.Y -= _scrollBar.Value;
        }

        return r;
    }

    /// <summary>The field label button of the <paramref name="row"/>-th displayed row (client coordinates, tests).</summary>
    internal Rectangle GetFieldBounds(int row)
    {
        EnsureLayout();
        return ToClient(_rows[row].FieldBounds);
    }

    /// <summary>The revert button of the <paramref name="row"/>-th displayed row, empty when it has none.</summary>
    internal Rectangle GetRevertBounds(int row)
    {
        EnsureLayout();
        return ToClient(_rows[row].Revert);
    }

    /// <summary>The show/hide unchanged toggle, empty when every field changed.</summary>
    internal Rectangle GetToggleBounds()
    {
        EnsureLayout();
        return ToClient(_toggle);
    }

    /// <summary>The number of displayed rows (tests).</summary>
    internal int DisplayedRowCount
    {
        get
        {
            EnsureLayout();
            return _rows.Count;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Scroll bar (non-client area)
    // ---------------------------------------------------------------------------------------------------------

    internal override Padding NTNonClientPadding => _scrollBar?.Padding ?? Padding.Empty;

    internal override void NTPaintNonClient(Graphics g)
    {
        if (_scrollBar?.Visible == true)
        {
            using (SolidBrush back = new(NTTheme.Resolve(BackColor)))
            {
                g.FillRectangle(back, ClientSize.Width, 0, Width - ClientSize.Width, Height);
            }

            PaintCard(g);
            _scrollBar.Paint(g);
        }
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _scrollBar.OnNonClientMouseMove(windowLocation);

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (!_scrollBar.OnNonClientMouseDown(windowLocation, button))
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
        }
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button) => _scrollBar.OnNonClientMouseUp(windowLocation, button);

    internal override bool NTHandlesMouseWheel => _scrollBar?.Visible ?? false;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward) => _scrollBar?.CanScrollFurther(vertical, forward) ?? false;

    internal override NTScrollArea? NTScrollArea => _scrollBar?.ScrollArea;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => _scrollBar?.DragBars ?? [];
}
