// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

// The collection editors the item collections of the controls ask for by name. Each is the collection editor of the
// library (the list of items, a property grid, Add, Remove and the order) with the item it creates and the text it
// lists an item with. WinForms-NT: written for this assembly.

/// <summary>Edits the columns of a <see cref="ListView"/>.</summary>
internal sealed class ColumnHeaderCollectionEditor : CollectionEditor
{
    public ColumnHeaderCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => [typeof(ColumnHeader)];

    protected override object? CreateInstance(Type itemType) => new ColumnHeader { Text = nameof(ColumnHeader) };

    protected override string GetDisplayText(object? value)
        => value is ColumnHeader { Text.Length: > 0 } column ? column.Text : base.GetDisplayText(value);
}

/// <summary>Edits the items of a <see cref="ListView"/>.</summary>
internal sealed class ListViewItemCollectionEditor : CollectionEditor
{
    public ListViewItemCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => [typeof(ListViewItem)];

    protected override object? CreateInstance(Type itemType)
        => new ListViewItem(nameof(ListViewItem)) { NTEditedListView = Context?.Instance as ListView };

    /// <summary>
    ///  Puts the edited items into the list. An item that leaves the list leaves its group too, so the groups chosen in
    ///  the dialog are set again.
    /// </summary>
    private protected override void NTSetItems(IList list, IReadOnlyList<object?> items)
    {
        (ListViewItem Item, ListViewGroup? Group)[] groups = [.. items.OfType<ListViewItem>().Select(item => (item, item.Group))];
        base.NTSetItems(list, items);
        foreach ((ListViewItem item, ListViewGroup? group) in groups)
        {
            item.NTEditedListView = null;
            if (item.Group != group && (group is null || group.ListView == item.ListView))
            {
                item.Group = group;
            }
        }
    }

    /// <summary>An item that was added in the dialog and is not kept must not stay in the group chosen for it.</summary>
    private protected override void NTDiscardItem(object item)
    {
        if (item is ListViewItem { ListView: null } discarded)
        {
            discarded.NTEditedListView = null;
            discarded.Group = null;
        }
    }

    protected override string GetDisplayText(object? value)
        => value is ListViewItem { Text.Length: > 0 } item ? item.Text : base.GetDisplayText(value);
}

/// <summary>
///  Edits the sub-items of a <see cref="ListViewItem"/>: the texts of its columns, the item's own text first; a
///  sub-item without a text is listed as "(empty)".
/// </summary>
internal sealed class ListViewSubItemCollectionEditor : CollectionEditor
{
    public ListViewSubItemCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => [typeof(ListViewItem.ListViewSubItem)];

    protected override object? CreateInstance(Type itemType) => new ListViewItem.ListViewSubItem { Text = nameof(ListViewItem.ListViewSubItem) };

    protected override string GetDisplayText(object? value)
        => value is ListViewItem.ListViewSubItem sub ? sub.Text.Length > 0 ? sub.Text : SR.NTCollectionEditor_Empty : base.GetDisplayText(value);
}

/// <summary>Edits the groups of a <see cref="ListView"/>.</summary>
internal sealed class ListViewGroupCollectionEditor : CollectionEditor
{
    public ListViewGroupCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => [typeof(ListViewGroup)];

    protected override object? CreateInstance(Type itemType) => new ListViewGroup(nameof(ListViewGroup));

    protected override string GetDisplayText(object? value)
        => value is ListViewGroup { Header.Length: > 0 } group ? group.Header : base.GetDisplayText(value);
}

/// <summary>Edits the pages of a <see cref="TabControl"/>.</summary>
internal sealed class TabPageCollectionEditor : CollectionEditor
{
    public TabPageCollectionEditor(Type type)
        : base(type)
    {
    }

    protected override Type[] CreateNewItemTypes() => [typeof(TabPage)];

    protected override object? CreateInstance(Type itemType) => new TabPage(nameof(TabPage)) { UseVisualStyleBackColor = true };

    protected override string GetDisplayText(object? value)
        => value is TabPage { Text.Length: > 0 } page ? page.Text : base.GetDisplayText(value);
}

/// <summary>Edits the items of a tool strip: <see cref="ToolStripItemCollectionEditor"/> under the name the collection asks for.</summary>
internal sealed class ToolStripCollectionEditor : ToolStripItemCollectionEditor
{
    public ToolStripCollectionEditor(Type type)
        : base(type)
    {
    }
}

/// <summary>
///  Edits the custom buttons of a <see cref="RichTextBox"/> toolbar. A new button gets a Name that no other button
///  has ("toolbarButton1", "toolbarButton2"...): the toolbar shows only named buttons, and the name is what
///  <see cref="RichTextBox.ToolbarButtonClick"/> passes back.
/// </summary>
internal sealed class RichTextBoxToolbarButtonCollectionEditor : CollectionEditor
{
    // The names of the buttons the collection had when the editor opened, and the names given since, so that
    // buttons added before OK do not get the same name.
    private readonly HashSet<string> _given = new(StringComparer.Ordinal);

    public RichTextBoxToolbarButtonCollectionEditor(Type type)
        : base(type)
    {
    }

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        Start(value);
        return base.EditValue(context, provider, value);
    }

    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
    {
        Start(value);
        return base.EditValueAsync(context, provider, value);
    }

    protected override Type[] CreateNewItemTypes() => [typeof(RichTextBoxToolbarButton)];

    private void Start(object? value)
    {
        _given.Clear();
        if (value is RichTextBoxToolbarButtonCollection buttons)
        {
            _given.UnionWith(buttons.Select(b => b.Name));
        }
    }

    protected override object? CreateInstance(Type itemType)
    {
        string name;
        int i = 1;
        do
        {
            name = "toolbarButton" + i.ToString(CultureInfo.InvariantCulture);
            i++;
        }
        while (_given.Contains(name));

        _given.Add(name);
        return new RichTextBoxToolbarButton { Name = name };
    }
}
