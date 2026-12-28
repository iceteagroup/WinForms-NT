// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Drawing;

namespace System.Windows.Forms;

// The native LISTBOX behind ListBox, replaced by the managed NTListBox engine: created with the "handle" from the
// styles CreateParams gave the window, painted in the client area (WM_DRAWITEM for owner draw lists), the border
// and the scroll bars in the non-client area, keyboard and mouse input, the notifications (LBN_SELCHANGE,
// LBN_DBLCLK, WM_MEASUREITEM, WM_VKEYTOITEM) and the integral height adjustment of the window.
public partial class ListBox
{
    private NTListBox? _ntList;

    /// <summary>
    ///  Adds and removes only the items that have changed in the bound list. The result is that of filling the list
    ///  again: nothing is selected or checked.
    /// </summary>
    private bool NTTryUpdateItems(IList list)
    {
        ItemArray items = Items.InnerArray;
        if (_sorted || !TryGetItemsToUpdate(list, items.Count, i => items.GetItem(i), out int index, out int removed, out int added))
        {
            return false;
        }

        foreach (ItemArray.Entry? entry in items.Entries)
        {
            entry!.State = 0;
        }

        _ntList?.ClearSelection();
        for (int i = index + removed - 1; i >= index; i--)
        {
            UpdateMaxItemWidth(items.GetItem(i), true);
            RemoveListItemAccessibleObjectAt(i);
            items.RemoveAt(i);
            _ntList?.RemoveAt(i);
        }

        for (int i = index; i < index + added; i++)
        {
            object item = list[i]!;
            items.Insert(i, item);
            if (IsHandleCreated)
            {
                NativeInsert(i, item);
                UpdateMaxItemWidth(item, false);
            }
        }

        UpdateHorizontalExtent();
        RefreshTextsLater(NTRefreshTexts);
        return true;
    }

    private void NTRefreshTexts()
    {
        bool isChanged = false;
        for (int i = 0; i < Items.Count && i < NTList.Count; i++)
        {
            string text = GetItemText(Items[i]) ?? string.Empty;
            if (text != NTList.GetText(i))
            {
                NTList.SetText(i, text);
                isChanged = true;
            }
        }

        if (isChanged)
        {
            _maxWidth = -1;
            UpdateHorizontalExtent();
        }
    }

    /// <summary>The managed LISTBOX; it exists while the handle is created.</summary>
    internal NTListBox NTList => _ntList ?? throw new InvalidOperationException("The list box handle is not created.");

    /// <summary>The managed LISTBOX, if the handle is created.</summary>
    internal NTListBox? NTListIfCreated => _ntList;

    internal override NTScrollBar? NTAccessibleScrollBar(bool vertical) => _ntList?.AccessibleScrollBar(vertical);

    /// <summary>
    ///  The GDI text metric height of a font (tmHeight: ascent + descent, truncated): the item height of
    ///  list boxes and combo boxes that are not owner drawn (15 for Segoe UI 9pt). A line height set on the font is it.
    /// </summary>
    internal static int NTGetTextMetricHeight(Font font)
    {
        if (font.ShouldSerializeLineHeight())
        {
            return Math.Max(1, font.Height);
        }

        FontFamily family = font.FontFamily;
        float pixels = font.SizeInPoints * 96f / 72f;
        int em = family.GetEmHeight(font.Style);
        return em > 0
            ? Math.Max(1, (int)(pixels * (family.GetCellAscent(font.Style) + family.GetCellDescent(font.Style)) / em))
            : font.Height;
    }

    /// <summary>Whether the items are drawn by <see cref="OnDrawItem"/> (LBS_OWNERDRAWFIXED/VARIABLE).</summary>
    private protected virtual bool NTIsOwnerDraw => _drawMode != DrawMode.Normal;

    /// <summary>The height of the items of a list that is not owner drawn.</summary>
    private int NTNormalItemHeight => NTGetTextMetricHeight(Font);

