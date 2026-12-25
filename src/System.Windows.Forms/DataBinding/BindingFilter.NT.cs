// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  A filter expression over the properties of an object. A <see cref="DataTable"/> with one row evaluates it, so the
///  syntax is that of <see cref="DataView.RowFilter"/>.
/// </summary>
internal sealed class BindingFilter
{
    private readonly DataRow _row;
    private readonly DataColumn _result;
    private readonly List<(PropertyDescriptor Property, DataColumn Column)> _columns = [];

    [RequiresUnreferencedCode(TrimmingConstants.BindingListViewFilterMessage)]
    public BindingFilter(string expression, PropertyDescriptorCollection properties, Type itemType)
    {
        DataTable table = new() { Locale = CultureInfo.CurrentCulture };
        foreach (PropertyDescriptor property in properties)
        {
            if (expression.Contains(property.Name, StringComparison.OrdinalIgnoreCase))
            {
                AddColumn(property);
            }
        }

        // Names in brackets that are not a property: paths, inherited members and keys.
        for (int start = expression.IndexOf('['); start >= 0; start = expression.IndexOf('[', start + 1))
        {
            int end = expression.IndexOf(']', start);
            if (end < 0)
            {
                break;
            }

            string name = expression[(start + 1)..end];
            if (!table.Columns.Contains(name) && ItemMembers.Find(properties, itemType, name) is { } member)
            {
                AddColumn(member);
            }
        }

        _result = table.Columns.Add(null, typeof(bool), $"IIF({expression}, true, false)");
        _row = table.NewRow();
        table.Rows.Add(_row);

        void AddColumn(PropertyDescriptor property)
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            _columns.Add((property, table.Columns.Add(property.Name, type.IsEnum ? typeof(string) : type)));
        }
    }

    public bool Matches(object? item)
    {
        if (item is null)
        {
            return false;
        }

        _row.BeginEdit();
        foreach ((PropertyDescriptor property, DataColumn column) in _columns)
        {
            object? value = property.GetValue(item);
            _row[column] = value is null ? DBNull.Value : column.DataType == typeof(string) ? value.ToString() : value;
        }

        _row.EndEdit();
        return _row[_result] is true;
    }
}
