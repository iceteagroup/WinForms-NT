// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing.Drawing2D;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT rendering and interaction of KanbanBoard (the wisej.web.KanbanBoard.js widget and the
// KanbanBoard.mixin.theme appearances): lanes with a tone dot heading and a count, cards painted with SDM, a
// per-lane vertical scroll bar, a horizontal board scroll bar, drag and drop with a lifted preview and a
// placeholder, keyboard navigation and Alt+arrow moves.
public partial class KanbanBoard
{
    private const int StripPadding = 4;
    private const int LaneGap = 16;
    private const int HeadingHeight = 24;
    private const int SectionGap = 8;
    private const int CardGap = 8;
    private const int BodyPadding = 2;
    private const int CardPadding = 12;
    private const int CardMinHeight = 66;
    private const int CardRadius = 9;
    private const int MoreHeight = 28;
    private const int AvatarSize = 24;
    private const int AutoScrollMargin = 28;

    private sealed class Lane
    {
        public KanbanColumn Column;
        public int Index;
        public int Count;
        public int More;
        public readonly List<Card> Cards = new();
        public Rectangle Bounds;
        public Rectangle Header;
        public Rectangle Body;
        public Rectangle MoreButton;
        public int ContentHeight;
        public PlanningScrollBar Scroll;
    }

    private sealed class Card
    {
        public object Record;
        public int Index;
        public string Title, Tag, Avatar, Meta;
        public MeterTone Tone;
        public double? Progress;
        public int Height;
        public int Top;        // display top inside the lane content (drag aware)
        public bool Hidden;    // the card being dragged
    }

    private sealed class DragState
    {
        public Card Card;
        public Lane Source;
        public Point Start;
        public Point Offset;
        public Point Location;
        public bool Active;
        public Lane Target;
        public int Position;   // position among the target lane cards (without the dragged card)
        public int Index;      // destination index for MoveCard
        public Size Size;
    }

