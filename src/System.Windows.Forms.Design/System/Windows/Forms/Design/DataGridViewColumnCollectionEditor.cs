// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a <see cref="DataGridView"/>'s columns in the collection dialog. Add creates a column of the type chosen next
///  to it: a text box, check box, combo box, button, image or link column, with "Column" as its header text.
///  WinForms-NT: written for this assembly (Microsoft's is in System.Design).
/// </summary>
public class DataGridViewColumnCollectionEditor : CollectionEditor
{
    private static readonly Type[] s_columnTypes =
    [
        typeof(DataGridViewTextBoxColumn),
        typeof(DataGridViewCheckBoxColumn),
        typeof(DataGridViewComboBoxColumn),
        typeof(DataGridViewButtonColumn),
        typeof(DataGridViewImageColumn),
        typeof(DataGridViewLinkColumn),
    ];

    public DataGridViewColumnCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => s_columnTypes;

    protected override object? CreateInstance(Type itemType)
    {
        DataGridViewColumn column = (DataGridViewColumn)Activator.CreateInstance(itemType)!;
        column.HeaderText = "Column";
        return column;
    }

    protected override string GetDisplayText(object? value)
        => value is DataGridViewColumn column && !string.IsNullOrEmpty(column.HeaderText) && string.IsNullOrEmpty(column.Name) ? column.HeaderText : base.GetDisplayText(value);
}
