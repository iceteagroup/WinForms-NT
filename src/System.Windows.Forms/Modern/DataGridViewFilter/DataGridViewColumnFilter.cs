// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.ObjectModel;
using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
/// The filter of one column of a <see cref="DataGridView"/>: a condition, a list of values, or both. A row is shown when
/// it passes the filters of all columns (<see cref="DataGridView.Filters"/>).
/// </summary>
/// <example>
/// <code>
/// dataGridView1.Filters.Add(new DataGridViewColumnFilter("Total", ">=100"));
/// dataGridView1.Filters.Add(new DataGridViewColumnFilter("City") { Values = ["Berlin", "Seattle"] });
/// </code>
/// </example>
public sealed class DataGridViewColumnFilter : INotifyPropertyChanged
{
    private string _member = "";
    private string _condition = "";
    private IReadOnlyList<object> _values;

    /// <summary>Creates an empty filter, for the designer.</summary>
    public DataGridViewColumnFilter()
    {
    }

    /// <summary>Creates a filter of <paramref name="member"/> with an optional <paramref name="condition"/>.</summary>
    /// <param name="member">The name of the column, or the property that it is bound to.</param>
    /// <param name="condition">The condition, as typed into the filter row.</param>
    public DataGridViewColumnFilter(string member, string condition = "")
    {
        ArgumentNullException.ThrowIfNull(member);
        _member = member;
        _condition = condition ?? "";
    }

    /// <summary>Occurs when a property changes.</summary>
    public event PropertyChangedEventHandler PropertyChanged;

    /// <summary>
    /// Gets or sets the column it filters: the property that the column is bound to
    /// (<see cref="DataGridViewColumn.DataPropertyName"/>), or its <see cref="DataGridViewColumn.Name"/>.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("The column that is filtered: the property that it is bound to, or its name.")]
    public string Member
    {
        get => _member;
        set
        {
            if (_member != (value ?? ""))
            {
                _member = value ?? "";
                Raise(nameof(Member));
            }
        }
    }

    /// <summary>
    /// Gets or sets the condition as the filter row takes it: <c>berlin</c> (contains), <c>=x</c>, <c>&lt;&gt;x</c>,
    /// <c>!x</c> (does not contain), <c>a*</c>, <c>*z</c>, <c>&gt;10</c>, <c>&lt;=10</c>, <c>10..20</c>, <c>=</c> (blank),
    /// <c>&lt;&gt;</c> (not blank). Numbers and dates are read in the format of the column. Empty: no condition.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("The condition, as typed into the filter row: berlin, =x, <>x, !x, a*, >10, 10..20.")]
    public string Condition
    {
        get => _condition;
        set
        {
            if (_condition != (value ?? ""))
            {
                _condition = value ?? "";
                Raise(nameof(Condition));
            }
        }
    }

    /// <summary>
    /// Gets or sets the values that are shown, or null for all of them. A null in the list stands for blank values.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<object> Values
    {
        get => _values;
        set
        {
            if (!ReferenceEquals(_values, value))
            {
                _values = value is null ? null : [.. value];
                Raise(nameof(Values));
            }
        }
    }

    /// <summary>Gets whether it lets every row through.</summary>
    [Browsable(false)]
    public bool IsEmpty => _values is null && string.IsNullOrWhiteSpace(_condition);

    /// <inheritdoc />
    public override string ToString() => _values is null ? $"{_member}: {_condition}" : $"{_member}: {_condition} [{_values.Count}]";

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>The column filters of a <see cref="DataGridView"/> (<see cref="DataGridView.Filters"/>).</summary>
public sealed class DataGridViewColumnFilterCollection : Collection<DataGridViewColumnFilter>
{
    private readonly Action _changed;
    private int _updating;
    private bool _pending;

    internal DataGridViewColumnFilterCollection(Action changed) => _changed = changed;

    /// <summary>Gets the filter of a member, or null.</summary>
    /// <param name="member">The <see cref="DataGridViewColumnFilter.Member"/>.</param>
    public DataGridViewColumnFilter this[string member] => this.FirstOrDefault(f => string.Equals(f.Member, member, StringComparison.OrdinalIgnoreCase));

    /// <summary>Changes several filters and filters the rows once, at the end.</summary>
    /// <param name="change">The code that changes the filters.</param>
    public void Update(Action change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _updating++;
        try
        {
            change();
        }
        finally
        {
            _updating--;
            if (_updating == 0 && _pending)
            {
                OnFiltersChanged();
            }
        }
    }

    /// <summary>Sets the condition and the values of a member; its filter is removed when both are empty.</summary>
    /// <param name="member">The <see cref="DataGridViewColumnFilter.Member"/>.</param>
    /// <param name="condition">The condition, as typed into the filter row, or an empty text.</param>
    /// <param name="values">The values to show, or null for all of them.</param>
    public void Set(string member, string condition, IReadOnlyList<object> values = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(member);
        Update(() =>
        {
            DataGridViewColumnFilter filter = this[member];
            if (string.IsNullOrWhiteSpace(condition) && values is null)
            {
                if (filter is not null)
                {
                    Remove(filter);
                }

                return;
            }

            if (filter is null)
            {
                Add(new DataGridViewColumnFilter(member, condition) { Values = values });
                return;
            }

            filter.Condition = condition;
            filter.Values = values;
        });
    }

    /// <inheritdoc />
    protected override void InsertItem(int index, DataGridViewColumnFilter item)
    {
        ArgumentNullException.ThrowIfNull(item);
        base.InsertItem(index, item);
        item.PropertyChanged += OnFilterChanged;
        OnFiltersChanged();
    }

    /// <inheritdoc />
    protected override void SetItem(int index, DataGridViewColumnFilter item)
    {
        ArgumentNullException.ThrowIfNull(item);
        this[index].PropertyChanged -= OnFilterChanged;
        base.SetItem(index, item);
        item.PropertyChanged += OnFilterChanged;
        OnFiltersChanged();
    }

    /// <inheritdoc />
    protected override void RemoveItem(int index)
    {
        this[index].PropertyChanged -= OnFilterChanged;
        base.RemoveItem(index);
        OnFiltersChanged();
    }

    /// <inheritdoc />
    protected override void ClearItems()
    {
        if (Count == 0)
        {
            return;
        }

        foreach (DataGridViewColumnFilter filter in this)
        {
            filter.PropertyChanged -= OnFilterChanged;
        }

        base.ClearItems();
        OnFiltersChanged();
    }

    private void OnFilterChanged(object sender, PropertyChangedEventArgs e) => OnFiltersChanged();

    private void OnFiltersChanged()
    {
        if (_updating > 0)
        {
            _pending = true;
            return;
        }

        _pending = false;
        _changed();
    }
}
