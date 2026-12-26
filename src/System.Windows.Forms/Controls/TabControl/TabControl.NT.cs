// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// The native WC_TABCONTROL (SysTabControl32, comctl32): the items (TCM_INSERTITEM/DELETEITEM, the current selection),
// the layout (tab sizes from the font, the padding, the image list and ItemSize; single line with the scroll arrows
// or multiline rows, rotated so that the selected row touches the pane; the four alignments; tabs, buttons and flat
// buttons), the themed painting (TAB parts, drawn for the top alignment and flipped or rotated for the others), owner
// draw (WM_DRAWITEM), the mouse (selection on button down, hot tracking, the up-down control), the keyboard (arrows,
// Home/End) and the tab tooltips (TCS_TOOLTIPS). TCN_SELCHANGING/TCN_SELCHANGE are reported as TabControl.WndProc
// handled them (WmSelChanging/WmSelChange).
public partial class TabControl
{
    private const string ThemeClass = "TAB";
    private const int PartTabItem = 1;
    private const int PartPane = 9;
    private const int ScrollButtonSize = 17;
    private const int ButtonSpacing = 3;
    private const int FlatButtonSpacing = 8;
    private const int DefaultFixedWidth = 96;
    private const int ScrollRepeatDelay = 400;
    private const int ScrollRepeatInterval = 100;

    // Native state.
    private int _ntItemCount;
    private int _ntCurSel = -1;
    private int _ntFirstVisible;

    // Layout (in client coordinates), recomputed when invalid or when the size or the font changed.
    private NTTabLayout? _ntLayout;
    private Size _ntLayoutSize;
    private Font? _ntLayoutFont;

    // Mouse.
    private int _ntHot = -1;
    private int _ntScrollHot;      // -1 left, 1 right, 0 none
    private int _ntScrollPressed;  // -1 left, 1 right, 0 none
    private NTTimer? _ntScrollTimer;
    private bool _ntMouseLeaveHooked;

    // Tab tooltips (TCS_TOOLTIPS).
    private ToolTip? _ntTabToolTip;
    private NTTimer? _ntToolTipTimer;
    private int _ntToolTipItem = -1;
    private int _ntToolTipShown = -1;

    private sealed class NTTabLayout
    {
        public Rectangle[] Items = [];
        public Rectangle[] Canonical = [];
        public int Rows;
        public int ItemHeight;
        public bool Scroll;
        public Rectangle ScrollBounds;
        public int StripDepth;
        public int Start;
        public int End;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Public members that wrapped window messages
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the tab control is managed, see <c>TabControl.NT.cs</c>).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    /// <summary>Not used: kept for source compatibility (the tab control is managed, see <c>TabControl.NT.cs</c>).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    protected override void CreateHandle() => base.CreateHandle();

    protected override AccessibleObject CreateAccessibilityInstance() => new NTTabControlAccessibleObject(this);

    /// <summary>The simplified accessible objects (the upstream ones are UI Automation providers): the default role.</summary>
    internal sealed class NTRoleAccessibleObject : ControlAccessibleObject
    {
        private readonly AccessibleRole _role;

        public NTRoleAccessibleObject(Control owner, AccessibleRole role) : base(owner) => _role = role;

        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : _role;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Items and selection (TCM_*)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The number of native items (TCM_GETITEMCOUNT); the items show the TabPages of the same index.</summary>
    internal int NTItemCount => _ntItemCount;

    /// <summary>The index of the hot (hovered) tab, or -1.</summary>
    internal int NTHotItem => _ntHot;

    /// <summary>The first tab shown when the tabs overflow a single row (the up-down control position).</summary>
    internal int NTFirstVisibleItem => _ntFirstVisible;

    /// <summary>Whether the up-down control is shown (the tabs overflow a single row).</summary>
    internal bool NTScrollVisible => NTGetLayout().Scroll;

    /// <summary>The up-down control bounds (client coordinates), empty when hidden.</summary>
    internal Rectangle NTScrollBounds => NTGetLayout() is { Scroll: true } layout ? layout.ScrollBounds : Rectangle.Empty;

    /// <summary>TCM_INSERTITEM: returns the index of the new item.</summary>
    private int NTInsertItem(int index)
    {
        index = Math.Clamp(index, 0, _ntItemCount);
        _ntItemCount++;
        if (_ntCurSel >= index && _ntCurSel >= 0)
        {
            _ntCurSel++;
        }
        else if (_ntCurSel < 0)
        {
            // The first item becomes the current one.
            _ntCurSel = 0;
        }

        NTInvalidateLayout();
        return index;
    }

