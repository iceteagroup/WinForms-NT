// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Input;

namespace System.Windows.Forms;

/// <summary>
///  Listens to the objects a control shows (commands, items with errors) and reports their changes on the UI thread:
///  they can raise their events on a worker thread. The owner calls <see cref="Release"/> when it no longer shows them:
///  they often live longer than the control.
/// </summary>
internal abstract class ItemListener<T>(Action changed) where T : class
{
    private readonly HashSet<T> _items = new(ReferenceEqualityComparer.Instance);
    private int _reportPosted;

    public int Count => _items.Count;

    public bool Contains(T item) => _items.Contains(item);

    public void Listen(T item)
    {
        if (_items.Add(item))
        {
            Attach(item);
        }
    }

    public void Release()
    {
        foreach (T item in _items)
        {
            Detach(item);
        }

        _items.Clear();
    }

    protected abstract void Attach(T item);

    protected abstract void Detach(T item);

    protected void OnChanged()
    {
        if (NTDispatcher.IsUIThread)
        {
            changed();
        }
        else if (Interlocked.Exchange(ref _reportPosted, 1) == 0)
        {
            NTDispatcher.Post(() =>
            {
                Volatile.Write(ref _reportPosted, 0);
                if (_items.Count > 0)
                {
                    changed();
                }
            });
        }
    }
}

/// <summary>Listens to <see cref="ICommand.CanExecuteChanged"/>.</summary>
internal sealed class CommandListener : ItemListener<ICommand>
{
    // One delegate for all the subscriptions, kept here: some commands hold their handlers weakly.
    private readonly EventHandler _canExecuteChanged;

    public CommandListener(Action changed) : base(changed) => _canExecuteChanged = (_, _) => OnChanged();

    protected override void Attach(ICommand item) => item.CanExecuteChanged += _canExecuteChanged;

    protected override void Detach(ICommand item) => item.CanExecuteChanged -= _canExecuteChanged;

    /// <summary>Runs a command if it can be executed.</summary>
    public static void Execute(ICommand? command, object? parameter)
    {
        if (command is not null && command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }
}

/// <summary>Listens to <see cref="INotifyDataErrorInfo.ErrorsChanged"/>.</summary>
internal sealed class DataErrorListener(Action changed) : ItemListener<INotifyDataErrorInfo>(changed)
{
    protected override void Attach(INotifyDataErrorInfo item) => item.ErrorsChanged += OnErrorsChanged;

    protected override void Detach(INotifyDataErrorInfo item) => item.ErrorsChanged -= OnErrorsChanged;

    private void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs e) => OnChanged();
}

/// <summary>The errors of an item: <see cref="IDataErrorInfo"/> or <see cref="INotifyDataErrorInfo"/>.</summary>
internal static class DataErrors
{
    /// <summary>Whether the item reports errors.</summary>
    public static bool IsSupported([NotNullWhen(true)] object? item) => item is IDataErrorInfo or INotifyDataErrorInfo;

    /// <summary>
    ///  The error of a property, or of the item itself without a property name; empty without an error. Several errors
    ///  are on separate lines.
    /// </summary>
    public static string Get(object? item, string? property)
    {
        if (item is IDataErrorInfo info
            && (string.IsNullOrEmpty(property) ? info.Error : info[property]) is { Length: > 0 } error)
        {
            return error;
        }

        if (item is not INotifyDataErrorInfo { HasErrors: true } notify || notify.GetErrors(property ?? "") is not { } errors)
        {
            return string.Empty;
        }

        // A string is an enumerable of characters.
        return errors as string
            ?? string.Join(Environment.NewLine, errors.Cast<object?>().Select(e => e?.ToString()).Where(e => !string.IsNullOrEmpty(e)).Distinct());
    }
}
