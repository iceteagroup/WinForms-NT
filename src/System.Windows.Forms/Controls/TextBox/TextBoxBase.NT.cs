// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// The managed replacement of the native EDIT control behind TextBoxBase: hosts an NTTextEditor, paints it, routes
// keyboard, mouse and IME input to it, draws the border and the scroll bars in the non-client area and blinks the caret.
public abstract partial class TextBoxBase
{
    private NTTextEngine? _ntEditor;
    private NTTimer? _ntCaretTimer;
    private bool _ntCaretOn = true;
    private NTTimer? _ntDragTimer;
    private bool _ntHovered;
    private NTScrollBar? _ntVBar;
    private NTScrollBar? _ntHBar;
    private NTScrollBar? _ntMouseBar;
    private bool _ntUpdatingScrollBars;

    /// <summary>The editing engine (the EDIT or RichEdit control's buffer, selection and layout).</summary>
    internal NTTextEngine NTEngine => _ntEditor ??= NTCreateEditor();

    /// <summary>The plain text engine of a TextBox or MaskedTextBox (not of a RichTextBox).</summary>
    internal NTTextEditor NTEditor => (NTTextEditor)NTEngine;

    /// <summary>The engine if it was created (it is created on first use).</summary>
    private protected NTTextEngine? NTEditorIfCreated => _ntEditor;

    /// <summary>Creates the engine: the plain text editor, or RichTextBox's rich text editor.</summary>
    private protected virtual NTTextEngine NTCreateEngine() => new NTTextEditor();

    private NTTextEngine NTCreateEditor()
    {
        NTTextEngine editor = NTCreateEngine();
        _ntEditor = editor;
        editor.TextChanged += NTOnEditorTextChanged;
        editor.SelectionChanged += NTOnEditorSelectionChanged;
        editor.ScrollChanged += NTUpdateScrollBars;
        editor.ScrollChanged += NTUpdateTextMirror;
        editor.Invalidated += NTOnEngineInvalidated;
        NTSyncEditor();
        return editor;
    }

    /// <summary>Part of the view must be repainted (the engine changed the text, the selection or the scroll position).</summary>
    private protected virtual void NTOnEngineInvalidated(Rectangle? rect)
    {
        if (rect is { } r)
        {
            Invalidate(r);
        }
        else
        {
            Invalidate();
        }
    }

    /// <summary>Pushes the properties of the control to the engine (what CreateParams and EM_SETxxx did).</summary>
    private protected virtual void NTSyncEditor()
    {
        NTTextEngine editor = NTEngine;
        editor.Font = Font;
        editor.Multiline = Multiline;
        editor.WordWrap = NTWordWrapEffective;
        editor.ReadOnly = ReadOnly;
        editor.MaxLength = MaxLength == 0 ? int.MaxValue : MaxLength;
        editor.RightToLeft = RightToLeft == RightToLeft.Yes;

        // ClearType text is measured with the advances it is drawn with; painting confirms the mode (NTTextEngine.Paint).
        editor.ClearTypeText = NTTextRendering.UsesClearTypeAt(NTTopLevel?.DeviceScale ?? 1f, out _, NTTopLevel?.Window) && NTTheme.Resolve(NTEffectiveBackColor).A == 255;
        NTLayoutEditor();
    }

    /// <summary>Whether lines wrap: TextBox only wraps multi-line text without a horizontal scroll bar.</summary>
    private protected virtual bool NTWordWrapEffective => WordWrap;

    /// <summary>The formatting rectangle (EM_GETRECT): the client area minus the EDIT margins.</summary>
    private protected virtual Rectangle NTFormattingRectangle
    {
        get
        {
            Size client = ClientSize;
            return new Rectangle(1, 1, Math.Max(0, client.Width - 2), Math.Max(0, client.Height - 1));
        }
    }

    internal void NTLayoutEditor()
    {
        if (_ntEditor is { } editor)
        {
            editor.TextArea = NTFormattingRectangle;
        }
    }

    /// <summary>A style that affects the native window changed (what RecreateHandle did for EDIT styles).</summary>
    private protected void NTOnStyleChanged()
    {
        NTSyncEditor();
        NTUpdateNonClient();
        NTLayoutEditor();
        NTUpdateScrollBars();
        Invalidate();
    }

    /// <summary>WM_SETTEXT.</summary>
    private protected void NTSetEditorText(string value)
    {
        NTEngine.SetText(value);
        Invalidate();
    }

    /// <summary>EM_SETSEL: a negative start removes the selection.</summary>
    private protected void NTSetSelection(int start, int end)
    {
        NTTextEngine editor = NTEngine;
        if (start < 0)
        {
            editor.Select(editor.CaretIndex, editor.CaretIndex);
        }
        else
        {
            editor.Select(start, end);
        }
    }