    /// <summary>TCM_DELETEITEM.</summary>
    private void NTDeleteItem(int index)
    {
        if (index < 0 || index >= _ntItemCount)
        {
            return;
        }

        _ntItemCount--;
        if (_ntCurSel == index)
        {
            _ntCurSel = -1;
        }
        else if (_ntCurSel > index)
        {
            _ntCurSel--;
        }

        if (_ntHot >= _ntItemCount)
        {
            _ntHot = -1;
        }

        _ntFirstVisible = Math.Clamp(_ntFirstVisible, 0, Math.Max(0, _ntItemCount - 1));
        NTInvalidateLayout();
    }

    /// <summary>TCM_DELETEALLITEMS.</summary>
    private void NTDeleteAllItems()
    {
        _ntItemCount = 0;
        _ntCurSel = -1;
        _ntHot = -1;
        _ntFirstVisible = 0;
        NTInvalidateLayout();
    }

    /// <summary>The window is destroyed: the native items go away with it.</summary>
    private void NTResetNativeState()
    {
        NTDeleteAllItems();
        NTHideTabToolTip();
        _ntScrollTimer?.Stop();
        _ntScrollPressed = 0;
    }

    /// <summary>TCM_SETCURSEL: changes the current item without notifications.</summary>
    private void NTSetCurSel(int index)
    {
        if (index < -1 || index >= _ntItemCount)
        {
            index = -1;
        }

        if (_ntCurSel == index)
        {
            return;
        }

        _ntCurSel = index;
        NTInvalidateLayout();
        NTEnsureVisible(index);
    }

    internal void NTInvalidateLayout()
    {
        _ntLayout = null;
        if (IsHandleCreated)
        {
            Invalidate();
        }
    }

    /// <summary>TCM_GETROWCOUNT.</summary>
    private int NTRowCount => NTGetLayout().Rows;

    /// <summary>TCM_GETITEMRECT.</summary>
    private Rectangle NTGetItemRect(int index)
    {
        NTTabLayout layout = NTGetLayout();
        if (index >= 0 && index < layout.Items.Length)
        {
            return layout.Items[index];
        }

        // ItemSize asks for the first item when there is none (State.GetTabRectfromItemSize).
        return new Rectangle(0, 0, 0, layout.ItemHeight);
    }

    /// <summary>TCM_ADJUSTRECT (smaller): the display area of a window rectangle.</summary>
    private Rectangle NTAdjustRect(Rectangle windowRect)
    {
        Rectangle display = NTDisplayArea(new Size(windowRect.Width, windowRect.Height));
        display.Offset(windowRect.Location);
        return display;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    private bool NTVertical => _alignment is TabAlignment.Left or TabAlignment.Right;

    private bool NTButtons => _appearance != TabAppearance.Normal;

    private bool NTFlat => Appearance == TabAppearance.FlatButtons;

    private int NTCount => Math.Min(_ntItemCount, _tabPages.Count);

    private static TextFormatFlags NTTextFlags => TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    /// <summary>The image of a tab, or -1.</summary>
    private int NTImageIndex(int index)
    {
        if (_imageList is null || index < 0 || index >= _tabPages.Count)
        {
            return -1;
        }

        int image = _tabPages[index].ImageIndexer.ActualIndex;
        return image >= 0 && image < _imageList.Images.Count ? image : -1;
    }

    /// <summary>The tab height (across the strip): the font, the image and the vertical padding, or ItemSize.Height.</summary>
    private int NTComputeItemHeight()
    {
        if (_itemSize.Height > 0)
        {
            return _itemSize.Height;
        }

        int textHeight = ListBox.NTGetTextMetricHeight(Font) + 2;
        int iconHeight = _imageList?.ImageSize.Height ?? 0;
        int itemHeight = Math.Max(textHeight, iconHeight);
        return itemHeight + (NTButtons ? 2 : 1) * _padding.Y;
    }

    /// <summary>The tab length (along the strip).</summary>
    private int NTComputeItemLength(int index)
    {
        if (_sizeMode == TabSizeMode.Fixed)
        {
            return _itemSize.Width > 0 ? _itemSize.Width : DefaultFixedWidth;
        }

        string text = index < _tabPages.Count ? _tabPages[index].Text : string.Empty;
        int length = 2 * _padding.X;
        if (!string.IsNullOrEmpty(text))
        {
            length += TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), NTTextFlags).Width;
        }

        if (NTImageIndex(index) >= 0)
        {
            length += _imageList!.ImageSize.Width + 3;
        }

