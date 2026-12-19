// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits the items of a <see cref="ToolStrip"/> (and the drop-down items of a menu item) in the collection dialog. Add
///  creates an item of the type chosen next to it, of the kinds the strip takes: buttons, labels and the like on a tool
///  strip, menu items on a menu, status labels on a status strip. WinForms-NT: written for this assembly (Microsoft's is in
///  System.Design).
/// </summary>
public class ToolStripItemCollectionEditor : CollectionEditor
{
    // The kinds of item each strip takes, the usual one first (what Add makes when none is chosen), as in Visual Studio.
    private static readonly Type[] s_toolStripTypes =
    [
        typeof(ToolStripButton),
        typeof(ToolStripLabel),
        typeof(ToolStripSplitButton),
        typeof(ToolStripDropDownButton),
        typeof(ToolStripSeparator),
        typeof(ToolStripComboBox),
        typeof(ToolStripTextBox),
        typeof(ToolStripProgressBar),
    ];

    private static readonly Type[] s_menuTypes =
    [
        typeof(ToolStripMenuItem),
        typeof(ToolStripComboBox),
        typeof(ToolStripSeparator),
        typeof(ToolStripTextBox),
    ];

    private static readonly Type[] s_statusTypes =
    [
        typeof(ToolStripStatusLabel),
        typeof(ToolStripProgressBar),
        typeof(ToolStripDropDownButton),
        typeof(ToolStripSplitButton),
    ];

    public ToolStripItemCollectionEditor(Type type)
        : base(type)
    {
    }

    /// <summary>
    ///  The kinds of item Add makes, by the strip being edited: a tool strip's buttons first, a menu's items, a status
    ///  strip's labels.
    /// </summary>
    protected override Type[] CreateNewItemTypes() => Context?.Instance switch
    {
        StatusStrip => s_statusTypes,
        MenuStrip or ToolStripDropDownItem or ToolStripDropDown => s_menuTypes,
        _ => s_toolStripTypes,
    };

    protected override object? CreateInstance(Type itemType) => Activator.CreateInstance(itemType);

    /// <summary>An item without a name or a text yet (one just added) is listed by its kind, not its full type name.</summary>
    protected override string GetDisplayText(object? value)
        => value is ToolStripItem { Name: null or "", Text: null or "" } item ? item.GetType().Name : base.GetDisplayText(value);
}
