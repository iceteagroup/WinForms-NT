// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.ComponentModel;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>Reads one column of a grid for its filter: the value of a row and the text that its cell shows.</summary>
internal sealed class DataGridViewFilterReader
{
    private const int SampledRows = 200;
    private static readonly TypeConverter s_stringConverter = TypeDescriptor.GetConverter(typeof(string));

    private readonly DataGridView _grid;
    private readonly DataGridViewCellStyle _style;
    private readonly PropertyDescriptor _property;
    private readonly IList _list;
    private readonly bool _asksCells;
    // The texts of the values seen: a column repeats its values, and formatting costs more than looking them up.
    private readonly Dictionary<object, string> _texts = [];
    private readonly Func<object, string> _display;
    private int _row;
    private Type _numberType;
    private TypeConverter _converter;
    private bool _isNumber;

    internal DataGridViewFilterReader(DataGridView grid, DataGridViewColumn column)
    {
        _grid = grid;
        Column = column;
        _style = column.InheritedStyle;
        Culture = _style.FormatProvider as CultureInfo ?? CultureInfo.CurrentCulture;
        if (!grid.VirtualMode && grid.NTBoundProperty(column) is { } bound && column is not DataGridViewAvatarColumn)
        {
            (_property, _list) = bound;
        }

        Type template = column.CellTemplate?.GetType();
        _asksCells = grid.NTFormatsCells || !(template == typeof(DataGridViewTextBoxCell) || template == typeof(DataGridViewLinkCell)
            || column is DataGridViewCheckBoxColumn or DataGridViewComboBoxColumn || typeof(DataGridViewVisualCell).IsAssignableFrom(template));
        _display = DisplayInRow;
        Kind = FindKind();
    }

    internal DataGridViewColumn Column { get; }

    /// <summary>How the values compare.</summary>
    internal FilterKind Kind { get; }

    /// <summary>Whether no value told the kind: the column has no type and no values yet.</summary>
    internal bool IsGuess { get; private set; }

    /// <summary>The culture that the cells show their values in, and that conditions are read in.</summary>
    internal CultureInfo Culture { get; }

    /// <summary>Whether a column shows values that can be filtered; reads no rows.</summary>
    internal static bool CanFilter(DataGridViewColumn column)
    {
        if (column is DataGridViewButtonColumn or DataGridViewImageColumn or DataGridViewSparklineColumn or DataGridViewActionsColumn
            or DataGridViewLinkColumn { UseColumnTextForLinkValue: true })
        {
            return false;
        }

        Type type = column.ValueType;
        return type is null || type == typeof(string) || type == typeof(object) || typeof(IFormattable).IsAssignableFrom(type) || !typeof(IEnumerable).IsAssignableFrom(type);
    }

    /// <summary>The value of a row; null for DBNull. A check box column gives true, false or null.</summary>
    internal object Value(int row)
    {
        object value;
        if (_property is not null)
        {
            try
            {
                value = row < _list.Count ? _property.GetValue(_list[row]) : null;
            }
            catch (Exception exception) when (!exception.IsCriticalException())
            {
                // The cell reports it when it is painted (DataError).
                return null;
            }
        }
        else
        {
            DataGridViewCell cell = _grid.Rows.SharedRow(row).Cells[Column.Index];
            value = Column is DataGridViewAvatarColumn { TextMember.Length: > 0 } avatar && cell is DataGridViewVisualCell visual
                ? GridVisualData.Member(visual, row, avatar.TextMember)
                : cell.GetValueInternal(row);
        }

        if (Column is DataGridViewCheckBoxColumn check)
        {
            return Checked(check, value);
        }

        return value == DBNull.Value ? null : value;
    }

