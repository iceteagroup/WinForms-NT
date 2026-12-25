// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Reflection;
using System.Drawing;

namespace System.Windows.Forms;

// EmptyState (wisej.web.EmptyState.js, EmptyState.mixin.theme): an art tile (the Kind symbol, or Image/Icon), the
// title and the description, and up to two action buttons, centered (or in one row when Compact). Like the widget,
// the actions are real buttons with their own tab stops (internal children, kept in sync with the properties).
public partial class EmptyState
{
    private const int ArtSize = 44;

    private Button? _action;
    private Button? _secondary;
    private Rectangle _artBounds, _titleBounds, _descriptionBounds;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        _action = CreateActionButton(secondary: false);
        _secondary = CreateActionButton(secondary: true);
        SyncActions();
    }

    private Button CreateActionButton(bool secondary)
    {
        Button button = new ActionCommandButton() { Visible = false, TabStop = true, UseVisualStyleBackColor = true, Font = DescriptionFont };
        button.Click += (_, _) => ActivateAction(secondary);
        Controls.Add(button);
        return button;
    }

    // Its click raises the event of the control first (the handler above), then runs the command if it still can.
    private sealed class ActionCommandButton : Button
    {
        protected override void OnRequestCommandExecute(EventArgs e) => CommandListener.Execute(Command, CommandParameter);
    }

    /// <summary>The primary and secondary action buttons, for tests.</summary>
    internal Button ActionButton => _action!;

    internal Button SecondaryActionButton => _secondary!;

    private static Font TitleFont => VisualPaint.UIFont(14, FontStyle.Bold);

    private static Font DescriptionFont => VisualPaint.UIFont(13);

    /// <summary>The heading after applying the localized Kind default.</summary>
    internal string ResolvedTitle => VisualText.Get("EmptyStateDefault" + Kind + "Title", Title);

    /// <summary>The explanation after applying the localized Kind default.</summary>
    internal string ResolvedDescription => VisualText.Get("EmptyStateDefault" + Kind + "Description", Description);

    private void StateChanged()
    {
        SyncActions();
        PerformLayout();
        Invalidate();
    }

    private void SyncActions()
    {
        if (_action is null || _secondary is null)
        {
            return;
        }

        SyncAction(_action, ActionText);
        SyncAction(_secondary, SecondaryActionText);
    }

    private static void SyncAction(Button button, string? text)
    {
        button.Text = text ?? "";
        button.Visible = !string.IsNullOrEmpty(text);
        Size size = VisualPaint.Measure(button.Text, button.Font);
        button.Size = new Size(size.Width + 30, Math.Max(32, size.Height + 14));
    }

    private void ActivateAction(bool secondary)
    {
        if (!Enabled || !Visible || IsDisposed)
        {
            return;
        }

        if (secondary)
        {
            if (!string.IsNullOrEmpty(SecondaryActionText)) OnSecondaryActionClick(EventArgs.Empty);
        }
        else if (!string.IsNullOrEmpty(ActionText))
        {
            OnActionClick(EventArgs.Empty);
        }
    }

    private int ContentPadding => Compact ? 12 : 24;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_action is null || _secondary is null)
        {
            return;
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        Rectangle content = Rectangle.Inflate(ClientRectangle, -ContentPadding, -ContentPadding);
        string title = ResolvedTitle, description = ResolvedDescription;
        List<Button> buttons = [.. new[] { _action, _secondary }.Where(b => b.Visible)];
        if (rtl)
        {
            buttons.Reverse();
        }

        int actionsWidth = buttons.Sum(b => b.Width) + Math.Max(0, buttons.Count - 1) * 8 + (buttons.Count > 0 ? 12 : 0);
        int actionsHeight = buttons.Count > 0 ? buttons.Max(b => b.Height) + 12 : 0;

        if (Compact)
        {
            int textWidth = Math.Max(0, content.Width - ArtSize - 16 - (actionsWidth > 0 ? actionsWidth + 16 : 0));
            Size titleSize = VisualPaint.MeasureWrapped(title, TitleFont, textWidth);
            Size descSize = VisualPaint.MeasureWrapped(description, DescriptionFont, textWidth);
            int textHeight = titleSize.Height + descSize.Height + (titleSize.Height > 0 && descSize.Height > 0 ? 7 : 0);
            int rowHeight = Math.Max(ArtSize, Math.Max(textHeight, actionsHeight));
            int top = content.Top + (content.Height - rowHeight) / 2;
            int artX = rtl ? content.Right - ArtSize : content.Left;
            _artBounds = new Rectangle(artX, top + (rowHeight - ArtSize) / 2, ArtSize, ArtSize);
            int textX = rtl ? content.Right - ArtSize - 16 - textWidth : content.Left + ArtSize + 16;
            int ty = top + (rowHeight - textHeight) / 2;
            _titleBounds = new Rectangle(textX, ty, textWidth, titleSize.Height);
            _descriptionBounds = new Rectangle(textX, ty + titleSize.Height + (titleSize.Height > 0 ? 7 : 0), textWidth, descSize.Height);
            int bx = rtl ? content.Left + 6 : content.Right - actionsWidth + 6;
            foreach (Button button in buttons)
            {
                button.Location = new Point(bx, top + (rowHeight - button.Height) / 2);
                bx += button.Width + 8;
            }
        }
        else
        {
            Size titleSize = VisualPaint.MeasureWrapped(title, TitleFont, content.Width);
            Size descSize = VisualPaint.MeasureWrapped(description, DescriptionFont, content.Width);
            int textHeight = titleSize.Height + descSize.Height + (titleSize.Height > 0 && descSize.Height > 0 ? 7 : 0);
            int total = ArtSize + (textHeight > 0 ? 10 + textHeight : 0) + (actionsHeight > 0 ? 10 + actionsHeight : 0);
            int y = content.Top + (content.Height - total) / 2;
            int centerX = content.Left + content.Width / 2;
            _artBounds = new Rectangle(centerX - ArtSize / 2, y, ArtSize, ArtSize);
            y += ArtSize;
            if (textHeight > 0)
            {
                y += 10;
                _titleBounds = new Rectangle(content.Left, y, content.Width, titleSize.Height);
                _descriptionBounds = new Rectangle(content.Left, y + titleSize.Height + (titleSize.Height > 0 ? 7 : 0), content.Width, descSize.Height);
                y += textHeight;
            }
            else
            {
                _titleBounds = _descriptionBounds = Rectangle.Empty;
            }

            if (actionsHeight > 0)
            {
                y += 10 + 6;
                int bx = centerX - (actionsWidth - 12) / 2;
                foreach (Button button in buttons)
                {
                    button.Location = new Point(bx, y);
                    bx += button.Width + 8;
                }
            }
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintEmptyState);
    }

    private void PaintEmptyState(Graphics g)
    {
        VisualPaint.Smooth(g);
        RectangleF bounds = new(0, 0, Width, Height);
        VisualPaint.FillRound(g, ModernTheme.Get("EmptyState.Background", ModernTheme.System(KnownColor.Window), ModernTheme.System(KnownColor.Window)), bounds, 8);
        Color muted = ModernTheme.Get("EmptyState.Muted", "#8994AA", "#97A2B6");
        VisualPaint.FillRound(g, ModernTheme.Get("EmptyState.Art", "#EDF0F6", "#2C313C"), _artBounds, 12);
        Image? image = Image ?? VisualPaint.ResolveImage(Icon);
        if (image is not null)
        {
            VisualPaint.DrawImage(g, image, Rectangle.Inflate(_artBounds, -6, -6));
        }
        else
        {
            PaintSymbol(g, Kind, new RectangleF(_artBounds.X + (_artBounds.Width - 24) / 2f, _artBounds.Y + (_artBounds.Height - 24) / 2f, 24, 24), muted);
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        TextFormatFlags align = Compact ? (rtl ? TextFormatFlags.Right : TextFormatFlags.Left) : TextFormatFlags.HorizontalCenter;
        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | align | (rtl ? TextFormatFlags.RightToLeft : 0);
        string title = ResolvedTitle, description = ResolvedDescription;
        if (title.Length > 0)
        {
            TextRenderer.DrawText(g, title, TitleFont, _titleBounds, ModernTheme.Get("EmptyState.Title", ModernTheme.System(KnownColor.WindowText), ModernTheme.System(KnownColor.WindowText)), flags);
        }

        if (description.Length > 0)
        {
            TextRenderer.DrawText(g, description, DescriptionFont, _descriptionBounds, muted, flags);
        }

        // The dashed outline (bordered state) over the surface.
        if (Bordered)
        {
            VisualPaint.StrokeRound(g, ModernTheme.Get("EmptyState.Border", "#CED4E5", "#4A5263"), bounds, 8, 1, DashStyle.Dash);
        }
    }

    /// <summary>Draws the Kind symbol (the 24x24 SVG strokes of the widget, 1.8 px, round caps).</summary>
    internal static void PaintSymbol(Graphics g, EmptyStateKind kind, RectangleF box, Color color)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        using Pen pen = new(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using SolidBrush brush = new(color);
        switch (kind)
        {
            case EmptyStateKind.NoResults:
                g.DrawEllipse(pen, 10 - 6.5f, 10 - 6.5f, 13, 13);
                g.DrawLine(pen, 15, 15, 21, 21);
                break;
            case EmptyStateKind.Error:
                g.DrawLine(pen, 12, 3, 12, 15);
                g.FillEllipse(brush, 11, 19, 2, 2);
                break;
            case EmptyStateKind.Offline:
                g.DrawLine(pen, 3, 3, 21, 21);
                // M3 9 a14 14 0 0 1 2 -1.4; M9 5.3 A14 14 0 0 1 21 9; M6 13 a9 9 0 0 1 3 -1.8; M14 11 a9 9 0 0 1 4 2; M10 17 a3 3 0 0 1 4 0
                DrawArcThrough(g, pen, new PointF(3, 9), new PointF(5, 7.6f), 14);
                DrawArcThrough(g, pen, new PointF(9, 5.3f), new PointF(21, 9), 14);
                DrawArcThrough(g, pen, new PointF(6, 13), new PointF(9, 11.2f), 9);
                DrawArcThrough(g, pen, new PointF(14, 11), new PointF(18, 13), 9);
                DrawArcThrough(g, pen, new PointF(10, 17), new PointF(14, 17), 3);
                g.FillEllipse(brush, 11, 20, 2, 2);
                break;
            default:
                g.DrawEllipse(pen, 3, 3, 18, 18);
                break;
        }

        g.Restore(state);
    }

    // An SVG "a r r 0 0 1" arc (small, clockwise) from p1 to p2.
    private static void DrawArcThrough(Graphics g, Pen pen, PointF p1, PointF p2, float r)
    {
        float dx = p2.X - p1.X, dy = p2.Y - p1.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d == 0 || d > 2 * r)
        {
            g.DrawLine(pen, p1, p2);
            return;
        }

        float mx = (p1.X + p2.X) / 2, my = (p1.Y + p2.Y) / 2, h = MathF.Sqrt(r * r - d * d / 4);

        // Clockwise sweep in screen coordinates: the center is to the right of the direction p1 -> p2.
        float cx = mx - dy / d * h, cy = my + dx / d * h;
        float a1 = MathF.Atan2(p1.Y - cy, p1.X - cx) * 180 / MathF.PI, a2 = MathF.Atan2(p2.Y - cy, p2.X - cx) * 180 / MathF.PI;
        float sweep = ((a2 - a1) % 360 + 360) % 360;
        g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, a1, sweep);
    }

    private static bool IsGridOrList(Control control)
    {
        for (Type? type = control.GetType(); type is not null; type = type.BaseType)
        {
            if (type.Name is "DataGridView" or "ListView")
            {
                return true;
            }
        }

        return false;
    }

    // NT-TODO(DataGridView, ListView): these controls are not ported yet; the count and the collection events are read
    // by name so that the overlay works as soon as they exist (and with compatible third-party controls).
    private static int TargetItemCount(Control control)
    {
        Type type = control.GetType();
        if (type.GetProperty("RowCount")?.GetValue(control) is int rows)
        {
            int newRow = type.GetProperty("NewRowIndex")?.GetValue(control) is int index ? index : -1;
            return rows - (newRow >= 0 ? 1 : 0);
        }

        object? items = type.GetProperty("Items")?.GetValue(control);
        return items?.GetType().GetProperty("Count")?.GetValue(items) is int count ? count : 0;
    }

    private void AttachCollectionEvents(Control control, bool attach)
    {
        if (attach) control.Invalidated += OnTargetInvalidated; else control.Invalidated -= OnTargetInvalidated;
        MethodInfo handler = typeof(EmptyState).GetMethod(nameof(OnTargetCollectionChanged), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (string name in (ReadOnlySpan<string>)["RowsAdded", "RowsRemoved", "DataBindingComplete"])
        {
            if (control.GetType().GetEvent(name) is { EventHandlerType: { } handlerType } info)
            {
                try
                {
                    Delegate callback = Delegate.CreateDelegate(handlerType, this, handler);
                    if (attach) info.AddEventHandler(control, callback); else info.RemoveEventHandler(control, callback);
                }
                catch (ArgumentException)
                {
                }
            }
        }
    }

    private void OnTargetCollectionChanged(object? sender, EventArgs e) => RefreshTarget();

    private void OnTargetInvalidated(object? sender, InvalidateEventArgs e)
    {
        if (targetControl is not null && Visible != (targetControl.Visible && TargetItemCount(targetControl) == 0))
        {
            BeginInvoke(RefreshTarget);
        }
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        PerformLayout();
    }

    private void DisposeNT()
    {
    }
}
