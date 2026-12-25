// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Platform;
using System.Windows.Input;

namespace System.Windows.Forms;

// The commands of the button, link and actions columns. A column has one command (Command) or each row has its own
// (CommandMember); the parameter is the row's object unless CommandParameterMember names another value. The commands
// of the rows are asked (CanExecute) when a row is painted, hit or clicked, never for the whole list, and the column
// listens to the commands it has asked, to paint itself again when one of them changes.

/// <summary>The command properties of a column, or of an action of a <see cref="DataGridViewActionsColumn"/>.</summary>
internal sealed class DataGridViewCommandSettings
{
    public ICommand? Command { get; set; }

    public string CommandMember { get; set; } = "";

    public string CommandParameterMember { get; set; } = "";

    public string EnabledMember { get; set; } = "";

    public string VisibleMember { get; set; } = "";

    /// <summary>Whether the row decides if the user can run the command.</summary>
    public bool IsSet => Command is not null || CommandMember.Length > 0 || EnabledMember.Length > 0;

    public DataGridViewCommandSettings Clone() => (DataGridViewCommandSettings)MemberwiseClone();

    /// <summary>The command of a row: its own (<see cref="CommandMember"/>) or the column's.</summary>
    public ICommand? GetCommand(DataGridView grid, object? item)
        => CommandMember.Length > 0 ? DataGridViewColumnCommands.GetMember(grid, item, CommandMember) as ICommand : Command;

    /// <summary>The parameter of the command: a value of the row, or the row's object.</summary>
    public object? GetParameter(DataGridView grid, object? item)
        => CommandParameterMember.Length > 0 ? DataGridViewColumnCommands.GetMember(grid, item, CommandParameterMember) : item;
}

/// <summary>Resolves the commands of the rows of a column, and repaints the column when one of them changes.</summary>
internal sealed class DataGridViewColumnCommands
{
    // Commands of rows that have scrolled away are released when more than this many are listened to.
    private const int MinimumCapacity = 128;

    private readonly DataGridViewColumn _column;
    private readonly HashSet<ICommand> _commands = new(ReferenceEqualityComparer.Instance);

    // One delegate for all the subscriptions, kept here: some commands hold their handlers weakly.
    private readonly EventHandler _canExecuteChanged;
    private int _capacity = MinimumCapacity;
    private int _refreshPosted;

    public DataGridViewColumnCommands(DataGridViewColumn column)
    {
        _column = column;
        _canExecuteChanged = OnCanExecuteChanged;
    }

    /// <summary>The command properties of the column itself (the button and link columns).</summary>
    public DataGridViewCommandSettings Settings { get; } = new();

    /// <summary>How many commands the column listens to.</summary>
    internal int ListenedCount => _commands.Count;

    /// <summary>
    ///  The object of a row: the data-bound item, or the <see cref="DataGridViewRow"/> of a grid without a data
    ///  source. <see langword="null"/> for the new row and the headers.
    /// </summary>
    public static object? GetItem(DataGridView grid, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= grid.Rows.Count || rowIndex == grid.NewRowIndex)
        {
            return null;
        }

        if (grid.DataConnection?.CurrencyManager is { } manager)
        {
            return rowIndex < manager.Count ? manager[rowIndex] : null;
        }

