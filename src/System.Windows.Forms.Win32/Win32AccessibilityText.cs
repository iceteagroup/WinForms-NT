// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Platform.Win32;

// The text and table patterns of the UI Automation provider: TextPattern and TextPattern2 for the text elements (their
// ranges are UiaTextRange objects over PlatformAccessibleText), Grid and Table for the tables, GridItem and TableItem
// for their cells (PlatformAccessibilityTable).
internal sealed unsafe partial class Win32Accessibility
{
    /// <summary>A rectangle in window logical units (from the form's origin, the margin included) to physical screen pixels.</summary>
    internal UiaRect ScreenRect(Rectangle logical)
    {
        Rectangle device = PlatformAccessibilityTree.ToDevice(logical, Scale);
        Point origin = _window.SurfaceOriginOnScreen();
        return new UiaRect { left = device.X + origin.X, top = device.Y + origin.Y, width = device.Width, height = device.Height };
    }

    /// <summary>A physical screen point to window logical units.</summary>
    internal Point WindowPoint(double x, double y)
        => PlatformAccessibilityTree.FromDevice(_window.ScreenToSurface(new Point((int)Math.Floor(x), (int)Math.Floor(y))), Scale);

    /// <summary>A SAFEARRAY of the IRawElementProviderSimple pointers of nodes (the array holds the references).</summary>
    internal nint ElementArray(IReadOnlyList<PlatformAccessibleNode> nodes)
    {
        nint array = OleAut32.SafeArrayCreateVector(OleAut32.VT_UNKNOWN, 0, (uint)nodes.Count);
        for (int i = 0; i < nodes.Count; i++)
        {
            nint item = PointerOf<IRawElementProviderSimple>(nodes[i]);
            int index = i;
            OleAut32.SafeArrayPutElement(array, &index, (void*)item);
            if (item != 0)
            {
                Marshal.Release(item);
            }
        }

        return array;
    }

    /// <summary>A SAFEARRAY of text range pointers.</summary>
    internal static nint RangeArray(params UiaTextRange[] ranges)
    {
        nint array = OleAut32.SafeArrayCreateVector(OleAut32.VT_UNKNOWN, 0, (uint)ranges.Length);
        for (int i = 0; i < ranges.Length; i++)
        {
            nint item = ComObjects.GetInterfacePointer<ITextRangeProvider>(ranges[i]);
            int index = i;
            OleAut32.SafeArrayPutElement(array, &index, (void*)item);
            Marshal.Release(item);
        }

        return array;
    }
}

