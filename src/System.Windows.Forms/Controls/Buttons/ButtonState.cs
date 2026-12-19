// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the appearance of a button.
/// </summary>
[Flags]
public enum ButtonState
{
    /// <summary>
    ///  The button has a checked or latched appearance. Use this appearance to
    ///  show that a toggle button has been pressed.
    /// </summary>
    Checked = 0x400,

    /// <summary>
    ///  The button has a flat, two-dimensional appearance.
    /// </summary>
    Flat = 0x4000,

    /// <summary>
    ///  The button is inactive (grayed).
    /// </summary>
    Inactive = 0x100,

    /// <summary>
    ///  The button has its normal appearance (three-dimensional and not pressed).
    /// </summary>
    Normal = 0,

    /// <summary>
    ///  The button is currently pressed.
    /// </summary>
    Pushed = 0x200,

    /// <summary>
    ///  All viable flags in the bit mask are used.
    /// </summary>
    All = Flat | Checked | Pushed | Inactive,
}
