// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// Painting of the managed list view: items (LISTVIEW theme parts), sub items, check boxes, groups, grid lines,
// the insertion mark, the marquee, the column header (HEADER theme parts) and the owner draw events (NM_CUSTOMDRAW).
public partial class ListView
{
    // The range of virtual items last announced with CacheVirtualItems (LVN_ODCACHEHINT).
    private int _ntCacheFrom = -1;
    private int _ntCacheTo = -1;

    /// <summary>Whether the control draws the Windows 10/11 themed (Explorer style) item visuals.</summary>
    private static bool NTThemed => Application.RenderWithVisualStyles && !NTFormChrome.IsClassic;

    // Theme palette names of the list view (with fallbacks for themes that do not define them).
    private static Color NTPalette(string name, KnownColor fallback)
        => NTTheme.Current.HasColor(name) ? NTTheme.Get(name) : NTTheme.Get(fallback);

    internal override bool NTIsWell => _borderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles;

    internal override void NTPaintNonClient(Graphics g)
    {
        NTEnsureLayout();
        Rectangle bounds = new(Point.Empty, Size);
        Color back = NTTheme.Resolve(BackColor);
        if (_borderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles)
        {
            if (NTBorders.PaintThemedEditBorder(g, bounds, Enabled, focused: false, hot: false, back, Parent?.BackColor ?? SystemColors.Control) == 1)
            {
                NTBorders.FillInsideBorder(g, bounds, back);
            }
        }
        else
        {
            NTBorders.Paint(g, bounds, _borderStyle);
        }

        if (!_ntVBarShown && !_ntHBarShown)
        {
            return;
        }

        NTLayoutScrollBars();
        if (_ntVBarShown)
        {
            NTVBar.Paint(g);
        }

        if (_ntHBarShown)
        {
            NTHBar.Paint(g);
        }

        if (_ntVBarShown && _ntHBarShown)
        {
            Rectangle corner = new(NTVBar.Bounds.X, NTHBar.Bounds.Y, NTVBar.Bounds.Width, NTHBar.Bounds.Height);
            NTScrollBar.PaintCorner(g, corner);
        }
    }

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        NTEnsureLayout();
        Graphics g = e.Graphics;
        Rectangle clip = e.ClipRectangle;
        Color back = NTTheme.Resolve(BackColor);
        g.FillRectangle(NTThemeBrushes.Brush(back), clip);
        if (BackgroundImage is { } image)
        {
            NTPaintBackgroundImage(g, image);
        }

        // Virtual items are asked again at each paint (LVN_GETDISPINFO).
        _ntVirtualCache.Clear();

        Rectangle itemsArea = new(0, NTItemsTop, ClientSize.Width, Math.Max(0, ClientSize.Height - NTItemsTop));
        Rectangle itemsClip = Rectangle.Intersect(clip, itemsArea);
        if (!itemsClip.IsEmpty)
        {
            GraphicsState saved = g.Save();
            g.SetClip(itemsClip, CombineMode.Intersect);
            List<int> visible = [.. NTVisibleItems(itemsClip)];
            if (VirtualMode && visible.Count > 0)
            {
                NTCacheHint(visible.Min(), visible.Max());
            }

            if (_ntGrouped)
            {
                NTPaintGroups(g, itemsClip);
            }

            if (_viewStyle == View.Details && GridLines)
            {
                NTPaintGridLines(g, itemsClip);
            }

            foreach (int index in visible)
            {
                if (index != _ntFocusedIndex || _viewStyle != View.LargeIcon)
                {
                    NTPaintItem(g, index, back);
                }
            }

            // The focused large icon is painted last: its label may cover the next row.
            if (_viewStyle == View.LargeIcon && visible.Contains(_ntFocusedIndex))
            {
                NTPaintItem(g, _ntFocusedIndex, back);
            }

            NTPaintInsertionMark(g);
            NTPaintMarquee(g);
            g.Restore(saved);
        }

        if (_ntHeaderHeight > 0 && clip.Top < _ntHeaderHeight)
        {
            NTPaintHeader(g);
        }

