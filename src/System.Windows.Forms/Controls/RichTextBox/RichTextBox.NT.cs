// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT: the RichTextBox hosts the managed rich text engine (NTRichTextEditor) in place of the RichEdit window:
// engine creation and synchronization, scroll bars, the selection margin, links, the cursor and drag and drop.
public partial class RichTextBox
{
    // The width of the selection margin (RichEdit's selection bar).
    private const int NTSelectionMarginWidth = 8;

    private int _lastScrollY;
    private int _lastScrollX;
    private (bool Horizontal, bool Vertical) _ntScrollBarsShown;
    private bool _ntUpdatingScrollBarVisibility;

    // Drag and drop of the selection (EnableAutoDragDrop).
    private Point _ntDragStart;
    private bool _ntDragPending;
    private bool _ntDragging;

    // The RTF assigned while the handle could not be created (RichTextBox._textRtf).
    private string? _ntRtf;

    // The SelectionBackColor assigned without a handle (RichTextBox._selectionBackColorToSetOnHandleCreated).
    private Color _ntSelectionBackColor = Color.Empty;

    /// <summary>A length in pixels as RichEdit keeps it in twips: values that do not fit are 0.</summary>
    private static int NTTwipsRange(int pixels) => pixels is > int.MaxValue / 15 or < int.MinValue / 15 ? 0 : pixels;

    /// <summary>
    ///  RichTextBox's ForceHandleCreate: the members that sent messages to RichEdit create the handle (and throw once the
    ///  control is disposed). Returns whether the handle exists: a subclass whose CreateHandle does nothing gets the
    ///  values RichTextBox returns without a window.
    /// </summary>
    private bool NTForceHandle()
    {
        if (!IsHandleCreated)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            CreateHandle();
        }