    /// <summary>WM_COPY.</summary>
    private protected virtual void NTCopyCore() => NTEngine.Copy();

    /// <summary>WM_CUT.</summary>
    private protected virtual void NTCutCore() => NTEngine.Cut();

    /// <summary>WM_PASTE.</summary>
    private protected virtual void NTPasteCore() => NTEngine.Paste();

    /// <summary>EM_UNDO.</summary>
    private protected virtual void NTUndoCore() => NTEngine.Undo();

    /// <summary>WM_CLEAR: deletes the selection.</summary>
    private protected virtual void NTClearCore()
    {
        if (NTEngine.SelectionLength > 0)
        {
            NTEngine.Delete();
        }
    }

    /// <summary>EN_UPDATE + EN_CHANGE (WmReflectCommand).</summary>
    private void NTOnEditorTextChanged()
    {
        NTUpdateTextMirror();
        if (_textBoxFlags[s_codeUpdateText] || _textBoxFlags[s_creatingHandle])
        {
            return;
        }

        // EN_UPDATE: refresh Modified (raises ModifiedChanged), then EN_CHANGE.
        _ = Modified;
        if (CanRaiseTextChangedEvent)
        {
            OnTextChanged(EventArgs.Empty);
        }

        NTOnUserTextChanged();
    }

    /// <summary>The user (or an EM_REPLACESEL-like API) changed the text (not WM_SETTEXT): used by AutoComplete.</summary>
    private protected virtual void NTOnUserTextChanged()
    {
    }

    private void NTOnEditorSelectionChanged()
    {
        NTRestartCaretBlink();
        NTUpdateTextInputArea();
        if (_ntEditor is { } editor)
        {
            NTPrimarySelection.OnSelectionChanged(editor, Focused);
        }
    }

    /// <summary>The text box is about to be focused by a click: no selection of the whole text on focus (TextBox).</summary>
    private protected virtual void NTSuppressSelectOnFocus()
    {
    }

    /// <summary>Pastes text the user gave (the PRIMARY selection on a middle click) at the selection.</summary>
    private protected virtual void NTPasteText(string text) => NTEngine.PasteText(text);

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The background the edit control paints (WM_CTLCOLOREDIT / WM_CTLCOLORSTATIC).</summary>
    private protected Color NTEffectiveBackColor
        => !Enabled && !ShouldSerializeBackColor() ? SystemColors.Control : BackColor;

    private protected Color NTEffectiveForeColor
        => !Enabled ? SystemColors.GrayText : ForeColor;

    /// <summary>Whether the selection is highlighted (EDIT hides it without the focus unless ES_NOHIDESEL).</summary>
    private protected bool NTShowsSelection => Focused || !HideSelection;

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color back = NTEffectiveBackColor;
        if (back.A == 255 || !back.IsEmpty)
        {
            g.FillRectangle(NTThemeBrushes.Brush(back), ClientRectangle);
        }