        return length;
    }

    /// <summary>The layout, recomputed when invalid.</summary>
    private NTTabLayout NTGetLayout()
    {
        if (_ntLayout is { } layout && _ntLayoutSize == ClientSize && ReferenceEquals(_ntLayoutFont, Font))
        {
            return layout;
        }

        _ntLayoutSize = ClientSize;
        _ntLayoutFont = Font;
        _ntLayout = NTComputeLayout();
        return _ntLayout;
    }

    /// <summary>
    ///  Computes the layout in a canonical frame (the "top" alignment: X along the strip, Y from the outer edge), then
    ///  maps it to the alignment.
    /// </summary>
    private NTTabLayout NTComputeLayout()
    {
        Size client = ClientSize;
        int lengthExtent = NTVertical ? client.Height : client.Width;
        int count = NTCount;
        int height = NTComputeItemHeight();
        bool buttons = NTButtons;
        int spacing = buttons ? (NTFlat ? FlatButtonSpacing : ButtonSpacing) : 0;
        int start = buttons ? 0 : 2;
        int end = buttons ? lengthExtent : lengthExtent - 2;

        NTTabLayout layout = new() { ItemHeight = height, Start = start, End = end };
        int[] lengths = new int[count];
        int[] rowOf = new int[count];
        int[] along = new int[count];
        for (int i = 0; i < count; i++)
        {
            lengths[i] = NTComputeItemLength(i);
        }

        bool multiline = Multiline || NTVertical;
        int rows = count > 0 ? 1 : 0;
        int x = start;
        for (int i = 0; i < count; i++)
        {
            if (multiline && x > start && x + lengths[i] > end)
            {
                rows++;
                x = start;
            }

            rowOf[i] = rows - 1;
            along[i] = x;
            x += lengths[i] + spacing;
        }

        // FillToRight (TCS_RIGHTJUSTIFY): with several rows, the tabs of each row are stretched to fill it.
        if (multiline && rows > 1 && _sizeMode == TabSizeMode.FillToRight)
        {
            for (int row = 0; row < rows; row++)
            {
                int first = Array.IndexOf(rowOf, row);
                int last = Array.LastIndexOf(rowOf, row);
                if (first < 0)
                {
                    continue;
                }

                int n = last - first + 1;
                int used = along[last] + lengths[last] - start;
                int extra = end - start - used;
                if (extra <= 0)
                {
                    continue;
                }

                int position = start;
                for (int i = first; i <= last; i++)
                {
                    int add = extra / n + (i - first < extra % n ? 1 : 0);
                    lengths[i] += add;
                    along[i] = position;
                    position += lengths[i] + spacing;
                }
            }
        }

        // Single line overflow: the up-down control and the first visible tab.
        int offset = 0;
        if (!multiline && count > 0 && along[count - 1] + lengths[count - 1] > end)
        {
            layout.Scroll = true;
            _ntFirstVisible = Math.Clamp(_ntFirstVisible, 0, count - 1);
            offset = along[_ntFirstVisible] - start;
        }
        else
        {
            _ntFirstVisible = 0;
        }

        // Rows: with tabs, the row of the selected tab is moved next to the pane.
        int selectedRow = _ntCurSel >= 0 && _ntCurSel < count ? rowOf[_ntCurSel] : 0;
        layout.Rows = rows;
        layout.Canonical = new Rectangle[count];
        for (int i = 0; i < count; i++)
        {
            int depth;
            if (buttons)
            {
                depth = rowOf[i] * (height + ButtonSpacing);
            }
            else
            {
                int fromPane = (rowOf[i] - selectedRow + rows) % rows;
                depth = 2 + (rows - 1 - fromPane) * height;
            }

            layout.Canonical[i] = new Rectangle(along[i] - offset, depth, lengths[i], height);
        }

        layout.StripDepth = buttons ? Math.Max(1, rows) * (height + ButtonSpacing) : 2 + Math.Max(1, rows) * height;
        if (layout.Scroll)
        {
            int depth = 2 + Math.Max(0, (height - ScrollButtonSize) / 2);
            layout.ScrollBounds = NTMap(new Rectangle(lengthExtent - 2 * ScrollButtonSize, depth, 2 * ScrollButtonSize, ScrollButtonSize), client);
        }

        layout.Items = new Rectangle[count];
        for (int i = 0; i < count; i++)
        {
            layout.Items[i] = NTMap(layout.Canonical[i], client);
        }

        return layout;
    }