        return IsHandleCreated;
    }

    /// <summary>The engine repaints itself without raising Invalidated, like the RichEdit window did.</summary>
    private protected override void NTOnEngineInvalidated(Rectangle? rect) => NTRepaintClient(rect);

    /// <summary>The rich text engine.</summary>
    internal NTRichTextEditor NTRich => (NTRichTextEditor)NTEngine;

    private protected override NTTextEngine NTCreateEngine()
    {
        NTRichTextEditor editor = new()
        {
            DetectUrls = _detectUrls,
            AutoWordSelection = _autoWordSelection,
            BulletIndent = _bulletIndent,
            RichShortcutsEnabled = _richTextShortcutsEnabled,
            RightMargin = _rightMargin,
            Zoom = float.IsNaN(_zoomFactor) ? 1 : _zoomFactor,
        };

        editor.SelectionChanged += () =>
        {
            OnSelectionChanged(EventArgs.Empty);
            NTUpdateToolbarState();
        };
        editor.ScrollChanged += NTOnEditorScrollChanged;
        editor.LinkClicked += (link, start, length) => OnLinkClicked(new LinkClickedEventArgs(link, start, length));
        editor.ProtectedChangeRefused += () => OnProtected(EventArgs.Empty);
        editor.ContentsResized += bounds => OnContentsResized(new ContentsResizedEventArgs(bounds));
        editor.FormatChanged += () =>
        {
            OnHtmlChanged(EventArgs.Empty);
            NTUpdateToolbarState();
        };
        return editor;
    }

    /// <summary>RichEdit wraps the lines whatever the scroll bars.</summary>
    private protected override bool NTWordWrapEffective => WordWrap;

    private protected override Rectangle NTFormattingRectangle
    {
        get
        {
            Rectangle area = base.NTFormattingRectangle;
            int top = NTToolbarHeight;
            area.Y += top;
            area.Height = Math.Max(0, area.Height - top);
            if (_showSelectionMargin)
            {
                area.X += NTSelectionMarginWidth;
                area.Width = Math.Max(0, area.Width - NTSelectionMarginWidth);
            }

            return area;
        }
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        // RichEdit gives all the text the new color (SCF_ALL): here the automatic color, which is the control's.
        NTRich.FormatAll(f => f with { ForeColor = Color.Empty });
        base.OnForeColorChanged(e);
    }

    /// <summary>RichEdit separates paragraphs with a single line feed.</summary>
    private static string NTNormalizeLineBreaks(string? value)
        => string.IsNullOrEmpty(value) ? value ?? string.Empty : value.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Replaces the document (Rtf, LoadFile, Html): the caret goes to the start, Modified is reset.</summary>
    private void NTSetDocument(NTRichDocument document)
    {
        NTRich.SetDocument(document);
        NTRich.Modified = false;
        NTUpdateScrollBarVisibility();
        Invalidate();
    }

    /// <summary>The value of a character property when it is the same for the whole selection.</summary>
    private (bool Same, T? Value) NTCommonChar<T>(Func<NTCharFormat, T> property)
    {
        bool first = true;
        T? value = default;
        foreach (NTCharFormat format in NTRich.SelectionCharFormats())
        {
            T current = property(format);
            if (first)
            {
                value = current;
                first = false;
            }
            else if (!EqualityComparer<T>.Default.Equals(value, current))
            {
                return (false, default);
            }
        }

        return (true, value);
    }

    /// <summary>The value of a paragraph property when it is the same for all the paragraphs of the selection.</summary>
    private (bool Same, T? Value) NTCommonParagraph<T>(Func<NTParaFormat, T> property)
    {
        NTRichTextEditor editor = NTRich;
        (int first, int last) = editor.SelectionParagraphs();
        T value = property(editor.Document.Paragraphs[first].Format);
        for (int p = first + 1; p <= last; p++)
        {
            if (!EqualityComparer<T>.Default.Equals(value, property(editor.Document.Paragraphs[p].Format)))
            {
                return (false, default);
            }
        }

        return (true, value);
    }

    /// <summary>A color as RichEdit returns it (COLORREF through ColorTranslator: known colors by name).</summary>
    private static Color NTPublicColor(Color color) => ColorTranslator.FromOle(ColorTranslator.ToOle(Color.FromArgb(color.ToArgb())));

    // ------------------------------------------------------------------------------------------------------------
    // Scroll bars
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>RichEdit shows the scroll bars only when they are needed (unless ForcedXxx).</summary>
    private protected override (bool Horizontal, bool Vertical) NTScrollBarsShown => Multiline ? _ntScrollBarsShown : (false, false);

    private void NTOnEditorScrollChanged()
    {
        NTRichTextEditor editor = NTRich;
        if (editor.ScrollY != _lastScrollY)
        {
            _lastScrollY = editor.ScrollY;
            OnVScroll(EventArgs.Empty);
        }

        if (editor.ScrollX != _lastScrollX)
        {
            _lastScrollX = editor.ScrollX;
            OnHScroll(EventArgs.Empty);
        }

        NTUpdateScrollBarVisibility();
    }

    private void NTUpdateScrollBarVisibility()
    {
        if (_ntUpdatingScrollBarVisibility || NTEditorIfCreated is not NTRichTextEditor editor)
        {
            return;
        }

        _ntUpdatingScrollBarVisibility = true;
        try
        {
            bool vertical = (_scrollBars & RichTextBoxScrollBars.Vertical) != 0
                && ((_scrollBars & RichTextBoxScrollBars.ForcedVertical) == RichTextBoxScrollBars.ForcedVertical
                    || editor.VerticalScrollExtent > editor.VerticalScrollPage);
            bool horizontal = (_scrollBars & RichTextBoxScrollBars.Horizontal) != 0 && (!WordWrap || _rightMargin > 0)
                && ((_scrollBars & RichTextBoxScrollBars.ForcedHorizontal) == RichTextBoxScrollBars.ForcedHorizontal
                    || editor.ContentWidth > editor.TextArea.Width);
            if ((horizontal, vertical) == _ntScrollBarsShown)
            {
                return;
            }

            _ntScrollBarsShown = (horizontal, vertical);
            NTOnStyleChanged();
        }
        finally
        {
            _ntUpdatingScrollBarVisibility = false;
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse: links, the selection margin, dragging the selection
    // ------------------------------------------------------------------------------------------------------------

    private bool NTInSelectionMargin(Point location)
    {
        if (!_showSelectionMargin)
        {
            return false;
        }

        Rectangle area = NTFormattingRectangle;
        return location.X < area.X && location.Y >= area.Y && location.Y < area.Bottom;
    }

    private protected override bool NTHandleEditorMouseDown(Point location, int clicks)
    {
        NTRichTextEditor editor = NTRich;
        bool shift = (Control.ModifierKeys & Keys.Shift) != 0;
        if (editor.LinkAt(location) is { } link && !shift)
        {
            // RichEdit raises EN_LINK on the button press and does not move the caret.
            OnLinkClicked(new LinkClickedEventArgs(link.Link, link.Start, link.Length));
            return true;
        }

        if (NTInSelectionMargin(location))
        {
            editor.EndComposition();
            editor.SelectLineAt(location, shift);
            return true;
        }

        if (clicks == 1 && !shift && editor.ColumnBorderAt(location) is not null)
        {
            // A table column border: the editor resizes the column.
            return false;
        }

        if (_enableAutoDragDrop && clicks == 1 && !shift && editor.IsInSelection(location))
        {
            // A press on the selection may start a drag: the caret moves on release if it does not.
            _ntDragPending = true;
            _ntDragStart = location;
            return true;
        }

        return false;
    }

    internal override void NTOnMouseMove(Point location)
    {
        if (_ntDragPending && !_ntDragging)
        {
            Size drag = SystemInformation.DragSize;
            if (Math.Abs(location.X - _ntDragStart.X) > drag.Width / 2 || Math.Abs(location.Y - _ntDragStart.Y) > drag.Height / 2)
            {
                // Where the platform cannot block, the drag goes on after this returns (DoDragDropAsync).
                Task dragTask = NTStartDrag(!Application.CanBlock);
                if (dragTask.IsCompleted)
                {
                    dragTask.GetAwaiter().GetResult();
                }
                else
                {
                    Design.NTEditorAsync.Forget(dragTask);
                }
            }

            return;
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (_ntDragPending && button == MouseButtons.Left)
        {
            // No drag: the click places the caret.
            _ntDragPending = false;
            NTRich.Select(NTRich.GetIndexFromPosition(location), NTRich.GetIndexFromPosition(location));
        }

        base.NTOnMouseUp(location, button);
    }

    internal override Cursor NTCurrentCursor
    {
        get
        {
            if (Cursor != Cursors.IBeam && Cursor != DefaultCursor)
            {
                return Cursor;
            }

            Point location = PointToClient(MousePosition);
            if (NTInSelectionMargin(location))
            {
                return Cursors.Arrow;
            }

            if (NTEditorIfCreated is NTRichTextEditor editor)
            {
                if (editor.IsResizingColumn || editor.ColumnBorderAt(location) is not null)
                {
                    return Cursors.VSplit;
                }

                if (editor.LinkAt(location) is not null)
                {
                    return Cursors.Hand;
                }
            }

            return base.NTCurrentCursor;
        }
    }

    private async Task NTStartDrag(bool nonBlocking)
    {
        _ntDragPending = false;
        _ntDragging = true;
        NTRichTextEditor editor = NTRich;
        int start = editor.SelectionStart;
        int end = editor.SelectionEnd;
        DataObject data = editor.CreateDataObject();
        _ntDragSource = (start, end);
        try
        {
            DragDropEffects allowed = ReadOnly ? DragDropEffects.Copy : DragDropEffects.Copy | DragDropEffects.Move;
            DragDropEffects effect = nonBlocking ? await DoDragDropAsync(data, allowed).ConfigureAwait(true) : DoDragDrop(data, allowed);
            if (effect == DragDropEffects.Move && _ntDragSource is (int s, int e) && !ReadOnly)
            {
                // Moved to another control: the text goes away here. (A move inside this box was done by the drop.)
                editor.Select(s, e);
                editor.ReplaceRich(s, e, new NTRichDocument(editor.BaseFormat), canUndo: true, NTUndoNames.DragDrop, userInput: true);
            }
        }
        finally
        {
            _ntDragging = false;
            _ntDragSource = null;
        }
    }

    // The selection being dragged: cleared when it was moved inside this box.
    private (int Start, int End)? _ntDragSource;

    internal override bool NTAcceptsDrop => _allowDrop || _enableAutoDragDrop;

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        NTAutoDragOver(drgevent);
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        NTAutoDragOver(drgevent);
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        if (_enableAutoDragDrop)
        {
            Invalidate();
        }
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (!_enableAutoDragDrop || ReadOnly || drgevent.Data is null)
        {
            return;
        }

        NTRichTextEditor editor = NTRich;
        int index = editor.GetIndexFromPosition(PointToClient(new Point(drgevent.X, drgevent.Y)));
        if (_ntDragSource is (int s, int e) && index >= s && index <= e)
        {
            // Dropped on the dragged text itself: nothing moves.
            _ntDragSource = null;
            drgevent.Effect = DragDropEffects.None;
            return;
        }

        bool move = _ntDragSource is not null && (drgevent.KeyState & 8) == 0 && (drgevent.AllowedEffect & DragDropEffects.Move) != 0;
        editor.Select(index, index);
        if (editor.ReadFragment(drgevent.Data) is not { } fragment)
        {
            return;
        }

        if (move && _ntDragSource is (int start, int end))
        {
            // Remove the dragged text first (the drop index shifts when it is after it), then insert.
            int length = end - start;
            editor.Select(start, end);
            editor.ReplaceRich(start, end, new NTRichDocument(editor.BaseFormat), canUndo: true, NTUndoNames.DragDrop, userInput: true);
            if (index > end)
            {
                index -= length;
            }

            _ntDragSource = null;
        }

        editor.Select(index, index);
        int insertedStart = index;
        editor.ReplaceRich(index, index, fragment, canUndo: true, NTUndoNames.DragDrop, userInput: true);
        editor.Select(insertedStart, editor.CaretIndex);
        drgevent.Effect = move ? DragDropEffects.Move : DragDropEffects.Copy;
        if (CanFocus)
        {
            Focus();
        }
    }

    private void NTAutoDragOver(DragEventArgs drgevent)
    {
        if (!_enableAutoDragDrop || drgevent.Effect != DragDropEffects.None)
        {
            return;
        }

        if (ReadOnly || drgevent.Data is null
            || !(drgevent.Data.GetDataPresent(DataFormats.Rtf) || drgevent.Data.GetDataPresent(DataFormats.UnicodeText, autoConvert: true)
                || drgevent.Data.GetDataPresent(DataFormats.Html)))
        {
            return;
        }

        bool copy = (drgevent.KeyState & 8) != 0 || _ntDragSource is null;
        drgevent.Effect = copy && (drgevent.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy
            : (drgevent.AllowedEffect & DragDropEffects.Move) != 0 ? DragDropEffects.Move : drgevent.AllowedEffect & DragDropEffects.Copy;
    }

    // The toolbar (RichTextBox.Toolbar.cs) takes the top of the client area when it is shown.
    private Control? _ntToolbar;

    private int NTToolbarHeight => _ntToolbar is { Visible: true } toolbar ? toolbar.Height : 0;
}
