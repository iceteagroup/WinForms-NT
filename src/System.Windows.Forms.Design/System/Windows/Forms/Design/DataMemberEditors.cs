// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits the name of a field of a data source (DisplayMember, ValueMember) in a drop-down: "(none)" and the
///  properties of the items of the list the object edited is bound to (its DataSource, and DataMember when it has
///  one). Closing the drop-down without a pick keeps the value. WinForms-NT: written for this assembly.
/// </summary>
internal class DataMemberFieldEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not (null or string))
        {
            return value;
        }

        IReadOnlyList<NTPickerList.Item> items = NTItems(context);
        int selected = 0;
        for (int i = 1; i < items.Count; i++)
        {
            if (items[i].Enabled && string.Equals(items[i].Value as string, value as string, StringComparison.OrdinalIgnoreCase))
            {
                selected = i;
            }
        }

        NTPickerList.Item? picked = await NTPickerList.Pick(service, items, selected, nonBlocking).ConfigureAwait(true);
        return picked is null ? value : picked.Value;
    }

    /// <summary>The rows of the drop-down: "(none)", then the names; without a data source, or without names, a hint.</summary>
    internal IReadOnlyList<NTPickerList.Item> NTItems(ITypeDescriptorContext? context)
    {
        List<NTPickerList.Item> items = [new NTPickerList.Item(SR.toStringNone, "")];
        object? instance = context?.Instance is object[] ? null : context?.Instance;
        (object? dataSource, string? dataMember) = NTDataSource(instance);
        if (dataSource is null)
        {
            items.Add(new NTPickerList.Item(SR.NTDataMemberEditor_NoDataSource, null, Enabled: false));
            return items;
        }

        try
        {
            foreach (string name in NTNames(dataSource, dataMember))
            {
                items.Add(new NTPickerList.Item(name, name));
            }
        }
        catch (ArgumentException)
        {
            // The data member does not exist on the data source (any more): there is nothing to list.
        }

        if (items.Count == 1)
        {
            items.Add(new NTPickerList.Item(SR.NTDataMemberEditor_NoMembers, null, Enabled: false));
        }

        return items;
    }

    /// <summary>The data source (and the list in it) the object edited is bound to: its DataSource and DataMember properties.</summary>
    internal virtual (object? DataSource, string? DataMember) NTDataSource(object? instance)
    {
        if (instance is null)
        {
            return (null, null);
        }

        PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(instance);
        return (properties["DataSource"]?.GetValue(instance), properties["DataMember"]?.GetValue(instance) as string);
    }

    /// <summary>The names offered: the properties of the items of the list.</summary>
    internal virtual IEnumerable<string> NTNames(object dataSource, string? dataMember)
    {
        foreach (PropertyDescriptor property in ListBindingHelper.GetListItemProperties(dataSource, dataMember, null))
        {
            if (property.IsBrowsable)
            {
                yield return property.Name;
            }
        }
    }
}

/// <summary>
///  Edits the name of a list of a data source (DataMember) in a drop-down: "(none)" and the members of the data
///  source that are lists (the tables of a data set, the collections of an object). WinForms-NT: written for this
///  assembly.
/// </summary>
internal sealed class DataMemberListEditor : DataMemberFieldEditor
{
    internal override (object? DataSource, string? DataMember) NTDataSource(object? instance)
        => (base.NTDataSource(instance).DataSource, null);

    internal override IEnumerable<string> NTNames(object dataSource, string? dataMember)
    {
        foreach (PropertyDescriptor property in ListBindingHelper.GetListItemProperties(dataSource))
        {
            Type type = property.PropertyType;
            if (property.IsBrowsable && type != typeof(string) && type != typeof(byte[])
                && (typeof(IList).IsAssignableFrom(type) || typeof(IListSource).IsAssignableFrom(type)
                    || type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IList<>))))
            {
                yield return property.Name;
            }
        }
    }
}

/// <summary>
///  Edits the field a <see cref="DataGridViewColumn"/> shows (<see cref="DataGridViewColumn.DataPropertyName"/>) in a
///  drop-down: "(none)" and the fields of the list its grid is bound to. WinForms-NT: written for this assembly.
/// </summary>
internal sealed class DataGridViewColumnDataPropertyNameEditor : DataMemberFieldEditor
{
    internal override (object? DataSource, string? DataMember) NTDataSource(object? instance)
        => instance is DataGridViewColumn { DataGridView: { } grid } ? (grid.DataSource, grid.DataMember) : (null, null);
}