    /// <summary>Maps a canonical rectangle (top alignment) to the client area.</summary>
    private Rectangle NTMap(Rectangle r, Size client)
    {
        Rectangle mapped = _alignment switch
        {
            TabAlignment.Bottom => new Rectangle(r.X, client.Height - r.Y - r.Height, r.Width, r.Height),
            TabAlignment.Left => new Rectangle(r.Y, r.X, r.Height, r.Width),
            TabAlignment.Right => new Rectangle(client.Width - r.Y - r.Height, r.X, r.Height, r.Width),
            _ => r,
        };

        return mapped;
    }

    /// <summary>The transform from the canonical frame to the client area.</summary>
    private Matrix NTCanonicalTransform(Size client)
    {
        Matrix m = _alignment switch
        {
            TabAlignment.Bottom => new Matrix(1, 0, 0, -1, 0, client.Height),
            TabAlignment.Left => new Matrix(0, 1, 1, 0, 0, 0),
            TabAlignment.Right => new Matrix(0, 1, -1, 0, client.Width, 0),
            _ => new Matrix(),
        };

        return m;
    }

    /// <summary>The display area (TCM_ADJUSTRECT) for a size.</summary>
    private Rectangle NTDisplayArea(Size size)
    {
        int rows = Math.Max(1, NTRowsFor(size));
        int height = NTComputeItemHeight();
        int strip = NTButtons ? rows * (height + ButtonSpacing) + 1 : 2 + rows * height + 2;
        Padding insets = _alignment switch
        {
            TabAlignment.Bottom => new Padding(4, 4, 4, strip),
            TabAlignment.Left => new Padding(strip, 4, 4, 4),
            TabAlignment.Right => new Padding(4, 4, strip, 4),
            _ => new Padding(4, strip, 4, 4),
        };

        return new Rectangle(
            insets.Left,
            insets.Top,
            Math.Max(0, size.Width - insets.Horizontal),
            Math.Max(0, size.Height - insets.Vertical));
    }

    private int NTRowsFor(Size size) => size == ClientSize ? NTGetLayout().Rows : NTGetLayout().Rows;

    /// <summary>Scrolls the single row so that a tab is visible.</summary>
    private void NTEnsureVisible(int index)
    {
        NTTabLayout layout = NTGetLayout();
        if (!layout.Scroll || index < 0 || index >= layout.Items.Length)
        {
            return;
        }

        int limit = layout.End - 2 * ScrollButtonSize + 2;
        int first = _ntFirstVisible;
        if (index < first)
        {
            first = index;
        }
        else
        {
            int baseAlong = layout.Canonical[first].X;
            while (first < index && layout.Canonical[index].Right - (layout.Canonical[first].X - baseAlong) > limit)
            {
                first++;
            }
        }

        if (first != _ntFirstVisible)
        {
            _ntFirstVisible = first;
            NTInvalidateLayout();
        }
    }

    /// <summary>Whether the up-down control can scroll left (-1) or right (1).</summary>
    private bool NTCanScroll(int direction)
    {
        NTTabLayout layout = NTGetLayout();
        if (!layout.Scroll)
        {
            return false;
        }

        if (direction < 0)
        {
            return _ntFirstVisible > 0;
        }

        int last = layout.Canonical.Length - 1;
        return last >= 0 && layout.Canonical[last].Right > layout.End - 2 * ScrollButtonSize + 2 && _ntFirstVisible < last;
    }

    /// <summary>Scrolls the single row by one tab (the up-down control).</summary>
    internal void NTScrollTabs(int direction)
    {
        if (NTCanScroll(direction))
        {
            _ntFirstVisible += direction;
            _ntHot = -1;
            NTInvalidateLayout();
        }
    }