internal sealed unsafe partial class UiaElement :
    IItemContainerProvider,
    IVirtualizedItemProvider,
    ITextProvider2,
    IGridProvider,
    IGridItemProvider,
    ITableProvider,
    ITableItemProvider
{
    /// <summary>The text, grid and table patterns (GetPatternProvider); returns whether <paramref name="patternId"/> is one of them.</summary>
    private bool TryGetExtraPattern(PlatformAccessibleNode node, int patternId, nint* provider)
    {
        switch (patternId)
        {
            case UiaText.TextPattern:
                *provider = node.Text is not null ? ComObjects.GetInterfacePointer<ITextProvider>(this) : 0;
                return true;
            case UiaText.TextPattern2:
                *provider = node.Text is not null ? ComObjects.GetInterfacePointer<ITextProvider2>(this) : 0;
                return true;
            case UiaText.GridPattern:
                *provider = node.IsTable ? ComObjects.GetInterfacePointer<IGridProvider>(this) : 0;
                return true;
            case UiaText.TablePattern:
                *provider = node.IsTable ? ComObjects.GetInterfacePointer<ITableProvider>(this) : 0;
                return true;
            case UiaText.GridItemPattern:
                *provider = node.IsCell && PlatformAccessibilityTable.ContainingTable(node) is not null ? ComObjects.GetInterfacePointer<IGridItemProvider>(this) : 0;
                return true;
            case UiaText.ItemContainerPattern:
                // The tables and lists: their rows and items are found by property, realized when not in view.
                *provider = node.IsTable || node.IsVirtualized || Win32UiaMapping.IsSelectionContainer(node.Role)
                    ? ComObjects.GetInterfacePointer<IItemContainerProvider>(this)
                    : 0;
                return true;
            case UiaText.VirtualizedItemPattern:
                *provider = node.Parent is { IsVirtualized: true } || node.IsCell && PlatformAccessibilityTable.ContainingTable(node) is { IsVirtualized: true }
                    ? ComObjects.GetInterfacePointer<IVirtualizedItemProvider>(this)
                    : 0;
                return true;
            case UiaText.TableItemPattern:
                *provider = node.IsCell && PlatformAccessibilityTable.ContainingTable(node) is not null ? ComObjects.GetInterfacePointer<ITableItemProvider>(this) : 0;
                return true;
            default:
                return false;
        }
    }

    internal Win32Accessibility Owner => _owner;

    internal int NodeId => _isRoot ? (_owner.Tree?.Root?.Id ?? 0) : _id;

    private UiaTextRange Range(int start, int end) => new(_owner, this, NodeId, start, end);

    // ---------------------------------------------------------------------------------------------------------
    // ITextProvider, ITextProvider2
    // ---------------------------------------------------------------------------------------------------------

    int ITextProvider.GetSelection(nint* ranges)
    {
        *ranges = 0;
        if (Node?.Text is not { } text)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        *ranges = Win32Accessibility.RangeArray(Range(text.SelectionStart, text.SelectionEnd));
        return Uia.S_OK;
    }

    int ITextProvider.GetVisibleRanges(nint* ranges)
    {
        *ranges = 0;
        if (Node?.Text is not { } text)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        (int start, int length) = text.VisibleRange;
        *ranges = Win32Accessibility.RangeArray(Range(start, start + length));
        return Uia.S_OK;
    }

    int ITextProvider.RangeFromChild(nint childElement, nint* range)
    {
        *range = 0;
        return Uia.E_INVALIDARG;
    }

    int ITextProvider.RangeFromPoint(UiaPoint point, nint* range)
    {
        *range = 0;
        if (Node is not { Text: { } text } node || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        int index = tree.GetTextIndexAt(node.Id, _owner.WindowPoint(point.x, point.y));
        index = index < 0 ? 0 : Math.Min(index, text.Length);
        *range = ComObjects.GetInterfacePointer<ITextRangeProvider>(Range(index, index));
        return Uia.S_OK;
    }

    int ITextProvider.get_DocumentRange(nint* range)
    {
        *range = 0;
        if (Node?.Text is not { } text)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        *range = ComObjects.GetInterfacePointer<ITextRangeProvider>(Range(0, text.Length));
        return Uia.S_OK;
    }

    int ITextProvider.get_SupportedTextSelection(int* selection)
    {
        *selection = UiaText.SupportedTextSelection_Single;
        return Uia.S_OK;
    }

    int ITextProvider2.RangeFromAnnotation(nint annotationElement, nint* range)
    {
        *range = 0;
        return Uia.E_INVALIDARG;
    }

    int ITextProvider2.GetCaretRange(int* isActive, nint* range)
    {
        *range = 0;
        *isActive = 0;
        if (Node is not { Text: { } text } node)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        *isActive = node.IsFocused || _owner.Tree?.Focused?.Id == node.Id ? 1 : 0;
        *range = ComObjects.GetInterfacePointer<ITextRangeProvider>(Range(text.Caret, text.Caret));
        return Uia.S_OK;
    }

    // ---------------------------------------------------------------------------------------------------------
    // IItemContainerProvider, IVirtualizedItemProvider: the rows of a large grid or list beyond the snapshot
    // ---------------------------------------------------------------------------------------------------------

    int IItemContainerProvider.FindItemByProperty(nint startAfter, int propertyId, VARIANT value, nint* found)
    {
        *found = 0;
        if (Node is not { } node || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        int startAfterId = startAfter != 0 && ComWrappers.TryGetObject(startAfter, out object? start) && start is UiaElement element ? element.NodeId : 0;
        string? text = value.vt == VARIANT.VT_BSTR && value.data1 != 0 ? Marshal.PtrToStringBSTR(value.data1) : null;
        bool flag = value.vt == VARIANT.VT_BOOL && (short)value.data1 != 0;
        Func<AccessibleObject, bool>? match = propertyId switch
        {
            0 => static _ => true,
            Uia.NameProperty when text is not null => o => o.Name == text,
            Uia.SelectionItemIsSelectedProperty => o => ((o.State & AccessibleStates.Selected) != 0) == flag,
            Uia.ValueValueProperty when text is not null => o => o.Value == text,
            _ => null,
        };

        if (match is null)
        {
            return Uia.E_INVALIDARG;
        }

        *found = _owner.PointerOf<IRawElementProviderSimple>(tree.FindItem(node.Id, startAfterId, match));
        return Uia.S_OK;
    }

    int IVirtualizedItemProvider.Realize()
    {
        if (Node is not { } node || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        tree.Perform(node.Id, PlatformAccessibleAction.ScrollIntoView);
        return Uia.S_OK;
    }

    // ---------------------------------------------------------------------------------------------------------
    // IGridProvider, ITableProvider
    // ---------------------------------------------------------------------------------------------------------

    int IGridProvider.GetItem(int row, int column, nint* item)
    {
        *item = 0;
        if (Node is not { IsTable: true } node)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        if (row < 0 || column < 0 || row >= node.TableSize.Rows || column >= node.TableSize.Columns)
        {
            return Uia.E_INVALIDARG;
        }

        // A cell of a row that is not in the snapshot (a large grid) is realized: its row scrolls into view.
        PlatformAccessibleNode? cell = PlatformAccessibilityTable.GetCell(node, row, column) ?? _owner.Tree?.RealizeCell(node.Id, row, column);
        *item = _owner.PointerOf<IRawElementProviderSimple>(cell);
        return Uia.S_OK;
    }

    int IGridProvider.get_RowCount(int* count)
    {
        *count = Node is { IsTable: true } node ? node.TableSize.Rows : 0;
        return Uia.S_OK;
    }

    int IGridProvider.get_ColumnCount(int* count)
    {
        *count = Node is { IsTable: true } node ? node.TableSize.Columns : 0;
        return Uia.S_OK;
    }

    int ITableProvider.GetRowHeaders(nint* headers)
    {
        *headers = Node is { IsTable: true } node ? _owner.ElementArray(PlatformAccessibilityTable.GetRowHeaders(node)) : _owner.ElementArray([]);
        return Uia.S_OK;
    }

    int ITableProvider.GetColumnHeaders(nint* headers)
    {
        *headers = Node is { IsTable: true } node ? _owner.ElementArray(PlatformAccessibilityTable.GetColumnHeaders(node)) : _owner.ElementArray([]);
        return Uia.S_OK;
    }

    int ITableProvider.get_RowOrColumnMajor(int* major)
    {
        *major = UiaText.RowOrColumnMajor_RowMajor;
        return Uia.S_OK;
    }

    // ---------------------------------------------------------------------------------------------------------
    // IGridItemProvider, ITableItemProvider
    // ---------------------------------------------------------------------------------------------------------

    int IGridItemProvider.get_Row(int* row)
    {
        *row = Node?.CellPosition.Row ?? 0;
        return Uia.S_OK;
    }

    int IGridItemProvider.get_Column(int* column)
    {
        *column = Node?.CellPosition.Column ?? 0;
        return Uia.S_OK;
    }

    int IGridItemProvider.get_RowSpan(int* span)
    {
        *span = Node?.CellSpan.RowSpan ?? 1;
        return Uia.S_OK;
    }

    int IGridItemProvider.get_ColumnSpan(int* span)
    {
        *span = Node?.CellSpan.ColumnSpan ?? 1;
        return Uia.S_OK;
    }

    int IGridItemProvider.get_ContainingGrid(nint* grid)
    {
        *grid = Node is { } node ? _owner.PointerOf<IRawElementProviderSimple>(PlatformAccessibilityTable.ContainingTable(node)) : 0;
        return Uia.S_OK;
    }

    int ITableItemProvider.GetRowHeaderItems(nint* headers)
    {
        PlatformAccessibleNode? header = Node is { } node ? PlatformAccessibilityTable.GetRowHeader(node) : null;
        *headers = _owner.ElementArray(header is null ? [] : [header]);
        return Uia.S_OK;
    }

    int ITableItemProvider.GetColumnHeaderItems(nint* headers)
    {
        PlatformAccessibleNode? header = Node is { } node ? PlatformAccessibilityTable.GetColumnHeader(node) : null;
        *headers = _owner.ElementArray(header is null ? [] : [header]);
        return Uia.S_OK;
    }
}

/// <summary>
///  A range of the text of a text element (ITextRangeProvider): two positions in the text of the node, read from the
///  latest snapshot (<see cref="PlatformAccessibleNode.Text"/>) and clamped to it, moved by the units of
///  <see cref="PlatformAccessibleText"/>.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class UiaTextRange : ITextRangeProvider
{
    private readonly Win32Accessibility _owner;
    private readonly UiaElement _element;
    private readonly int _id;
    private int _start;
    private int _end;

    internal UiaTextRange(Win32Accessibility owner, UiaElement element, int id, int start, int end)
    {
        _owner = owner;
        _element = element;
        _id = id;
        _start = Math.Max(0, Math.Min(start, end));
        _end = Math.Max(start, end);
    }

    private PlatformAccessibleText? Text => _owner.Tree?.Find(_id)?.Text;

    /// <summary>The endpoints clamped to the current text (the text may have changed since the range was made).</summary>
    private (int Start, int End, PlatformAccessibleText Text)? Current()
    {
        if (Text is not { } text)
        {
            return null;
        }

        _start = Math.Clamp(_start, 0, text.Length);
        _end = Math.Clamp(_end, _start, text.Length);
        return (_start, _end, text);
    }

    private static UiaTextRange? Unwrap(nint pointer)
        => pointer != 0 && ComWrappers.TryGetObject(pointer, out object? obj) ? obj as UiaTextRange : null;

    private static PlatformTextUnit Unit(int unit) => unit is >= 0 and <= 6 ? (PlatformTextUnit)unit : PlatformTextUnit.Document;

    int ITextRangeProvider.Clone(nint* clone)
    {
        *clone = ComObjects.GetInterfacePointer<ITextRangeProvider>(new UiaTextRange(_owner, _element, _id, _start, _end));
        return Uia.S_OK;
    }

    int ITextRangeProvider.Compare(nint range, int* same)
    {
        UiaTextRange? other = Unwrap(range);
        *same = other is not null && other._id == _id && other._start == _start && other._end == _end ? 1 : 0;
        return Uia.S_OK;
    }

    int ITextRangeProvider.CompareEndpoints(int endpoint, nint targetRange, int targetEndpoint, int* result)
    {
        *result = 0;
        if (Unwrap(targetRange) is not { } other || other._id != _id)
        {
            return Uia.E_INVALIDARG;
        }

        int mine = endpoint == UiaText.EndpointStart ? _start : _end;
        int theirs = targetEndpoint == UiaText.EndpointStart ? other._start : other._end;
        *result = mine - theirs;
        return Uia.S_OK;
    }

    int ITextRangeProvider.ExpandToEnclosingUnit(int unit)
    {
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        (_start, _end) = current.Text.GetUnitRange(current.Start, Unit(unit));
        return Uia.S_OK;
    }

    int ITextRangeProvider.FindAttribute(int attributeId, VARIANT value, int backward, nint* found)
    {
        *found = 0;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        if (UiaTextAttributes.Read(attributeId) is not { } read || UiaTextAttributes.FromVariant(attributeId, value) is not { } wanted)
        {
            return Uia.S_OK;
        }

        if (current.Text.FindAttribute(current.Start, current.End, read, wanted, backward != 0) is { } range)
        {
            *found = ComObjects.GetInterfacePointer<ITextRangeProvider>(new UiaTextRange(_owner, _element, _id, range.Start, range.End));
        }

        return Uia.S_OK;
    }

    int ITextRangeProvider.FindText(nint text, int backward, int ignoreCase, nint* found)
    {
        *found = 0;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        string? search = text == 0 ? null : Marshal.PtrToStringBSTR(text);
        if (string.IsNullOrEmpty(search) || current.Text.IsPassword)
        {
            return Uia.S_OK;
        }

        string range = current.Text.GetText(current.Start, current.End - current.Start);
        StringComparison comparison = ignoreCase != 0 ? StringComparison.CurrentCultureIgnoreCase : StringComparison.CurrentCulture;
        int index = backward != 0 ? range.LastIndexOf(search, comparison) : range.IndexOf(search, comparison);
        if (index >= 0)
        {
            *found = ComObjects.GetInterfacePointer<ITextRangeProvider>(
                new UiaTextRange(_owner, _element, _id, current.Start + index, current.Start + index + search.Length));
        }

        return Uia.S_OK;
    }

    int ITextRangeProvider.GetAttributeValue(int attributeId, VARIANT* value)
    {
        *value = VARIANT.Empty;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        PlatformAccessibleText text = current.Text;
        if (attributeId == UiaText.IsReadOnlyAttribute)
        {
            *value = VARIANT.FromBool(text.IsReadOnly);
            return Uia.S_OK;
        }

        if (UiaTextAttributes.Read(attributeId) is not { } read)
        {
            *value = Reserved(mixed: false);
            return Uia.S_OK;
        }

        *value = text.TryGetUniform(current.Start, current.End, read, out object uniform)
            ? UiaTextAttributes.ToVariant(uniform)
            : Reserved(mixed: true);
        return Uia.S_OK;

        static VARIANT Reserved(bool mixed)
        {
            nint reserved = 0;
            int hr = mixed ? UiaTextCore.UiaGetReservedMixedAttributeValue(&reserved) : UiaTextCore.UiaGetReservedNotSupportedValue(&reserved);
            if (hr == Uia.S_OK && reserved != 0)
            {
                Marshal.AddRef(reserved);
                return VARIANT.FromUnknown(reserved);
            }

            return VARIANT.Empty;
        }
    }

    int ITextRangeProvider.GetBoundingRectangles(nint* rectangles)
    {
        *rectangles = 0;
        if (Current() is not { } current || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        // A degenerate range has no rectangles (UI Automation reads the caret position from its own rectangle).
        Rectangle[] rects = current.End > current.Start ? tree.GetTextBounds(_id, current.Start, current.End - current.Start) : [];
        nint array = OleAut32.SafeArrayCreateVector(UiaText.VT_R8, 0, (uint)(rects.Length * 4));
        int index = 0;
        foreach (Rectangle rect in rects)
        {
            UiaRect screen = _owner.ScreenRect(rect);
            Put(array, ref index, screen.left);
            Put(array, ref index, screen.top);
            Put(array, ref index, screen.width);
            Put(array, ref index, screen.height);
        }

        *rectangles = array;
        return Uia.S_OK;

        static void Put(nint array, ref int index, double value)
        {
            int i = index++;
            OleAut32.SafeArrayPutElement(array, &i, &value);
        }
    }

    int ITextRangeProvider.GetEnclosingElement(nint* element)
    {
        *element = ComObjects.GetInterfacePointer<IRawElementProviderSimple>(_element);
        return Uia.S_OK;
    }

    int ITextRangeProvider.GetText(int maxLength, nint* text)
    {
        *text = 0;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        int length = current.End - current.Start;
        if (maxLength >= 0)
        {
            length = Math.Min(length, maxLength);
        }

        string value = current.Text.GetText(current.Start, length);
        fixed (char* chars = value)
        {
            *text = UiaTextCore.SysAllocStringLen(chars, (uint)value.Length);
        }

        return Uia.S_OK;
    }

    int ITextRangeProvider.Move(int unit, int count, int* moved)
    {
        *moved = 0;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        PlatformAccessibleText text = current.Text;
        PlatformTextUnit textUnit = Unit(unit);
        bool degenerate = current.Start == current.End;
        if (count == 0)
        {
            return Uia.S_OK;
        }

        // From the start of the unit of the range: a degenerate range moves and stays degenerate, another range becomes
        // the unit it moved to.
        int from = degenerate ? current.Start : text.GetUnitRange(current.Start, textUnit).Start;
        int position = text.Move(from, textUnit, count, out int units);
        if (!degenerate && position >= text.Length && units > 0 && text.Length > 0)
        {
            // A range does not move past the last unit.
            units--;
            position = text.GetUnitRange(text.Length, textUnit).Start;
        }

        *moved = units;
        if (degenerate)
        {
            _start = _end = position;
        }
        else if (units != 0)
        {
            (_start, _end) = text.GetUnitRange(position, textUnit);
        }

        return Uia.S_OK;
    }

    int ITextRangeProvider.MoveEndpointByUnit(int endpoint, int unit, int count, int* moved)
    {
        *moved = 0;
        if (Current() is not { } current)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        int position = endpoint == UiaText.EndpointStart ? current.Start : current.End;
        position = current.Text.Move(position, Unit(unit), count, out int units);
        *moved = units;
        SetEndpoint(endpoint, position);
        return Uia.S_OK;
    }

    int ITextRangeProvider.MoveEndpointByRange(int endpoint, nint targetRange, int targetEndpoint)
    {
        if (Unwrap(targetRange) is not { } other || other._id != _id)
        {
            return Uia.E_INVALIDARG;
        }

        SetEndpoint(endpoint, targetEndpoint == UiaText.EndpointStart ? other._start : other._end);
        return Uia.S_OK;
    }

    // An endpoint moved past the other one moves it too (the range becomes degenerate there).
    private void SetEndpoint(int endpoint, int position)
    {
        if (endpoint == UiaText.EndpointStart)
        {
            _start = position;
            if (_end < _start)
            {
                _end = _start;
            }
        }
        else
        {
            _end = position;
            if (_start > _end)
            {
                _start = _end;
            }
        }
    }

    int ITextRangeProvider.Select()
    {
        if (Current() is not { } current || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        return tree.SetTextSelection(_id, current.Start, current.End - current.Start) ? Uia.S_OK : Uia.UIA_E_INVALIDOPERATION;
    }

    int ITextRangeProvider.AddToSelection() => Uia.UIA_E_INVALIDOPERATION;

    int ITextRangeProvider.RemoveFromSelection() => Uia.UIA_E_INVALIDOPERATION;

    int ITextRangeProvider.ScrollIntoView(int alignToTop)
    {
        if (Current() is not { } current || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        return tree.ScrollTextIntoView(_id, current.Start, current.End - current.Start, alignToTop != 0) ? Uia.S_OK : Uia.UIA_E_INVALIDOPERATION;
    }

    int ITextRangeProvider.GetChildren(nint* children)
    {
        *children = OleAut32.SafeArrayCreateVector(OleAut32.VT_UNKNOWN, 0, 0);
        return Uia.S_OK;
    }
}

/// <summary>
///  The UI Automation text attributes of a <see cref="PlatformTextAttributes"/>: the value of each attribute as a boxed
///  .NET value (compared by FindAttribute, uniform over a range for GetAttributeValue) and its VARIANT.
/// </summary>
internal static unsafe class UiaTextAttributes
{
    private const int TextDecorationLineStyle_None = 0;
    private const int TextDecorationLineStyle_Single = 1;

    /// <summary>The reader of an attribute, or <see langword="null"/> when it is not supported.</summary>
    internal static Func<PlatformTextAttributes, object>? Read(int attributeId) => attributeId switch
    {
        UiaText.FontNameAttribute => static a => a.FontName,
        UiaText.FontSizeAttribute => static a => (double)a.FontSize,
        UiaText.FontWeightAttribute => static a => a.FontWeight,
        UiaText.ForegroundColorAttribute => static a => PlatformTextAttributes.ToColorRef(a.ForeColor),
        UiaText.BackgroundColorAttribute => static a => PlatformTextAttributes.ToColorRef(a.BackColor),
        UiaText.IsItalicAttribute => static a => a.IsItalic,
        UiaText.UnderlineStyleAttribute => static a => a.IsUnderline ? TextDecorationLineStyle_Single : TextDecorationLineStyle_None,
        UiaText.StrikethroughStyleAttribute => static a => a.IsStrikethrough ? TextDecorationLineStyle_Single : TextDecorationLineStyle_None,
        UiaText.IsHiddenAttribute => static a => a.IsHidden,
        UiaText.IsSuperscriptAttribute => static a => a.BaselineShift > 0,
        UiaText.IsSubscriptAttribute => static a => a.BaselineShift < 0,
        _ => null,
    };

    /// <summary>The VARIANT of an attribute value (a BSTR, an I4, an R8 or a BOOL).</summary>
    internal static VARIANT ToVariant(object value) => value switch
    {
        string s => VARIANT.FromString(s),
        int i => VARIANT.FromInt(i),
        double d => VARIANT.FromDouble(d),
        bool b => VARIANT.FromBool(b),
        _ => VARIANT.Empty,
    };

    /// <summary>The value FindAttribute looks for, as the reader of the attribute gives it, or <see langword="null"/>.</summary>
    internal static object? FromVariant(int attributeId, VARIANT value)
    {
        object? raw = value.vt switch
        {
            VARIANT.VT_I4 => (int)value.data1,
            VARIANT.VT_R8 => *(double*)&value.data1,
            VARIANT.VT_BOOL => (short)value.data1 != 0,
            VARIANT.VT_BSTR => value.data1 == 0 ? string.Empty : Marshal.PtrToStringBSTR(value.data1),
            _ => null,
        };

        return (attributeId, raw) switch
        {
            (UiaText.FontSizeAttribute, int i) => (double)i,
            (UiaText.FontSizeAttribute, double d) => d,
            (UiaText.FontNameAttribute, string s) => s,
            (UiaText.FontWeightAttribute or UiaText.ForegroundColorAttribute or UiaText.BackgroundColorAttribute
                or UiaText.UnderlineStyleAttribute or UiaText.StrikethroughStyleAttribute, int i) => i,
            (UiaText.IsItalicAttribute or UiaText.IsHiddenAttribute or UiaText.IsSuperscriptAttribute or UiaText.IsSubscriptAttribute, bool b) => b,
            _ => null,
        };
    }
}