        return grid.Rows[rowIndex];
    }

    /// <summary>A value of the row: a property path of its object, or the value of the column with that name.</summary>
    public static object? GetMember(DataGridView grid, object? item, string path)
    {
        if (item is DataGridViewRow row)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Name == path && column.Index < row.Cells.Count)
                {
                    return NullIfDBNull(row.Cells[column.Index].Value);
                }
            }

            return null;
        }

        object? value = item;
        foreach (string part in path.Split('.'))
        {
            if (value is null || value == DBNull.Value)
            {
                return null;
            }

            value = value is IDictionary dictionary
                ? dictionary[part]
                : TypeDescriptor.GetProperties(value).Find(part, ignoreCase: true)?.GetValue(value);
        }

        return NullIfDBNull(value);
    }

    private static object? NullIfDBNull(object? value) => value == DBNull.Value ? null : value;

    /// <summary>Whether a value of the row is anything but false (false, 0 or "false").</summary>
    private static bool IsTrue(DataGridView grid, object? item, string path)
    {
        if (path.Length == 0)
        {
            return true;
        }

        switch (GetMember(grid, item, path))
        {
            case bool value:
                return value;
            case string text:
                return !bool.TryParse(text, out bool parsed) || parsed;
            case IConvertible number when number.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal:
                return number.ToBoolean(CultureInfo.InvariantCulture);
            default:
                return true;
        }
    }

    /// <summary>Whether the row shows the action (<see cref="CardAction.VisibleMember"/>).</summary>
    public bool IsVisible(DataGridViewCommandSettings? settings, int rowIndex)
        => settings is null || settings.VisibleMember.Length == 0 || _column.DataGridView is not { } grid
            || IsTrue(grid, GetItem(grid, rowIndex), settings.VisibleMember);

    /// <summary>Whether the user can run the command of the row.</summary>
    public bool IsEnabled(DataGridViewCommandSettings? settings, int rowIndex)
    {
        if (settings is not { IsSet: true } || _column.DataGridView is not { } grid)
        {
            return true;
        }

        return GetItem(grid, rowIndex) is { } item && IsEnabled(grid, settings, item);
    }

    private bool IsEnabled(DataGridView grid, DataGridViewCommandSettings settings, object item)
    {
        if (!IsTrue(grid, item, settings.EnabledMember))
        {
            return false;
        }

        if (settings.GetCommand(grid, item) is not { } command)
        {
            return true;
        }

        Listen(command);
        return command.CanExecute(settings.GetParameter(grid, item));
    }

    /// <summary>
    ///  Prepares the command of a clicked row. The click event comes first and its handlers can move or remove the
    ///  row, so the row's object is kept; the command and its parameter are read when the command runs.
    /// </summary>
    /// <returns>Runs the command if it can still be executed; <see langword="null"/> without a command.</returns>
    public Action? Prepare(DataGridViewCommandSettings? settings, int rowIndex)
    {
        if (settings is not { IsSet: true } || _column.DataGridView is not { } grid || GetItem(grid, rowIndex) is not { } item)
        {
            return null;
        }

        return () =>
        {
            if (settings.GetCommand(grid, item) is { } command && IsTrue(grid, item, settings.EnabledMember))
            {
                object? parameter = settings.GetParameter(grid, item);
                if (command.CanExecute(parameter))
                {
                    command.Execute(parameter);
                }
            }
        };
    }

    /// <summary>A command property changed: the commands are asked again.</summary>
    public void OnSettingsChanged()
    {
        Release();
        Refresh();
    }

    /// <summary>Stops listening to the commands (the column left its grid or was disposed).</summary>
    public void Release()
    {
        foreach (ICommand command in _commands)
        {
            command.CanExecuteChanged -= _canExecuteChanged;
        }

        _commands.Clear();
        _capacity = MinimumCapacity;
    }

    private void Listen(ICommand command)
    {
        if (_commands.Contains(command))
        {
            return;
        }

        if (_commands.Count >= _capacity)
        {
            // Each row can have its own command: start again with those of the rows on screen, which ask for theirs
            // when they are painted.
            int displayed = _column.DataGridView?.DisplayedRowCount(includePartialRow: true) ?? 0;
            Release();
            _capacity = Math.Max(MinimumCapacity, displayed * 8);
            Refresh();
        }

        _commands.Add(command);
        command.CanExecuteChanged += _canExecuteChanged;
    }

    private void OnCanExecuteChanged(object? sender, EventArgs e)
    {
        if (NTDispatcher.IsUIThread)
        {
            Refresh();
        }
        else if (Interlocked.Exchange(ref _refreshPosted, 1) == 0)
        {
            NTDispatcher.Post(() =>
            {
                Volatile.Write(ref _refreshPosted, 0);
                Refresh();
            });
        }
    }

    private void Refresh()
    {
        if (_column.DataGridView is { } grid && _column.Index >= 0)
        {
            grid.InvalidateColumn(_column.Index);
        }
    }
}

public partial class DataGridViewColumn
{
    /// <summary>The commands of the column; <see langword="null"/> until a command property is set.</summary>
    internal DataGridViewColumnCommands? NTCommands { get; private protected set; }

    /// <summary>The command properties of the button and link columns, for a setter.</summary>
    private protected DataGridViewCommandSettings NTCommandSettings => (NTCommands ??= new DataGridViewColumnCommands(this)).Settings;

    /// <inheritdoc/>
    protected override void OnDataGridViewChanged()
    {
        NTCommands?.Release();
        base.OnDataGridViewChanged();
    }

    /// <summary>The clones of a column have the same commands.</summary>
    private protected void NTCopyCommandsTo(DataGridViewColumn column)
    {
        if (NTCommands?.Settings is { } source)
        {
            DataGridViewCommandSettings target = column.NTCommandSettings;
            target.Command = source.Command;
            target.CommandMember = source.CommandMember;
            target.CommandParameterMember = source.CommandParameterMember;
            target.EnabledMember = source.EnabledMember;
        }
    }
}

public partial class DataGridViewCell
{
    /// <summary>
    ///  Whether the command of the cell's button or link can run (always without one): a disabled cell has the
    ///  disabled look and no content click.
    /// </summary>
    internal bool NTIsCommandEnabled(int rowIndex)
        => this is not (DataGridViewButtonCell or DataGridViewLinkCell)
            || OwningColumn?.NTCommands is not { } commands
            || rowIndex < 0
            || commands.IsEnabled(commands.Settings, rowIndex);

    /// <summary>The text of a disabled button or link: gray, or the selection's color faded into its background.</summary>
    private protected static Color NTDisabledTextColor(DataGridViewCellStyle cellStyle, bool selected)
        => !selected || SystemInformation.HighContrast
            ? SystemColors.GrayText
            : VisualPaint.Mix(cellStyle.SelectionForeColor, cellStyle.SelectionBackColor, 0.55);
}

public partial class DataGridView
{
    /// <summary>The click on the content of a cell: the event, then the command of the button or link.</summary>
    private void NTContentClick(DataGridViewCellEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.ColumnIndex >= Columns.Count || e.RowIndex < 0 || e.RowIndex >= Rows.Count
            || Columns[e.ColumnIndex].NTCommands is not { } commands
            || Rows.SharedRow(e.RowIndex).Cells[e.ColumnIndex] is not (DataGridViewButtonCell or DataGridViewLinkCell))
        {
            OnCellContentClick(e);
            return;
        }

        if (!commands.IsEnabled(commands.Settings, e.RowIndex))
        {
            return;
        }

        Action? execute = commands.Prepare(commands.Settings, e.RowIndex);
        OnCellContentClick(e);
        execute?.Invoke();
    }

    /// <summary>A value of the row changed: its commands may have another state.</summary>
    private void NTInvalidateCommands(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
        {
            return;
        }

        foreach (DataGridViewColumn column in Columns)
        {
            if (column.NTCommands is not null && column.Visible)
            {
                InvalidateCell(column.Index, rowIndex);
            }
        }
    }
}
