// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

public sealed partial class PlatformAccessibleNode
{
    /// <summary>
    ///  The text of a text element (a text box, the edit field of a combo box or of an up-down) for moving through it by
    ///  character, word, line and paragraph; <see langword="null"/> for the other elements.
    /// </summary>
    public PlatformAccessibleText? Text { get; internal set; }

    /// <summary>For a table (a grid, a calendar month): its number of rows and columns; (-1, -1) for the other elements.</summary>
    public (int Rows, int Columns) TableSize { get; internal set; } = (-1, -1);

    /// <summary>Whether the node is a table with a known shape (<see cref="TableSize"/>).</summary>
    public bool IsTable => TableSize.Rows >= 0 && TableSize.Columns >= 0;

    /// <summary>Whether the node is a data cell of a table (<see cref="CellPosition"/> has a row and a column).</summary>
    public bool IsCell => CellPosition.Row >= 0 && CellPosition.Column >= 0;

    /// <summary>Whether the node is a column header of a table (its <see cref="CellPosition"/> is (-1, column)).</summary>
    public bool IsColumnHeader => CellPosition.Row < 0 && CellPosition.Column >= 0;

    /// <summary>Whether the node is a row header of a table (its <see cref="CellPosition"/> is (row, -1)).</summary>
    public bool IsRowHeader => CellPosition.Row >= 0 && CellPosition.Column < 0;
}

// The text ranges and the table shape of the nodes (see PlatformAccessibleText and PlatformAccessibilityTable).
public sealed partial class PlatformAccessibilityTree
{
    // Called by Build for every node (UI thread).
    private static void FillExtra(PlatformAccessibleNode node, AccessibleObject obj)
    {
        try
        {
            if (obj.NTTextSource is { } source)
            {
                PlatformAccessibleText text = source.Snapshot();
                node.Text = text;
                node.TextSelection ??= source.IsPassword ? null : (text.SelectionStart, text.SelectionLength);
                // (A read-only text box still has a caret and a selection.)
                if (node.IsEnabled)
                {
                    node.Actions |= PlatformAccessibleActions.SetTextSelection;
                }
            }
        }
        catch (Exception)
        {
            node.Text = null;
        }

        try
        {
            node.TableSize = obj.NTTableSize;
        }
        catch (Exception)
        {
            node.TableSize = (-1, -1);
        }

        try
        {
            FillTable(node, obj);
        }
        catch (Exception)
        {
        }
    }

    private static bool TextSelectionChanged(PlatformAccessibleNode old, PlatformAccessibleNode node)
        => node.Text is { } text && old.Text is { } previous
            && (text.SelectionStart != previous.SelectionStart || text.SelectionLength != previous.SelectionLength || text.Caret != previous.Caret);

    /// <summary>
    ///  The rectangles of a range of the text of the node <paramref name="id"/>, in window logical units, one per visual
    ///  line and clipped to the visible text (the caret rectangle for an empty range). Asked on the UI thread (waits for
    ///  it from another thread, at most <see cref="UIThreadTimeout"/>); empty when the node has no text.
    /// </summary>
    public Rectangle[] GetTextBounds(int id, int start, int length)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node?.Text is null)
        {
            return [];
        }

        AccessibleObject obj = node.Object;
        return Invoke(() =>
        {
            if (_window.IsDisposed || obj.NTTextSource is not { } source)
            {
                return [];
            }

            Point origin = _window.Window.Bounds.Location;
            Rectangle[] rects = source.GetBounds(start, length);
            for (int i = 0; i < rects.Length; i++)
            {
                rects[i].Offset(-origin.X, -origin.Y);
            }

            return rects;
        }, []);
    }

    /// <summary>The character of the text of the node nearest to <paramref name="location"/> (window logical units), or -1.</summary>
    public int GetTextIndexAt(int id, Point location)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node?.Text is null)
        {
            return -1;
        }

        AccessibleObject obj = node.Object;
        return Invoke(() =>
        {
            if (_window.IsDisposed || obj.NTTextSource is not { } source)
            {
                return -1;
            }

            Point origin = _window.Window.Bounds.Location;
            return source.IndexAt(new Point(location.X + origin.X, location.Y + origin.Y));
        }, -1);
    }

    /// <summary>
    ///  Moves the caret (<paramref name="length"/> 0) or selects a range of the text of the node <paramref name="id"/>,
    ///  on the UI thread (queued from another thread, like <see cref="Perform"/>), then builds a new snapshot. Returns
    ///  whether the node has a text.
    /// </summary>
    public bool SetTextSelection(int id, int start, int length)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node?.Text is null || (node.Actions & PlatformAccessibleActions.SetTextSelection) == 0)
        {
            return false;
        }

        if (NTDispatcher.IsUIThread)
        {
            return SetTextSelectionOnUIThread(node, start, length);
        }

        NTDispatcher.Post(() => SetTextSelectionOnUIThread(node, start, length));
        return true;
    }

    /// <summary>
    ///  Scrolls the text of the node <paramref name="id"/> so that a range is in view, without moving the caret: its
    ///  start on the first visible line (<paramref name="alignToTop"/>) or its end on the last (UI Automation's
    ///  ScrollIntoView of a text range); the containers of the element scroll it into view first. On the UI thread
    ///  (queued from another thread). Returns whether the node has a text.
    /// </summary>
    public bool ScrollTextIntoView(int id, int start, int length, bool alignToTop)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node?.Text is null)
        {
            return false;
        }

        void Run()
        {
            if (_window.IsDisposed)
            {
                return;
            }

            try
            {
                if ((node.Actions & PlatformAccessibleActions.ScrollIntoView) != 0)
                {
                    NTAccessibility.Perform(node.Object, PlatformAccessibleAction.ScrollIntoView, null, 0);
                }

                node.Object.NTTextSource?.ScrollIntoView(start, length, alignToTop);
            }
            catch (Exception)
            {
            }
            finally
            {
                if (!_window.IsDisposed)
                {
                    MarkDirty();
                    Refresh();
                }
            }
        }

        if (NTDispatcher.IsUIThread)
        {
            Run();
        }
        else
        {
            NTDispatcher.Post(Run);
        }

        return true;
    }

    private bool SetTextSelectionOnUIThread(PlatformAccessibleNode node, int start, int length)
    {
        if (_window.IsDisposed || _window.ModalBlocked)
        {
            return false;
        }

        try
        {
            return node.Object.NTSetTextSelection(start, length);
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (!_window.IsDisposed)
            {
                MarkDirty(focus: true);
                Refresh();
            }
        }
    }
}
