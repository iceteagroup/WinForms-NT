// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Enum to be used with the drawMenuGlyph function.
/// </summary>
public enum MenuGlyph
{
    /// <summary>
    ///  Draws a submenu arrow.
    /// </summary>
    Arrow = 0,

    /// <summary>
    ///  Draws a menu checkmark.
    /// </summary>
    Checkmark = 1,

    /// <summary>
    ///  Draws a menu bullet.
    /// </summary>
    Bullet = 2,

    Min = 0,
    Max = 2,
}
