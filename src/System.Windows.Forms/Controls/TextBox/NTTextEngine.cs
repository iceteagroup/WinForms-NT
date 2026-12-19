// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;

namespace System.Windows.Forms;

/// <summary>
///  The editing engine behind <see cref="TextBoxBase"/>: what the native EDIT and RichEdit windows did. The plain text
///  engine is <see cref="NTTextEditor"/> (TextBox, MaskedTextBox); <see cref="NTRichTextEditor"/> is the rich text
///  engine of <see cref="RichTextBox"/>.
/// </summary>
/// <remarks>
///  <para>
///   Indexes are character positions in <see cref="Text"/>. Lines are visual lines (after word wrap). Vertical scrolling
///   is in engine units (<see cref="VerticalScrollPosition"/>): lines for the plain engine, pixels for the rich one.
///  </para>
/// </remarks>
internal abstract class NTTextEngine
{
    // ------------------------------------------------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The text changed (the EN_CHANGE notification).</summary>
    internal event Action? TextChanged;

    /// <summary>The selection or the caret moved.</summary>
    internal event Action? SelectionChanged;

    /// <summary>The scroll position or the scrollable extent changed.</summary>
    internal event Action? ScrollChanged;

    /// <summary>Part of the view (client coordinates) must be repainted; <see langword="null"/> for the whole view.</summary>
    internal event Action<Rectangle?>? Invalidated;

    /// <summary>The user tried to enter text over <see cref="MaxLength"/> (EN_MAXTEXT).</summary>
    internal event Action? MaxTextReached;

    private protected void RaiseTextChanged() => TextChanged?.Invoke();

    private protected void RaiseSelectionChanged() => SelectionChanged?.Invoke();

    private protected void RaiseScrollChanged() => ScrollChanged?.Invoke();

    private protected void RaiseMaxTextReached() => MaxTextReached?.Invoke();

    internal void Invalidate() => Invalidated?.Invoke(null);

    internal void Invalidate(Rectangle area) => Invalidated?.Invoke(area);

    // ------------------------------------------------------------------------------------------------------------
    // Configuration
    // ------------------------------------------------------------------------------------------------------------

    internal abstract Font Font { get; set; }

    internal abstract bool Multiline { get; set; }

    internal abstract bool WordWrap { get; set; }

    internal abstract bool RightToLeft { get; set; }

    internal bool ReadOnly { get; set; }

    /// <summary>The maximum number of characters the user can enter (EM_LIMITTEXT); applies to user input only.</summary>
    internal int MaxLength { get; set; } = int.MaxValue;

    /// <summary>The formatting rectangle (EM_GETRECT) in client coordinates.</summary>
    internal abstract Rectangle TextArea { get; set; }

    /// <summary>
    ///  Whether the text is measured for ClearType text (<see cref="NTTextRendering"/>): the advances of unhinted text,
    ///  which ClearType glyphs keep (placed at fractional positions), instead of the hinted whole pixel advances of
    ///  grayscale text. The host sets it from the device scale; <see cref="Paint"/> follows the graphics it paints on.
    ///  Changing it lays the text out again.
    /// </summary>
    internal abstract bool ClearTypeText { get; set; }

    /// <summary>The text settings a paint restores (<see cref="BeginTextPaint"/>).</summary>
    private protected readonly record struct TextPaintState(TextRenderingHint Hint, TextSubpixelOrder Order, float Gamma, float Contrast, bool Fractional);

    /// <summary>
    ///  Sets the text rendering of a paint: ClearType where the graphics draws ClearType text and the background is
    ///  opaque (per-channel blending needs it; transparent backgrounds get grayscale text), with the measurement mode to
    ///  match; otherwise grayscale hinted text at the hinted advances, as before.
    /// </summary>
    private protected TextPaintState BeginTextPaint(Graphics g, Color backColor)
    {
        TextPaintState state = new(g.TextRenderingHint, g.TextSubpixelOrder, g.TextGamma, g.TextEnhancedContrast, g.FractionalGridFitAdvances);
        bool clearType = NTTextRendering.UsesClearType(g, out NTTextSmoothing smoothing) && NTTheme.Resolve(backColor).A == 255;
        if (clearType != ClearTypeText)
        {
            ClearTypeText = clearType;
        }

        if (clearType)
        {
            NTTextRendering.ApplyClearType(g, smoothing);
        }
        else
        {
            // TextRenderer's rule (NTTextRendering.Apply): unhinted above 16 device pixels per em, where the hinted glyphs
            // sat a device pixel off TextRenderer's (a PropertyGrid value moved when its edit box showed, at 150 %).
            g.TextRenderingHint = NTTextRendering.GrayscaleHint(g, Font, NTTextEditor.DrawRenderingHint);
            g.TextSubpixelOrder = TextSubpixelOrder.None;
            g.TextGamma = 1f;
            g.TextEnhancedContrast = NTTextRendering.GrayscaleEnhancedContrast(g);
            g.FractionalGridFitAdvances = false;
        }

        return state;
    }