    /// <summary>The tab at a client point, or -1 (TCM_HITTEST).</summary>
    internal int NTHitTest(Point p)
    {
        NTTabLayout layout = NTGetLayout();
        if (layout.Scroll && layout.ScrollBounds.Contains(p))
        {
            return -1;
        }

        for (int i = 0; i < layout.Items.Length; i++)
        {
            if (layout.Items[i].Contains(p) && (!layout.Scroll || i >= _ntFirstVisible))
            {
                return i;
            }
        }

        return -1;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Size client = ClientSize;
        NTTabLayout layout = NTGetLayout();

        // The tab control does not paint the strip background: the parent's background shows through.
        PaintTransparentBackground(e, ClientRectangle);

        GraphicsState state = g.Save();
        if (layout.Scroll)
        {
            g.ExcludeClip(layout.ScrollBounds);
        }

        bool buttons = NTButtons;
        if (!buttons)
        {
            int depth = layout.StripDepth;
            int lengthExtent = NTVertical ? client.Height : client.Width;
            int depthExtent = NTVertical ? client.Width : client.Height;
            Rectangle pane = new(0, depth - 1, lengthExtent, Math.Max(0, depthExtent - depth + 1));
            NTDrawCanonical(g, client, pane, PartPane, 1);
            if (_alignment == TabAlignment.Top)
            {
                NTSetPaintedHalo(ThemeClass, PartPane, 1, pane);
            }
        }

        // The unselected tabs, the hot one last (adjacent tabs share their border).
        for (int i = 0; i < layout.Items.Length; i++)
        {
            if (i != _ntCurSel && i != _ntHot && (!layout.Scroll || i >= _ntFirstVisible))
            {
                NTPaintItem(g, layout, i, selected: false);
            }
        }

        if (_ntHot >= 0 && _ntHot != _ntCurSel && _ntHot < layout.Items.Length && (!layout.Scroll || _ntHot >= _ntFirstVisible))
        {
            NTPaintItem(g, layout, _ntHot, selected: false);
        }

        if (_ntCurSel >= 0 && _ntCurSel < layout.Items.Length && (!layout.Scroll || _ntCurSel >= _ntFirstVisible))
        {
            NTPaintItem(g, layout, _ntCurSel, selected: true);
        }

        g.Restore(state);

        if (layout.Scroll)
        {
            NTPaintScrollButtons(g, layout.ScrollBounds);
        }

        return true;
    }

    /// <summary>Draws a theme part given in the canonical frame (top alignment), flipped or rotated for the alignment.</summary>
    private void NTDrawCanonical(Graphics g, Size client, Rectangle canonical, int part, int state, string themeClass = ThemeClass)
    {
        if (_alignment == TabAlignment.Top)
        {
            NTDrawPart(g, canonical, part, state, themeClass);
            return;
        }

        GraphicsState saved = g.Save();
        using Matrix transform = NTCanonicalTransform(client);
        g.MultiplyTransform(transform, MatrixOrder.Prepend);
        NTDrawPart(g, canonical, part, state, themeClass);
        g.Restore(saved);
    }

    private static void NTDrawPart(Graphics g, Rectangle bounds, int part, int state, string themeClass)
    {
        NTPartStyle style = NTVisualStyles.GetStyle(themeClass, part, state);
        if (themeClass == ThemeClass && part == PartTabItem && style.EdgeStyle is { } edge and not NTEdgeStyle.Flat)
        {
            // Classic tabs: a raised edge on the left, top and right sides only (the bottom opens on the pane).
            if (NTTheme.Current.ParseColor(style.Fill) is { } fill)
            {
                g.FillRectangle(NTThemeBrushes.Brush(fill), bounds);
            }

            NTClassic.DrawEdge(g, bounds, edge == NTEdgeStyle.Sunken3D ? 0xA : 0x5, 0x1 | 0x2 | 0x4 | 0x1000);
            return;
        }

        NTVisualStyles.DrawBackground(g, themeClass, part, state, bounds);
    }

    private int NTItemState(int index, bool selected)
        => !Enabled ? 4 : selected ? 3 : index == _ntHot ? 2 : 1;

