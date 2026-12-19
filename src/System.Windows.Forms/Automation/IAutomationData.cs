// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Automation;

/// <summary>
///  WinForms-NT: a control or form that gives automation what it shows as rows and columns, a page at a time: an AI agent
///  through MCP (<c>data</c>; docs/MCP.md), scripts and UI tests. The data controls of WinForms-NT implement it
///  (DataGridView, ListView, ListBox, CheckedListBox, ComboBox, DomainUpDown, TreeView, DataRepeater); an application
///  implements it for what it draws itself, or publishes a list property with <see cref="AutomationDataAttribute"/>.
/// </summary>
public interface IAutomationData
{
    /// <summary>The rows from <paramref name="offset"/>, at most <paramref name="limit"/> of them.</summary>
    AutomationDataPage GetData(int offset, int limit);

    /// <summary>
    ///  The rows from <paramref name="offset"/>, at most <paramref name="limit"/> of them, with <paramref name="options"/>
    ///  (the columns asked for, the underlying values). By default the options are ignored.
    /// </summary>
    AutomationDataPage GetData(int offset, int limit, AutomationDataOptions options) => GetData(offset, limit);
}

/// <summary>WinForms-NT: what <see cref="IAutomationData.GetData(int, int, AutomationDataOptions)"/> is asked for.</summary>
/// <param name="Columns">Only these columns (by name, header text or index); <see langword="null"/>: those shown.</param>
/// <param name="UnderlyingValues">Also the values behind the displayed texts (<see cref="AutomationDataPage.Values"/>).</param>
public sealed record AutomationDataOptions(IReadOnlyList<string>? Columns = null, bool UnderlyingValues = false);

/// <summary>WinForms-NT: a page of <see cref="IAutomationData"/>.</summary>
/// <param name="Columns">The names of the columns.</param>
/// <param name="Rows">The rows of the page: one value per column, as the user sees it (text) or as it is (numbers, dates...).</param>
/// <param name="Count">How many rows there are in all.</param>
public sealed record AutomationDataPage(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int Count)
{
    /// <summary>The values behind <see cref="Rows"/>, when asked for (<see cref="AutomationDataOptions.UnderlyingValues"/>).</summary>
    public IReadOnlyList<IReadOnlyList<object?>>? Values { get; init; }

    /// <summary>
    ///  More about the data, by name: the kind of control ("kind"), a description of each column ("columns"), the current
    ///  row or cell, the selection, a combo box's text...
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Details { get; init; }
}