    /// <summary>Creates the managed LISTBOX with the styles of CreateParams (WM_CREATE).</summary>
    private void NTCreateList()
    {
        _ntList?.Dispose();
        NTListBox list = new()
        {
            SelectionMode = _selectionMode,
            MultiColumn = _multiColumn,
            VariableHeight = DrawMode == DrawMode.OwnerDrawVariable,
            VerticalScrollBar = !_multiColumn,
            HorizontalScrollBar = _multiColumn || _horizontalScrollbar,
            DisableNoScroll = _scrollAlwaysVisible,
            ItemHeight = NTIsOwnerDraw ? ItemHeight : NTNormalItemHeight,
            ColumnWidth = _columnWidth,
            Enabled = Enabled,
            Focused = Focused,
        };

        list.Invalidated += rect =>
        {
            if (rect is { } r)
            {
                Invalidate(r);
            }
            else
            {
                Invalidate();
            }
        };
        list.ScrollBarsChanged += NTInvalidateNonClient;
        list.ScrollBarVisibilityChanged += NTUpdateNonClient;
        list.SelChange += NTOnSelChange;
        list.DblClk += NTOnDblClk;
        list.VKeyToItem = NTOnVKeyToItem;
        list.MeasureItem = NTMeasureItem;
        _ntList = list;
        list.FollowsHostScrollBarSide = true;
        list.SetOverlayHost(this);
        NTSyncListSize();
    }

    private void NTDestroyList()
    {
        _ntList?.Dispose();
        _ntList = null;
    }

    /// <summary>The window was created and filled: the integral height adjustment of LISTBOX applies.</summary>
    private void NTOnListCreated()
    {
        _integralHeightAdjust = true;
        try
        {
            Height = _requestedHeight;
        }
        finally
        {
            _integralHeightAdjust = false;
        }

        NTApplyIntegralHeight();
    }

    /// <summary>WM_MEASUREITEM for an item of an owner draw variable list.</summary>
    private int NTMeasureItem(int index)
    {
        if (_drawMode != DrawMode.OwnerDrawVariable)
        {
            return ItemHeight;
        }

        using Graphics graphics = CreateGraphicsInternal();
        MeasureItemEventArgs mie = new(graphics, index, ItemHeight);
        OnMeasureItem(mie);
        return mie.ItemHeight;
    }

    /// <summary>LBN_SELCHANGE (WmReflectCommand).</summary>
    private protected virtual void NTOnSelChange()
    {
        _selectedItems?.Dirty();
        OnSelectedIndexChanged(EventArgs.Empty);
    }

    /// <summary>LBN_DBLCLK (WmReflectCommand): the double click events are raised on the button up.</summary>
    private protected virtual void NTOnDblClk()
    {
    }

    /// <summary>WM_VKEYTOITEM (LBS_WANTKEYBOARDINPUT): returns whether the key was handled (-2).</summary>
    private protected virtual bool NTOnVKeyToItem(Keys key) => false;

    /// <summary>The scroll bar metrics may have changed (scroll bar mode): lay out the list again.</summary>
    internal override void NTOnMetricsChanged() => _ntList?.Refresh();

    /// <summary>The size of the list inside the border changed.</summary>
    private void NTSyncListSize()
    {
        if (_ntList is { } list)
        {
            Padding border = NTBorders.GetPadding(_borderStyle);
            list.Size = new Size(Math.Max(0, Width - border.Horizontal), Math.Max(0, Height - border.Vertical));
        }
    }

    /// <summary>
    ///  Called after the bounds changed. Without LBS_NOINTEGRALHEIGHT the native list box shrinks its window so that
    ///  the client height is a multiple of the item height (WM_SIZE); and the WM_WINDOWPOSCHANGED handling of
    ///  ListBox makes sure that a font change leaves room for one item.
    /// </summary>
    private void NTAfterSetBounds()
    {
        NTSyncListSize();
        if (_integralHeight && _fontIsChanged && IsHandleCreated)
        {
            _fontIsChanged = false;
            if (Height < ItemHeight)
            {
                Height = ItemHeight;
            }
        }

        NTApplyIntegralHeight();
    }

