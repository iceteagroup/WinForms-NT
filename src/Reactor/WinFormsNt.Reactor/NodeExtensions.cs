// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>Children and layout: the hand-written methods of <see cref="Node{T}"/>.</summary>
public static class NodeExtensions
{
    /// <summary>Adds children to the control's default slot: its controls (with docking, the last child docks first), a
    /// tool strip's items, a menu item's drop-down items. Null children are skipped.</summary>
    public static Node<T> Children<T>(this Node<T> node, params VisualNode?[] children) where T : System.ComponentModel.Component, new()
    {
        node.AddChildren(null, children);
        return node;
    }

    /// <summary>Adds children to the control's default slot.</summary>
    public static Node<T> Children<T>(this Node<T> node, IEnumerable<VisualNode?> children) where T : System.ComponentModel.Component, new()
    {
        node.AddChildren(null, children);
        return node;
    }

    /// <summary>The children of the first panel of a split container.</summary>
    public static Node<T> Panel1<T>(this Node<T> node, params VisualNode?[] children) where T : SplitContainer, new()
    {
        node.AddChildren(WinFormsSlots.Panel1, children);
        return node;
    }

    /// <summary>The children of the second panel of a split container.</summary>
    public static Node<T> Panel2<T>(this Node<T> node, params VisualNode?[] children) where T : SplitContainer, new()
    {
        node.AddChildren(WinFormsSlots.Panel2, children);
        return node;
    }

    /// <summary>Docks the control: <c>.DockTop()</c>, as in the fluent markup.</summary>
    public static Node<T> DockTop<T>(this Node<T> node) where T : Control, new() => node.Dock(DockStyle.Top);

    /// <summary>Docks the control to the bottom of its parent.</summary>
    public static Node<T> DockBottom<T>(this Node<T> node) where T : Control, new() => node.Dock(DockStyle.Bottom);

    /// <summary>Docks the control to the left of its parent.</summary>
    public static Node<T> DockLeft<T>(this Node<T> node) where T : Control, new() => node.Dock(DockStyle.Left);

    /// <summary>Docks the control to the right of its parent.</summary>
    public static Node<T> DockRight<T>(this Node<T> node) where T : Control, new() => node.Dock(DockStyle.Right);

    /// <summary>Fills its parent with the control.</summary>
    public static Node<T> DockFill<T>(this Node<T> node) where T : Control, new() => node.Dock(DockStyle.Fill);

    /// <summary>The rows of a table layout panel: <c>.Rows("Auto, *, 2*, 40")</c> (auto size, percent shares, pixels).</summary>
    public static Node<T> Rows<T>(this Node<T> node, string rows) where T : TableLayoutPanel, new()
    {
        node.SetProperty(TableStyles.RowsKey, rows);
        return node;
    }

    /// <summary>The columns of a table layout panel: <c>.Columns("Auto, *")</c>.</summary>
    public static Node<T> Columns<T>(this Node<T> node, string columns) where T : TableLayoutPanel, new()
    {
        node.SetProperty(TableStyles.ColumnsKey, columns);
        return node;
    }

    /// <summary>Puts the control in a cell of its table layout panel (a property of the parent, applied once the
    /// control is in it).</summary>
    public static Node<T> Cell<T>(this Node<T> node, int row, int column, int rowSpan = 1, int columnSpan = 1) where T : Control, new()
    {
        node.SetProperty(TableStyles.CellKey, (row, column, rowSpan, columnSpan));
        return node;
    }

    /// <summary>The items of a list box, combo box or checked list box. They are replaced when the list differs from the
    /// previous render's.</summary>
    public static Node<T> Items<T>(this Node<T> node, IEnumerable<object> items) where T : ListControl, new()
    {
        node.SetProperty(ListItems.Key, items as IReadOnlyList<object> ?? items.ToList());
        return node;
    }

    /// <summary>The items of a list box, combo box or checked list box.</summary>
    public static Node<T> Items<T>(this Node<T> node, params object[] items) where T : ListControl, new() =>
        node.Items((IEnumerable<object>)items);

    /// <summary>Sets a property by name, through its <see cref="PropertyDescriptor"/>: for a control without generated
    /// methods (a third-party control used through <see cref="ReactorComponent.Element{T}"/>).</summary>
    public static Node<T> Set<T>(this Node<T> node, string property, object? value) where T : System.ComponentModel.Component, new()
    {
        node.SetProperty(DescriptorKeys.Get(typeof(T), property), value);
        return node;
    }
}

internal static class TableStyles
{
    public static readonly PropertyKey RowsKey = new PropertyKey<TableLayoutPanel, string?>("Rows", null,
        (t, v) => { t.RowStyles.Clear(); foreach (var s in Parse(v)) t.RowStyles.Add(new RowStyle(s.Type, s.Size)); t.RowCount = t.RowStyles.Count; },
        t => { t.RowStyles.Clear(); t.RowCount = 0; });

