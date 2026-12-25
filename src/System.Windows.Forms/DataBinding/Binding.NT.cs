// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// A Binding used as the description of a binding rather than as the live one: the DataRepeater reads the bindings of
// the controls of its item template and applies them to every item, each on its own row.
public partial class Binding
{
    /// <summary>Raises <see cref="Format"/> for a value that is shown by another control than <see cref="Control"/>.</summary>
    internal void NTRaiseFormat(ConvertEventArgs e) => _onFormat?.Invoke(this, e);

    /// <summary>Raises <see cref="Parse"/> for a value that was entered in another control than <see cref="Control"/>.</summary>
    internal void NTRaiseParse(ConvertEventArgs e) => _onParse?.Invoke(this, e);

    // The item that was the current one when the value of the control changed.
    private object? _modifiedItem;

    private void SetModified()
    {
        _state.ChangeFlags(BindingStates.Modified, true);
        _modifiedItem = _bindingManagerBase is CurrencyManager { Count: > 0, Position: >= 0 } manager && manager.Position < manager.Count
            ? manager.Current
            : null;
    }

    /// <summary>
    ///  Whether a change of the list leaves the value of the control alone: the user changed it, and the item that it is
    ///  for is still the current one.
    /// </summary>
    private bool KeepsUnsavedValue
        => _bindingManagerBase is CurrencyManager { KeepsUnsavedValues: true } manager
            && IsBinding
            && _state.HasFlag(BindingStates.Modified)
            && DataSourceUpdateMode != DataSourceUpdateMode.Never
            && _modifiedItem is not null
            && manager.Position >= 0
            && manager.Position < manager.Count
            && ReferenceEquals(manager.Current, _modifiedItem);
}