    private void NTApplyIntegralHeight()
    {
        if (!_integralHeight || _drawMode == DrawMode.OwnerDrawVariable || _ntList is not { } list)
        {
            return;
        }

        int itemHeight = list.ItemHeight;
        int clientHeight = ClientSize.Height;
        int remaining = itemHeight > 0 ? clientHeight % itemHeight : 0;
        if (clientHeight > itemHeight && remaining > 0)
        {
            bool adjusting = _integralHeightAdjust;
            _integralHeightAdjust = true;
            try
            {
                Height -= remaining;
            }
            finally
            {
                _integralHeightAdjust = adjusting;
            }
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (_ntList is { } list)
        {
            list.Enabled = Enabled;
            list.Refresh();
        }

        base.OnEnabledChanged(e);
        NTInvalidateNonClient();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        if (_ntList is not { } list)
        {
            return false;
        }

        list.Focused = Focused;
        list.Enabled = Enabled;
        list.Paint(e.Graphics, e.ClipRectangle, BackColor, NTDrawItem);
        return true;
    }

    /// <summary>WM_DRAWITEM: owner draw lists raise DrawItem, the others draw the item text.</summary>
    private void NTDrawItem(Graphics g, int index, Rectangle bounds, DrawItemState state)
    {
        if (!ShowFocusCues)
        {
            state |= DrawItemState.NoFocusRect;
        }

        if (!ShowKeyboardCues)
        {
            state |= DrawItemState.NoAccelerator;
        }

        if (NTIsOwnerDraw)
        {
            if (HorizontalScrollbar)
            {
                bounds.Width = MultiColumn ? Math.Max(ColumnWidth, bounds.Width) : Math.Max(MaxItemWidth, bounds.Width);
            }

            Drawing.Drawing2D.GraphicsState saved = g.Save();
            try
            {
                g.SetClip(bounds, Drawing.Drawing2D.CombineMode.Intersect);
                using DrawItemEventArgs e = new(g, Font, bounds, index, state, ForeColor, BackColor);
                OnDrawItem(e);
            }
            finally
            {
                g.Restore(saved);
            }

            return;
        }

        NTDrawItemText(g, index < 0 ? string.Empty : NTList.GetText(index), bounds, state);
    }

    /// <summary>The way the native list box draws an item: highlight, text, focus rectangle.</summary>
    private void NTDrawItemText(Graphics g, string text, Rectangle bounds, DrawItemState state)
    {
        bool selected = (state & DrawItemState.Selected) != 0;
        bool disabled = (state & DrawItemState.Disabled) != 0;
        Color back = BackColor;
        Color fore = disabled ? SystemColors.GrayText : ForeColor;
        if (selected)
        {
            back = disabled ? SystemColors.InactiveBorder : SystemColors.Highlight;
            fore = disabled ? SystemColors.GrayText : SystemColors.HighlightText;
            if (!disabled && NTPaintSelectedRow(g, bounds, ref fore))
            {
                back = Color.Empty;
            }
            else
            {
                g.FillRectangle(NTThemeBrushes.Brush(back), bounds);
            }
        }

        if (text.Length > 0)
        {
            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Rectangle textBounds = bounds;
            bool rtl = RightToLeft == RightToLeft.Yes;
            if (rtl)
            {
                flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
                textBounds.Width -= NTItemTextMargin;
            }
            else
            {
                textBounds.X += NTItemTextMargin;
                textBounds.Width -= NTItemTextMargin;
            }

            if (_useTabStops && text.Contains('\t'))
            {
                // LBS_USETABSTOPS: TabbedTextOut with the stops of LB_SETTABSTOPS (CustomTabOffsets).
                NTDrawTabbedText(g, text, textBounds, fore, back, flags, rtl);
            }
            else
            {
                TextRenderer.DrawText(g, text, Font, textBounds, fore, back, flags);
            }
        }

        if ((state & DrawItemState.Focus) != 0 && (state & DrawItemState.NoFocusRect) == 0)
        {
            ControlPaint.DrawFocusRectangle(g, bounds, fore, back);
        }
    }

    /// <summary>Draws a selected item as the theme part LISTBOX/5, when the theme has it, and gives its text color.</summary>
    internal static bool NTPaintSelectedRow(Graphics g, Rectangle bounds, ref Color fore)
    {
        const int Item = 5, Selected = 3;   // (LBP_ITEM, LBPSI_SELECTED)
        if (!NTVisualStyles.IsStyled("LISTBOX", Item, Selected))
        {
            return false;
        }

        NTVisualStyles.DrawBackground(g, "LISTBOX", Item, Selected, bounds);
        fore = NTVisualStyles.GetColor("LISTBOX", Item, Selected, VisualStyles.ColorProperty.TextColor) ?? fore;
        return true;
    }

    /// <summary>The space before the text of an item.</summary>
    private const int NTItemTextMargin = 2;

    /// <summary>
    ///  The tab stops of the items in pixels from the start of the text (LB_SETTABSTOPS): <see cref="CustomTabOffsets"/>
    ///  are dialog units (a quarter of the average character width of the font). One value is the distance between
    ///  stops; several are the stops themselves, followed by the default stops. Returns the explicit stops and the
    ///  distance of the repeating stops (32 dialog units by default, 8 average characters).
    /// </summary>
    internal (int[] Stops, int Interval) NTGetTabStops()
    {
        float average = NTTextEditor.FontMetrics.Get(Font).AverageCharWidth;
        int interval = Math.Max(1, (int)Math.Round(average * 8));
        if (!_useCustomTabOffsets || _customTabOffsets is not { Count: > 0 } offsets)
        {
            return ([], interval);
        }

        int[] stops = new int[offsets.Count];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = (int)Math.Round(offsets[i] * average / 4);
        }

        if (stops.Length == 1)
        {
            return ([], Math.Max(1, stops[0]));
        }

        return (stops, interval);
    }

