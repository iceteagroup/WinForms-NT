// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the ApprovalTrail: the layout and look of wisej.web.ApprovalTrail.js / ApprovalTrail.mixin.theme.
public partial class ApprovalTrail
{
    private const int Portrait = 40;
    private const int BodyPadding = 18;

    private sealed class StepView
    {
        public required ApprovalStep Step { get; init; }

        public Rectangle Portrait { get; set; }

        public Rectangle Title { get; set; }

        public Rectangle SubText { get; set; }

        public Rectangle Status { get; set; }

        public string StatusText { get; set; } = "";

        public bool Vertical { get; set; }
    }

    private sealed class CommentView
    {
        public required ApprovalStep Step { get; init; }

        public required string Text { get; init; }

        public Rectangle Bounds { get; set; }

        public Rectangle TextBounds { get; set; }
    }

    private readonly record struct PartKey(string Kind, ApprovalStep Step);

    private WorkflowParts _parts = null!;
    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<StepView> _views = [];
    private readonly List<CommentView> _comments = [];
    private Rectangle _footer;
    private Rectangle _approve;
    private Rectangle _reject;
    private ApprovalStep? _pending;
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

    /// <summary>The Wisej "Update()" (send the state to the browser): lay out and repaint.</summary>
    private void UpdateView()
    {
        _layoutValid = false;
        Invalidate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (ApprovalTrail.mixin.theme, which uses the Stepper and Avatar colors)
    // ---------------------------------------------------------------------------------------------------------

    private static Color BackgroundColor => WorkflowDraw.Surface("ApprovalTrail.Background");

    private static Color CommentBackColor => WorkflowDraw.C("ApprovalTrail.CommentBackground", "#F4F5F9", WorkflowDraw.Mix(ModernTheme.System(KnownColor.Window), Color.White, 0.12f));

    private static readonly string[] s_avatarBack = ["#DDE4FF", "#D7F2ED", "#FFEAD2", "#F3DFF2", "#E5EDCD", "#DCEAF6"];
    private static readonly string[] s_avatarFore = ["#424BDB", "#008C92", "#B76320", "#9F4099", "#628125", "#28678D"];
    private static readonly string[] s_avatarBackDark = ["#2E3470", "#134843", "#4D3317", "#47264A", "#34411A", "#1C3A50"];
    private static readonly string[] s_avatarForeDark = ["#C3C9FF", "#8EE3D8", "#FFC48A", "#F0B6EC", "#C8E08C", "#A9D2F1"];

    internal static Color AvatarBack(int index) => WorkflowDraw.C("Avatar.Background" + index, s_avatarBack[index], s_avatarBackDark[index]);

    internal static Color AvatarFore(int index) => WorkflowDraw.C("Avatar.Foreground" + index, s_avatarFore[index], s_avatarForeDark[index]);

    private static Color StateColor(ApprovalState state) => state switch
    {
        ApprovalState.Approved => Stepper.SuccessColor,
        ApprovalState.Pending => Stepper.PrimaryColor,
        ApprovalState.Rejected => Stepper.ErrorColor,
        _ => Stepper.MutedColor,
    };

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
            int height = LayoutTrail(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                height = LayoutTrail(ClientSize.Width);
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

    private static Font StatusFont => WorkflowDraw.Mono(10);

    private string StatusText(ApprovalStep step)
        => Localize("State" + step.State) + (step.Date is { } date ? " · " + date.ToString("g", CultureInfo.CurrentCulture) : "");

    private int LayoutTrail(int width)
    {
        _views.Clear();
        _comments.Clear();
        _parts.Clear();
        Font font = Font;
        bool vertical = Orientation == Orientation.Vertical;
        bool rtl = RightToLeft == RightToLeft.Yes;
        Rectangle body = new(BodyPadding, BodyPadding, Math.Max(1, width - BodyPadding * 2), 0);
        Rectangle chain = new(body.X + 4, body.Y + 4, Math.Max(1, body.Width - 8), 0);
        int y = chain.Y;
        int count = Steps.Count;
        if (vertical)
        {
            foreach (ApprovalStep step in Steps)
            {
                StepView view = new() { Step = step, Vertical = true, StatusText = StatusText(step) };
                Rectangle item = new(chain.X + 4, y + 4, chain.Width - 8, 0);
                int textX = item.X + Portrait + 12;
                int textWidth = Math.Max(1, item.Right - textX);
                int ty = item.Y;
                view.Title = new Rectangle(textX, ty, textWidth, WorkflowDraw.Measure(step.Text, font, textWidth).Height);
                ty = view.Title.Bottom + 5;
                if (step.SubText.Length > 0)
                {
                    view.SubText = new Rectangle(textX, ty, textWidth, WorkflowDraw.Measure(step.SubText, font, textWidth).Height);
                    ty = view.SubText.Bottom + 5;
                }

                view.Status = new Rectangle(textX, ty, textWidth, WorkflowDraw.Measure("✓ " + view.StatusText, StatusFont, textWidth - 12).Height);
                ty = view.Status.Bottom;
                int itemHeight = Math.Max(Portrait, ty - item.Y);
                view.Portrait = new Rectangle(item.X, item.Y, Portrait, Portrait);
                if (rtl)
                {
                    view.Portrait = Mirror(view.Portrait, width);
                    view.Title = Mirror(view.Title, width);
                    view.SubText = Mirror(view.SubText, width);
                    view.Status = Mirror(view.Status, width);
                }

                _views.Add(view);
                y = item.Y + itemHeight + 4 + 16;
            }

            if (count > 0)
            {
                y -= 16;
            }
        }
        else if (count > 0)
        {
            int itemWidth = Math.Max(92, (chain.Width - 14 * (count - 1)) / count);
            int bottom = y;
            for (int i = 0; i < count; i++)
            {
                ApprovalStep step = Steps[i];
                StepView view = new() { Step = step, StatusText = StatusText(step) };
                int slot = rtl ? count - 1 - i : i;
                Rectangle item = new(chain.X + slot * (itemWidth + 14) + 4, y + 4, itemWidth - 8, 0);
                view.Portrait = new Rectangle(item.X + (item.Width - Portrait) / 2, item.Y, Portrait, Portrait);
                int ty = view.Portrait.Bottom + 6;
                view.Title = new Rectangle(item.X, ty, item.Width, WorkflowDraw.Measure(step.Text, font, item.Width).Height);
                ty = view.Title.Bottom + 5;
                if (step.SubText.Length > 0)
                {
                    view.SubText = new Rectangle(item.X, ty, item.Width, WorkflowDraw.Measure(step.SubText, font, item.Width).Height);
                    ty = view.SubText.Bottom + 5;
                }

                view.Status = new Rectangle(item.X, ty, item.Width, WorkflowDraw.Measure("✓ " + view.StatusText, StatusFont, item.Width - 12).Height);
                bottom = Math.Max(bottom, view.Status.Bottom + 4);
                _views.Add(view);
            }

            y = bottom;
        }

        y += 4; // chain padding
        foreach (StepView view in _views)
        {
            ApprovalStep step = view.Step;
            _parts.Add(new PartKey("step", step), view.Portrait, () => ProcessStepClick(step), toolTip: step.Text, radius: Portrait / 2);
        }

        if (ShowComments)
        {
            foreach (ApprovalStep step in Steps)
            {
                if (string.IsNullOrWhiteSpace(step.Comment))
                {
                    continue;
                }

                string text = step.Comment + " — " + step.Text;
                int commentWidth = body.Width - 8;
                int textHeight = WorkflowDraw.Measure(text, font, commentWidth - 24).Height;
                y += 14 + 2;
                CommentView comment = new() { Step = step, Text = text, Bounds = new Rectangle(body.X + 4, y, commentWidth, textHeight + 20) };
                comment.TextBounds = new Rectangle(comment.Bounds.X + 12, comment.Bounds.Y + 10, commentWidth - 24, textHeight);
                _comments.Add(comment);
                y = comment.Bounds.Bottom + 2;
                _parts.Add(new PartKey("comment", step), comment.Bounds, () => ProcessCommentClick(step), radius: 8);
            }
        }

        _pending = Steps.FirstOrDefault(s => s.State == ApprovalState.Pending);
        _footer = _approve = _reject = Rectangle.Empty;
        if (ShowActions && _pending is not null)
        {
            y += 14;
            _footer = new Rectangle(body.X, y, body.Width, 0);
            string approve = Localize("ApproveText");
            string reject = Localize("RejectText");
            Size approveSize = WorkflowDraw.Measure(approve, font);
            Size rejectSize = WorkflowDraw.Measure(reject, font);
            int buttonHeight = Math.Max(approveSize.Height, rejectSize.Height) + 14 + 2;
            int top = y + 1 + 12;
            int approveWidth = approveSize.Width + 26 + 2;
            int rejectWidth = rejectSize.Width + 26 + 2;
            if (rtl)
            {
                _approve = new Rectangle(body.X + 4, top, approveWidth, buttonHeight);
                _reject = new Rectangle(_approve.Right + 8, top, rejectWidth, buttonHeight);
            }
            else
            {
                _approve = new Rectangle(body.Right - 4 - approveWidth, top, approveWidth, buttonHeight);
                _reject = new Rectangle(_approve.X - 8 - rejectWidth, top, rejectWidth, buttonHeight);
            }

            _footer = new Rectangle(body.X, y, body.Width, 1 + 12 + buttonHeight + 4);
            y = _footer.Bottom;
            ApprovalStep pending = _pending;
            _parts.Add(new PartKey("reject", pending), _reject, () => ProcessRejected(pending), radius: 6);
            _parts.Add(new PartKey("approve", pending), _approve, () => ProcessApproved(pending), radius: 6);
        }

        _parts.Validate();
        return y + BodyPadding;
    }

    private static Rectangle Mirror(Rectangle r, int width) => r.IsEmpty ? r : new Rectangle(width - r.Right, r.Y, r.Width, r.Height);

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        PaintCard(e.Graphics);
    }

    /// <summary>The rounded card (background and border) over the whole bounds, also under the scroll bar.</summary>
    private void PaintCard(Graphics g)
    {
        WorkflowDraw.Prepare(g);
        RectangleF card = new(0, 0, Width, Height);
        WorkflowDraw.Fill(g, BackgroundColor, card, 10);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(Stepper.TrackColor, Enabled), card, 10, 1);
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
        bool rtl = RightToLeft == RightToLeft.Yes;
        foreach (StepView view in _views)
        {
            PaintPortrait(g, view, enabled);
            TextFormatFlags align = view.Vertical ? (rtl ? TextFormatFlags.Right : TextFormatFlags.Left) : TextFormatFlags.HorizontalCenter;
            WorkflowDraw.Text(g, view.Step.Text, font, view.Title, WorkflowDraw.Fade(Stepper.TextColor, enabled), WorkflowDraw.Wrap | align);
            WorkflowDraw.Text(g, view.Step.SubText, font, view.SubText, WorkflowDraw.Fade(Stepper.MutedColor, enabled), WorkflowDraw.Wrap | align);
            PaintStatus(g, view, enabled, align);
        }

        foreach (CommentView comment in _comments)
        {
            PartKey key = new("comment", comment.Step);
            Color back = CommentBackColor;
            if (_parts.IsHot(key))
            {
                back = WorkflowDraw.Mix(back, Stepper.PrimaryColor, _parts.IsPressed(key) ? 0.14f : 0.07f);
            }

            WorkflowDraw.Fill(g, WorkflowDraw.Fade(back, enabled), comment.Bounds, 8);
            WorkflowDraw.Text(g, comment.Text, font, comment.TextBounds, WorkflowDraw.Fade(Stepper.MutedColor, enabled), WorkflowDraw.Wrap | (rtl ? TextFormatFlags.Right : TextFormatFlags.Left));
            if (_parts.IsFocused(key) && ShowFocusCues)
            {
                WorkflowDraw.FocusRing(g, Stepper.PrimaryColor, comment.Bounds, 8);
            }
        }

        if (!_footer.IsEmpty && _pending is not null)
        {
            using (SolidBrush line = new(WorkflowDraw.Fade(Stepper.TrackColor, enabled)))
            {
                g.FillRectangle(line, _footer.X, _footer.Y, _footer.Width, 1);
            }

            PaintButton(g, new PartKey("reject", _pending), _reject, Localize("RejectText"), BackgroundColor, Stepper.TrackColor, Stepper.ErrorColor, enabled);
            PaintButton(g, new PartKey("approve", _pending), _approve, Localize("ApproveText"), Stepper.SuccessColor, Stepper.SuccessColor, Color.White, enabled);
        }

        g.Restore(saved);
        g.Clip = clip;
    }

