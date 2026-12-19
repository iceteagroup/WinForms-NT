// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace System.Windows.Forms.Platform.Win32.Interop;

// The text and table patterns of UI Automation (UIAutomationCore.idl): TextPattern and TextPattern2 with their ranges,
// Grid, GridItem, Table and TableItem. Source-generated COM interfaces like those of UiaInterop.cs: IDL order, HRESULTs
// kept, blittable arguments (interface pointers and SAFEARRAYs as nint, BOOL as int).

/// <summary>UiaPoint (physical screen pixels).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct UiaPoint
{
    public double x;
    public double y;
}

/// <summary>ITextProvider.</summary>
[GeneratedComInterface]
[Guid("3589c92c-63f3-4367-99bb-ada653b77cf2")]
internal unsafe partial interface ITextProvider
{
    [PreserveSig]
    int GetSelection(nint* ranges);

    [PreserveSig]
    int GetVisibleRanges(nint* ranges);

    [PreserveSig]
    int RangeFromChild(nint childElement, nint* range);

    [PreserveSig]
    int RangeFromPoint(UiaPoint point, nint* range);

    [PreserveSig]
    int get_DocumentRange(nint* range);

    [PreserveSig]
    int get_SupportedTextSelection(int* selection);
}

/// <summary>ITextProvider2 (Windows 8): the caret range.</summary>
[GeneratedComInterface]
[Guid("0dc5e6ed-3e16-4bf1-8f9a-a979878bc195")]
internal unsafe partial interface ITextProvider2 : ITextProvider
{
    [PreserveSig]
    int RangeFromAnnotation(nint annotationElement, nint* range);

    [PreserveSig]
    int GetCaretRange(int* isActive, nint* range);
}

/// <summary>ITextRangeProvider.</summary>
[GeneratedComInterface]
[Guid("5347ad7b-c355-46f8-aff5-909033582f63")]
internal unsafe partial interface ITextRangeProvider
{
    [PreserveSig]
    int Clone(nint* clone);

    [PreserveSig]
    int Compare(nint range, int* same);

    [PreserveSig]
    int CompareEndpoints(int endpoint, nint targetRange, int targetEndpoint, int* result);

    [PreserveSig]
    int ExpandToEnclosingUnit(int unit);

    [PreserveSig]
    int FindAttribute(int attributeId, VARIANT value, int backward, nint* found);

    [PreserveSig]
    int FindText(nint text, int backward, int ignoreCase, nint* found);

    [PreserveSig]
    int GetAttributeValue(int attributeId, VARIANT* value);

    [PreserveSig]
    int GetBoundingRectangles(nint* rectangles);

    [PreserveSig]
    int GetEnclosingElement(nint* element);

    [PreserveSig]
    int GetText(int maxLength, nint* text);

    [PreserveSig]
    int Move(int unit, int count, int* moved);

    [PreserveSig]
    int MoveEndpointByUnit(int endpoint, int unit, int count, int* moved);

    [PreserveSig]
    int MoveEndpointByRange(int endpoint, nint targetRange, int targetEndpoint);

    [PreserveSig]
    int Select();

    [PreserveSig]
    int AddToSelection();

    [PreserveSig]
    int RemoveFromSelection();

    [PreserveSig]
    int ScrollIntoView(int alignToTop);

    [PreserveSig]
    int GetChildren(nint* children);
}

/// <summary>IGridProvider.</summary>
[GeneratedComInterface]
[Guid("b17d6187-0907-464b-a168-0ef17a1572b1")]
internal unsafe partial interface IGridProvider
{
    [PreserveSig]
    int GetItem(int row, int column, nint* item);

    [PreserveSig]
    int get_RowCount(int* count);

    [PreserveSig]
    int get_ColumnCount(int* count);
}

/// <summary>IGridItemProvider.</summary>
[GeneratedComInterface]
[Guid("d02541f1-fb81-4d64-ae32-f520f8a6dbd1")]
internal unsafe partial interface IGridItemProvider
{
    [PreserveSig]
    int get_Row(int* row);