    private void NTPaintItem(Graphics g, NTTabLayout layout, int index, bool selected)
    {
        Size client = ClientSize;
        Rectangle canonical = layout.Canonical[index];
        Rectangle item = layout.Items[index];
        int state = NTItemState(index, selected);
        bool buttons = NTButtons;

        if (buttons)
        {
            int buttonState = !Enabled ? 4 : selected ? 3 : index == _ntHot ? 2 : 1;
            if (!NTFlat || buttonState != 1)
            {
                NTDrawCanonical(g, client, canonical, 1, buttonState, "BUTTON");
            }
        }
        else if (selected)
        {
            Rectangle drawn = new(canonical.X - 2, canonical.Y - 2, canonical.Width + 4, canonical.Height + 2);
            NTDrawCanonical(g, client, drawn, PartTabItem, state);
        }
        else
        {
            // Adjacent tabs share their border: a tab followed by another one in its row covers that one's edge.
            bool followed = NTVisualStyles.GetStyle(ThemeClass, PartTabItem, 1).EdgeStyle is null or NTEdgeStyle.Flat
                && index + 1 < layout.Canonical.Length
                && layout.Canonical[index + 1].Y == canonical.Y
                && layout.Canonical[index + 1].X == canonical.Right;
            Rectangle drawn = new(canonical.X, canonical.Y, canonical.Width + (followed ? 1 : 0), canonical.Height - 1);
            NTDrawCanonical(g, client, drawn, PartTabItem, state);
        }

        if (_drawMode == TabDrawMode.OwnerDrawFixed)
        {
            // WM_DRAWITEM: the owner paints the inside of the tab.
            Rectangle inside = selected && !buttons
                ? NTMap(new Rectangle(canonical.X, canonical.Y, canonical.Width, canonical.Height - 1), client)
                : NTMap(new Rectangle(canonical.X + 2, canonical.Y + 2, Math.Max(0, canonical.Width - 4), Math.Max(0, canonical.Height - 3)), client);
            DrawItemState itemState = selected ? DrawItemState.Selected : DrawItemState.None;
            if (!Enabled)
            {
                itemState |= DrawItemState.Disabled;
            }

            if (selected && Focused)
            {
                itemState |= DrawItemState.Focus;
            }

            GraphicsState saved = g.Save();
            using (DrawItemEventArgs e = new(g, Font, inside, index, itemState, ForeColor, BackColor))
            {
                OnDrawItem(e);
            }

            g.Restore(saved);
            return;
        }

        NTPaintItemContent(g, index, item, state);

        if (selected && Focused && ShowFocusCues)
        {
            Rectangle focus = Rectangle.Inflate(item, -3, -3);
            if (focus.Width > 0 && focus.Height > 0)
            {
                ControlPaint.DrawFocusRectangle(g, focus);
            }
        }
    }

    /// <summary>
    ///  NT: the background of the tab icons (<see cref="NTDarkIcons"/>): the tabs are drawn by the theme, on its control
    ///  color, whatever the <see cref="Control.BackColor"/>.
    /// </summary>
    private static Color NTIconBackground => NTTheme.Get(KnownColor.Control);

    /// <summary>The image and the text of a tab, centered (rotated for the left and right alignments).</summary>
    private void NTPaintItemContent(Graphics g, int index, Rectangle item, int state)
    {
        string text = index < _tabPages.Count ? _tabPages[index].Text : string.Empty;
        Color color = !Enabled
            ? NTTheme.Get(KnownColor.GrayText)
            : NTButtons
                ? NTVisualStyles.GetTextColor("BUTTON", 1, state == 3 ? 3 : 1, disabled: false)
                : NTVisualStyles.GetTextColor(ThemeClass, PartTabItem, state, disabled: false);
        if (HotTrack && state == 2 && NTTheme.GetMetric("Window.Classic", 0) != 0)
        {
            color = NTTheme.Get(KnownColor.HotTrack);
        }

        int image = NTImageIndex(index);
        Size imageSize = image >= 0 ? _imageList!.ImageSize : Size.Empty;
        Size textSize = string.IsNullOrEmpty(text) ? Size.Empty : TextRenderer.MeasureText(g, text, Font, new Size(int.MaxValue, int.MaxValue), NTTextFlags);
        int gap = image >= 0 && textSize.Width > 0 ? 3 : 0;
        int groupLength = imageSize.Width + gap + textSize.Width;
        TextFormatFlags flags = NTTextFlags | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.RightToLeft;
        }

        if (!NTVertical)
        {
            int x = item.X + Math.Max(_padding.X, (item.Width - groupLength) / 2);
            if (image >= 0)
            {
                _imageList!.NTDrawIcon(g, x, item.Y + (item.Height - imageSize.Height) / 2, image, NTIconBackground);
                x += imageSize.Width + gap;
            }

            if (textSize.Width > 0)
            {
                Rectangle textBounds = new(x, item.Y + (item.Height - textSize.Height) / 2, Math.Min(textSize.Width, item.Right - x), textSize.Height);
                TextRenderer.DrawText(g, text, Font, textBounds, color, flags);
            }

            return;
        }