    public static readonly PropertyKey ColumnsKey = new PropertyKey<TableLayoutPanel, string?>("Columns", null,
        (t, v) => { t.ColumnStyles.Clear(); foreach (var s in Parse(v)) t.ColumnStyles.Add(new ColumnStyle(s.Type, s.Size)); t.ColumnCount = t.ColumnStyles.Count; },
        t => { t.ColumnStyles.Clear(); t.ColumnCount = 0; });

    public static readonly PropertyKey CellKey = new PropertyKey<Control, (int Row, int Column, int RowSpan, int ColumnSpan)>("Cell", null,
        (c, v) =>
        {
            if (c.Parent is not TableLayoutPanel table)
                return;
            table.SetCellPosition(c, new TableLayoutPanelCellPosition(v.Column, v.Row));
            table.SetRowSpan(c, v.RowSpan);
            table.SetColumnSpan(c, v.ColumnSpan);
        },
        c =>
        {
            if (c.Parent is TableLayoutPanel table)
            {
                table.SetCellPosition(c, new TableLayoutPanelCellPosition(-1, -1));
                table.SetRowSpan(c, 1);
                table.SetColumnSpan(c, 1);
            }
        },
        appliesAfterAttach: true);

    /// <summary>"Auto, *, 2*, 40": auto size, shares of the rest (as percents), pixels.</summary>
    private static IEnumerable<(SizeType Type, float Size)> Parse(string? sizes)
    {
        if (string.IsNullOrWhiteSpace(sizes))
            yield break;
        var parts = sizes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        float stars = parts.Where(p => p.EndsWith('*')).Sum(p => p.Length == 1 ? 1f : float.Parse(p[..^1], CultureInfo.InvariantCulture));
        foreach (var raw in parts)
        {
            if (raw.Equals("Auto", StringComparison.OrdinalIgnoreCase))
                yield return (SizeType.AutoSize, 0);
            else if (raw.EndsWith('*'))
                yield return (SizeType.Percent, 100f * (raw.Length == 1 ? 1f : float.Parse(raw[..^1], CultureInfo.InvariantCulture)) / stars);
            else
                yield return (SizeType.Absolute, float.Parse(raw, CultureInfo.InvariantCulture));
        }
    }
}

internal static class ListItems
{
    public static readonly PropertyKey Key = new ItemsKey();

    private sealed class ItemsKey() : PropertyKey("Items")
    {
        public override bool ValueEquals(object? a, object? b) =>
            a is IReadOnlyList<object> x && b is IReadOnlyList<object> y && x.SequenceEqual(y);

        public override void Apply(object native, object? value)
        {
            var items = Collection(native);
            var list = (IReadOnlyList<object>?)value ?? [];
            if (items.Count == list.Count && items.Cast<object>().SequenceEqual(list))
                return;
            object? selected = native is ListControl { SelectedIndex: >= 0 } c ? Selected(c) : null;
            BeginEnd(native, begin: true);
            items.Clear();
            foreach (var item in list)
                items.Add(item);
            BeginEnd(native, begin: false);
            if (selected is not null && native is ListBox box && box.Items.IndexOf(selected) is int i and >= 0)
                box.SelectedIndex = i;
            else if (selected is not null && native is ComboBox combo && combo.Items.IndexOf(selected) is int j and >= 0)
                combo.SelectedIndex = j;
        }

        public override void Reset(object native) => Collection(native).Clear();

        private static System.Collections.IList Collection(object native) => native switch
        {
            ListBox b => b.Items,
            ComboBox c => c.Items,
            _ => throw new NotSupportedException($"{native.GetType().Name} has no item list."),
        };

        private static object? Selected(ListControl c) => c switch
        {
            ListBox b => b.SelectedItem,
            ComboBox x => x.SelectedItem,
            _ => null,
        };

        private static void BeginEnd(object native, bool begin)
        {
            switch (native)
            {
                case ListBox b when begin: b.BeginUpdate(); break;
                case ListBox b: b.EndUpdate(); break;
                case ComboBox c when begin: c.BeginUpdate(); break;
                case ComboBox c: c.EndUpdate(); break;
            }
        }
    }
}

internal static class DescriptorKeys
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type, string), PropertyKey> s_keys = new();

    public static PropertyKey Get(Type type, string name) => s_keys.GetOrAdd((type, name), k => new DescriptorKey(k.Item1, k.Item2));

    private sealed class DescriptorKey(Type type, string name) : PropertyKey(name)
    {
        private PropertyDescriptor Descriptor => TypeDescriptor.GetProperties(type)[Name]
            ?? throw new InvalidOperationException($"{type.Name} has no property {Name}.");

        public override void Apply(object native, object? value)
        {
            var descriptor = Descriptor;
            if (!Equals(descriptor.GetValue(native), value))
                descriptor.SetValue(native, value);
        }

        public override void Reset(object native)
        {
            var descriptor = Descriptor;
            if (descriptor.CanResetValue(native))
                descriptor.ResetValue(native);
        }
    }
}
