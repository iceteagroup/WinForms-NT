// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

// The text and table attributes of the elements: the NSAccessibility text attributes of the text elements
// (number of characters, selected text and range, visible range, line of an index, range of a line, string, attributed
// string and frame of a range, insertion point line: VoiceOver's caret, word and line reading) and the table, row and
// cell attributes of the grids (row and column counts, rows, column headers, cell at a position, row and column index
// ranges of a cell), answered from PlatformAccessibleText and PlatformAccessibilityTable.
internal sealed unsafe partial class MacAccessibility
{
    private const string RangeType = "{_NSRange=QQ}";

    /// <summary>Adds the text and table methods to the element class (before it is registered).</summary>
    private static void RegisterTextAndTable(nint cls)
    {
        string rect = Rect;
        ObjC.AddMethod(cls, "accessibilityNumberOfCharacters", (nint)(delegate* unmanaged<nint, nint, nint>)&NumberOfCharacters, "q@:");
        ObjC.AddMethod(cls, "accessibilitySelectedText", (nint)(delegate* unmanaged<nint, nint, nint>)&SelectedText, "@@:");
        ObjC.AddMethod(cls, "accessibilitySelectedTextRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&SelectedTextRange, RangeType + "@:");
        ObjC.AddMethod(cls, "setAccessibilitySelectedTextRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, void>)&SetSelectedTextRange, "v@:" + RangeType);
        ObjC.AddMethod(cls, "accessibilityVisibleCharacterRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&VisibleCharacterRange, RangeType + "@:");
        ObjC.AddMethod(cls, "accessibilityInsertionPointLineNumber", (nint)(delegate* unmanaged<nint, nint, nint>)&InsertionPointLineNumber, "q@:");
        ObjC.AddMethod(cls, "accessibilityStringForRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint>)&StringForRange, "@@:" + RangeType);
        ObjC.AddMethod(cls, "accessibilityAttributedStringForRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint>)&AttributedStringForRange, "@@:" + RangeType);
        ObjC.AddMethod(cls, "accessibilityLineForIndex:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&LineForIndex, "q@:q");
        ObjC.AddMethod(cls, "accessibilityRangeForLine:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange>)&RangeForLine, RangeType + "@:q");
        ObjC.AddMethod(cls, "accessibilityRangeForIndex:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange>)&RangeForIndex, RangeType + "@:q");
        ObjC.AddMethod(cls, "accessibilityStyleRangeForIndex:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange>)&StyleRangeForIndex, RangeType + "@:q");
        ObjC.AddMethod(cls, "accessibilityRangeForPosition:", (nint)(delegate* unmanaged<nint, nint, CGPoint, NSRange>)&RangeForPosition, RangeType + "@:" + Point);
        ObjC.AddMethod(cls, "accessibilityFrameForRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, CGRect>)&FrameForRange, rect + "@:" + RangeType);

        ObjC.AddMethod(cls, "accessibilityRowCount", (nint)(delegate* unmanaged<nint, nint, nint>)&RowCount, "q@:");
        ObjC.AddMethod(cls, "accessibilityColumnCount", (nint)(delegate* unmanaged<nint, nint, nint>)&ColumnCount, "q@:");
        ObjC.AddMethod(cls, "accessibilityRows", (nint)(delegate* unmanaged<nint, nint, nint>)&Rows, "@@:");
        ObjC.AddMethod(cls, "accessibilityVisibleRows", (nint)(delegate* unmanaged<nint, nint, nint>)&Rows, "@@:");
        ObjC.AddMethod(cls, "accessibilityColumnHeaderUIElements", (nint)(delegate* unmanaged<nint, nint, nint>)&ColumnHeaders, "@@:");
        ObjC.AddMethod(cls, "accessibilityRowHeaderUIElements", (nint)(delegate* unmanaged<nint, nint, nint>)&RowHeaders, "@@:");
        ObjC.AddMethod(cls, "accessibilityCellForColumn:row:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&CellForColumnRow, "@@:qq");
        ObjC.AddMethod(cls, "accessibilitySelectedRows", (nint)(delegate* unmanaged<nint, nint, nint>)&SelectedRows, "@@:");
        ObjC.AddMethod(cls, "setAccessibilitySelectedRows:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&SetSelectedRows, "v@:@");
        ObjC.AddMethod(cls, "accessibilitySelectedColumns", (nint)(delegate* unmanaged<nint, nint, nint>)&SelectedColumns, "@@:");
        ObjC.AddMethod(cls, "accessibilityRowIndexRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&RowIndexRange, RangeType + "@:");
        ObjC.AddMethod(cls, "accessibilityColumnIndexRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&ColumnIndexRange, RangeType + "@:");
    }

    /// <summary>
    ///  Whether a text or table selector applies to a node (<c>isAccessibilitySelectorAllowed:</c>); <see langword="null"/>
    ///  for the other selectors.
    /// </summary>
    private static bool? TextOrTableSelectorAllowed(PlatformAccessibleNode n, string? name) => name switch
    {
        "accessibilityNumberOfCharacters" or "accessibilitySelectedText" or "accessibilitySelectedTextRange" or "accessibilityVisibleCharacterRange"
            or "accessibilityInsertionPointLineNumber" or "accessibilityStringForRange:" or "accessibilityAttributedStringForRange:"
            or "accessibilityLineForIndex:" or "accessibilityRangeForLine:" or "accessibilityRangeForIndex:" or "accessibilityStyleRangeForIndex:"
            or "accessibilityRangeForPosition:" or "accessibilityFrameForRange:" => n.Text is not null,
        "setAccessibilitySelectedTextRange:" => n.Text is not null && (n.Actions & PlatformAccessibleActions.SetTextSelection) != 0,
        "accessibilityRowCount" or "accessibilityColumnCount" or "accessibilityRows" or "accessibilityVisibleRows"
            or "accessibilityColumnHeaderUIElements" or "accessibilityRowHeaderUIElements" or "accessibilityCellForColumn:row:"
            or "accessibilitySelectedRows" or "accessibilitySelectedColumns" => n.IsTable,
        "setAccessibilitySelectedRows:" => n.IsTable && (n.TableSelectionModes & PlatformTableSelectionModes.Rows) != 0,
        "accessibilityRowIndexRange" or "accessibilityColumnIndexRange" => n.IsCell,
        _ => null,
    };

    private static NSRange Range(int start, int length) => new(start, length);

    private static (int Start, int Length) Clamp(PlatformAccessibleText text, NSRange range)
    {
        int start = (int)Math.Clamp(range.Location, 0, text.Length);
        int length = (int)Math.Clamp(range.Length, 0, text.Length - start);
        return (start, length);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Text
    // ---------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static nint NumberOfCharacters(nint self, nint sel) => With(self, (o, n) => (nint)(n.Text?.Length ?? 0), 0);

    [UnmanagedCallersOnly]
    private static nint SelectedText(nint self, nint sel)
        => With(self, (o, n) => n.Text is { } text ? ObjC.NSString(text.GetText(text.SelectionStart, text.SelectionLength)) : 0, 0);

    [UnmanagedCallersOnly]
    private static NSRange SelectedTextRange(nint self, nint sel)
        => With(self, (o, n) => n.Text is { } text ? Range(text.SelectionStart, text.SelectionLength) : default, default);

    [UnmanagedCallersOnly]
    private static void SetSelectedTextRange(nint self, nint sel, NSRange range) => With(self, (o, n) =>
    {
        if (n.Text is not { } text || o.Tree is not { } tree)
        {
            return false;
        }

        (int start, int length) = Clamp(text, range);
        return tree.SetTextSelection(n.Id, start, length);
    }, false);

    [UnmanagedCallersOnly]
    private static NSRange VisibleCharacterRange(nint self, nint sel)
        => With(self, (o, n) => n.Text is { } text ? Range(text.VisibleRange.Start, text.VisibleRange.Length) : default, default);

    [UnmanagedCallersOnly]
    private static nint InsertionPointLineNumber(nint self, nint sel)
        => With(self, (o, n) => n.Text is { } text ? (nint)text.GetLineOfIndex(text.Caret) : 0, 0);

    [UnmanagedCallersOnly]
    private static nint StringForRange(nint self, nint sel, NSRange range) => With(self, (o, n) =>
    {
        if (n.Text is not { } text)
        {
            return 0;
        }

        (int start, int length) = Clamp(text, range);
        return ObjC.NSString(text.GetText(start, length));
    }, 0);

    [UnmanagedCallersOnly]
    private static nint AttributedStringForRange(nint self, nint sel, NSRange range) => With(self, (o, n) =>
    {
        if (n.Text is not { } text)
        {
            return 0;
        }

        (int start, int length) = Clamp(text, range);
        return AttributedString(text, start, length);
    }, 0);

    /// <summary>
    ///  The attributed string of a range with the NSAccessibility text attributes of its runs (AXFont with the font
    ///  name, family and size; AXForegroundColor and AXBackgroundColor as CGColors; AXUnderline, AXStrikethrough,
    ///  AXSuperscript), as VoiceOver reads them for "text attributes" and its formatting announcements.
    /// </summary>
    internal static nint AttributedString(PlatformAccessibleText text, int start, int length)
    {
        nint attributed = ObjC.Send(ObjC.Send(ObjC.Class("NSMutableAttributedString"), "alloc"), "initWithString:", ObjC.NSString(text.GetText(start, length)));
        if (!text.IsPassword && length > 0)
        {
            var addAttribute = (delegate* unmanaged<nint, nint, nint, nint, NSRange, void>)ObjC.MsgSend;
            nint selector = ObjC.Sel("addAttribute:value:range:");
            foreach (PlatformTextRun run in text.GetRuns(start, start + length))
            {
                PlatformTextAttributes a = run.Attributes;
                NSRange r = new(run.Start - start, run.Length);

                nint font = ObjC.New("NSMutableDictionary");
                ObjC.Send(font, "setObject:forKey:", ObjC.NSString(a.FontName), ObjC.NSString("AXFontName"));
                ObjC.Send(font, "setObject:forKey:", ObjC.NSString(a.FontName), ObjC.NSString("AXFontFamily"));
                ObjC.Send(font, "setObject:forKey:", ObjC.NSString(VisibleFontName(a)), ObjC.NSString("AXVisibleName"));
                ObjC.Send(font, "setObject:forKey:", Number(a.FontSize), ObjC.NSString("AXFontSize"));
                addAttribute(attributed, selector, ObjC.NSString("AXFont"), font, r);
                ObjC.Release(font);

                nint fore = CGColorCreateGenericRGB(a.ForeColor.R / 255.0, a.ForeColor.G / 255.0, a.ForeColor.B / 255.0, 1);
                nint back = CGColorCreateGenericRGB(a.BackColor.R / 255.0, a.BackColor.G / 255.0, a.BackColor.B / 255.0, 1);
                addAttribute(attributed, selector, ObjC.NSString("AXForegroundColor"), fore, r);
                addAttribute(attributed, selector, ObjC.NSString("AXBackgroundColor"), back, r);
                MacNative.CFRelease(fore);
                MacNative.CFRelease(back);
                if (a.IsUnderline)
                {
                    addAttribute(attributed, selector, ObjC.NSString("AXUnderline"), Integer(1), r);
                }

                if (a.IsStrikethrough)
                {
                    addAttribute(attributed, selector, ObjC.NSString("AXStrikethrough"), Integer(1), r);
                }

                if (a.BaselineShift != 0)
                {
                    addAttribute(attributed, selector, ObjC.NSString("AXSuperscript"), Integer(a.BaselineShift), r);
                }
            }
        }

        return ObjC.Send(attributed, "autorelease");
    }

    // The name VoiceOver reads: the family and the style ("Arial Bold Italic").
    private static string VisibleFontName(PlatformTextAttributes a)
        => a.FontName + (a.IsBold ? " Bold" : string.Empty) + (a.IsItalic ? " Italic" : string.Empty);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGColorCreateGenericRGB(double red, double green, double blue, double alpha);

    [UnmanagedCallersOnly]
    private static nint LineForIndex(nint self, nint sel, nint index)
        => With(self, (o, n) => n.Text is { } text ? (nint)text.GetLineOfIndex((int)Math.Clamp(index, 0, text.Length)) : 0, 0);

    [UnmanagedCallersOnly]
    private static NSRange RangeForLine(nint self, nint sel, nint line) => With(self, (o, n) =>
    {
        if (n.Text is not { } text || line < 0 || line >= text.LineCount)
        {
            return default;
        }

        (int start, int length) = text.GetLineRange((int)line);
        return Range(start, length);
    }, default);

    [UnmanagedCallersOnly]
    private static NSRange RangeForIndex(nint self, nint sel, nint index) => With(self, (o, n) =>
    {
        if (n.Text is not { } text || index < 0 || index >= text.Length)
        {
            return default;
        }

        (int start, int end) = text.GetUnitRange((int)index, PlatformTextUnit.Character);
        return Range(start, end - start);
    }, default);

    [UnmanagedCallersOnly]
    private static NSRange StyleRangeForIndex(nint self, nint sel, nint index) => With(self, (o, n) =>
    {
        if (n.Text is not { } text)
        {
            return default;
        }

        // The run of characters with the same attributes as the character at the index.
        PlatformTextRun run = text.GetRun((int)Math.Clamp(index, 0, text.Length));
        return text.Length == 0 ? Range(0, 0) : Range(run.Start, run.Length);
    }, default);

    [UnmanagedCallersOnly]
    private static NSRange RangeForPosition(nint self, nint sel, CGPoint point) => With(self, (o, n) =>
    {
        if (n.Text is not { } text || o.Tree is not { } tree)
        {
            return default;
        }

        Point screen = MacGeometry.ToLogical(point, MacPlatform.PrimaryHeight);
        Rectangle window = o._window.Bounds;
        int index = tree.GetTextIndexAt(n.Id, new Point(screen.X - window.X, screen.Y - window.Y));
        if (index < 0)
        {
            return Range(0, 0);
        }

        (int start, int end) = text.GetUnitRange(Math.Min(index, Math.Max(0, text.Length - 1)), PlatformTextUnit.Character);
        return Range(start, end - start);
    }, default);

    [UnmanagedCallersOnly]
    private static CGRect FrameForRange(nint self, nint sel, NSRange range) => With(self, (o, n) =>
    {
        if (n.Text is not { } text || o.Tree is not { } tree)
        {
            return default;
        }

        (int start, int length) = Clamp(text, range);
        Rectangle[] rects = tree.GetTextBounds(n.Id, start, length);
        if (rects.Length == 0)
        {
            return default;
        }

        Rectangle union = rects[0];
        for (int i = 1; i < rects.Length; i++)
        {
            union = Rectangle.Union(union, rects[i]);
        }

        Rectangle window = o._window.Bounds;
        union.Offset(window.Location);
        return MacGeometry.ToCocoa(union, MacPlatform.PrimaryHeight);
    }, default);

    // ---------------------------------------------------------------------------------------------------------
    // Tables
    // ---------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static nint RowCount(nint self, nint sel) => With(self, (o, n) => (nint)Math.Max(0, n.TableSize.Rows), 0);

    [UnmanagedCallersOnly]
    private static nint ColumnCount(nint self, nint sel) => With(self, (o, n) => (nint)Math.Max(0, n.TableSize.Columns), 0);

    [UnmanagedCallersOnly]
    private static nint Rows(nint self, nint sel) => With(self, (o, n) => o.ElementsOf(PlatformAccessibilityTable.GetRows(n)), 0);

    [UnmanagedCallersOnly]
    private static nint ColumnHeaders(nint self, nint sel) => With(self, (o, n) => o.ElementsOf(PlatformAccessibilityTable.GetColumnHeaders(n)), 0);

    [UnmanagedCallersOnly]
    private static nint RowHeaders(nint self, nint sel) => With(self, (o, n) => o.ElementsOf(PlatformAccessibilityTable.GetRowHeaders(n)), 0);

    [UnmanagedCallersOnly]
    private static nint CellForColumnRow(nint self, nint sel, nint column, nint row) => With(self, (o, n) =>
    {
        if (!n.IsTable)
        {
            return 0;
        }

        // A cell of a row that is not in the snapshot (a large grid) is realized: its row scrolls into view.
        PlatformAccessibleNode? cell = PlatformAccessibilityTable.GetCell(n, (int)row, (int)column) ?? o.Tree?.RealizeCell(n.Id, (int)row, (int)column);
        return cell is not null ? o.ElementOf(cell) : 0;
    }, 0);

    [UnmanagedCallersOnly]
    private static NSRange RowIndexRange(nint self, nint sel) => With(self, (o, n) => n.IsCell ? Range(n.CellPosition.Row, n.CellSpan.RowSpan) : default, default);

    [UnmanagedCallersOnly]
    private static NSRange ColumnIndexRange(nint self, nint sel) => With(self, (o, n) => n.IsCell ? Range(n.CellPosition.Column, n.CellSpan.ColumnSpan) : default, default);

    // The selected rows of a table (VoiceOver's selection of rows), and setting them.
    [UnmanagedCallersOnly]
    private static nint SelectedRows(nint self, nint sel) => With(self, (o, n) =>
    {
        List<PlatformAccessibleNode> rows = [];
        foreach (PlatformAccessibleNode row in PlatformAccessibilityTable.GetRows(n))
        {
            if (n.SelectedRows.Contains(PlatformAccessibilityTable.RowIndex(row)) || row.IsSelected)
            {
                rows.Add(row);
            }
        }

        return o.ElementsOf(rows);
    }, 0);

    [UnmanagedCallersOnly]
    private static void SetSelectedRows(nint self, nint sel, nint rows) => With(self, (o, n) =>
    {
        if (o.Tree is not { } tree || rows == 0)
        {
            return 0;
        }

        bool first = true;
        for (nint i = 0, count = ObjC.Send(rows, "count"); i < count; i++)
        {
            nint element = ObjC.Send(rows, "objectAtIndex:", i);
            if (s_elements.TryGetValue(element, out (MacAccessibility Owner, int Id) entry) && tree.Find(entry.Id) is { } row
                && PlatformAccessibilityTable.RowIndex(row) is int index and >= 0)
            {
                tree.SelectTableRow(n.Id, index, first ? PlatformSelectionChange.Replace : PlatformSelectionChange.Add);
                first = false;
            }
        }

        return 0;
    }, 0);

    [UnmanagedCallersOnly]
    private static nint SelectedColumns(nint self, nint sel) => With(self, (o, n) =>
    {
        List<PlatformAccessibleNode> headers = [];
        foreach (PlatformAccessibleNode header in PlatformAccessibilityTable.GetColumnHeaders(n))
        {
            if (n.SelectedColumns.Contains(header.CellPosition.Column))
            {
                headers.Add(header);
            }
        }

        return o.ElementsOf(headers);
    }, 0);

    /// <summary>An NSArray of the elements of nodes (those that are elements).</summary>
    private nint ElementsOf(List<PlatformAccessibleNode> nodes)
    {
        List<nint> elements = [];
        foreach (PlatformAccessibleNode node in nodes)
        {
            if (IsElementNode(node))
            {
                elements.Add(ElementOf(node));
            }
        }

        return Array(elements);
    }
}
