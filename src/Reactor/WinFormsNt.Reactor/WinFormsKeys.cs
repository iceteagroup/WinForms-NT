// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.ComponentModel;
using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>Property keys for WinForms NT, used by the generated code.</summary>
/// <remarks>
/// WinForms has no property system of its own; its component model is the equivalent: a property is set through its
/// typed setter (skipped when the control already has the value), and a property a render no longer sets is reset the
/// way the designer resets it: the control's Reset method (<c>ResetBackColor</c>, which also puts back the inheritance
/// of an ambient property from the parent), else its <see cref="DefaultValueAttribute"/>, else its
/// <see cref="PropertyDescriptor.ResetValue(object)"/>. The generator writes the first two as code; the third is looked up
/// at run time.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class WinFormsKeys
{
    /// <summary>A CLR property.</summary>
    public static PropertyKey Clr<TNative, TValue>(string name, Func<TNative, TValue>? get, Action<TNative, TValue> set, Action<TNative>? reset)
        where TNative : class
        => PropertyKeys.Clr(name, get, set, reset);
}