    private void PaintPortrait(Graphics g, StepView view, bool enabled)
    {
        ApprovalStep step = view.Step;
        bool colored = step.State is not (ApprovalState.Waiting or ApprovalState.Skipped);
        int index = WorkflowDraw.ColorIndex(step.Text);
        Color back = colored ? AvatarBack(index) : WorkflowDraw.C("Avatar.Background", "#E5E8EF", "#343A4A");
        Color fore = colored ? AvatarFore(index) : WorkflowDraw.C("Avatar.Foreground", "#58627A", "#B4BDCE");
        PartKey key = new("step", step);
        if (_parts.IsHot(key))
        {
            back = WorkflowDraw.Mix(back, fore, _parts.IsPressed(key) ? 0.2f : 0.1f);
        }

        RectangleF r = view.Portrait;
        WorkflowDraw.Circle(g, WorkflowDraw.Fade(back, enabled), r);
        if (step.Image is { } image)
        {
            using Drawing.Drawing2D.GraphicsPath circle = new();
            circle.AddEllipse(RectangleF.Inflate(r, -4, -4));
            Region old = g.Clip;
            g.SetClip(circle, Drawing.Drawing2D.CombineMode.Intersect);
            WorkflowDraw.DrawImage(g, image, RectangleF.Inflate(r, -4, -4));
            g.Clip = old;
        }
        else
        {
            WorkflowDraw.Text(g, WorkflowDraw.Initials(step.Text), WorkflowDraw.Font(13), Rectangle.Round(r), WorkflowDraw.Fade(fore, enabled),
                WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        }

        if (step.State is ApprovalState.Approved or ApprovalState.Pending or ApprovalState.Rejected)
        {
            WorkflowDraw.Ring(g, WorkflowDraw.Fade(StateColor(step.State), enabled), r, 2);
        }

        if (_parts.IsFocused(key) && ShowFocusCues)
        {
            WorkflowDraw.Ring(g, Stepper.PrimaryColor, RectangleF.Inflate(r, 3, 3), 2);
        }
    }

    private static void PaintStatus(Graphics g, StepView view, bool enabled, TextFormatFlags align)
    {
        Color color = WorkflowDraw.Fade(StateColor(view.Step.State), enabled);
        Font font = StatusFont;
        bool marker = view.Step.State is ApprovalState.Approved or ApprovalState.Rejected or ApprovalState.Pending;
        Size size = WorkflowDraw.Measure(view.StatusText, font, view.Status.Width - (marker ? 12 : 0));
        int totalWidth = size.Width + (marker ? 12 : 0);
        int x = (align & TextFormatFlags.HorizontalCenter) != 0 ? view.Status.X + (view.Status.Width - totalWidth) / 2
            : (align & TextFormatFlags.Right) != 0 ? view.Status.Right - totalWidth : view.Status.X;
        if (marker)
        {
            RectangleF glyph = new(x, view.Status.Y + (font.Height - 9) / 2f, 9, 9);
            switch (view.Step.State)
            {
                case ApprovalState.Approved: WorkflowDraw.Check(g, color, glyph, 1.6f); break;
                case ApprovalState.Rejected: WorkflowDraw.Cross(g, color, RectangleF.Inflate(glyph, 2, 2), 1.6f); break;
                default: WorkflowDraw.Circle(g, color, RectangleF.Inflate(glyph, -2.5f, -2.5f)); break;
            }

            x += 12;
        }

        WorkflowDraw.Text(g, view.StatusText, font, new Rectangle(x, view.Status.Y, totalWidth - (marker ? 12 : 0) + 1, view.Status.Height), color, WorkflowDraw.Wrap);
    }

    private void PaintButton(Graphics g, PartKey key, Rectangle bounds, string text, Color back, Color border, Color fore, bool enabled)
    {
        if (_parts.IsHot(key))
        {
            back = WorkflowDraw.Mix(back, back.GetBrightness() > 0.6f ? Color.Black : Color.White, _parts.IsPressed(key) ? 0.12f : 0.06f);
        }

        WorkflowDraw.Fill(g, WorkflowDraw.Fade(back, enabled), bounds, 6);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(border, enabled), bounds, 6, 1);
        WorkflowDraw.Text(g, text, Font, bounds, WorkflowDraw.Fade(fore, enabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        if (_parts.IsFocused(key) && ShowFocusCues)
        {
            WorkflowDraw.FocusRing(g, Stepper.PrimaryColor, bounds, 6);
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

    protected override void OnFontChanged(EventArgs e)
    {
        UpdateView();
        base.OnFontChanged(e);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        UpdateView();
        base.OnRightToLeftChanged(e);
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

    private Rectangle ToClient(Rectangle r)
    {
        if (!r.IsEmpty)
        {
            r.Y -= _scrollBar.Value;
        }

        return r;
    }

    /// <summary>The portrait bounds of a step in client coordinates (tests, accessibility).</summary>
    internal Rectangle GetPortraitBounds(int index)
    {
        EnsureLayout();
        return ToClient(_views[index].Portrait);
    }

    /// <summary>The bounds of the comment of the <paramref name="index"/>-th commented step.</summary>
    internal Rectangle GetCommentBounds(int index)
    {
        EnsureLayout();
        return ToClient(_comments[index].Bounds);
    }

    /// <summary>The bounds of the approve (reject) button, empty when hidden.</summary>
    internal Rectangle GetActionBounds(bool approve)
    {
        EnsureLayout();
        return ToClient(approve ? _approve : _reject);
    }
}