    private protected static void EndTextPaint(Graphics g, in TextPaintState state)
    {
        g.TextRenderingHint = state.Hint;
        g.TextSubpixelOrder = state.Order;
        g.TextGamma = state.Gamma;
        g.TextEnhancedContrast = state.Contrast;
        g.FractionalGridFitAdvances = state.Fractional;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Text and selection
    // ------------------------------------------------------------------------------------------------------------

    internal abstract string Text { get; }

    internal abstract int TextLength { get; }

    /// <summary>Whether the text was modified by the user (EM_GETMODIFY).</summary>
    internal bool Modified { get; set; }

    internal abstract int SelectionStart { get; }

    internal abstract int SelectionLength { get; }

    internal int SelectionEnd => SelectionStart + SelectionLength;

    /// <summary>The caret position (the active end of the selection).</summary>
    internal abstract int CaretIndex { get; }

    /// <summary>Replaces the whole text (WM_SETTEXT): the caret goes to the start, the undo history is cleared.</summary>
    internal abstract void SetText(string? text);

    /// <summary>Selects text (EM_SETSEL). <paramref name="caret"/> is the active end.</summary>
    internal abstract void Select(int anchor, int caret);

    internal abstract void SelectAll();

    /// <summary>Replaces characters (EM_REPLACESEL-like primitive used by the API); the caret goes after the new text.</summary>
    internal abstract void Replace(int start, int length, string text, bool canUndo = true);

    /// <summary>Deletes the selection, or the character after the caret (Delete).</summary>
    internal abstract bool Delete();

    // ------------------------------------------------------------------------------------------------------------
    // Clipboard and undo
    // ------------------------------------------------------------------------------------------------------------

    internal abstract void Copy();

    internal abstract void Cut();

    internal abstract void Paste();

    internal abstract bool CanUndo { get; }

    internal abstract bool CanRedo { get; }

    internal abstract bool Undo();

    internal abstract bool Redo();

    /// <summary>Clears the undo history (EM_EMPTYUNDOBUFFER).</summary>
    internal abstract void ClearUndo();

    /// <summary>Starts a new undo step for the next change.</summary>
    internal abstract void BreakUndoMerge();

    // ------------------------------------------------------------------------------------------------------------
    // Lines and coordinates
    // ------------------------------------------------------------------------------------------------------------

    internal abstract int LineCount { get; }

    /// <summary>The visual line containing <paramref name="index"/> (EM_LINEFROMCHAR).</summary>
    internal abstract int LineIndexOf(int index);

    /// <summary>The first character of a visual line (EM_LINEINDEX), or -1.</summary>
    internal abstract int GetLineStart(int line);

    /// <summary>The line the caret is displayed on.</summary>
    internal abstract int CaretLine { get; }

    /// <summary>The client position of the character at <paramref name="index"/> (EM_POSFROMCHAR).</summary>
    internal abstract Point GetPositionFromIndex(int index);

    /// <summary>The character nearest to a client point (EM_CHARFROMPOS).</summary>
    internal abstract int GetIndexFromPosition(Point point);

    /// <summary>The caret rectangle in client coordinates.</summary>
    internal abstract Rectangle CaretBounds { get; }

    /// <summary>The caret rectangle including the composition cursor, for the IME candidate window.</summary>
    internal abstract Rectangle CompositionCaretBounds { get; }

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The vertical scroll position in engine units (lines or pixels).</summary>
    internal abstract int VerticalScrollPosition { get; }

    /// <summary>The largest <see cref="VerticalScrollPosition"/>.</summary>
    internal abstract int VerticalScrollMaxPosition { get; }

    /// <summary>The vertical extent of the content in engine units (the scroll bar's range is 0 to this minus one).</summary>
    internal abstract int VerticalScrollExtent { get; }

    /// <summary>The visible part of the vertical extent (the scroll bar's page).</summary>
    internal abstract int VerticalScrollPage { get; }

    /// <summary>The vertical scroll step of a scroll bar arrow (and of one wheel line).</summary>
    internal abstract int VerticalScrollLine { get; }

    /// <summary>The horizontal scroll offset in pixels.</summary>
    internal abstract int ScrollX { get; }

    /// <summary>The widest line, for the horizontal scroll range.</summary>
    internal abstract int ContentWidth { get; }

    /// <summary>The largest <see cref="ScrollX"/>.</summary>
    internal abstract int MaxScrollX { get; }

    /// <summary>Scrolls to a vertical position (engine units) and a horizontal offset (pixels).</summary>
    internal abstract void ScrollTo(int vertical, int scrollX);

    /// <summary>Scrolls the view so that the caret is visible (EM_SCROLLCARET).</summary>
    internal abstract void EnsureCaretVisible();

    /// <summary>
    ///  Scrolls the view, without moving the caret, so that the line of <paramref name="index"/> is at the top of the
    ///  text area (<paramref name="alignToTop"/>) or at its bottom, as far as the scroll range allows, and the character
    ///  horizontally in view (UI Automation's ScrollIntoView of a text range). Returns whether the view has a text area.
    /// </summary>
    internal virtual bool ScrollIndexIntoView(int index, bool alignToTop)
    {
        Rectangle area = TextArea;
        if (area.Width <= 0 || area.Height <= 0)
        {
            return false;
        }

        index = Math.Clamp(index, 0, TextLength);
        Point position = GetPositionFromIndex(index);
        int height = Math.Max(1, LineHeightAt(index));
        int pixels = alignToTop ? position.Y - area.Top : position.Y + height - area.Bottom;

        // The plain engine scrolls by lines, the rich one by pixels.
        int units = this is NTTextEditor
            ? (int)(alignToTop ? Math.Floor(pixels / (double)height) : Math.Ceiling(pixels / (double)height))
            : pixels;
        int vertical = Multiline ? Math.Clamp(VerticalScrollPosition + units, 0, Math.Max(0, VerticalScrollMaxPosition)) : VerticalScrollPosition;

        int scrollX = ScrollX;
        if (position.X < area.Left)
        {
            scrollX -= area.Left - position.X;
        }
        else if (position.X >= area.Right)
        {
            scrollX += position.X - area.Right + 1;
        }

        ScrollTo(vertical, Math.Clamp(scrollX, 0, Math.Max(0, MaxScrollX)));
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting and input
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Paints the visible text. The background must already be painted.</summary>
    internal abstract void Paint(Graphics g, Rectangle clip, Color foreColor, Color backColor, bool showSelection, bool showCaret);

    /// <summary>The default handling of a key down. Returns whether the key was handled.</summary>
    internal abstract bool HandleKeyDown(Keys keyData, bool shortcutsEnabled = true);

    /// <summary>The default handling of a character (WM_CHAR). Returns whether the character was handled.</summary>
    internal abstract bool HandleChar(char c, bool shortcutsEnabled = true);

    internal abstract void MouseDown(Point point, int clicks, bool shift);

    internal abstract void MouseMove(Point point);

    internal abstract void MouseUp();

    internal abstract bool IsMouseSelecting { get; }

    /// <summary>Whether a mouse selection is in progress outside the view (the host repeats <see cref="DragScroll"/>).</summary>
    internal abstract bool NeedsDragScroll { get; }

    internal abstract void DragScroll();

    /// <summary>The IME composition string in progress (displayed at the caret, not yet part of the text).</summary>
    internal abstract void SetComposition(string text, int cursor, int selectionLength = 0);

    internal abstract void EndComposition();

    // ------------------------------------------------------------------------------------------------------------
    // Native text input (the keyboards of mobile platforms, see NTTextInputDocument)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The IME composition string in progress.</summary>
    internal virtual string Composition => string.Empty;

    /// <summary>The width of the first <paramref name="length"/> characters of the composition string.</summary>
    internal virtual float MeasureComposition(int length) => 0;

    /// <summary>Whether the text is masked (a password): native keyboards see the mask characters.</summary>
    internal virtual bool IsPassword => false;

    /// <summary>The text as a native keyboard sees it: <see cref="Text"/> with the same indexes (a password is masked).</summary>
    internal virtual string InputText => Text;

    /// <summary>The line break a new line typed on a native keyboard becomes.</summary>
    internal virtual string InputLineBreak => "\n";

    /// <summary>The word at <paramref name="index"/> with the spaces that follow it (double click, the edit menu's Select).</summary>
    internal virtual (int Start, int End) GetWordAt(int index) => (index, index);

    // ------------------------------------------------------------------------------------------------------------
    // PRIMARY selection (X11, see NTPrimarySelection)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The text the engine offers as the PRIMARY selection: the selected text, nothing for a password.</summary>
    internal virtual string? PrimarySelectionText
        => SelectionLength > 0 && !IsPassword ? Text.Substring(SelectionStart, SelectionLength) : null;

    /// <summary>The selection changed during a mouse selection: PRIMARY is owned when it ends.</summary>
    internal bool PrimarySelectionPending { get; set; }

    /// <summary>
    ///  Replaces the selection with text pasted by the user (a middle-click paste of the PRIMARY selection): the rules of
    ///  typed text apply (read-only, length limit, casing, the first line of a single-line text box).
    /// </summary>
    internal abstract bool PasteText(string text);

    /// <summary>The height of the line that displays <paramref name="index"/>, in pixels.</summary>
    internal virtual int LineHeightAt(int index) => Math.Max(1, CaretBounds.Height);
}