    private readonly List<Lane> _lanes = new();
    private PlanningScrollBar _hScroll;
    private PlanningScrollBar _scrollTracking;
    private bool _dataValid;
    private object _focusRecord;
    private object _hoverRecord;
    private object _pressedRecord;
    private Lane _hoverMore;
    private Lane _pressedMore;
    private DragState _drag;
    private Font _metaFont;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        _hScroll = new PlanningScrollBar(vertical: false, this) { SmallChange = 60 };
        _hScroll.ValueChanged += () => { Arrange(); Invalidate(); };
    }

    #region Colors

    private static Color TextColor => ModernTheme.Get("KanbanBoard.Text", "#14213A", "#E6E9F2");
    private static Color MutedColor => ModernTheme.Get("KanbanBoard.Muted", "#8793AC", "#8B95AB");
    private static Color BorderColor => ModernTheme.Get("KanbanBoard.Border", "#DFE4EF", "#363D50");
    private static Color CardColor => ModernTheme.Get("KanbanBoard.Card", "#FFFFFF", "#1E2433");
    private static Color PrimaryColor => ModernTheme.Get("KanbanBoard.Primary", "#4F46E5", "#8B85FF");
    private static Color HoverColor => ModernTheme.Get("KanbanBoard.Hover", "#F6F7FF", "#262D40");
    private static Color DropColor => ModernTheme.Get("KanbanBoard.Drop", "#EEEDFF", "#2B2A52");
    private static Color ProgressTrackColor => ModernTheme.Get("KanbanBoard.ProgressTrack", "#E9ECF4", "#2C3345");
    private static Color AvatarColor => ModernTheme.Get("KanbanBoard.Avatar", "#E4E5FF", "#2E2C5C");

    private static Color ToneColor(MeterTone tone) => tone switch
    {
        MeterTone.Primary => PrimaryColor,
        MeterTone.Success => ModernTheme.Get("KanbanBoard.Success", "#00AE60", "#2BC47E"),
        MeterTone.Warning => ModernTheme.Get("KanbanBoard.Warning", "#F58D24", "#F7A04B"),
        MeterTone.Danger => ModernTheme.Get("KanbanBoard.Danger", "#EF3340", "#F2606B"),
        _ => ModernTheme.Get("KanbanBoard.Neutral", "#8994A9", "#8B95AB"),
    };

    private static (Color Back, Color Text) TagColors(MeterTone tone) => tone switch
    {
        MeterTone.Primary => (ModernTheme.Get("KanbanBoard.Tag.Primary", "#EEEDFF", "#2E2C5C"), PrimaryColor),
        MeterTone.Success => (ModernTheme.Get("KanbanBoard.Tag.Success", "#DEF6EB", "#173D2C"), ToneColor(tone)),
        MeterTone.Warning => (ModernTheme.Get("KanbanBoard.Tag.Warning", "#FFF0DF", "#4A3420"), ToneColor(tone)),
        MeterTone.Danger => (ModernTheme.Get("KanbanBoard.Tag.Danger", "#FFE7EA", "#4A2328"), ToneColor(tone)),
        _ => (ModernTheme.Get("KanbanBoard.Tag.Neutral", "#EEF0F6", "#2C3345"), TextColor),
    };

    #endregion

    #region Layout

    private Font MetaFont => _metaFont ??= PlanningGraphics.Mono(8f);

    private int TitleHeight => Font.Height;

    private int MetaHeight => MetaFont.Height;

    private int FootHeight => Math.Max(AvatarSize, MetaHeight + 4);

    private void InvalidateLayout()
    {
        _dataValid = false;
        if (IsHandleCreated)
        {
            Arrange();
        }

        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _metaFont?.Dispose();
        _metaFont = null;
        base.OnFontChanged(e);
        InvalidateLayout();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Arrange();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InvalidateLayout();
    }

    /// <summary>Reads the bound records into lanes and cards (the BuildData snapshot of the web control).</summary>
    private void BuildLanes()
    {
        _dataValid = true;
        Dictionary<KanbanColumn, int> scroll = _lanes.Where(l => l.Scroll is not null).ToDictionary(l => l.Column, l => l.Scroll.Value);
        foreach (Lane old in _lanes)
        {
            old.Scroll?.Detach();
        }

        _lanes.Clear();
        try
        {
            ValidateRecords(boundList);
            ValidateColumns();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Duplicate column values or invalid records: nothing can be displayed (the web control threw while rendering).
            return;
        }

        int index = 0;
        foreach (KanbanColumn column in Columns)
        {
            List<object> records = Records(column);
            List<object> shown = records.Take(expanded.Contains(column) ? int.MaxValue : MaxVisibleCards).ToList();
            Lane lane = new() { Column = column, Index = index++, Count = records.Count, More = records.Count - shown.Count };
            lane.Scroll = new PlanningScrollBar(vertical: true, this);
            Lane captured = lane;
            lane.Scroll.ValueChanged += () => { PlaceTemplates(captured); Invalidate(); };
            for (int i = 0; i < shown.Count; i++)
            {
                object record = shown[i];
                object tone = Read(record, TagToneMember);
                MeterTone toneValue = tone != null && Enum.TryParse(Convert.ToString(tone, CultureInfo.InvariantCulture), true, out MeterTone parsed) && parsed.IsDefined() ? parsed : MeterTone.Neutral;
                object progressValue = ProgressMember.Length == 0 ? null : Read(record, ProgressMember);
                double? progress = progressValue == null ? null : Convert.ToDouble(progressValue, CultureInfo.InvariantCulture);
                if (progress.HasValue && !progress.Value.IsFinite())
                {
                    progress = null;
                }

                Card card = new()
                {
                    Record = record,
                    Index = i,
                    Title = Convert.ToString(Read(record, TitleMember), CultureInfo.CurrentCulture),
                    Tag = Convert.ToString(Read(record, TagMember), CultureInfo.CurrentCulture),
                    Tone = toneValue,
                    Avatar = Convert.ToString(Read(record, AvatarMember), CultureInfo.CurrentCulture),
                    Meta = Convert.ToString(Read(record, MetaMember), CultureInfo.CurrentCulture),
                    Progress = progress,
                };
                card.Height = MeasureCard(card);
                lane.Cards.Add(card);
            }

            if (scroll.TryGetValue(column, out int value))
            {
                lane.Scroll.SetRange(int.MaxValue / 2, 1);
                lane.Scroll.Value = value;
            }

            _lanes.Add(lane);
        }

        if (_focusRecord is not null && FindCard(_focusRecord).Card is null)
        {
            _focusRecord = null;
        }
    }

    private int MeasureCard(Card card)
    {
        if (templates.TryGetValue(card.Record, out UserControl template))
        {
            return Math.Max(CardMinHeight, template.Height + 2 * CardPadding);
        }

        int height = 2 * CardPadding + TitleHeight;
        if (card.Progress.HasValue)
        {
            height += SectionGap + 4;
        }

        if (!string.IsNullOrEmpty(card.Meta))
        {
            height += SectionGap + MetaHeight;
        }

        if (!string.IsNullOrEmpty(card.Tag) || !string.IsNullOrEmpty(card.Avatar))
        {
            height += SectionGap + FootHeight;
        }

        return Math.Max(CardMinHeight, height);
    }

    private void EnsureLayout()
    {
        if (!_dataValid)
        {
            BuildLanes();
            Arrange();
        }
    }

    /// <summary>Computes the lane rectangles (client coordinates), the scroll ranges and the template bounds.</summary>
    private void Arrange()
    {
        if (!_dataValid)
        {
            BuildLanes();
        }

        Rectangle client = ClientRectangle;
        int count = _lanes.Count;
        int gaps = Math.Max(0, count - 1) * LaneGap;
        int laneWidth = AutoSizeColumns && count > 0 ? Math.Max(ColumnWidth, (client.Width - 2 * StripPadding - gaps) / count) : ColumnWidth;
        int total = 2 * StripPadding + count * laneWidth + gaps;
        int thickness = PlanningScrollBar.Thickness;
        bool horizontal = total > client.Width && client.Width > 0;
        int viewHeight = client.Height - (horizontal ? thickness : 0);
        _hScroll.SetRange(total, client.Width);
        _hScroll.Bounds = horizontal ? new Rectangle(0, client.Height - thickness, client.Width, thickness) : Rectangle.Empty;

        int x = StripPadding - _hScroll.Value;
        foreach (Lane lane in _lanes)
        {
            lane.Bounds = new Rectangle(x, StripPadding, laneWidth, Math.Max(0, viewHeight - 2 * StripPadding));
            lane.Header = new Rectangle(x, StripPadding, laneWidth, HeadingHeight);
            int bodyTop = lane.Header.Bottom + SectionGap;
            int moreSpace = lane.More > 0 ? MoreHeight + SectionGap : 0;
            lane.Body = new Rectangle(x, bodyTop, laneWidth, Math.Max(60, lane.Bounds.Bottom - bodyTop - moreSpace));
            lane.MoreButton = lane.More > 0 ? new Rectangle(x, lane.Body.Bottom + SectionGap, laneWidth, MoreHeight) : Rectangle.Empty;
            ArrangeCards(lane);
            x += laneWidth + LaneGap;
        }
    }

    /// <summary>Stacks the cards of a lane (leaving out the dragged card and leaving room for the placeholder).</summary>
    private void ArrangeCards(Lane lane)
    {
        int y = BodyPadding;
        int position = 0;
        foreach (Card card in lane.Cards)
        {
            card.Hidden = _drag is { Active: true } && ReferenceEquals(_drag.Card, card);
            if (card.Hidden)
            {
                continue;
            }

            if (_drag is { Active: true } && _drag.Target == lane && _drag.Position == position)
            {
                y += _drag.Size.Height + CardGap;
            }

            card.Top = y;
            y += card.Height + CardGap;
            position++;
        }

        if (_drag is { Active: true } && _drag.Target == lane && _drag.Position >= position)
        {
            y += _drag.Size.Height + CardGap;
        }

        lane.ContentHeight = y - CardGap + BodyPadding;
        lane.Scroll.SetRange(lane.ContentHeight, lane.Body.Height);
        int thickness = PlanningScrollBar.Thickness;
        lane.Scroll.Bounds = lane.Scroll.IsNeeded ? new Rectangle(lane.Body.Right - thickness, lane.Body.Y, thickness, lane.Body.Height) : Rectangle.Empty;
        PlaceTemplates(lane);
    }

    private int CardWidth(Lane lane) => lane.Body.Width - 2 * BodyPadding - (lane.Scroll.IsNeeded ? PlanningScrollBar.Thickness + 2 : 0);

    private Rectangle CardBounds(Lane lane, Card card)
        => new(lane.Body.X + BodyPadding, lane.Body.Y + card.Top - lane.Scroll.Value, CardWidth(lane), card.Height);

    private Rectangle PlaceholderBounds(Lane lane)
    {
        int y = BodyPadding;
        int position = 0;
        foreach (Card card in lane.Cards)
        {
            if (card.Hidden)
            {
                continue;
            }

            if (position == _drag.Position)
            {
                break;
            }

            y = card.Top + card.Height + CardGap;
            position++;
        }

        return new Rectangle(lane.Body.X + BodyPadding, lane.Body.Y + y - lane.Scroll.Value, CardWidth(lane), _drag.Size.Height);
    }

    /// <summary>Positions the custom card templates of a lane over their cards (hidden when not entirely visible).</summary>
    private void PlaceTemplates(Lane lane)
    {
        if (templates.Count == 0)
        {
            return;
        }

        foreach (Card card in lane.Cards)
        {
            if (!templates.TryGetValue(card.Record, out UserControl template))
            {
                continue;
            }

            Rectangle bounds = CardBounds(lane, card);
            bool visible = !card.Hidden && lane.Body.Contains(bounds) && ClientRectangle.IntersectsWith(bounds);
            if (visible)
            {
                template.Bounds = Rectangle.Inflate(bounds, -CardPadding, -CardPadding);
            }

            template.Visible = visible;
        }
    }

    /// <summary>The bounds of the card of <paramref name="record"/> in client coordinates (tests).</summary>
    internal Rectangle GetCardBounds(object record)
    {
        EnsureLayout();
        (Lane lane, Card card) = FindCard(record);
        return card is null ? Rectangle.Empty : CardBounds(lane, card);
    }

    /// <summary>The bounds of the "+ N more" button of a column (tests).</summary>
    internal Rectangle GetMoreButtonBounds(KanbanColumn column)
    {
        EnsureLayout();
        return _lanes.FirstOrDefault(l => l.Column == column)?.MoreButton ?? Rectangle.Empty;
    }

    private (Lane Lane, Card Card) FindCard(object record)
    {
        foreach (Lane lane in _lanes)
        {
            foreach (Card card in lane.Cards)
            {
                if (ReferenceEquals(card.Record, record))
                {
                    return (lane, card);
                }
            }
        }

        return default;
    }

    private (Lane Lane, Card Card, bool More) HitTest(Point p)
    {
        foreach (Lane lane in _lanes)
        {
            if (lane.MoreButton.Contains(p))
            {
                return (lane, null, true);
            }

            if (!lane.Body.Contains(p))
            {
                continue;
            }

            foreach (Card card in VisibleCards(lane))
            {
                if (CardBounds(lane, card).Contains(p))
                {
                    return (lane, card, false);
                }
            }

            return (lane, null, false);
        }

        return default;
    }

    /// <summary>The cards of a lane that intersect its body viewport (binary search on the stacked tops).</summary>
    private IEnumerable<Card> VisibleCards(Lane lane)
    {
        int top = lane.Scroll.Value;
        int bottom = top + lane.Body.Height;
        List<Card> cards = lane.Cards;
        int lo = 0, hi = cards.Count - 1, first = cards.Count;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (cards[mid].Top + cards[mid].Height >= top)
            {
                first = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }

        for (int i = Math.Max(0, first - 1); i < cards.Count; i++)
        {
            Card card = cards[i];
            if (card.Hidden)
            {
                continue;
            }

            if (card.Top > bottom)
            {
                break;
            }

            if (card.Top + card.Height >= top)
            {
                yield return card;
            }
        }
    }

    #endregion

    #region Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        PlanningGraphics.Smooth(g);
        Rectangle clip = e.ClipRectangle;
        foreach (Lane lane in _lanes)
        {
            if (lane.Bounds.Right < clip.Left || lane.Bounds.Left > clip.Right)
            {
                continue;
            }

            PaintHeading(g, lane);
            PaintBody(g, lane);
            if (lane.More > 0)
            {
                PaintMore(g, lane);
            }
        }

        _hScroll.Paint(g);
        if (_drag is { Active: true })
        {
            Rectangle ghost = new(new Point(_drag.Location.X - _drag.Offset.X, _drag.Location.Y - _drag.Offset.Y), _drag.Size);
            PlanningGraphics.Shadow(g, ghost, CardRadius, Color.Black, 8);
            PaintCard(g, _drag.Card, ghost, hovered: false, focused: false);
        }

        if (!Enabled)
        {
            using SolidBrush veil = new(PlanningGraphics.WithAlpha(NTTheme.Resolve(BackColor), 0.45f));
            g.FillRectangle(veil, ClientRectangle);
        }
    }

    private void PaintHeading(Graphics g, Lane lane)
    {
        Rectangle r = Rectangle.Inflate(lane.Header, -2, -2);
        KanbanColumn column = lane.Column;
        PlanningGraphics.FillCircle(g, ToneColor(column.Tone), new PointF(r.X + 4, r.Y + r.Height / 2f), 4);
        string count = lane.Count.ToString(CultureInfo.CurrentCulture) + (column.WipLimit > 0 ? " / " + column.WipLimit.ToString(CultureInfo.CurrentCulture) : "");
        Size countSize = PlanningGraphics.Measure(count, MetaFont);
        bool full = column.WipLimit > 0 && lane.Count >= column.WipLimit;
        Rectangle countBounds = new(r.Right - countSize.Width, r.Y, countSize.Width, r.Height);
        PlanningGraphics.Text(g, count, MetaFont, countBounds, full ? ToneColor(MeterTone.Warning) : MutedColor);
        Rectangle title = new(r.X + 16, r.Y, countBounds.X - 8 - (r.X + 16), r.Height);
        PlanningGraphics.Text(g, column.Text, Font, title, TextColor);
    }

    private void PaintBody(Graphics g, Lane lane)
    {
        if (_drag is { Active: true } && _drag.Target == lane)
        {
            PlanningGraphics.FillRound(g, DropColor, lane.Body, 6);
        }

        GraphicsState state = g.Save();
        g.SetClip(lane.Body, System.Drawing.Drawing2D.CombineMode.Intersect);
        Card hover = null;
        foreach (Card card in VisibleCards(lane))
        {
            bool focused = Focused && ReferenceEquals(card.Record, _focusRecord);
            bool hovered = _drag is not { Active: true } && ReferenceEquals(card.Record, _hoverRecord);
            if (hovered)
            {
                hover = card;
            }

            PaintCard(g, card, CardBounds(lane, card), hovered, focused);
        }

        if (_drag is { Active: true } && _drag.Target == lane)
        {
            Rectangle placeholder = PlaceholderBounds(lane);
            PlanningGraphics.FillRound(g, DropColor, placeholder, CardRadius);
            PlanningGraphics.DrawRound(g, PrimaryColor, 1, placeholder, CardRadius, DashStyle.Dash);
        }

        g.Restore(state);
        lane.Scroll.Paint(g);
    }

    private void PaintCard(Graphics g, Card card, Rectangle r, bool hovered, bool focused)
    {
        PlanningGraphics.FillRound(g, hovered ? HoverColor : CardColor, r, CardRadius);
        PlanningGraphics.DrawRound(g, focused ? PrimaryColor : BorderColor, focused ? 2 : 1, r, CardRadius);
        if (templates.ContainsKey(card.Record))
        {
            return;
        }

        Rectangle inner = Rectangle.Inflate(r, -CardPadding, -CardPadding);
        int y = inner.Y;
        PlanningGraphics.Text(g, card.Title, Font, new Rectangle(inner.X, y, inner.Width, TitleHeight), TextColor);
        y += TitleHeight;
        if (card.Progress.HasValue)
        {
            y += SectionGap;
            Rectangle track = new(inner.X, y, inner.Width, 4);
            PlanningGraphics.FillRound(g, ProgressTrackColor, track, 2);
            double value = Math.Round(Math.Clamp(card.Progress.Value, 0, 100));
            PlanningGraphics.FillRound(g, PrimaryColor, new RectangleF(track.X, track.Y, (float)(track.Width * value / 100), track.Height), 2);
            y += 4;
        }

        if (!string.IsNullOrEmpty(card.Meta))
        {
            y += SectionGap;
            PlanningGraphics.Text(g, card.Meta, MetaFont, new Rectangle(inner.X, y, inner.Width, MetaHeight), MutedColor);
            y += MetaHeight;
        }

        if (!string.IsNullOrEmpty(card.Tag) || !string.IsNullOrEmpty(card.Avatar))
        {
            y += SectionGap;
            int foot = FootHeight;
            int right = inner.Right;
            if (!string.IsNullOrEmpty(card.Avatar))
            {
                RectangleF avatar = new(inner.Right - AvatarSize, y + (foot - AvatarSize) / 2f, AvatarSize, AvatarSize);
                PlanningGraphics.FillRound(g, AvatarColor, avatar, AvatarSize / 2f);
                PlanningGraphics.Text(g, PlanningGraphics.Initials(card.Avatar), MetaFont, Rectangle.Round(avatar), PrimaryColor,
                    PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
                right = (int)avatar.X - 6;
            }

            if (!string.IsNullOrEmpty(card.Tag))
            {
                (Color back, Color text) = TagColors(card.Tone);
                Size size = PlanningGraphics.Measure(card.Tag, MetaFont);
                int height = MetaHeight + 4;
                Rectangle chip = new(inner.X, y + (foot - height) / 2, Math.Min(size.Width + 16, right - inner.X), height);
                PlanningGraphics.FillRound(g, back, chip, 8);
                PlanningGraphics.Text(g, card.Tag, MetaFont, Rectangle.Inflate(chip, -8, 0), text);
            }
        }
    }

    private void PaintMore(Graphics g, Lane lane)
    {
        Rectangle r = lane.MoreButton;
        if (_hoverMore == lane)
        {
            PlanningGraphics.FillRound(g, HoverColor, r, 3);
        }

        string text = string.Format(CultureInfo.CurrentCulture, ControlText.Get(lane.More == 1 ? "KanbanBoardDefaultMoreItemText" : "KanbanBoardDefaultMoreItemsText", lane.More == 1 ? MoreItemText : MoreItemsText), lane.More);
        PlanningGraphics.Text(g, text, Font, r, MutedColor, PlanningGraphics.SingleLine | TextFormatFlags.HorizontalCenter);
    }

    #endregion

    #region Mouse

    private PlanningScrollBar ScrollBarAt(Point p)
    {
        if (_hScroll.Contains(p))
        {
            return _hScroll;
        }

        foreach (Lane lane in _lanes)
        {
            if (lane.Scroll.Contains(p))
            {
                return lane.Scroll;
            }
        }

        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        EnsureLayout();
        if (CanFocus && !Focused)
        {
            Focus();
        }

        if (ScrollBarAt(e.Location) is PlanningScrollBar bar)
        {
            _scrollTracking = bar;
            bar.OnMouseDown(e.Location, e.Button);
            Capture = true;
            return;
        }

        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        (Lane lane, Card card, bool more) = HitTest(e.Location);
        if (more)
        {
            _pressedMore = lane;
            return;
        }

        if (card is null)
        {
            return;
        }

        SetFocusCard(card.Record);
        if (e.Clicks >= 2)
        {
            _pressedRecord = null;
            OnCardDoubleClick(new KanbanCardEventArgs(card.Record, lane.Column));
            return;
        }

        _pressedRecord = card.Record;
        if (AllowDrag)
        {
            Rectangle bounds = CardBounds(lane, card);
            _drag = new DragState
            {
                Card = card,
                Source = lane,
                Start = e.Location,
                Location = e.Location,
                Offset = new Point(e.X - bounds.X, e.Y - bounds.Y),
                Size = bounds.Size,
            };
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseMove(e.Location);
            return;
        }

        _hScroll.OnMouseMove(e.Location);
        foreach (Lane lane in _lanes)
        {
            lane.Scroll.OnMouseMove(e.Location);
        }

        if (_drag is not null)
        {
            Size threshold = SystemInformation.DragSize;
            if (!_drag.Active && (Math.Abs(e.X - _drag.Start.X) > threshold.Width / 2 || Math.Abs(e.Y - _drag.Start.Y) > threshold.Height / 2))
            {
                _drag.Active = true;
                _pressedRecord = null;
                _hoverRecord = null;
            }

            if (_drag.Active)
            {
                _drag.Location = e.Location;
                UpdateDropTarget();
                Invalidate();
            }

            return;
        }

        (Lane hoverLane, Card card, bool more) = HitTest(e.Location);
        object hover = card?.Record;
        Lane hoverMore = more ? hoverLane : null;
        if (!ReferenceEquals(hover, _hoverRecord) || hoverMore != _hoverMore)
        {
            _hoverRecord = hover;
            _hoverMore = hoverMore;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseUp(e.Location, e.Button);
            _scrollTracking = null;
            Capture = false;
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        DragState drag = _drag;
        _drag = null;
        if (drag is { Active: true })
        {
            Capture = false;
            drag.Location = e.Location;
            object record = drag.Card.Record;
            Lane target = drag.Target;
            int index = drag.Index;
            Arrange();
            Invalidate();
            if (target is not null && Enabled && AllowDrag)
            {
                MoveCard(record, target.Column, index);
            }

            return;
        }

        Capture = false;
        if (_pressedMore is Lane pressedMore)
        {
            _pressedMore = null;
            if (HitTest(e.Location).More && HitTest(e.Location).Lane == pressedMore && Enabled)
            {
                expanded.Add(pressedMore.Column);
                InvalidateBoard();
            }

            return;
        }

        object pressed = _pressedRecord;
        _pressedRecord = null;
        if (pressed is not null && Enabled)
        {
            (Lane lane, Card card, _) = HitTest(e.Location);
            if (card is not null && ReferenceEquals(card.Record, pressed))
            {
                OnCardClick(new KanbanCardEventArgs(pressed, lane.Column));
            }
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hScroll.OnMouseLeave();
        foreach (Lane lane in _lanes)
        {
            lane.Scroll.OnMouseLeave();
        }

        if (_hoverRecord is not null || _hoverMore is not null)
        {
            _hoverRecord = null;
            _hoverMore = null;
            Invalidate();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _scrollTracking?.Cancel();
            _scrollTracking = null;
            if (_drag is { Active: true } && MouseButtons == MouseButtons.None)
            {
                return;
            }

            CancelDrag();
        }
    }

    /// <summary>A finger dragged on the board scrolls the lanes (vertically) and the board (horizontally); hold to drag a card.</summary>
    internal override bool NTTouchScrolls => true;

    /// <summary>
    ///  Scroll chaining: up and down, the lane under the point scrolls, or the wheel elsewhere scrolls the board sideways;
    ///  at the end, and where a lane does not scroll, the movement goes to the page around the board.
    /// </summary>
    internal override bool? NTCanScrollFurtherAt(Point location, bool vertical, bool forward)
    {
        EnsureLayout();
        if (!vertical)
        {
            return _hScroll.CanScrollFurther(forward);
        }

        return _lanes.FirstOrDefault(l => l.Body.Contains(location)) is { } lane ? lane.Scroll.CanScrollFurther(forward)
            : !NTTopLevelWindow.IsTouchMovement && _hScroll.CanScrollFurther(forward);
    }

    /// <summary>The board, which scrolls sideways, then the lanes, which scroll up and down.</summary>
    internal override IEnumerable<NTScrollArea> NTScrollAreas
    {
        get
        {
            EnsureLayout();
            Rectangle board = ClientRectangle;
            if (_hScroll.IsNeeded)
            {
                board.Height = _hScroll.Bounds.Top;
            }

            yield return new(board, new Point(_hScroll.Value, 0), new Point(_hScroll.MaxValue, 0), 0)
            {
                WheelX = _hScroll.WheelStep,
                Bars = [_hScroll.Bar],
                // The wheel scrolls the board sideways there, and a lane up and down elsewhere: left to the server.
                Opaque = _hScroll.IsNeeded ? [.. AroundLanes(board)] : [],
            };
            foreach (Lane lane in _lanes)
            {
                Rectangle body = lane.Body;
                if (lane.Scroll.IsNeeded)
                {
                    body.Width -= PlanningScrollBar.Thickness;
                    yield return new(Rectangle.Intersect(body, board), new Point(0, lane.Scroll.Value), new Point(0, lane.Scroll.MaxValue), 0)
                    {
                        Key = lane.Column,
                        Wheel = lane.Scroll.WheelStep,
                        Bars = [lane.Scroll.Bar],
                    };
                }
            }
        }
    }

    private IEnumerable<Rectangle> AroundLanes(Rectangle board)
    {
        int x = board.Left;
        foreach (Lane lane in _lanes)
        {
            Rectangle body = lane.Body;
            yield return Rectangle.FromLTRB(x, board.Top, body.Left, board.Bottom);
            yield return Rectangle.FromLTRB(body.Left, board.Top, body.Right, body.Top);
            yield return Rectangle.FromLTRB(body.Left, body.Bottom, body.Right, Math.Max(body.Bottom, board.Bottom));
            x = body.Right;
        }

        yield return Rectangle.FromLTRB(x, board.Top, Math.Max(x, board.Right), board.Bottom);
    }

    /// <summary>WM_MOUSEHWHEEL (and horizontal touch panning): scrolls the board like Shift+wheel.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        EnsureLayout();
        return _hScroll.OnWheel(-deltaX);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureLayout();
        bool handled;
        Lane lane = _lanes.FirstOrDefault(l => l.Body.Contains(e.Location));
        if (lane is not null && (ModifierKeys & Keys.Shift) == 0)
        {
            handled = lane.Scroll.OnWheel(e.Delta);
        }
        else
        {
            handled = _hScroll.OnWheel(e.Delta);
        }

        if (e is HandledMouseEventArgs handledArgs)
        {
            handledArgs.Handled = true;
        }

        _ = handled;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            CancelDrag();
        }

        Invalidate();
    }

    private void CancelDrag()
    {
        if (_drag is null)
        {
            return;
        }

        bool active = _drag.Active;
        _drag = null;
        if (active)
        {
            Arrange();
            Invalidate();
        }
    }

    /// <summary>Finds the lane under the dragged card, scrolls near the edges and computes the destination index.</summary>
    private void UpdateDropTarget()
    {
        DragState drag = _drag;
        Point p = drag.Location;
        Lane previous = drag.Target;
        int previousPosition = drag.Position;
        drag.Target = null;
        Rectangle client = ClientRectangle;
        if (p.X < AutoScrollMargin)
        {
            _hScroll.Value -= 12;
        }
        else if (p.X > client.Right - AutoScrollMargin)
        {
            _hScroll.Value += 12;
        }

        foreach (Lane lane in _lanes)
        {
            Rectangle area = Rectangle.Union(lane.Body, lane.Header);
            if (p.X < area.Left || p.X > area.Right || p.Y < area.Top || p.Y > lane.Bounds.Bottom)
            {
                continue;
            }

            if (!lane.Column.AllowDrop || (lane == drag.Source && !AllowReorder))
            {
                break;
            }

            if (p.Y < lane.Body.Top + AutoScrollMargin)
            {
                lane.Scroll.Value -= 12;
            }
            else if (p.Y > lane.Body.Bottom - AutoScrollMargin)
            {
                lane.Scroll.Value += 12;
            }

            List<Card> cards = lane.Cards.Where(c => !ReferenceEquals(c, drag.Card)).ToList();
            int position = cards.Count;
            for (int j = 0; j < cards.Count; j++)
            {
                Rectangle r = CardBounds(lane, cards[j]);
                if (p.Y < r.Top + r.Height / 2)
                {
                    position = j;
                    break;
                }
            }

            int others = lane.Count - (lane == drag.Source ? 1 : 0);
            drag.Target = lane;
            drag.Position = position;
            drag.Index = position < cards.Count ? position : others;
            break;
        }

        if (drag.Target != previous || drag.Position != previousPosition || !drag.Card.Hidden)
        {
            foreach (Lane lane in _lanes)
            {
                ArrangeCards(lane);
            }
        }
    }

    #endregion

    #region Keyboard

    private void SetFocusCard(object record)
    {
        if (ReferenceEquals(_focusRecord, record))
        {
            return;
        }

        _focusRecord = record;
        if (record is not null)
        {
            EnsureCardVisible(record);
        }

        Invalidate();
    }

    private void EnsureCardVisible(object record)
    {
        (Lane lane, Card card) = FindCard(record);
        if (card is null)
        {
            return;
        }

        if (card.Top - lane.Scroll.Value < 0)
        {
            lane.Scroll.Value = card.Top - BodyPadding;
        }
        else if (card.Top + card.Height - lane.Scroll.Value > lane.Body.Height)
        {
            lane.Scroll.Value = card.Top + card.Height + BodyPadding - lane.Body.Height;
        }

        if (lane.Bounds.Left < 0)
        {
            _hScroll.Value += lane.Bounds.Left - StripPadding;
        }
        else if (lane.Bounds.Right > ClientSize.Width)
        {
            _hScroll.Value += lane.Bounds.Right - ClientSize.Width + StripPadding;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        EnsureLayout();
        if (_focusRecord is null)
        {
            _focusRecord = _lanes.SelectMany(l => l.Cards).FirstOrDefault()?.Record;
        }

        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
            case Keys.Home:
            case Keys.End:
                return true;
        }

        return base.IsInputKey(keyData);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Alt+arrows move the focused card (the keyboard equivalent of drag and drop).
        if (Focused && (keyData & Keys.Alt) != 0 && (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            if (KeyboardMove(keyData & Keys.KeyCode))
            {
                return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Tab moves between the cards like the focusable card widgets of the web control, then leaves the board.
        if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0 && Focused)
        {
            List<object> order = _lanes.SelectMany(l => l.Cards).Select(c => c.Record).ToList();
            int index = order.FindIndex(r => ReferenceEquals(r, _focusRecord));
            int next = index + ((keyData & Keys.Shift) != 0 ? -1 : 1);
            if (index >= 0 && next >= 0 && next < order.Count)
            {
                SetFocusCard(order[next]);
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        EnsureLayout();
        (Lane lane, Card card) = _focusRecord is null ? default : FindCard(_focusRecord);
        switch (e.KeyCode)
        {
            case Keys.Enter:
            case Keys.Space:
                if (card is not null)
                {
                    OnCardClick(new KanbanCardEventArgs(card.Record, lane.Column));
                    e.Handled = true;
                }

                break;
            case Keys.Escape:
                if (_drag is not null)
                {
                    Capture = false;
                    CancelDrag();
                    e.Handled = true;
                }

                break;
            case Keys.Up:
            case Keys.Down:
                if (card is not null)
                {
                    int i = lane.Cards.IndexOf(card) + (e.KeyCode == Keys.Up ? -1 : 1);
                    if (i >= 0 && i < lane.Cards.Count)
                    {
                        SetFocusCard(lane.Cards[i].Record);
                    }
                }
                else
                {
                    FocusFirst();
                }

                e.Handled = true;
                break;
            case Keys.Left:
            case Keys.Right:
                if (card is not null)
                {
                    int step = e.KeyCode == Keys.Right ? 1 : -1;
                    for (int l = lane.Index + step; l >= 0 && l < _lanes.Count; l += step)
                    {
                        if (_lanes[l].Cards.Count > 0)
                        {
                            Card target = _lanes[l].Cards[Math.Min(lane.Cards.IndexOf(card), _lanes[l].Cards.Count - 1)];
                            SetFocusCard(target.Record);
                            break;
                        }
                    }
                }
                else
                {
                    FocusFirst();
                }

                e.Handled = true;
                break;
            case Keys.Home:
            case Keys.End:
                if (lane is not null && lane.Cards.Count > 0)
                {
                    SetFocusCard((e.KeyCode == Keys.Home ? lane.Cards[0] : lane.Cards[^1]).Record);
                }

                e.Handled = true;
                break;
        }
    }

    private void FocusFirst()
    {
        if (_lanes.SelectMany(l => l.Cards).FirstOrDefault() is Card first)
        {
            SetFocusCard(first.Record);
        }
    }

    private bool KeyboardMove(Keys key)
    {
        if (!Enabled || !AllowDrag || _focusRecord is null)
        {
            return false;
        }

        EnsureLayout();
        (Lane lane, Card card) = FindCard(_focusRecord);
        if (card is null)
        {
            return false;
        }

        Lane destination;
        int index;
        if (key is Keys.Left or Keys.Right)
        {
            int target = lane.Index + (key == Keys.Right ? 1 : -1) * (RightToLeft == RightToLeft.Yes ? -1 : 1);
            if (target < 0 || target >= _lanes.Count || !_lanes[target].Column.AllowDrop)
            {
                return true;
            }

            destination = _lanes[target];
            index = destination.Count;
        }
        else
        {
            if (!AllowReorder)
            {
                return true;
            }

            destination = lane;
            index = card.Index + (key == Keys.Down ? 1 : -1);
            if (index < 0 || index >= lane.Count)
            {
                return true;
            }
        }

        object record = card.Record;
        MoveCard(record, destination.Column, index);
        EnsureLayout();
        EnsureCardVisible(record);
        Invalidate();
        return true;
    }

    #endregion
}