    [PreserveSig]
    int get_Column(int* column);

    [PreserveSig]
    int get_RowSpan(int* span);

    [PreserveSig]
    int get_ColumnSpan(int* span);

    [PreserveSig]
    int get_ContainingGrid(nint* grid);
}

/// <summary>ITableProvider.</summary>
[GeneratedComInterface]
[Guid("9c860395-97b3-490a-b52a-858cc22af166")]
internal unsafe partial interface ITableProvider
{
    [PreserveSig]
    int GetRowHeaders(nint* headers);

    [PreserveSig]
    int GetColumnHeaders(nint* headers);

    [PreserveSig]
    int get_RowOrColumnMajor(int* major);
}

/// <summary>ITableItemProvider.</summary>
[GeneratedComInterface]
[Guid("b9734fa6-771f-4d78-9c90-2517999349cd")]
internal unsafe partial interface ITableItemProvider
{
    [PreserveSig]
    int GetRowHeaderItems(nint* headers);

    [PreserveSig]
    int GetColumnHeaderItems(nint* headers);
}

/// <summary>IItemContainerProvider: finds an item of a container, virtualized or not.</summary>
[GeneratedComInterface]
[Guid("e747770b-39ce-4382-ab30-d8fb3f336f24")]
internal unsafe partial interface IItemContainerProvider
{
    [PreserveSig]
    int FindItemByProperty(nint startAfter, int propertyId, VARIANT value, nint* found);
}

/// <summary>IVirtualizedItemProvider: makes a virtualized item available (scrolls it into view).</summary>
[GeneratedComInterface]
[Guid("cb98b665-2d35-4fac-ad35-f3c60d0c0b8b")]
internal partial interface IVirtualizedItemProvider
{
    [PreserveSig]
    int Realize();
}

/// <summary>The UI Automation constants of the text and table patterns (UIAutomationClient.h).</summary>
internal static class UiaText
{
    public const int GridPattern = 10006;
    public const int GridItemPattern = 10007;
    public const int TablePattern = 10012;
    public const int TableItemPattern = 10013;
    public const int TextPattern = 10014;
    public const int TextPattern2 = 10024;
    public const int ItemContainerPattern = 10019;
    public const int VirtualizedItemPattern = 10020;

    public const int Text_TextSelectionChangedEvent = 20014;
    public const int Text_TextChangedEvent = 20015;

    // TextPatternRangeEndpoint
    public const int EndpointStart = 0;
    public const int EndpointEnd = 1;

    // SupportedTextSelection, RowOrColumnMajor
    public const int SupportedTextSelection_Single = 1;
    public const int RowOrColumnMajor_RowMajor = 0;

    // Text attributes (UIA_*AttributeId)
    public const int BackgroundColorAttribute = 40001;
    public const int FontNameAttribute = 40005;
    public const int FontSizeAttribute = 40006;
    public const int FontWeightAttribute = 40007;
    public const int ForegroundColorAttribute = 40008;
    public const int IsHiddenAttribute = 40013;
    public const int IsItalicAttribute = 40014;
    public const int IsReadOnlyAttribute = 40015;
    public const int IsSubscriptAttribute = 40016;
    public const int IsSuperscriptAttribute = 40017;
    public const int StrikethroughStyleAttribute = 40026;
    public const int UnderlineStyleAttribute = 40030;
    public const int LinkAttribute = 40035;

    public const ushort VT_R8 = 5;
}

internal static unsafe partial class UiaTextCore
{
    [LibraryImport("UIAutomationCore.dll")]
    public static partial int UiaGetReservedNotSupportedValue(nint* notSupportedValue);

    [LibraryImport("UIAutomationCore.dll")]
    public static partial int UiaGetReservedMixedAttributeValue(nint* mixedAttributeValue);

    [LibraryImport("oleaut32.dll")]
    public static partial nint SysAllocStringLen(char* text, uint length);

    [LibraryImport("oleaut32.dll")]
    public static partial uint SysStringLen(nint bstr);
}
