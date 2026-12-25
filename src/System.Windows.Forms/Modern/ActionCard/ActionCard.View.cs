// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the ActionCard: the layout and look of wisej.web.ActionCard.js / ActionCard.mixin.theme.
public partial class ActionCard
{
    private const int CardPadding = 14;
    private const int IconSize = 32;

    private readonly record struct ActionView(CardAction Action, Rectangle Bounds);

    private static readonly object s_headerKey = new();

    private WorkflowParts _parts = null!;
    private readonly List<ActionView> _actionViews = [];
    private Rectangle _card;
    private Rectangle _header;
    private Rectangle _icon;
    private Rectangle _title;
    private Rectangle _badge;
    private Rectangle _description;
    private Rectangle _meta;
    private Rectangle _content;
    private bool _layoutValid;
    private bool _positioning;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        // Click is raised by the header activation (after the Selectable toggle), not by any click on the card.
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        _parts = new WorkflowParts(this);
        Disposed += (s, e) => _parts.Dispose();
    }

    /// <summary>The Wisej "Update()" (send the state to the browser): lay out and repaint.</summary>
    private void UpdateView()
    {
        _layoutValid = false;
        Invalidate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (ActionCard.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    internal static Color BackgroundColor => WorkflowDraw.Surface("ActionCard.Background");

    internal static Color BorderColor => WorkflowDraw.C("ActionCard.Border", "#DFE4EF", "#3B4256");

    internal static Color TextColor => WorkflowDraw.C("ActionCard.Text", "#14213A", "#E5E9F2");

    internal static Color MutedColor => WorkflowDraw.C("ActionCard.Muted", "#8390A8", "#8D99B3");

    internal static Color DetailColor => WorkflowDraw.C("ActionCard.Detail", "#61718E", "#A3AEC4");

    internal static Color ShadowColor => WorkflowDraw.C("ActionCard.Shadow", "#D6DCE8", "#000000");

    internal static Color ActionColor => WorkflowDraw.C("ActionCard.Action", "#ECEFF3", WorkflowDraw.Mix(ModernTheme.System(KnownColor.Window), Color.White, 0.14f));

    internal static Color ToneColor(ActionCardTone tone) => tone switch
    {
        ActionCardTone.Primary => WorkflowDraw.C("ActionCard.Primary", "#4F46E5", "#6366F1"),
        ActionCardTone.Success => WorkflowDraw.C("ActionCard.Success", "#00A860", "#10B981"),
        ActionCardTone.Warning => WorkflowDraw.C("ActionCard.Warning", "#E57713", "#FBBF24"),
        ActionCardTone.Danger => WorkflowDraw.C("ActionCard.Danger", "#E63340", "#EF4444"),
        _ => WorkflowDraw.C("ActionCard.Neutral", "#64748B", "#A3AEC4"),
    };

    internal static Color SoftColor(ActionCardTone tone)
    {
        Color dark = WorkflowDraw.Mix(BackgroundColor, ToneColor(tone), 0.18f);
        return tone switch
        {
            ActionCardTone.Primary => WorkflowDraw.C("ActionCard.PrimarySoft", "#EEEDFF", dark),
            ActionCardTone.Success => WorkflowDraw.C("ActionCard.SuccessSoft", "#E8F9EF", dark),
            ActionCardTone.Warning => WorkflowDraw.C("ActionCard.WarningSoft", "#FFF1DF", dark),
            ActionCardTone.Danger => WorkflowDraw.C("ActionCard.DangerSoft", "#FFECEE", dark),
            _ => WorkflowDraw.C("ActionCard.NeutralSoft", "#F1F4F8", dark),
        };
    }

    private static Font TitleFont => WorkflowDraw.Font(14);

    private static Font MetaFont => WorkflowDraw.Mono(11);

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    private void EnsureLayout()
    {
        if (_layoutValid)
        {
            return;
        }

        _layoutValid = true;
        _parts.Clear();
        _actionViews.Clear();
        Font font = Font;
        bool rtl = RightToLeft == RightToLeft.Yes;
        _card = Elevation == ActionCardElevation.Raised ? new Rectangle(2, 1, Width - 4, Height - 5) : new Rectangle(0, 0, Width, Height);
        Rectangle inner = Rectangle.Inflate(_card, -(CardPadding + 1), -(CardPadding + 1));

        // Actions (right), measured first.
        List<(CardAction Action, Size Size)> buttons = [];
        int actionsWidth = 0;
        int actionsHeight = 0;
        foreach (CardAction action in VisibleActions())
        {
            Size text = WorkflowDraw.Measure(action.Text, font);
            int w = text.Width + 20 + (WorkflowDraw.Icon(action.Icon) is not null ? 20 : 0);
            int h = Math.Max(text.Height, 16) + 12;
            buttons.Add((action, new Size(w, h)));
            actionsWidth += w + (actionsWidth > 0 ? 6 : 0);
            actionsHeight = Math.Max(actionsHeight, h);
        }

        int headerWidth = Math.Max(0, inner.Width - (buttons.Count > 0 ? actionsWidth + 12 : 0));
        bool hasIcon = Icon.Length > 0;
        int textX = hasIcon ? IconSize + 12 : 0;
        int textWidth = Math.Max(1, headerWidth - textX);

        Size badge = Badge.Length > 0 ? WorkflowDraw.Measure(Badge, font) + new Size(14, 4) : Size.Empty;
        int titleWidth = Math.Max(1, textWidth - (badge.IsEmpty ? 0 : badge.Width + 8));
        int titleHeight = Title.Length > 0 ? WorkflowDraw.Measure(Title, TitleFont, titleWidth).Height : 0;
        int headingHeight = Math.Max(titleHeight, badge.Height);
        int y = 0;
        _title = new Rectangle(textX, y + (headingHeight - titleHeight) / 2, titleWidth, titleHeight);
        _badge = badge.IsEmpty ? Rectangle.Empty : new Rectangle(textX + textWidth - badge.Width, y + (headingHeight - badge.Height) / 2, badge.Width, badge.Height);
        y += headingHeight;
        _description = Rectangle.Empty;
        if (Description.Length > 0)
        {
            int h = WorkflowDraw.Measure(Description, font, textWidth).Height;
            y += y > 0 ? 4 : 0;
            _description = new Rectangle(textX, y, textWidth, h);
            y += h;
        }

        _meta = Rectangle.Empty;
        if (Meta.Length > 0)
        {
            int h = WorkflowDraw.Measure(Meta, MetaFont, textWidth).Height;
            y += y > 0 ? 4 : 0;
            _meta = new Rectangle(textX, y, textWidth, h);
            y += h;
        }

        int textHeight = y;
        int rowHeight = Math.Max(Math.Max(hasIcon ? IconSize : 0, textHeight), actionsHeight);
        int textTop = inner.Y + (rowHeight - textHeight) / 2;
        _title.Offset(inner.X, textTop);
        _badge.Offset(_badge.IsEmpty ? 0 : inner.X, _badge.IsEmpty ? 0 : textTop);
        _description.Offset(_description.IsEmpty ? 0 : inner.X, _description.IsEmpty ? 0 : textTop);
        _meta.Offset(_meta.IsEmpty ? 0 : inner.X, _meta.IsEmpty ? 0 : textTop);
        _icon = hasIcon ? new Rectangle(inner.X, inner.Y + (rowHeight - IconSize) / 2, IconSize, IconSize) : Rectangle.Empty;
        _header = new Rectangle(inner.X - 3, inner.Y - 3, headerWidth + 6, rowHeight + 6);

        int x = inner.Right - actionsWidth;
        foreach ((CardAction action, Size size) in buttons)
        {
            Rectangle bounds = new(x, inner.Y + (rowHeight - size.Height) / 2, size.Width, size.Height);
            _actionViews.Add(new ActionView(action, bounds));
            x += size.Width + 6;
        }

        _content = Rectangle.Empty;
        if (Content is { IsDisposed: false } content)
        {
            _content = new Rectangle(inner.X, inner.Y + rowHeight + 10, inner.Width, Math.Max(0, Math.Min(content.Height, inner.Bottom - (inner.Y + rowHeight + 10))));
        }

        if (rtl)
        {
            _header = Mirror(_header);
            _icon = Mirror(_icon);
            _title = Mirror(_title);
            _badge = Mirror(_badge);
            _description = Mirror(_description);
            _meta = Mirror(_meta);
            for (int i = 0; i < _actionViews.Count; i++)
            {
                _actionViews[i] = _actionViews[i] with { Bounds = Mirror(_actionViews[i].Bounds) };
            }
        }

        _parts.Add(s_headerKey, _header, ProcessExecute, radius: 3);
        foreach (ActionView view in _actionViews)
        {
            CardAction action = view.Action;
            _parts.Add(action, view.Bounds, () => ProcessActionClick(action), enabled: IsActionEnabled(action), radius: 4);
        }

        _parts.Validate();
        PositionContent();
    }

    private Rectangle Mirror(Rectangle r) => r.IsEmpty ? r : new Rectangle(Width - r.Right, r.Y, r.Width, r.Height);

    private void PositionContent()
    {
        if (Content is { IsDisposed: false } content && !_content.IsEmpty)
        {
            _positioning = true;
            try
            {
                content.Bounds = new Rectangle(_content.X, _content.Y, _content.Width, content.Height);
            }
            finally
            {
                _positioning = false;
            }
        }
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        e.Control!.Resize += OnContentResize;
        base.OnControlAdded(e);
        UpdateView();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        e.Control!.Resize -= OnContentResize;
        base.OnControlRemoved(e);
        UpdateView();
    }

    private void OnContentResize(object? sender, EventArgs e)
    {
        if (!_positioning)
        {
            UpdateView();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        bool enabled = Enabled;
        Font font = Font;
        if (Elevation == ActionCardElevation.Raised)
        {
            // box-shadow: 0 2px 7px: a few translucent layers.
            Color shadow = ShadowColor;
            for (int i = 3; i >= 1; i--)
            {
                RectangleF layer = new(_card.X - i + 1, _card.Y + 2 - i + 1, _card.Width + (i - 1) * 2, _card.Height + (i - 1) * 2);
                WorkflowDraw.Fill(g, WorkflowDraw.Alpha(shadow, ModernTheme.IsDark ? 0.18f : 0.32f), layer, 10 + i);
            }
        }

        Color back = BackgroundColor;
        if (_parts.IsHot(s_headerKey))
        {
            back = WorkflowDraw.Mix(back, ToneColor(ActionCardTone.Primary), _parts.IsPressed(s_headerKey) ? 0.06f : 0.03f);
        }

        Color border = Selected ? ToneColor(ActionCardTone.Primary) : BorderColor;
        WorkflowDraw.Fill(g, back, _card, 10);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(border, enabled), _card, 10, Selected ? 1.5f : 1);

        if (!_icon.IsEmpty)
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Fade(SoftColor(IconTone), enabled), _icon, 8);
            RectangleF glyph = RectangleF.Inflate(_icon, -6, -6);
            if (WorkflowDraw.Icon(Icon) is { } image)
            {
                WorkflowDraw.DrawImage(g, image, glyph);
            }
            else
            {
                PaintFallbackIcon(g, WorkflowDraw.Fade(ToneColor(IconTone), enabled), RectangleF.Inflate(glyph, -2, -2));
            }
        }

        TextFormatFlags start = RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right : TextFormatFlags.Left;
        WorkflowDraw.Text(g, Title, TitleFont, _title, WorkflowDraw.Fade(TextColor, enabled), WorkflowDraw.Wrap | start);
        if (!_badge.IsEmpty)
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Fade(SoftColor(BadgeTone), enabled), _badge, 8);
            WorkflowDraw.Text(g, Badge, font, _badge, WorkflowDraw.Fade(ToneColor(BadgeTone), enabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        }

        WorkflowDraw.Text(g, Description, font, _description, WorkflowDraw.Fade(DetailColor, enabled), WorkflowDraw.Wrap | start);
        WorkflowDraw.Text(g, Meta, MetaFont, _meta, WorkflowDraw.Fade(MutedColor, enabled), WorkflowDraw.Wrap | start);
        if (_parts.IsFocused(s_headerKey) && ShowFocusCues)
        {
            WorkflowDraw.Stroke(g, ToneColor(ActionCardTone.Primary), _header, 3, 1);
        }

        foreach (ActionView view in _actionViews)
        {
            PaintAction(g, view, font, enabled);
        }
    }

    internal static void PaintFallbackIcon(Graphics g, Color color, RectangleF r)
    {
        // Theme icon names ("icon-...", font icons) have no image here: a neutral "item" glyph in the tone color.
        WorkflowDraw.Stroke(g, color, r, 3, 1.6f);
        using Pen pen = WorkflowDraw.GlyphPen(color, 1.6f);
        float x = r.X + r.Width * 0.3f, right = r.Right - r.Width * 0.28f;
        g.DrawLine(pen, x, r.Y + r.Height * 0.38f, right, r.Y + r.Height * 0.38f);
        g.DrawLine(pen, x, r.Y + r.Height * 0.62f, right - r.Width * 0.15f, r.Y + r.Height * 0.62f);
    }

    private void PaintAction(Graphics g, ActionView view, Font font, bool enabled)
    {
        CardAction action = view.Action;
        bool actionEnabled = enabled && IsActionEnabled(action);
        Color back = action.Primary ? ToneColor(ActionCardTone.Primary) : ActionColor;
        Color fore = action.Primary ? Color.White : TextColor;
        if (_parts.IsHot(action))
        {
            back = WorkflowDraw.Mix(back, action.Primary || ModernTheme.IsDark ? Color.Black : Color.Black, _parts.IsPressed(action) ? 0.16f : 0.08f);
        }

        WorkflowDraw.Fill(g, WorkflowDraw.Fade(back, actionEnabled), view.Bounds, 4);
        Rectangle text = view.Bounds;
        if (WorkflowDraw.Icon(action.Icon) is { } image)
        {
            WorkflowDraw.DrawImage(g, image, new RectangleF(text.X + 10, text.Y + (text.Height - 16) / 2f, 16, 16));
            text = new Rectangle(text.X + 20, text.Y, text.Width - 20, text.Height);
        }

        WorkflowDraw.Text(g, action.Text, font, text, WorkflowDraw.Fade(fore, actionEnabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        if (_parts.IsFocused(action) && ShowFocusCues)
        {
            WorkflowDraw.FocusRing(g, ToneColor(ActionCardTone.Primary), view.Bounds, 4);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        _layoutValid = false;
        base.OnResize(e);
        EnsureLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (!_positioning)
        {
            _layoutValid = false;
            EnsureLayout();
        }

        base.OnLayout(levent);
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

    /// <summary>The bounds of the header (click target) in client coordinates (tests, accessibility).</summary>
    internal Rectangle GetHeaderBounds()
    {
        EnsureLayout();
        return _header;
    }

    /// <summary>The bounds of an action button in client coordinates.</summary>
    internal Rectangle GetActionBounds(int index)
    {
        EnsureLayout();
        CardAction action = Actions[index];
        return _actionViews.FirstOrDefault(v => ReferenceEquals(v.Action, action)).Bounds;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Commands of the actions
    // ---------------------------------------------------------------------------------------------------------

    private CommandListener? _commands;
    private INotifyPropertyChanged? _observedItem;

    /// <summary>The record of the card in an <see cref="ActionCardList"/>.</summary>
    internal object? Record { get; set; }

    /// <summary>What the member names of the actions refer to, and the parameter of their commands.</summary>
    private object CommandItem => Record ?? DataContext ?? this;

    /// <summary>The actions that their <see cref="CardAction.VisibleMember"/> does not hide.</summary>
    private IEnumerable<CardAction> VisibleActions()
    {
        // The layout asks for the actions first: this is where the card starts to listen to what they depend on.
        _commands?.Release();
        ObserveItem(Record is null && Actions.Any(a => a.Commands is not null) ? CommandItem as INotifyPropertyChanged : null);
        return Actions.Where(IsActionVisible);
    }

    internal bool IsActionVisible(CardAction action)
        => action.Commands is not { VisibleMember.Length: > 0 } settings || DataGridViewColumnCommands.IsTrue(null, CommandItem, settings.VisibleMember);

    /// <summary>Whether the user can run an action: it is enabled, and so is its command.</summary>
    internal bool IsActionEnabled(CardAction action)
    {
        if (!action.Enabled || action.Commands is not { IsSet: true } settings)
        {
            return action.Enabled;
        }

        object item = CommandItem;
        if (!DataGridViewColumnCommands.IsTrue(null, item, settings.EnabledMember))
        {
            return false;
        }

        if (settings.GetCommand(null, item) is not { } command)
        {
            return true;
        }

        if (!IsDisposed)
        {
            (_commands ??= new CommandListener(UpdateView)).Listen(command);
        }

        return command.CanExecute(settings.GetParameter(null, item));
    }

    private void ExecuteCommand(CardAction action, object item)
    {
        if (action.Commands is { } settings && DataGridViewColumnCommands.IsTrue(null, item, settings.EnabledMember))
        {
            CommandListener.Execute(settings.GetCommand(null, item), settings.GetParameter(null, item));
        }
    }

    private void ObserveItem(INotifyPropertyChanged? item)
    {
        if (!ReferenceEquals(_observedItem, item))
        {
            _observedItem?.PropertyChanged -= OnItemPropertyChanged;
            _observedItem = item;
            _observedItem?.PropertyChanged += OnItemPropertyChanged;
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (NTDispatcher.IsUIThread)
        {
            UpdateView();
        }
        else
        {
            NTDispatcher.Post(UpdateView);
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        UpdateView();
        base.OnDataContextChanged(e);
    }

    private void ReleaseCommands()
    {
        _commands?.Release();
        ObserveItem(null);
    }
}