    /// <summary>The text of a value of a row as its cell shows it.</summary>
    internal string Display(object value, int row)
    {
        if (value is null)
        {
            return "";
        }

        if (value is string text && !_asksCells && Column is not DataGridViewComboBoxColumn)
        {
            return text;
        }

        if (_asksCells && Column is not DataGridViewCheckBoxColumn)
        {
            return FormattedText(value, row);
        }

        // Most numbers of a column are different: written faster than they are looked up.
        if (Column is not DataGridViewComboBoxColumn && IsNumber(value))
        {
            return ((IFormattable)value).ToString(_style.Format is { Length: > 0 } format ? format : null, _style.FormatProvider ?? Culture);
        }

        if (!_texts.TryGetValue(value, out string known))
        {
            // Not an endless copy of a column where each value is another one.
            if (_texts.Count >= 50_000)
            {
                _texts.Clear();
            }

            known = Column is DataGridViewComboBoxColumn && _grid.Rows.SharedRow(row).Cells[Column.Index] is DataGridViewComboBoxCell combo
                ? combo.NTDisplayText(value, row) ?? PlainText(value) : PlainText(value);
            _texts.Add(value, known);
        }

        return known;
    }

    internal bool Matches(FilterCondition condition, object value, int row)
    {
        _row = row;
        return condition.Matches(value, _display);
    }

    /// <summary>The text of a key of the list of values: a date without its time.</summary>
    internal string DisplayKey(object key, object value, int row) => key is null ? null
        : key is DateOnly date && value is DateTime { TimeOfDay.Ticks: not 0 } or DateTimeOffset ? date.ToString("d", Culture)
        : Display(value, row);

    private TypeConverter Converter => _converter ??= _grid.Rows.SharedRow(_grid.Rows.Count - 1).Cells[Column.Index].NTValueTypeConverter;

    // The numbers of .NET, unless the application has its own converter for them: ToString is then what the cells do.
    private bool IsNumber(object value)
    {
        Type type = value.GetType();
        if (type != _numberType)
        {
            _numberType = type;
            _isNumber = !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal
                && TypeDescriptor.GetConverter(type).GetType().Assembly == typeof(TypeConverter).Assembly
                && (Converter is null || Converter.GetType().Assembly == typeof(TypeConverter).Assembly);
        }

        return _isNumber;
    }

    private string DisplayInRow(object value) => Display(value, _row);

    private string PlainText(object value)
    {
        try
        {
            // As the text cells do it, with the converter of the property or of the column's type.
            return Formatter.FormatObject(value, typeof(string), Converter, s_stringConverter,
                _style.Format, _style.FormatProvider, "", DBNull.Value) as string ?? "";
        }
        catch (Exception exception) when (!exception.IsCriticalException())
        {
            return Convert.ToString(value, Culture) ?? "";
        }
    }

    // What the application's CellFormatting or its own cell makes of the value.
    private string FormattedText(object value, int row)
    {
        DataGridViewCell cell = _grid.Rows.SharedRow(row).Cells[Column.Index];
        return cell.NTFormattedText(value, row, _style) ?? PlainText(value);
    }

    private static object Checked(DataGridViewCheckBoxColumn column, object value) => value switch
    {
        null or DBNull => null,
        bool => value,
        CheckState state => state == CheckState.Indeterminate ? null : state == CheckState.Checked,
        _ when column.TrueValue is { } yes && yes.Equals(value) => true,
        _ when column.FalseValue is { } no && no.Equals(value) => false,
        _ => null,
    };

    private FilterKind FindKind()
    {
        if (Column is DataGridViewCheckBoxColumn)
        {
            return FilterKind.Boolean;
        }

        if (Column is DataGridViewComboBoxColumn { DataSource: not null } or DataGridViewComboBoxColumn { DisplayMember.Length: > 0 } or DataGridViewAvatarColumn)
        {
            return FilterKind.Text;
        }

        if (Column.ValueType is { } type && type != typeof(object))
        {
            return FilterValues.KindOf(type);
        }

        // A column without a data source has no type: that of its values, when they agree.
        FilterKind? kind = null;
        int seen = 0;
        for (int row = 0; row < _grid.Rows.Count && seen < SampledRows; row++)
        {
            if (row != _grid.NewRowIndex && Value(row) is { } value && !FilterValues.IsBlank(value))
            {
                seen++;
                FilterKind found = FilterValues.KindOf(value.GetType());
                if (kind is not null && kind != found)
                {
                    return FilterKind.Text;
                }

                kind = found;
            }
        }

        IsGuess = kind is null;
        return kind ?? FilterKind.Text;
    }
}

/// <summary>The filters of a grid at one moment, ready to test its rows.</summary>
internal sealed class DataGridViewFilterSnapshot
{
    private sealed record ColumnTest(DataGridViewFilterReader Reader, FilterCondition Condition, HashSet<object> Values, bool Blanks);

