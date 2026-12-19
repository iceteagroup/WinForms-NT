// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the type of scroll arrow to create on a scroll bar.
/// </summary>
public enum ScrollButton
{
    /// <summary>
    ///  A down-scroll arrow.
    /// </summary>
    Down = 1,

    /// <summary>
    ///  A left-scroll arrow.
    /// </summary>
    Left = 2,

    /// <summary>
    ///  A right-scroll arrow.
    /// </summary>
    Right = 3,

    /// <summary>
    ///  An up-scroll arrow.
    /// </summary>
    Up = 0,

    Min = 0,

    Max = 3,
}
