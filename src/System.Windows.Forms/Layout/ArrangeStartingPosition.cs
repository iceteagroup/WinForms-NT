// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the starting position that the system uses to arrange minimized
///  windows.
/// </summary>
[Flags]
public enum ArrangeStartingPosition
{
    /// <summary>
    ///  Starts at the lower-left corner of the screen, which is the default position.
    /// </summary>
    BottomLeft = 0x0,

    /// <summary>
    ///  Starts at the lower-right corner of the screen.
    /// </summary>
    BottomRight = 0x1,

    /// <summary>
    ///  Hides minimized windows by moving them off the visible area of the
    ///  screen.
    /// </summary>
    Hide = 0x8,

    /// <summary>
    ///  Starts at the upper-left corner of the screen.
    /// </summary>
    TopLeft = 0x2,

    /// <summary>
    ///  Starts at the upper-right corner of the screen.
    /// </summary>
    TopRight = 0x3,
}
