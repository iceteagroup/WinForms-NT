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
}
