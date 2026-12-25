using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace System.Windows.Forms.Markup;

// BindCommand for the items of tool strips, menus and status strips. An item is not a control and has no data context
// of its own: it uses the one of its ToolStrip (of the strip at the top of its menus, for the item of a submenu).

/// <summary>Command bindings of the <see cref="ToolStripItem"/> classes.</summary>
public static class ToolStripItemMarkupExtensions
{
    private static readonly ConditionalWeakTable<ToolStripItem, CommandBinding> s_bindings = new();

    /// <summary>
    ///  Binds <see cref="ToolStripItem.Command"/> to <paramref name="path"/> (an <see cref="ICommand"/>) in the data
    ///  context of the item's strip, or in <paramref name="source"/>, and sets its parameter.
    /// </summary>
    public static T BindCommand<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this T item, string path, object? parameter = null, object? source = null) where T : ToolStripItem
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(path);
        if (parameter is not null)
            item.CommandParameter = parameter;

        if (s_bindings.TryGetValue(item, out CommandBinding? old))
        {
            old.Remove();
            s_bindings.Remove(item);
        }

        CommandBinding binding = new(item, path, source);
        s_bindings.Add(item, binding);
        binding.Update();
        return item;
    }

    /// <summary>
    ///  Binds <see cref="ToolStripItem.Command"/> to the command the lambda reads: <c>.BindCommand((CustomerViewModel vm) => vm.Save)</c>.
    /// </summary>
    public static T BindCommand<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(this T item, Func<TSource, ICommand?> command, object? parameter = null, object? source = null,
        [CallerArgumentExpression(nameof(command))] string commandExpression = "") where T : ToolStripItem
    {
        ArgumentNullException.ThrowIfNull(command);
        return item.BindCommand(BindingPath.FromLambda(commandExpression, nameof(command)), parameter, source);
    }

    private sealed class CommandBinding(ToolStripItem item, string path, object? source)
    {
        // What the data context depends on: the item, the strip it is in, the item that opens that one...
        private readonly List<ToolStripItem> _items = [];
        private readonly List<ToolStrip> _strips = [];
        private Binding? _applied;

        public void Update()
        {
            object? context = source ?? FindDataContext();
            if (_applied is not null)
            {
                if (ReferenceEquals(_applied.DataSource, context))
                    return;

                item.DataBindings.Remove(_applied);
                _applied = null;
                item.Command = null;
            }

            if (context is null || item.IsDisposed)
                return;

            _applied = new Binding(nameof(ToolStripItem.Command), context, path, formattingEnabled: true, DataSourceUpdateMode.Never);
            item.DataBindings.Add(_applied);
        }

        public void Remove()
        {
            Unsubscribe();
            if (_applied is not null)
                item.DataBindings.Remove(_applied);

            _applied = null;
        }

        private object? FindDataContext()
        {
            Unsubscribe();
            ToolStrip? strip = null;
            for (ToolStripItem? current = item; current is not null; current = (strip as ToolStripDropDown)?.OwnerItem)
            {
                _items.Add(current);
                current.OwnerChanged += Changed;
                strip = current.Owner;
                if (strip is null)
                    return null;

                _strips.Add(strip);
                strip.DataContextChanged += Changed;
                strip.BindingContextChanged += Changed;
            }

            return strip?.DataContext;
        }

        private void Unsubscribe()
        {
            foreach (ToolStripItem subscribed in _items)
                subscribed.OwnerChanged -= Changed;

            foreach (ToolStrip strip in _strips)
            {
                strip.DataContextChanged -= Changed;
                strip.BindingContextChanged -= Changed;
            }

            _items.Clear();
            _strips.Clear();
        }

        private void Changed(object? sender, EventArgs e) => Update();
    }
}