    /// <summary>The position of the tab stop after <paramref name="x"/> (TabbedTextOut).</summary>
    internal static int NTNextTabStop(int x, int[] stops, int interval)
    {
        foreach (int stop in stops)
        {
            if (stop > x)
            {
                return stop;
            }
        }

        return ((x / interval) + 1) * interval;
    }

    /// <summary>Draws text with its tabs expanded to the tab stops (from the right edge when right to left).</summary>
    private void NTDrawTabbedText(Graphics g, string text, Rectangle bounds, Color fore, Color back, TextFormatFlags flags, bool rtl)
    {
        (int[] stops, int interval) = NTGetTabStops();
        flags &= ~TextFormatFlags.Right;
        Font font = Font;
        int x = 0;
        string[] parts = text.Split('\t');
        for (int i = 0; i < parts.Length && x < bounds.Width; i++)
        {
            string part = parts[i];
            int width = part.Length == 0 ? 0 : TextRenderer.MeasureText(g, part, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            if (width > 0)
            {
                Rectangle segment = rtl
                    ? Rectangle.FromLTRB(Math.Max(bounds.Left, bounds.Right - x - width), bounds.Top, bounds.Right - x, bounds.Bottom)
                    : Rectangle.FromLTRB(bounds.Left + x, bounds.Top, bounds.Right, bounds.Bottom);
                TextRenderer.DrawText(g, part, font, segment, fore, back, rtl ? flags | TextFormatFlags.Right : flags);
            }

            x = NTNextTabStop(x + width, stops, interval);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Non-client area: border and scroll bars
    // ------------------------------------------------------------------------------------------------------------

    private Padding NTBorderPadding => NTBorders.GetPadding(_borderStyle);

    internal override Padding NTNonClientPadding
    {
        get
        {
            Padding padding = NTBorderPadding;
            if (_ntList is { } list)
            {
                if (list.VScrollShown)
                {
                    padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
                }

                if (list.HScrollShown)
                {
                    padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
                }
            }

            return padding;
        }
    }

    internal override bool NTIsWell => _borderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles;

    internal override void NTPaintNonClient(Graphics g)
    {
        Rectangle bounds = new(Point.Empty, Size);
        if (_borderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles)
        {
            // The themed list box border (WmPrint): the text control border, then a line of the background.
            NTBorders.PaintThemedEditBorder(g, bounds, Enabled, focused: false, hot: false);
            NTBorders.FillInsideBorder(g, bounds, BackColor);
        }
        else
        {
            NTBorders.Paint(g, bounds, _borderStyle);
        }

        if (_ntList is { } list)
        {
            Padding border = NTBorderPadding;
            Drawing.Drawing2D.GraphicsState state = g.Save();
            g.TranslateTransform(border.Left, border.Top);
            list.PaintScrollBars(g);
            g.Restore(state);
        }
    }

    private Point NTToList(Point windowLocation)
    {
        Padding border = NTBorderPadding;
        return new Point(windowLocation.X - border.Left, windowLocation.Y - border.Top);
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _ntList?.ScrollBarMouseMove(NTToList(windowLocation));

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (_ntList is { } list && list.IsOnScrollBar(NTToList(windowLocation)))
        {
            if (CanFocus && !Focused)
            {
                Focus();
            }

            Capture = true;
            list.ScrollBarMouseDown(NTToList(windowLocation), button);
            return;
        }

        base.NTOnNonClientMouseDown(windowLocation, button, clicks);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _ntList?.ScrollBarMouseUp(NTToList(windowLocation), button);
        Capture = false;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        NTSyncListSize();
        base.OnSizeChanged(e);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        if (button == MouseButtons.Left)
        {
            // WM_LBUTTONDOWN / WM_LBUTTONDBLCLK.
            _selectedItems?.Dirty();
            if (clicks >= 2)
            {
                _doubleClickFired = true;
            }

            if (Enabled && _ntList is { } list)
            {
                if (CanFocus && !Focused)
                {
                    Focus();
                }

                list.Focused = Focused;
                list.MouseDown(location, clicks, ModifierKeys);
            }
        }

        base.NTOnMouseDown(location, button, clicks);
    }

    internal override void NTOnMouseMove(Point location)
    {
        _ntList?.ScrollBarMouseLeave();
        if (_ntList is { IsCaptured: true } list)
        {
            list.MouseMove(location, (MouseButtons & MouseButtons.Left) != 0);
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            // ListBox.WndProc(WM_LBUTTONUP): the click events (the native control has no StandardClick).
            bool captured = Capture;
            if (captured && ClientRectangle.Contains(location))
            {
                if (!_doubleClickFired && !ValidationCancelled)
                {
                    OnClick(new MouseEventArgs(MouseButtons.Left, 1, location));
                    OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, location));
                }
                else
                {
                    _doubleClickFired = false;
                    if (!ValidationCancelled)
                    {
                        OnDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, location));
                        OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, location));
                    }
                }
            }

            if (!IsDisposed)
            {
                // The native WM_LBUTTONUP: LBN_SELCHANGE.
                _ntList?.MouseUp();
            }

            if (!IsDisposed)
            {
                base.NTOnMouseUp(location, button);
            }

            _doubleClickFired = false;
            return;
        }

        if (button == MouseButtons.Right && Capture && ClientRectangle.Contains(location))
        {
            _selectedItems?.Dirty();
        }

        base.NTOnMouseUp(location, button);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _ntList is { } list)
        {
            list.CancelScrollBar();
            if (list.IsCaptured)
            {
                // Like WM_CAPTURECHANGED: the drag ends and the selection is reported.
                list.MouseUp();
            }
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _ntList?.ScrollBarMouseLeave();
        base.OnMouseLeave(e);
    }

    internal override bool NTHandlesMouseWheel => true;

    /// <summary>Vertically from the top index (a multi-column list does not say: the wheel scrolls its columns).</summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        if (_ntList is not { } list || !vertical)
        {
            return false;
        }

        if (list.MultiColumn)
        {
            return null;
        }

        return forward ? list.TopIndex < list.MaxTopIndex : list.TopIndex > 0;
    }

    internal override int NTTouchLineHeight(bool vertical)
        => vertical && _ntList is { MultiColumn: false } list ? list.GetItemHeight(list.TopIndex) : 0;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTClientOriginOnSurface;
            if ((_ntList?.AccessibleScrollBar(true)) is { } vertical)
            {
                yield return (vertical, origin);
            }

            if ((_ntList?.AccessibleScrollBar(false)) is { } horizontal)
            {
                yield return (horizontal, origin);
            }
        }
    }

    internal override NTScrollArea? NTScrollArea
        => _ntList?.ScrollArea() is { } area ? area with { Keys = Focused ? area.Keys : null } : null;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        bool handled = base.NTOnMouseWheel(location, deltaX, deltaY);
        if (deltaY != 0 && _ntList is { } list)
        {
            list.MouseWheel(deltaY);
            return true;
        }

        return handled;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard and focus
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>LISTBOX answers WM_GETDLGCODE with DLGC_WANTARROWS | DLGC_WANTCHARS.</summary>
    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows | NTDialogCodes.WantChars;

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (_ntList is { } list && Enabled)
        {
            list.Focused = Focused;
            if (list.HandleKeyDown(e.KeyData))
            {
                return;
            }
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        if (_ntList is { } list && Enabled && list.HandleChar(e.KeyChar))
        {
            return;
        }

        base.NTDefaultKeyPress(e);
    }

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (_ntList is { } list)
        {
            list.Focused = Focused;
            list.InvalidateItem(list.Count == 0 ? -1 : list.CaretIndex);
        }
    }

    internal override void NTOnKillFocus()
    {
        if (_ntList is { } list)
        {
            list.Focused = false;
            list.InvalidateItem(list.Count == 0 ? -1 : list.CaretIndex);
        }

        base.NTOnKillFocus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ntList?.Dispose();
        }

        base.Dispose(disposing);
    }
}