        return true;
    }

    private void NTCacheHint(int from, int to)
    {
        if (from == _ntCacheFrom && to == _ntCacheTo)
        {
            return;
        }

        _ntCacheFrom = from;
        _ntCacheTo = to;
        OnCacheVirtualItems(new CacheVirtualItemsEventArgs(from, to));
    }

    private void NTPaintBackgroundImage(Graphics g, Image image)
    {
        if (BackgroundImageTiled)
        {
            using TextureBrush brush = new(image);
            brush.TranslateTransform(-_ntScrollX, -_ntScrollY);
            g.FillRectangle(brush, ClientRectangle);
        }
        else
        {
            g.DrawImage(image, new Rectangle(-_ntScrollX, NTItemsTop - _ntScrollY, image.Width, image.Height));
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Items
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The NM_CUSTOMDRAW item state of an item.</summary>
    private ListViewItemStates NTItemStates(int index, ListViewItem item, out bool selected, out bool hot, out bool focused)
    {
        ListViewItemStates states = 0;
        bool dropping = _ntDropHighlightIndex >= 0;
        selected = (NTIsSelected(index) && (Focused || !HideSelection || _ntEditIndex == index)) || index == _ntDropHighlightIndex;
        focused = index == _ntFocusedIndex && Focused && !dropping;
        hot = index == _ntHotIndex && Enabled;
        if (selected)
        {
            states |= ListViewItemStates.Selected;
        }

        if (focused)
        {
            states |= ListViewItemStates.Focused;
        }

        if (hot)
        {
            states |= ListViewItemStates.Hot;
        }

        if (CheckBoxes && item.Checked)
        {
            states |= ListViewItemStates.Checked;
        }

        if (!Enabled)
        {
            states |= ListViewItemStates.Grayed;
        }

        if (ShowKeyboardCues)
        {
            states |= ListViewItemStates.ShowKeyboardCues;
        }

        return states;
    }

    private void NTPaintItem(Graphics g, int index, Color back)
    {
        ListViewItem item = NTItem(index);
        NTItemParts parts = NTGetParts(index, item);
        if (parts.Cell.IsEmpty)
        {
            return;
        }

        ListViewItemStates states = NTItemStates(index, item, out bool selected, out bool hot, out bool focused);
        if (OwnerDraw)
        {
            GraphicsState saved = g.Save();
            DrawListViewItemEventArgs e = new(g, item, parts.Bounds, index, states);
            OnDrawItem(e);
            g.Restore(saved);
            if (_viewStyle == View.Details)
            {
                if (e.DrawDefault)
                {
                    NTPaintItemDefault(g, index, item, parts, states, selected, hot, focused, back);
                }

                NTPaintOwnerDrawSubItems(g, index, item, parts, states);
                return;
            }

            if (!e.DrawDefault)
            {
                return;
            }
        }

        NTPaintItemDefault(g, index, item, parts, states, selected, hot, focused, back);
    }

    private void NTPaintOwnerDrawSubItems(Graphics g, int index, ListViewItem item, NTItemParts parts, ListViewItemStates states)
    {
        if (_columnHeaders is null)
        {
            return;
        }

        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int columnIndex = column.Index;
            if (columnIndex >= item.SubItems.Count)
            {
                continue;
            }

            Rectangle bounds = NTColumnRect(columnIndex, parts.Cell);
            if (bounds.Width <= 0 || bounds.Right < 0 || bounds.Left > ClientSize.Width)
            {
                continue;
            }

            GraphicsState saved = g.Save();
            DrawListViewSubItemEventArgs e = new(g, bounds, item, item.SubItems[columnIndex], index, columnIndex, column, states);
            OnDrawSubItem(e);
            g.Restore(saved);
            if (e.DrawDefault)
            {
                if (columnIndex == 0)
                {
                    NTPaintItemImages(g, item, parts, blend: false);
                }

                Color fore = NTSubItemForeColor(item, columnIndex, (states & ListViewItemStates.Selected) != 0, out Font font);
                NTPaintSubItemText(g, item, columnIndex, column, bounds, parts, fore, font, hot: false);
            }
        }
    }

    private void NTPaintItemDefault(Graphics g, int index, ListViewItem item, NTItemParts parts, ListViewItemStates states, bool selected, bool hot, bool focused, Color back)
    {
        bool themed = NTThemed;
        bool details = _viewStyle == View.Details;

        // Item and sub item back colors.
        if (details)
        {
            NTPaintRowBackColors(g, item, parts);
        }
        else if (item.BackColor is { IsEmpty: false } itemBack && NTTheme.Resolve(itemBack) != back)
        {
            g.FillRectangle(NTThemeBrushes.Brush(itemBack), _viewStyle == View.Tile ? parts.Highlight : parts.Label);
        }

        // Selection and hot highlight.
        Color selectedText = Color.Empty;
        bool showHot = hot && (themed || HotTracking);
        if (selected || showHot)
        {
            selectedText = NTPaintHighlight(g, parts.Highlight, selected, showHot, themed);
        }

        NTPaintItemImages(g, item, parts, selected && !themed && Focused);

        // Label and sub items.
        if (_ntEditIndex != index || _ntEditBox is null)
        {
            Color fore = selectedText.IsEmpty ? NTItemForeColor(item) : selectedText;
            bool underline = NTUnderlineHot(hot, selected);
            switch (_viewStyle)
            {
                case View.Details:
                    NTPaintDetailsTexts(g, item, parts, fore, selected, underline);
                    break;
                case View.LargeIcon:
                    NTPaintLargeIconLabel(g, item, parts, fore, underline);
                    break;
                case View.Tile:
                    NTPaintTileLines(g, item, parts, fore, selected);
                    break;
                default:
                    NTDrawText(g, item.Text, NTFont(item.Font, underline), parts.Text, fore, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
                    break;
            }
        }

        // The focus rectangle.
        if (focused && ShowFocusCues && (!themed || !selected))
        {
            Rectangle focus = parts.Highlight;
            if (!themed && _viewStyle == View.Details && !FullRowSelect)
            {
                focus = parts.Highlight;
            }

            Color focusBack = selected && !themed ? NTTheme.Get(KnownColor.Highlight) : back;
            ControlPaint.DrawFocusRectangle(g, focus, NTTheme.Get(KnownColor.WindowText), focusBack);
        }
    }

    /// <summary>The state image (check box) and the icon of an item.</summary>
    private void NTPaintItemImages(Graphics g, ListViewItem item, NTItemParts parts, bool blend)
    {
        if (!parts.State.IsEmpty)
        {
            NTPaintStateImage(g, item, parts.State);
        }

        if (parts.Icon.IsEmpty)
        {
            return;
        }

        ImageList? images = _viewStyle is View.LargeIcon or View.Tile ? _imageListLarge : _imageListSmall;
        int imageIndex = item.ImageIndexer.ActualIndex;
        if (images is not null && imageIndex >= 0 && imageIndex < images.Images.Count)
        {
            images.NTDrawIcon(g, parts.Icon.X, parts.Icon.Y, parts.Icon.Width, parts.Icon.Height, imageIndex, BackColor);
            if (blend)
            {
                // ILD_BLEND50 of the selected icon (classic look).
                using SolidBrush brush = new(Color.FromArgb(90, NTTheme.Get(KnownColor.Highlight)));
                g.FillRectangle(brush, parts.Icon);
            }
        }
    }

    /// <summary>A palette color, or a fallback when it does not contrast with the background (themes based on others).</summary>
    private Color NTReadable(Color color, KnownColor fallback)
    {
        Color back = NTTheme.Resolve(BackColor);
        return Math.Abs(color.GetBrightness() - back.GetBrightness()) < 0.4f ? NTTheme.Get(fallback) : color;
    }

    /// <summary>LVS_EX_UNDERLINEHOT, LVS_EX_ONECLICKACTIVATE, LVS_EX_TWOCLICKACTIVATE: the hot item is underlined.</summary>
    private bool NTUnderlineHot(bool hot, bool selected)
        => hot && (HotTracking || _activation == ItemActivation.OneClick || (_activation == ItemActivation.TwoClick && selected));

    private static Font NTFont(Font font, bool underline)
        => underline ? NTUnderlineFont(font) : font;

    private static Font? s_ntUnderlineBase;
    private static Font? s_ntUnderlineFont;

    private static Font NTUnderlineFont(Font font)
    {
        if (s_ntUnderlineBase != font || s_ntUnderlineFont is null)
        {
            s_ntUnderlineFont = new Font(font, font.Style | FontStyle.Underline);
            s_ntUnderlineBase = font;
        }

        return s_ntUnderlineFont;
    }

    private Color NTItemForeColor(ListViewItem item)
    {
        if (!Enabled)
        {
            return NTTheme.Get(KnownColor.GrayText);
        }

        return NTTheme.Resolve(item.ForeColor);
    }

    private Color NTSubItemForeColor(ListViewItem item, int columnIndex, bool selected, out Font font)
    {
        font = item.Font;
        if (!Enabled)
        {
            return NTTheme.Get(KnownColor.GrayText);
        }

        if (!item.UseItemStyleForSubItems && columnIndex < item.SubItems.Count)
        {
            ListViewItem.ListViewSubItem subItem = item.SubItems[columnIndex];
            font = subItem.Font;
            return NTTheme.Resolve(subItem.ForeColor);
        }

        return NTTheme.Resolve(item.ForeColor);
    }

    /// <summary>The selection or hot background; returns the text color to use (empty: the item's color).</summary>
    private Color NTPaintHighlight(Graphics g, Rectangle highlight, bool selected, bool hot, bool themed)
    {
        bool focused = Focused || _ntDropHighlightIndex >= 0 || _ntEditBox is not null;
        if (themed)
        {
            int state = selected
                ? (hot ? 6 : focused ? 3 : 5)
                : 2;
            if (!Enabled)
            {
                state = selected ? 5 : 0;
            }

            if (state == 0)
            {
                return Color.Empty;
            }

            NTVisualStyles.DrawBackground(g, "LISTVIEW", 1, state, highlight);
            return selected && NTVisualStyles.GetColor("LISTVIEW", 1, state, ColorProperty.TextColor) is { } text ? text : Color.Empty;
        }

        if (selected)
        {
            if (focused && Enabled)
            {
                g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), highlight);
                return NTTheme.Get(KnownColor.HighlightText);
            }

            g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Control), highlight);
            return NTTheme.Get(KnownColor.ControlText);
        }

        // Classic hot tracking: the text in the hot track color.
        return HotTracking ? NTTheme.Get(KnownColor.HotTrack) : Color.Empty;
    }

    private void NTPaintRowBackColors(Graphics g, ListViewItem item, NTItemParts parts)
    {
        Color back = NTTheme.Resolve(BackColor);
        if (item.BackColor is { IsEmpty: false } itemBack && NTTheme.Resolve(itemBack) != back)
        {
            Rectangle row = FullRowSelect || item.UseItemStyleForSubItems
                ? new Rectangle(parts.Cell.Left, parts.Cell.Top, parts.Cell.Width, parts.Cell.Height)
                : NTColumnRect(0, parts.Cell);
            g.FillRectangle(NTThemeBrushes.Brush(itemBack), row);
        }

        if (!item.UseItemStyleForSubItems && _columnHeaders is not null)
        {
            for (int i = 1; i < _columnHeaders.Length && i < item.SubItems.Count; i++)
            {
                ListViewItem.ListViewSubItem subItem = item.SubItems[i];
                if (subItem.CustomStyle && subItem.CustomBackColor)
                {
                    g.FillRectangle(NTThemeBrushes.Brush(subItem.BackColor), NTColumnRect(i, parts.Cell));
                }
            }
        }
    }

    private void NTPaintDetailsTexts(Graphics g, ListViewItem item, NTItemParts parts, Color fore, bool selected, bool underline)
    {
        if (_columnHeaders is null)
        {
            return;
        }

        bool selectionTextApplies = selected && FullRowSelect;
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int columnIndex = column.Index;
            Rectangle bounds = NTColumnRect(columnIndex, parts.Cell);
            if (bounds.Width <= 0 || bounds.Right < 0 || bounds.Left > ClientSize.Width)
            {
                continue;
            }

            if (columnIndex == 0)
            {
                NTDrawText(g, item.Text, NTFont(item.Font, underline), parts.Text, fore, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
                continue;
            }

            if (columnIndex >= item.SubItems.Count)
            {
                continue;
            }

            Color subFore = NTSubItemForeColor(item, columnIndex, selected, out Font font);
            if (selectionTextApplies && fore != NTItemForeColor(item))
            {
                subFore = fore;
            }

            NTPaintSubItemText(g, item, columnIndex, column, bounds, parts, subFore, font, underline && FullRowSelect);
        }
    }

    private void NTPaintSubItemText(Graphics g, ListViewItem item, int columnIndex, ColumnHeader column, Rectangle bounds, NTItemParts parts, Color fore, Font font, bool hot)
    {
        if (columnIndex == 0)
        {
            NTDrawText(g, item.Text, font, parts.Text, fore, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
            return;
        }

        TextFormatFlags align = column.TextAlign switch
        {
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            HorizontalAlignment.Right => TextFormatFlags.Right,
            _ => TextFormatFlags.Left,
        };

        // Sub items have a margin of 6 pixels (2 * g_cxLabelMargin + the edge) on each side.
        Rectangle text = new(bounds.Left + 6, bounds.Top, Math.Max(0, bounds.Width - 12), bounds.Height);
        NTDrawText(g, item.SubItems[columnIndex].Text, NTFont(font, hot), text, fore, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | align);
    }

    private void NTPaintLargeIconLabel(Graphics g, ListViewItem item, NTItemParts parts, Color fore, bool underline)
    {
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis
            | (LabelWrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        NTDrawText(g, item.Text, NTFont(item.Font, underline), parts.Text, fore, flags);
    }

    private void NTPaintTileLines(Graphics g, ListViewItem item, NTItemParts parts, Color fore, bool selected)
    {
        int lineHeight = FontHeight;
        Rectangle line = new(parts.Text.Left, parts.Text.Top, parts.Text.Width, lineHeight);
        NTDrawText(g, item.Text, item.Font, line, fore, NTSingleLine | TextFormatFlags.EndEllipsis);
        Color gray = Enabled ? NTTheme.Get(KnownColor.GrayText) : fore;
        for (int i = 1; i < parts.Lines && i < item.SubItems.Count; i++)
        {
            line.Y += lineHeight;
            Color color = item.UseItemStyleForSubItems ? gray : NTTheme.Resolve(item.SubItems[i].ForeColor);
            NTDrawText(g, item.SubItems[i].Text, item.UseItemStyleForSubItems ? item.Font : item.SubItems[i].Font, line, color, NTSingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    private static void NTDrawText(Graphics g, string? text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    private void NTPaintStateImage(Graphics g, ListViewItem item, Rectangle bounds)
    {
        int stateImage = NTStateImageOf(item);
        if (_imageListState is { Images.Count: > 0 } stateImages && (CheckBoxes ? stateImages.Images.Count >= 2 : true))
        {
            int index = CheckBoxes ? (item.Checked ? 1 : 0) : stateImage;
            if (index >= 0 && index < stateImages.Images.Count)
            {
                Size size = stateImages.ImageSize;
                int width = Math.Min(size.Width, StateImageSize);
                int height = Math.Min(size.Height, StateImageSize);
                stateImages.Draw(g, bounds.X + ((bounds.Width - width) / 2), bounds.Y + ((bounds.Height - height) / 2), width, height, index);
            }

            return;
        }

        if (!CheckBoxes)
        {
            return;
        }

        CheckBoxState state = item.Checked
            ? (Enabled ? CheckBoxState.CheckedNormal : CheckBoxState.CheckedDisabled)
            : (Enabled ? CheckBoxState.UncheckedNormal : CheckBoxState.UncheckedDisabled);
        Size glyph = CheckBoxRenderer.GetGlyphSize(g, state);
        CheckBoxRenderer.DrawCheckBox(g, new Point(bounds.X + ((bounds.Width - glyph.Width) / 2), bounds.Y + ((bounds.Height - glyph.Height) / 2)), state);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Grid lines, groups, insertion mark, marquee
    // ------------------------------------------------------------------------------------------------------------

    private void NTPaintGridLines(Graphics g, Rectangle clip)
    {
        Color color = NTPalette("ListView.GridLine", KnownColor.ControlLight);
        Pen pen = NTThemeBrushes.Pen(color);
        int rowHeight = Math.Max(1, _ntRowHeight);
        Size client = ClientSize;

        // Horizontal lines below every row, down to the bottom of the client area (comctl32).
        if (!_ntGrouped)
        {
            int first = NTItemsTop - (_ntScrollY % rowHeight) + rowHeight - 1;
            for (int y = first; y < clip.Bottom; y += rowHeight)
            {
                if (y >= clip.Top)
                {
                    g.DrawLine(pen, clip.Left, y, clip.Right, y);
                }
            }
        }
        else
        {
            foreach (int index in NTVisibleItems(clip))
            {
                Rectangle cell = NTCellRect(index);
                g.DrawLine(pen, clip.Left, cell.Bottom - 1, Math.Min(clip.Right, cell.Right), cell.Bottom - 1);
            }
        }

        // Vertical lines at the right of every column.
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int x = _ntColumnLeft[column.Index] + Math.Max(0, column._width) - 1 - _ntScrollX;
            if (x >= clip.Left && x < clip.Right)
            {
                g.DrawLine(pen, x, Math.Max(clip.Top, NTItemsTop), x, Math.Min(clip.Bottom, client.Height));
            }
        }
    }

    private void NTPaintGroups(Graphics g, Rectangle clip)
    {
        Color headerColor = NTReadable(NTPalette("ListView.GroupHeader", KnownColor.HotTrack), KnownColor.WindowText);
        Color lineColor = NTPalette("ListView.GroupHeaderLine", KnownColor.ControlLight);
        Color gray = NTTheme.Get(KnownColor.GrayText);
        int fontHeight = FontHeight;
        for (int s = 0; s < _ntSections.Count; s++)
        {
            NTSection section = _ntSections[s];
            Rectangle header = NTGroupHeaderRect(section);
            if (header.Bottom > clip.Top && header.Top < clip.Bottom && section.Group is { } group)
            {
                if (_ntHotGroup == group && NTThemed)
                {
                    NTVisualStyles.DrawBackground(g, "LISTVIEW", 1, 2, Rectangle.Inflate(header with { Y = header.Y + 2, Height = _ntGroupHeaderHeight - 4 }, -2, 0));
                }

                NTPaintGroupHeader(g, section, group, header, headerColor, lineColor, gray, fontHeight);
            }

            if (section.FooterHeight > 0 && section.Group is { } footerGroup)
            {
                int footerTop = section.ItemsTop + (section.Rows * _ntCell.Height) - _ntScrollY + NTItemsTop;
                Rectangle footer = new(10, footerTop + 2, Math.Max(0, ClientSize.Width - 20), fontHeight);
                if (footer.Bottom > clip.Top && footer.Top < clip.Bottom)
                {
                    NTDrawText(g, footerGroup.Footer, Font, footer, gray, NTSingleLine | TextFormatFlags.EndEllipsis | NTAlignFlags(footerGroup.FooterAlignment));
                }
            }
        }
    }

    private static TextFormatFlags NTAlignFlags(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
        HorizontalAlignment.Right => TextFormatFlags.Right,
        _ => TextFormatFlags.Left,
    };

    /// <summary>The color of the task links: the hot track color, or the group header color when it does not contrast.</summary>
    private Color NTLinkColor(Color headerColor)
    {
        Color link = NTTheme.Get(KnownColor.HotTrack);
        return NTReadable(link, KnownColor.WindowText) == link ? link : headerColor;
    }

    private void NTPaintGroupHeader(Graphics g, NTSection section, ListViewGroup group, Rectangle header, Color headerColor, Color lineColor, Color gray, int fontHeight)
    {
        int lineTop = header.Top + 4;
        int lineHeight = _ntGroupHeaderHeight - 8;
        int left = 10;
        int right = ClientSize.Width - 8;
        bool collapsible = group.CollapsedState != ListViewGroupCollapsedState.Default;
        if (collapsible)
        {
            Rectangle button = NTGroupButtonRect(section);
            NTPaintGroupButton(g, button, collapsed: section.Collapsed, hot: _ntHotGroup == group && _ntHotGroupButton, headerColor);
            right = button.Left - 6;
        }

        // Title image (GroupImageList).
        int imageIndex = group.ImageIndexer.ActualIndex;
        if (_imageListGroup is { } groupImages && imageIndex >= 0 && imageIndex < groupImages.Images.Count)
        {
            Size size = groupImages.ImageSize;
            groupImages.NTDrawIcon(g, left, lineTop + ((lineHeight - size.Height) / 2), imageIndex, BackColor);
            left += size.Width + 6;
        }

        // Task link.
        if (!string.IsNullOrEmpty(group.TaskLink))
        {
            Rectangle task = NTGroupTaskRect(section, group);
            bool hotTask = _ntHotGroup == group && _ntHotGroupTask;
            NTDrawText(g, group.TaskLink, NTFont(Font, hotTask), task, NTLinkColor(headerColor), NTSingleLine | TextFormatFlags.VerticalCenter);
            right = task.Left - 8;
        }

        Font font = Font;
        string text = group.Header;
        int textWidth = string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width;
        int available = Math.Max(0, right - left);
        textWidth = Math.Min(textWidth, available);
        int textLeft = group.HeaderAlignment switch
        {
            HorizontalAlignment.Center => left + ((available - textWidth) / 2),
            HorizontalAlignment.Right => right - textWidth,
            _ => left,
        };

        Rectangle textRect = new(textLeft, lineTop, textWidth, lineHeight);
        NTDrawText(g, text, font, textRect, headerColor, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);

        // The line after (and before, when centered or right aligned) the header text.
        int y = lineTop + (lineHeight / 2);
        Pen pen = NTThemeBrushes.Pen(lineColor);
        if (textRect.Right + 8 < right)
        {
            g.DrawLine(pen, textRect.Right + 8, y, right, y);
        }

        if (group.HeaderAlignment != HorizontalAlignment.Left && textRect.Left - 8 > left)
        {
            g.DrawLine(pen, left, y, textRect.Left - 8, y);
        }

        if (!string.IsNullOrEmpty(group.Subtitle))
        {
            Rectangle subtitle = new(left, lineTop + lineHeight, Math.Max(0, right - left), fontHeight);
            NTDrawText(g, group.Subtitle, font, subtitle, gray, NTSingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>The task link of a group header (right aligned, before the collapse button).</summary>
    private Rectangle NTGroupTaskRect(NTSection section, ListViewGroup group)
    {
        Rectangle header = NTGroupHeaderRect(section);
        int right = group.CollapsedState != ListViewGroupCollapsedState.Default ? NTGroupButtonRect(section).Left - 8 : ClientSize.Width - 8;
        int width = TextRenderer.MeasureText(group.TaskLink, Font, new Size(int.MaxValue, int.MaxValue), NTSingleLine).Width;
        return new Rectangle(right - width, header.Top + 4, width, _ntGroupHeaderHeight - 8);
    }

    private static void NTPaintGroupButton(Graphics g, Rectangle button, bool collapsed, bool hot, Color color)
    {
        if (hot)
        {
            NTVisualStyles.DrawBackground(g, "LISTVIEW", 1, 2, button);
        }

        // A chevron: up when expanded (click to collapse), down when collapsed.
        int cx = button.Left + (button.Width / 2);
        int cy = button.Top + (button.Height / 2);
        Point[] points = collapsed
            ? [new(cx - 4, cy - 2), new(cx, cy + 2), new(cx + 4, cy - 2)]
            : [new(cx - 4, cy + 2), new(cx, cy - 2), new(cx + 4, cy + 2)];
        SmoothingMode mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using Pen pen = new(color, 1.5f);
        g.DrawLines(pen, points);
        g.SmoothingMode = mode;
    }

    private void NTPaintInsertionMark(Graphics g)
    {
        if (_insertionMark is not { Index: >= 0, NTIsSet: true } mark || !IsHandleCreated)
        {
            return;
        }

        Rectangle bounds = NTGetInsertionMarkBounds(mark.Index, mark.AppearsAfterItem);
        if (bounds.IsEmpty)
        {
            return;
        }

        Color color = NTTheme.Resolve(mark.Color);
        using SolidBrush brush = new(color);
        g.FillRectangle(brush, bounds);

        // The small serifs at the ends of the mark.
        if (bounds.Width <= 3)
        {
            g.FillRectangle(brush, bounds.Left - 2, bounds.Top, bounds.Width + 4, 2);
            g.FillRectangle(brush, bounds.Left - 2, bounds.Bottom - 2, bounds.Width + 4, 2);
        }
        else
        {
            g.FillRectangle(brush, bounds.Left, bounds.Top - 2, 2, bounds.Height + 4);
            g.FillRectangle(brush, bounds.Right - 2, bounds.Top - 2, 2, bounds.Height + 4);
        }
    }

    private void NTPaintMarquee(Graphics g)
    {
        if (!_ntMarqueeActive)
        {
            return;
        }

        Rectangle r = NTMarqueeClientRect;
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        Color highlight = NTTheme.Get(KnownColor.Highlight);
        using SolidBrush fill = new(Color.FromArgb(56, highlight));
        g.FillRectangle(fill, r);
        g.DrawRectangle(NTThemeBrushes.Pen(highlight), r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Column header (HEADER theme parts)
    // ------------------------------------------------------------------------------------------------------------

    private void NTPaintHeader(Graphics g)
    {
        int height = _ntHeaderHeight;
        Size client = ClientSize;
        GraphicsState saved = g.Save();
        g.SetClip(new Rectangle(0, 0, client.Width, height), CombineMode.Intersect);
        Color headerBack = NTTheme.Get(KnownColor.Control);
        g.FillRectangle(NTThemeBrushes.Brush(NTThemed ? NTTheme.Resolve(BackColor) : headerBack), 0, 0, client.Width, height);

        int right = 0;
        foreach (ColumnHeader column in _ntColumnOrder)
        {
            int width = Math.Max(0, column._width);
            int left = _ntColumnLeft[column.Index] - _ntScrollX;
            right = left + width;
            if (width == 0 || right < 0 || left > client.Width || column == _ntDragColumn)
            {
                continue;
            }

            NTPaintHeaderItem(g, column, new Rectangle(left, 0, width, height), pressed: column == _ntPressedHeaderColumn && _ntHeaderPressed);
        }

        // The rest of the header (an empty item).
        if (right < client.Width)
        {
            NTVisualStyles.DrawBackground(g, "HEADER", 1, 1, new Rectangle(right, 0, client.Width - right + 2, height));
        }

        // The column being dragged follows the mouse; the drop position is marked.
        if (_ntDragColumn is { } dragged)
        {
            Rectangle r = new(_ntDragColumnX, 0, Math.Max(0, dragged._width), height);
            NTPaintHeaderItem(g, dragged, r, pressed: true);
            using SolidBrush veil = new(Color.FromArgb(70, NTTheme.Get(KnownColor.Highlight)));
            g.FillRectangle(veil, r);
            int x = NTDropMarkX();
            g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Highlight)), x - 1, 0, 2, height);
        }

        g.Restore(saved);
    }

    private void NTPaintHeaderItem(Graphics g, ColumnHeader column, Rectangle r, bool pressed)
    {
        bool clickable = _headerStyle == ColumnHeaderStyle.Clickable;
        bool hot = clickable && column.Index == _ntHotHeader && Enabled;
        int state = pressed && clickable ? 3 : hot ? 2 : 1;
        if (OwnerDraw)
        {
            ListViewItemStates states = pressed ? ListViewItemStates.Selected : hot ? ListViewItemStates.Hot : 0;
            GraphicsState saved = g.Save();
            g.SetClip(r, CombineMode.Intersect);
            DrawListViewColumnHeaderEventArgs e = new(g, r, column.Index, column, states, NTTheme.Get(KnownColor.ControlText), NTTheme.Get(KnownColor.Control), Font);
            OnDrawColumnHeader(e);
            g.Restore(saved);
            if (!e.DrawDefault)
            {
                return;
            }
        }

        NTVisualStyles.DrawBackground(g, "HEADER", 1, state, r);
        Color textColor = NTVisualStyles.GetColor("HEADER", 1, state, ColorProperty.TextColor) ?? NTTheme.Get(KnownColor.ControlText);
        if (!Enabled)
        {
            textColor = NTTheme.Get(KnownColor.GrayText);
        }

        Rectangle content = new(r.Left + 6, r.Top, Math.Max(0, r.Width - 12), r.Height);
        if (pressed && clickable)
        {
            content.Offset(1, 1);
        }

        // Image (HDF_IMAGE): the small image list.
        int imageIndex = column.ActualImageIndex_Internal;
        if (_imageListSmall is { } images && imageIndex >= 0 && imageIndex < images.Images.Count)
        {
            Size size = images.ImageSize;
            images.NTDrawIcon(g, content.Left, r.Top + ((r.Height - size.Height) / 2), imageIndex, NTTheme.Get(KnownColor.Control));
            content.X += size.Width + 4;
            content.Width = Math.Max(0, content.Width - size.Width - 4);
        }

        TextFormatFlags align = column.Index == 0 ? TextFormatFlags.Left : NTAlignFlags(column.TextAlign);
        NTDrawText(g, column.Text, Font, content, textColor, NTSingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | align);

        // Sort glyph (HDF_SORTUP / HDF_SORTDOWN): centered at the top of the item.
        if (column.SortGlyphDirection != SortOrder.None)
        {
            int glyphState = column.SortGlyphDirection == SortOrder.Ascending ? 1 : 2;
            Size glyph = NTVisualStyles.GetPartSize("HEADER", 4, glyphState, null, ThemeSizeType.True);
            if (glyph.IsEmpty)
            {
                glyph = new Size(9, 5);
            }

            Rectangle glyphBounds = new(r.Left + ((r.Width - glyph.Width) / 2), r.Top + 1, glyph.Width, glyph.Height);
            NTVisualStyles.DrawBackground(g, "HEADER", 4, glyphState, glyphBounds);
        }
    }
}