        // Vertical tabs: the text reads bottom to top on the left, top to bottom on the right.
        bool left = _alignment == TabAlignment.Left;
        int y = item.Y + Math.Max(_padding.X, (item.Height - groupLength) / 2);
        if (left)
        {
            // The group starts at the bottom: image, then the text going up.
            int bottom = item.Bottom - Math.Max(_padding.X, (item.Height - groupLength) / 2);
            if (image >= 0)
            {
                _imageList!.NTDrawIcon(g, item.X + (item.Width - imageSize.Height) / 2, bottom - imageSize.Width, image, NTIconBackground);
                bottom -= imageSize.Width + gap;
            }

            if (textSize.Width > 0)
            {
                GraphicsState saved = g.Save();
                g.TranslateTransform(item.X + (item.Width - textSize.Height) / 2, bottom);
                g.RotateTransform(-90);
                TextRenderer.DrawText(g, text, Font, new Rectangle(0, 0, textSize.Width, textSize.Height), color, flags);
                g.Restore(saved);
            }
        }
        else
        {
            if (image >= 0)
            {
                _imageList!.NTDrawIcon(g, item.X + (item.Width - imageSize.Height) / 2, y, image, NTIconBackground);
                y += imageSize.Width + gap;
            }

            if (textSize.Width > 0)
            {
                GraphicsState saved = g.Save();
                g.TranslateTransform(item.X + (item.Width + textSize.Height) / 2, y);
                g.RotateTransform(90);
                TextRenderer.DrawText(g, text, Font, new Rectangle(0, 0, textSize.Width, textSize.Height), color, flags);
                g.Restore(saved);
            }
        }
    }

    /// <summary>The up-down control (msctls_updown32 with UDS_HORZ) shown when the tabs overflow.</summary>
    private void NTPaintScrollButtons(Graphics g, Rectangle bounds)
    {
        Rectangle leftButton = new(bounds.X, bounds.Y, bounds.Width / 2, bounds.Height);
        Rectangle rightButton = new(leftButton.Right, bounds.Y, bounds.Width - leftButton.Width, bounds.Height);
        NTVisualStyles.DrawBackground(g, "SPIN", 4, NTScrollButtonState(-1), leftButton);
        NTVisualStyles.DrawBackground(g, "SPIN", 3, NTScrollButtonState(1), rightButton);
    }

    private int NTScrollButtonState(int direction)
        => !Enabled || !NTCanScroll(direction) ? 4 : _ntScrollPressed == direction ? 3 : _ntScrollHot == direction ? 2 : 1;

    private int NTScrollButtonAt(Point p)
    {
        NTTabLayout layout = NTGetLayout();
        if (!layout.Scroll || !layout.ScrollBounds.Contains(p))
        {
            return 0;
        }

        return p.X < layout.ScrollBounds.X + layout.ScrollBounds.Width / 2 ? -1 : 1;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Selection by the user (TCN_SELCHANGING / TCN_SELCHANGE)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The user selects a tab: TCN_SELCHANGING (can be cancelled), the change, TCN_SELCHANGE.</summary>
    internal void NTUserSelect(int index)
    {
        if (index < 0 || index >= _ntItemCount || index == _ntCurSel)
        {
            return;
        }

        // TCN_SELCHANGING (TabControl.WndProc).
        if (WmSelChanging())
        {
            SetState(State.UISelection, false);
            return;
        }

        if (ValidationCancelled)
        {
            SetState(State.UISelection, false);
            return;
        }

        SetState(State.UISelection, true);
        NTSetCurSel(index);

        // TCN_SELCHANGE.
        if (WmSelChange())
        {
            SetState(State.UISelection, false);
        }
        else
        {
            SetState(State.UISelection, true);
        }

        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHookMouseLeave();
        NTHideTabToolTip();
        if (button == MouseButtons.Left && Enabled)
        {
            int scroll = NTScrollButtonAt(location);
            if (scroll != 0)
            {
                // The up-down control is a child window: the tab control does not get the click.
                if (NTCanScroll(scroll))
                {
                    _ntScrollPressed = scroll;
                    NTScrollTabs(scroll);
                    _ntScrollTimer ??= new NTTimer(NTOnScrollTimer);
                    _ntScrollTimer.Interval = ScrollRepeatDelay;
                    _ntScrollTimer.Start();
                    Capture = true;
                    Invalidate();
                }

                return;
            }

            int hit = NTHitTest(location);
            if (hit >= 0)
            {
                if (!NTButtons && CanFocus && !Focused)
                {
                    Focus();
                }

                NTUserSelect(hit);
            }
        }

        if (!IsDisposed)
        {
            base.NTOnMouseDown(location, button, clicks);
        }
    }

    private void NTOnScrollTimer()
    {
        if (_ntScrollPressed == 0 || IsDisposed || !NTCanScroll(_ntScrollPressed))
        {
            _ntScrollTimer?.Stop();
            return;
        }

        if (NTScrollButtonAt(PointToClient(MousePosition)) == _ntScrollPressed)
        {
            NTScrollTabs(_ntScrollPressed);
        }

        _ntScrollTimer!.Interval = ScrollRepeatInterval;
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (_ntScrollPressed != 0)
        {
            _ntScrollPressed = 0;
            _ntScrollTimer?.Stop();
            Capture = false;
            Invalidate();
            return;
        }

        base.NTOnMouseUp(location, button);
    }

    internal override void NTOnMouseMove(Point location)
    {
        NTHookMouseLeave();
        int hot = _ntScrollPressed == 0 ? NTHitTest(location) : -1;
        int scrollHot = NTScrollButtonAt(location);
        if (hot != _ntHot || scrollHot != _ntScrollHot)
        {
            _ntHot = hot;
            _ntScrollHot = scrollHot;
            Invalidate();
        }

        if (ShowToolTips && !DesignMode)
        {
            NTTrackToolTip(hot);
        }

        if (_ntScrollPressed == 0)
        {
            base.NTOnMouseMove(location);
        }
    }

    private void NTHookMouseLeave()
    {
        if (_ntMouseLeaveHooked)
        {
            return;
        }

        _ntMouseLeaveHooked = true;
        MouseLeave += (sender, e) =>
        {
            if (_ntHot != -1 || _ntScrollHot != 0)
            {
                _ntHot = -1;
                _ntScrollHot = 0;
                Invalidate();
            }

            NTHideTabToolTip();
        };
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

    /// <summary>The tab control's own keys: the arrows move the selection, Home/End select the first/last tab.</summary>
    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (!e.Control && !e.Alt && _ntItemCount > 0)
        {
            // A mirrored tab strip (RightToLeftLayout) gets its Left and Right arrows swapped (NTKeyboard).
            int target = e.KeyCode switch
            {
                Keys.Left => _ntCurSel - 1,
                Keys.Up => _ntCurSel - 1,
                Keys.Right => _ntCurSel + 1,
                Keys.Down => _ntCurSel + 1,
                Keys.Home => 0,
                Keys.End => _ntItemCount - 1,
                _ => int.MinValue,
            };

            if (target != int.MinValue)
            {
                if (target >= 0 && target < _ntItemCount && target != _ntCurSel)
                {
                    NTUserSelect(target);
                }

                e.Handled = true;
                return;
            }
        }

        base.NTDefaultKeyDown(e);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Tab tooltips (TCS_TOOLTIPS, TTN_GETDISPINFO)
    // ------------------------------------------------------------------------------------------------------------

    internal override bool NTShowsToolTipAt(Point screenPoint)
    {
        // The control's ToolTip text is shown by the tab tooltips (TCM_SETTOOLTIPS) over the tabs.
        if (ShowToolTips && NTHitTest(PointToClient(screenPoint)) >= 0)
        {
            return false;
        }

        return base.NTShowsToolTipAt(screenPoint);
    }

    /// <summary>The text of a tab tooltip (WmNeedText).</summary>
    private string? NTToolTipText(int index)
    {
        if (index < 0 || index >= _tabPages.Count)
        {
            return null;
        }

        string? text = GetToolTipText(_tabPages[index]);
        if (string.IsNullOrEmpty(text))
        {
            text = _controlTipText;
        }

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private void NTTrackToolTip(int hot)
    {
        if (hot == _ntToolTipItem)
        {
            return;
        }

        NTHideTabToolTip();
        _ntToolTipItem = hot;
        if (hot >= 0)
        {
            _ntToolTipTimer ??= new NTTimer(NTOnToolTipTimer);
            _ntToolTipTimer.Interval = SystemInformation.MouseHoverTime;
            _ntToolTipTimer.Start();
        }
    }

    private void NTOnToolTipTimer()
    {
        _ntToolTipTimer?.Stop();
        if (IsDisposed || !IsHandleCreated || _ntToolTipItem < 0 || NTToolTipText(_ntToolTipItem) is not { } text)
        {
            return;
        }

        _ntTabToolTip ??= new ToolTip();
        Point p = PointToClient(MousePosition);
        _ntTabToolTip.Show(text, this, p.X, p.Y + 20);
        _ntToolTipShown = _ntToolTipItem;
    }

    private void NTHideTabToolTip()
    {
        _ntToolTipTimer?.Stop();
        _ntToolTipItem = -1;
        if (_ntToolTipShown >= 0)
        {
            _ntToolTipShown = -1;
            _ntTabToolTip?.Hide(this);
        }
    }

    /// <summary>The tab whose tooltip is shown, or -1 (for tests).</summary>
    internal int NTToolTipItem => _ntToolTipShown;

    /// <summary>The tooltip of the tabs (for tests).</summary>
    internal ToolTip? NTTabToolTip => _ntTabToolTip;
}