        NTPaintText(e);
        return true;
    }

    /// <summary>Paints the text (overridden to paint something else, like the TextBox placeholder).</summary>
    private protected virtual void NTPaintText(PaintEventArgs e)
    {
        bool focused = Focused && Enabled;
        NTEngine.Paint(e.Graphics, e.ClipRectangle, NTEffectiveForeColor, NTEffectiveBackColor, NTShowsSelection, focused && _ntCaretOn);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Non-client area: border and scroll bars
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The scroll bars shown in the non-client area (TextBox.ScrollBars, RichTextBox.ScrollBars).</summary>
    private protected virtual (bool Horizontal, bool Vertical) NTScrollBarsShown => (false, false);

    /// <summary>
    ///  Whether the .NET 11 modern chrome is drawn (<see cref="VisualStylesMode.Net11"/> or later): a rounded field
    ///  with a strong bottom edge and an accent focus underline, and the padding band of
    ///  <see cref="ModernControlVisualStyles.GetFieldPadding"/> around the text.
    /// </summary>
    private bool NTModernChrome => EffectiveVisualStylesMode >= VisualStylesMode.Net11;

    /// <summary>The inset of the scroll bars: the border (in the modern chrome, the border padding component).</summary>
    private Padding NTBorderPadding => NTModernChrome
        ? ModernControlVisualStyles.GetFieldPadding(
            BorderStyle,
            Padding.Empty,
            Application.SystemVisualSettings.FocusBorderMetrics,
            Application.SystemVisualSettings.TextScaleFactor,
            DeviceDpiInternal) - new Padding(ScaleVisualStylesMetric(ModernControlVisualStyles.InternalChromeInset))
        : NTBorders.GetPadding(BorderStyle);

    /// <summary>
    ///  The additional padding required to clear the live scrollbars, if any are currently shown (the scroll bars of
    ///  the non-client area: overlay scroll bars take no room).
    /// </summary>
    private protected virtual Padding GetScrollBarPadding()
    {
        Padding padding = Padding.Empty;
        (bool h, bool v) = NTScrollBarsShown;
        if (v)
        {
            padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
        }

        if (h)
        {
            padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
        }

        return padding;
    }

    /// <summary>
    ///  The modern non-client area (WM_NCCALCSIZE of the .NET 11 TextBoxBase): the padding band, floored so that a
    ///  single line text box keeps room for its text.
    /// </summary>
    private Padding NTModernNonClientPadding
    {
        get
        {
            Padding padding = GetVisualStylesPadding(includeScrollbars: true);
            if (Multiline)
            {
                return padding;
            }

            // Keep enough single-line client height for the text metrics when the modern chrome carve would
            // otherwise leave too little room.
            int minimumSingleLineClientHeight = FontHeight + ScaleVisualStylesMetric(3);
            int maxVerticalCarve = Math.Max(0, Height - minimumSingleLineClientHeight);
            if (padding.Vertical <= maxVerticalCarve)
            {
                return padding;
            }

            int overflow = padding.Vertical - maxVerticalCarve;
            int minimumTopPadding = BorderStyle switch
            {
                BorderStyle.None => 0,
                BorderStyle.FixedSingle => ScaleVisualStylesMetric(ModernControlVisualStyles.BorderThickness),
                _ => ScaleVisualStylesMetric(ModernControlVisualStyles.InternalChromeInset + ModernControlVisualStyles.BorderThickness)
            };
            int minimumBottomPadding = BorderStyle == BorderStyle.None
                ? 0
                : ScaleVisualStylesMetric(ModernControlVisualStyles.BorderThickness);

            // Bias the recovery toward the bottom inset first so the text sits slightly lower.
            int bottomReduction = Math.Min(overflow, Math.Max(0, padding.Bottom - minimumBottomPadding));
            padding.Bottom -= bottomReduction;
            overflow -= bottomReduction;

            int topReduction = Math.Min(overflow, Math.Max(0, padding.Top - minimumTopPadding));
            padding.Top -= topReduction;
            overflow -= topReduction;

            if (overflow > 0)
            {
                int minimumVisible = BorderStyle == BorderStyle.None
                    ? 0
                    : ScaleVisualStylesMetric(ModernControlVisualStyles.BorderThickness);
                bottomReduction = Math.Min(overflow, Math.Max(0, padding.Bottom - minimumVisible));
                padding.Bottom -= bottomReduction;
                overflow -= bottomReduction;
                padding.Top -= Math.Min(overflow, Math.Max(0, padding.Top - minimumVisible));
            }

            return padding;
        }
    }

    internal override Padding NTNonClientPadding
    {
        get
        {
            if (NTModernChrome)
            {
                return NTModernNonClientPadding;
            }

            Padding padding = NTBorderPadding;
            (bool h, bool v) = NTScrollBarsShown;
            if (v)
            {
                padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
            }

            if (h)
            {
                padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
            }

            return padding;
        }
    }

    internal override bool NTIsWell => BorderStyle == BorderStyle.Fixed3D && !NTModernChrome && Application.RenderWithVisualStyles;

    internal override void NTPaintWell(Graphics g)
        => NTBorders.PaintWell(g, new Rectangle(Point.Empty, Size), Enabled, Focused, _ntHovered, Parent?.BackColor ?? SystemColors.Control);

    internal override void NTPaintNonClient(Graphics g)
    {
        Rectangle bounds = new(Point.Empty, Size);
        switch (BorderStyle)
        {
            case var _ when NTModernChrome:
                NTPaintModernChrome(g, bounds);
                break;
            case BorderStyle.Fixed3D when Application.RenderWithVisualStyles:
                // Windows 10 themed edit border: one pixel whose color follows the state, then the background.
                // NT: the EDIT theme part (its edge style and corner radius) with the Edit.Border* state colors.
                if (NTBorders.PaintThemedEditBorder(g, bounds, Enabled, Focused, _ntHovered, NTEffectiveBackColor, Parent?.BackColor ?? SystemColors.Control) == 1)
                {
                    NTBorders.FillInsideBorder(g, bounds, NTEffectiveBackColor);
                }

                break;
            default:
                NTBorders.Paint(g, bounds, BorderStyle);
                break;
        }

        (bool h, bool v) = NTScrollBarsShown;
        if (!h && !v)
        {
            return;
        }

        NTLayoutScrollBars();
        if (v)
        {
            NTVBar.Paint(g);
        }

        if (h)
        {
            NTHBar.Paint(g);
        }

        if (v && h)
        {
            Rectangle corner = new(NTVBar.Bounds.X, NTHBar.Bounds.Y, NTVBar.Bounds.Width, NTHBar.Bounds.Height);
            NTScrollBar.PaintCorner(g, corner);
        }
    }

    /// <summary>
    ///  Paints the .NET 11 modern chrome (TextBoxBase.OnNcPaint of .NET 11): the field surface, a rounded
    ///  <see cref="BorderStyle.Fixed3D"/> frame whose side and bottom strokes follow the state, and the accent focus
    ///  underline. The colors come from the theme (back color, accent, dark mode and the "Field.*" palette).
    /// </summary>
    private void NTPaintModernChrome(Graphics graphics, Rectangle bounds)
    {
        int cornerRadius = ScaleVisualStylesMetric(ModernControlVisualStyles.FieldCornerRadius);
        Size focusBorderMetrics = ModernControlVisualStyles.GetFocusBorderMetrics(
            Application.SystemVisualSettings.FocusBorderMetrics,
            Application.SystemVisualSettings.TextScaleFactor,
            DeviceDpiInternal);
        int borderThickness = ScaleVisualStylesMetric(ModernControlVisualStyles.BorderThickness);
        bool focused = Focused && Enabled;
        Color clientBackColor = NTTheme.Resolve(NTEffectiveBackColor);

        ModernFieldStrokeContext strokeContext = new(
            BackColor: clientBackColor,
            Enabled: Enabled,
            ReadOnly: ReadOnly,
            Focused: false,
            Hovered: _ntHovered,
            DarkMode: NTTheme.IsDark,
            AccentColor: Application.SystemVisualSettings.AccentColor,
            DeviceDpi: DeviceDpiInternal);
        ModernFieldStroke stroke = ModernFieldStrokeResolver.GetStroke(strokeContext);
        Color parentBackColor = Parent?.BackColor ?? BackColor;
        int bottomEdgeThickness = Math.Max(1, (int)MathF.Round(stroke.BottomThicknessDip * DeviceDpiInternal / 96f));

        SolidBrush clientBackgroundBrush = NTThemeBrushes.Brush(clientBackColor);
        Pen adornerPen = NTThemeBrushes.Pen(stroke.SideTopColor, borderThickness);

        // Making sure we never color outside the lines.
        Rectangle deflatedBounds = bounds;
        deflatedBounds.Width -= 1;
        deflatedBounds.Height -= 1;

        GraphicsState state = graphics.Save();
        graphics.SmoothingMode = BorderStyle == BorderStyle.Fixed3D ? SmoothingMode.AntiAlias : SmoothingMode.None;
        bool canRenderRoundedChrome = CanRenderVisualStylesRoundedChrome(deflatedBounds, cornerRadius, borderThickness);

        if (BorderStyle == BorderStyle.Fixed3D && canRenderRoundedChrome)
        {
            ParentBackgroundRenderer.Paint(this, graphics, bounds, parentBackColor);
        }
        else
        {
            graphics.FillRectangle(NTThemeBrushes.Brush(parentBackColor), bounds);
        }

        switch (BorderStyle)
        {
            case BorderStyle.None:
                graphics.FillRectangle(clientBackgroundBrush, deflatedBounds);
                break;

            case BorderStyle.FixedSingle:
                graphics.FillRectangle(clientBackgroundBrush, deflatedBounds);
                graphics.DrawRectangle(adornerPen, deflatedBounds);
                break;

            case BorderStyle.Fixed3D:
                if (canRenderRoundedChrome)
                {
                    using GraphicsPath roundedBodyPath = new();
                    roundedBodyPath.AddRoundedRectangle(deflatedBounds, new Size(cornerRadius, cornerRadius));
                    graphics.FillPath(clientBackgroundBrush, roundedBodyPath);
                    graphics.DrawPath(adornerPen, roundedBodyPath);
                }
                else
                {
                    // Chrome degradation fallback - flat render in place of the broken lozenge.
                    graphics.FillRectangle(clientBackgroundBrush, deflatedBounds);
                    graphics.DrawRectangle(adornerPen, deflatedBounds);
                }

                break;
        }

        // The lower edge: the strong stroke (the accent when focused) along the rounded field, one pixel for the
        // straight styles.
        Color focusColor = GetVisualStylesFocusColor(SystemInformation.HighContrast);
        if (BorderStyle == BorderStyle.Fixed3D && canRenderRoundedChrome)
        {
            using GraphicsPath bottomEdgePath = CreateVisualStylesBottomEdgePath(deflatedBounds, cornerRadius, bottomEdgeThickness);
            graphics.FillPath(NTThemeBrushes.Brush(focused ? focusColor : stroke.BottomColor), bottomEdgePath);
        }
        else if (BorderStyle == BorderStyle.FixedSingle || (BorderStyle == BorderStyle.None && focused))
        {
            Pen bottomPen = NTThemeBrushes.Pen(focused ? focusColor : stroke.BottomColor, borderThickness);
            graphics.DrawLine(bottomPen, deflatedBounds.Left, deflatedBounds.Bottom, deflatedBounds.Right, deflatedBounds.Bottom);
        }
        else if (focused && BorderStyle == BorderStyle.Fixed3D)
        {
            Pen focusPen = NTThemeBrushes.Pen(focusColor, borderThickness);
            int focusLineCount = Math.Min(Math.Max(2, focusBorderMetrics.Height), Math.Max(1, deflatedBounds.Height));
            for (int i = 0; i < focusLineCount; i++)
            {
                graphics.DrawLine(focusPen, deflatedBounds.Left, deflatedBounds.Bottom - i, deflatedBounds.Right, deflatedBounds.Bottom - i);
            }
        }

        graphics.Restore(state);
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  <para>
    ///   Switching between the classic and the modern (Net11 and later) modes changes the metrics (the padding band
    ///   and the preferred height); modern-to-modern transitions only repaint.
    ///  </para>
    /// </remarks>
    protected override VisualStylesModeChangeImpact GetVisualStylesModeChangeImpact(
        VisualStylesMode oldMode,
        VisualStylesMode newMode)
    {
        bool oldUsesModernMetrics = oldMode >= VisualStylesMode.Net11;
        bool newUsesModernMetrics = newMode >= VisualStylesMode.Net11;

        return oldUsesModernMetrics != newUsesModernMetrics
            ? VisualStylesModeChangeImpact.Metrics
            : VisualStylesModeChangeImpact.Repaint;
    }

    /// <inheritdoc/>
    protected override void OnVisualStylesModeChanged(EventArgs e)
    {
        base.OnVisualStylesModeChanged(e);
        AdjustHeight(false);
        NTEnsureModernMultilineAutoSizeHeight();
        NTUpdateNonClient();
        NTInvalidateNonClient();
    }

    /// <summary>An auto sized multiline text box is at least one line high in the modern mode.</summary>
    private void NTEnsureModernMultilineAutoSizeHeight()
    {
        if (!AutoSize || !Multiline || !NTModernChrome)
        {
            return;
        }

        int singleLineHeight = PreferredHeight;
        if (Height < singleLineHeight)
        {
            Height = singleLineHeight;
            _requestedHeight = singleLineHeight;
        }
    }

    /// <summary>The height at the top of the vertical scroll bar's strip that it leaves free (RichTextBox's toolbar).</summary>
    private protected virtual int NTScrollBarTopInset => 0;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTWindowOriginOnSurface;
            if ((NTScrollBarsShown.Vertical ? _ntVBar : null) is { } vertical)
            {
                yield return (vertical, origin);
            }

            if ((NTScrollBarsShown.Horizontal ? _ntHBar : null) is { } horizontal)
            {
                yield return (horizontal, origin);
            }
        }
    }

    internal override NTScrollBar? NTAccessibleScrollBar(bool vertical) => vertical ? _ntVBar : _ntHBar;

    private NTScrollBar NTVBar => _ntVBar ??= NTCreateBar(vertical: true);

    private NTScrollBar NTHBar => _ntHBar ??= NTCreateBar(vertical: false);

    private NTScrollBar NTCreateBar(bool vertical)
    {
        NTScrollBar bar = new(vertical, _ => NTInvalidateNonClient());
        bar.AttachOverlay(this, vertical ? () => NTScrollBarsShown.Vertical : () => NTScrollBarsShown.Horizontal);
        bar.Scroll += (type, position) => NTOnScroll(vertical, type, position);
        return bar;
    }

    private void NTLayoutScrollBars()
    {
        Padding border = NTBorderPadding;
        Rectangle inner = new(border.Left, border.Top, Width - border.Horizontal, Height - border.Vertical);
        int vWidth = SystemInformation.VerticalScrollBarWidth;
        int hHeight = SystemInformation.HorizontalScrollBarHeight;
        (bool h, bool v) = NTScrollBarsShown;
        if (v)
        {
            int top = Math.Min(NTScrollBarTopInset, inner.Height);
            Rectangle vInner = new(inner.X, inner.Y + top, inner.Width, inner.Height - top);
            NTVBar.Bounds = NTVerticalScrollBarBounds(vInner, vWidth, Math.Max(0, vInner.Height - (h ? hHeight : 0)));
        }

        if (h)
        {
            NTHBar.Bounds = new Rectangle(inner.Left + (v && NTLeftScrollBar ? vWidth : 0), inner.Bottom - hHeight, Math.Max(0, inner.Width - (v ? vWidth : 0)), hHeight);
        }
    }

    /// <summary>Updates the scroll bars from the engine's scroll state (what EDIT did with SetScrollInfo).</summary>
    private void NTUpdateScrollBars()
    {
        if (_ntEditor is not { } editor || _ntUpdatingScrollBars)
        {
            return;
        }

        (bool h, bool v) = NTScrollBarsShown;
        if (!h && !v)
        {
            return;
        }

        _ntUpdatingScrollBars = true;
        try
        {
            if (v)
            {
                NTScrollBar bar = NTVBar;
                int page = Math.Max(1, editor.VerticalScrollPage);
                int extent = Math.Max(editor.VerticalScrollExtent, editor.VerticalScrollPosition + page);
                bar.Minimum = 0;
                bar.Maximum = Math.Max(0, extent - 1);
                bar.PageSize = page;
                bar.Enabled = Enabled && editor.VerticalScrollExtent > page;
                if (!bar.IsTracking)
                {
                    bar.Value = editor.VerticalScrollPosition;
                }
            }

            if (h)
            {
                NTScrollBar bar = NTHBar;
                int page = Math.Max(1, editor.TextArea.Width);
                int max = Math.Max(editor.ContentWidth, editor.ScrollX + page);
                bar.Minimum = 0;
                bar.Maximum = Math.Max(0, max - 1);
                bar.PageSize = page;
                bar.Enabled = Enabled && max > page;
                if (!bar.IsTracking)
                {
                    bar.Value = editor.ScrollX;
                }
            }
        }
        finally
        {
            _ntUpdatingScrollBars = false;
        }

        NTInvalidateNonClient();
    }

    /// <summary>WM_VSCROLL / WM_HSCROLL handling of EDIT.</summary>
    private void NTOnScroll(bool vertical, ScrollEventType type, int position)
    {
        NTTextEngine editor = NTEngine;
        if (vertical)
        {
            int page = Math.Max(1, editor.VerticalScrollPage);
            int small = Math.Max(1, editor.VerticalScrollLine);
            int line = editor.VerticalScrollPosition;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => line - small,
                ScrollEventType.SmallIncrement => line + small,
                ScrollEventType.LargeDecrement => line - page,
                ScrollEventType.LargeIncrement => line + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => editor.VerticalScrollMaxPosition,
                _ => line,
            };

            editor.ScrollTo(target, editor.ScrollX);
        }
        else
        {
            int page = Math.Max(1, editor.TextArea.Width);
            int small = Math.Max(1, (int)Math.Round(Font.Size));
            int x = editor.ScrollX;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => x - small,
                ScrollEventType.SmallIncrement => x + small,
                ScrollEventType.LargeDecrement => x - page,
                ScrollEventType.LargeIncrement => x + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => editor.MaxScrollX,
                _ => x,
            };

            editor.ScrollTo(editor.VerticalScrollPosition, target);
        }

        NTUpdateScrollBars();
    }

    private NTScrollBar? NTBarAt(Point windowLocation)
    {
        (bool h, bool v) = NTScrollBarsShown;
        NTLayoutScrollBars();
        if (v && NTVBar.Bounds.Contains(windowLocation))
        {
            return NTVBar;
        }

        if (h && NTHBar.Bounds.Contains(windowLocation))
        {
            return NTHBar;
        }

        return null;
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation)
    {
        if (_ntMouseBar is { IsTracking: true } tracking)
        {
            tracking.OnMouseMove(windowLocation);
            return;
        }

        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar != _ntMouseBar)
        {
            _ntMouseBar?.OnMouseLeave();
            _ntMouseBar = bar;
        }

        bar?.OnMouseMove(windowLocation);
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar is null)
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
            return;
        }

        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntMouseBar = bar;
        Capture = true;
        bar.OnMouseDown(windowLocation, button);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _ntMouseBar?.OnMouseUp(windowLocation, button);
        Capture = false;
    }

    internal override bool NTHandlesMouseWheel => Multiline;

    /// <summary>A multiline text box scrolls vertically on the wheel; a single line box does not say.</summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        if (!Multiline)
        {
            return null;
        }

        if (!vertical || _ntEditor is not { } editor)
        {
            return false;
        }

        return forward ? editor.VerticalScrollPosition < editor.VerticalScrollMaxPosition : editor.VerticalScrollPosition > 0;
    }

    /// <summary>The height of a line of a text box, which scrolls by lines; a rich text box moves by the finger's pixels.</summary>
    internal override int NTTouchLineHeight(bool vertical)
        => vertical && Multiline && _ntEditor is NTTextEditor text ? Math.Max(1, text.LineHeight) : 0;

    internal override NTScrollArea? NTScrollArea
    {
        get
        {
            if (!Multiline || _ntEditor is not { VerticalScrollMaxPosition: > 0 } editor)
            {
                return null;
            }

            int lines = SystemInformation.MouseWheelScrollLines;
            return new NTScrollArea(
                Rectangle.Intersect(ClientRectangle, editor.TextArea),
                new Point(0, editor.VerticalScrollPosition),
                new Point(0, editor.VerticalScrollMaxPosition),
                NTTouchLineHeight(vertical: true))
            {
                Wheel = lines < 0 ? editor.VerticalScrollPage : Math.Max(1, lines * Math.Max(1, editor.VerticalScrollLine)),
            };
        }
    }

    /// <summary>An editable text box takes typed text (touch platforms show their on-screen keyboard).</summary>
    internal override bool NTAcceptsTextEditing => !ReadOnly && Enabled;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        bool handled = base.NTOnMouseWheel(location, deltaX, deltaY);
        if (Multiline && deltaY != 0 && _ntEditor is { } editor)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = Math.Max(1, editor.VerticalScrollLine);
            int delta = NTTopLevelWindow.IsTouchMovement && editor is not NTTextEditor ? -deltaY   // a finger: its own pixels
                : lines < 0 ? -editor.VerticalScrollPage * Math.Sign(deltaY) : -deltaY * lines * step / 120;
            if (delta == 0)
            {
                delta = -Math.Sign(deltaY);
            }

            editor.ScrollTo(editor.VerticalScrollPosition + delta, editor.ScrollX);
            return true;
        }

        return handled;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Hover and focus
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnMouseEnter(EventArgs e)
    {
        _ntHovered = true;
        NTInvalidateNonClient();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _ntHovered = false;
        _ntMouseBar?.OnMouseLeave();
        _ntMouseBar = null;
        NTInvalidateNonClient();
        base.OnMouseLeave(e);
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        NTLayoutEditor();
        NTUpdateScrollBars();
        base.OnClientSizeChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        NTUpdateScrollBars();
        NTInvalidateNonClient();
        Invalidate();
    }

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (!Focused)
        {
            return;
        }

        NTRestartCaretBlink();
        NTUpdateTextInputArea();
        NTInvalidateNonClient();
        Invalidate();
    }

    internal override void NTOnKillFocus()
    {
        _ntCaretTimer?.Stop();
        _ntEditor?.EndComposition();
        _ntEditor?.MouseUp();
        NTHideTextMirror();
        NTTopLevel?.EndTextInput();
        base.NTOnKillFocus();
        NTInvalidateNonClient();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Caret
    // ------------------------------------------------------------------------------------------------------------

    private void NTRestartCaretBlink()
    {
        _ntCaretOn = true;
        if (!Focused)
        {
            return;
        }

        int blink = SystemInformation.CaretBlinkTime;
        if (blink > 0)
        {
            _ntCaretTimer ??= new NTTimer(NTOnCaretTimer);
            _ntCaretTimer.Interval = blink;
            _ntCaretTimer.Stop();
            _ntCaretTimer.Start();
        }

        Invalidate(Rectangle.Inflate(NTEngine.CaretBounds, 1, 0));
    }

    private void NTOnCaretTimer()
    {
        if (!Focused || IsDisposed)
        {
            _ntCaretTimer?.Stop();
            _ntCaretOn = true;
            return;
        }

        _ntCaretOn = !_ntCaretOn;
        Invalidate(Rectangle.Inflate(NTEngine.CaretBounds, 1, 0));
    }

    /// <summary>Whether the caret is currently drawn (it blinks while the control has the focus).</summary>
    internal bool NTCaretVisible => Focused && _ntCaretOn;

    /// <summary>Tells the platform where the caret is, for the IME candidate window.</summary>
    private void NTUpdateTextInputArea()
    {
        if (!Focused || NTTopLevel is not { } window || !IsHandleCreated)
        {
            return;
        }

        window.UpdateTextInputArea(NTClientToSurface(NTEngine.CompositionCaretBounds));
        NTUpdateTextMirror();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard (WM_GETDLGCODE, WM_KEYDOWN, WM_CHAR, WM_IME_COMPOSITION)
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode
    {
        get
        {
            // EDIT: DLGC_WANTCHARS | DLGC_HASSETSEL | DLGC_WANTARROWS, plus DLGC_WANTALLKEYS for ES_MULTILINE;
            // then TextBoxBase.WmGetDlgCode adds or removes the tab.
            NTDialogCodes codes = NTDialogCodes.WantChars | NTDialogCodes.WantArrows;
            if (Multiline)
            {
                codes |= NTDialogCodes.WantAllKeys;
            }

            return AcceptsTab ? codes | NTDialogCodes.WantTab : codes & ~(NTDialogCodes.WantTab | NTDialogCodes.WantAllKeys);
        }
    }

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        Keys keyData = e.KeyData;
        Keys key = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        bool control = (keyData & Keys.Control) != 0;
        if ((keyData & Keys.Alt) == 0)
        {
            if (key == Keys.Delete && shift && !control)
            {
                NTCutCore();
                return;
            }

            if (key == Keys.Insert && shift && !control)
            {
                if (!ReadOnly)
                {
                    NTPasteCore();
                }

                return;
            }

            if (key == Keys.Insert && control && !shift)
            {
                Copy();
                return;
            }

            if (NTEngine.HandleKeyDown(keyData, ShortcutsEnabled))
            {
                NTEngine.BreakUndoMerge();
                return;
            }
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        NTTextEngine editor = NTEngine;
        editor.EndComposition();
        switch (e.KeyChar)
        {
            case '\x03':
                Copy();
                return;
            case '\x16':
                if (!ReadOnly)
                {
                    NTPasteCore();
                }

                return;
            case '\x18':
                NTCutCore();
                return;
            case '\x1a':
                if (!ReadOnly)
                {
                    NTUndoCore();
                }

                return;
        }

        if (!editor.HandleChar(e.KeyChar, ShortcutsEnabled))
        {
            base.NTDefaultKeyPress(e);
        }
    }

    internal override void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
        if (ReadOnly || !Enabled || (!CanEnableIme && text.Length > 0))
        {
            NTEngine.EndComposition();
            return;
        }

        NTEngine.SetComposition(text, cursor, selectionLength);
        NTUpdateTextInputArea();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse (WM_LBUTTONDOWN / WM_MOUSEMOVE / WM_LBUTTONUP of EDIT)
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        if (button == MouseButtons.Left && Enabled)
        {
            if (CanFocus && !Focused)
            {
                Focus();
            }

            if (clicks >= 2)
            {
                _doubleClickFired = true;
            }

            if (!NTHandleEditorMouseDown(location, clicks))
            {
                NTEngine.EndComposition();
                NTEngine.MouseDown(location, clicks, (ModifierKeys & Keys.Shift) != 0);
                NTStartDragTimer();
            }
        }
        else if (button == MouseButtons.Middle && Enabled && NTPrimarySelection.Platform is not null)
        {
            // X11: the middle button pastes the PRIMARY selection at the click point (GTK's behavior).
            bool wasFocused = Focused;
            if (CanFocus && !wasFocused)
            {
                NTSuppressSelectOnFocus();
                Focus();
            }

            NTPrimarySelection.HandleMiddleClick(NTEngine, location, ReadOnly, wasFocused, NTPasteText);
        }

        base.NTOnMouseDown(location, button, clicks);
    }

    /// <summary>A left button press the control handles instead of the editor (RichTextBox: links, the selection margin).</summary>
    private protected virtual bool NTHandleEditorMouseDown(Point location, int clicks) => false;

    internal override void NTOnMouseMove(Point location)
    {
        if (_ntMouseBar is not null && !_ntMouseBar.IsTracking)
        {
            _ntMouseBar.OnMouseLeave();
            _ntMouseBar = null;
        }

        if (_ntEditor is { IsMouseSelecting: true } editor)
        {
            editor.MouseMove(location);
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            _ntEditor?.MouseUp();
            _ntDragTimer?.Stop();
            if (_ntEditor is { } editor)
            {
                NTPrimarySelection.OnMouseSelectionEnded(editor);
            }
        }

        base.NTOnMouseUp(location, button);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _ntEditor?.MouseUp();
            _ntDragTimer?.Stop();
            if (_ntEditor is { } editor)
            {
                NTPrimarySelection.OnMouseSelectionEnded(editor);
            }

            if (_ntMouseBar is { IsTracking: true } bar)
            {
                bar.Cancel();
            }
        }

        base.OnMouseCaptureChanged(e);
    }

    private void NTStartDragTimer()
    {
        _ntDragTimer ??= new NTTimer(() =>
        {
            if (_ntEditor is { IsMouseSelecting: true, NeedsDragScroll: true } editor)
            {
                editor.DragScroll();
            }
            else if (_ntEditor is not { IsMouseSelecting: true })
            {
                _ntDragTimer?.Stop();
            }
        })
        {
            Interval = 50,
        };

        _ntDragTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ntCaretTimer?.Stop();
            _ntDragTimer?.Stop();
            NTReleaseTextProvider();
            NTDisposeEditMenu();
        }

        base.Dispose(disposing);
    }
}