    private readonly List<ColumnTest> _tests = [];
    private readonly DataGridViewFilterReader[] _searched = [];
    private readonly string[] _words;
    private readonly CompareInfo _compare = CultureInfo.CurrentCulture.CompareInfo;

    /// <param name="grid">The grid.</param>
    /// <param name="except">A column whose own filter is left out: its menu offers the values that the others leave.</param>
    internal DataGridViewFilterSnapshot(DataGridView grid, DataGridViewColumn except = null)
    {
        foreach (DataGridViewColumnFilter filter in grid.Filters)
        {
            if (!filter.IsEmpty && grid.NTFilteredColumn(filter.Member) is { } column && column != except
                && Test(new DataGridViewFilterReader(grid, column), filter) is { } test)
            {
                _tests.Add(test);
            }
        }

        _words = Words(grid.SearchText);
        if (_words.Length > 0)
        {
            _searched = [.. grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c.CanUserFilter && DataGridViewFilterReader.CanFilter(c))
                .OrderBy(c => c.DisplayIndex).Select(c => new DataGridViewFilterReader(grid, c))];
        }
    }

    /// <summary>Whether it hides nothing.</summary>
    internal bool IsEmpty => _tests.Count == 0 && _words.Length == 0;

    /// <summary>Whether the kind of a column was guessed without values.</summary>
    internal bool IsGuess => _tests.Any(t => t.Reader.IsGuess);

    /// <summary>The words of a search; "quoted text" is one.</summary>
    internal static string[] Words(string search)
    {
        var words = new List<string>();
        ReadOnlySpan<char> rest = (search ?? "").AsSpan().Trim();
        while (!rest.IsEmpty)
        {
            int end;
            if (rest[0] == '"' && (end = rest[1..].IndexOf('"')) >= 0)
            {
                Add(rest.Slice(1, end));
                rest = rest[(end + 2)..].TrimStart();
                continue;
            }

            end = rest.IndexOfAny(' ', '\t');
            Add(end < 0 ? rest : rest[..end]);
            rest = end < 0 ? default : rest[end..].TrimStart();
        }

        return [.. words];

        void Add(ReadOnlySpan<char> word)
        {
            if (!word.IsWhiteSpace())
            {
                words.Add(word.ToString());
            }
        }
    }

    internal bool Matches(int row)
    {
        foreach (ColumnTest test in _tests)
        {
            object value = test.Reader.Value(row);
            if (test.Condition is not null && !test.Reader.Matches(test.Condition, value, row))
            {
                return false;
            }

            if (test.Values is not null && !(FilterValues.Key(value) is { } key ? test.Values.Contains(key) : test.Blanks))
            {
                return false;
            }
        }

        if (_words.Length == 0)
        {
            return true;
        }

        Span<bool> found = _words.Length <= 64 ? stackalloc bool[_words.Length] : new bool[_words.Length];
        int left = _words.Length;
        foreach (DataGridViewFilterReader reader in _searched)
        {
            string text = reader.Display(reader.Value(row), row);
            for (int i = 0; i < _words.Length; i++)
            {
                if (!found[i] && FilterValues.Contains(text, _words[i], _compare))
                {
                    found[i] = true;
                    if (--left == 0)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static ColumnTest Test(DataGridViewFilterReader reader, DataGridViewColumnFilter filter)
    {
        FilterCondition condition = FilterCondition.Parse(filter.Condition, reader.Kind, reader.Culture);
        condition = condition is { IsValid: true } ? condition : null;
        if (filter.Values is null)
        {
            return condition is null ? null : new ColumnTest(reader, condition, null, false);
        }

        var values = new HashSet<object>(filter.Values.Select(FilterValues.Key).Where(k => k is not null));
        return new ColumnTest(reader, condition, values, filter.Values.Any(v => FilterValues.Key(v) is null));
    }
}

/// <summary>One line of the list of values in a filter menu.</summary>
internal sealed class FilterValue(object key, object value, string text)
{
    public object Key { get; } = key;

    public object Value { get; } = value;

    public string Text { get; } = text;

    public int Count { get; set; }

    public bool IsChecked { get; set; } = true;
}
