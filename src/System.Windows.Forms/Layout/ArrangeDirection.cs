// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the direction the system uses to arrange minimized windows.
/// </summary>
[Flags]
public enum ArrangeDirection
{
    /// <summary>
    ///  Arranges vertically, from top to bottom.
    /// </summary>
    Down = 0x4,

    /// <summary>
    ///  Arranges horizontally, from left to right.
    /// </summary>
    Left = 0x0,

    /// <summary>
    ///  Arranges horizontally, from right to left.
    /// </summary>
    Right = 0x0,

    /// <summary>
    ///  Arranges vertically, from bottom to top.
    /// </summary>
    Up = 0x4,
}
