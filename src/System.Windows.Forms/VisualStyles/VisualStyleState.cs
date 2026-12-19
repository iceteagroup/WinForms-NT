// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms.VisualStyles;

/// <summary>
///  Determines whether visual styles are enabled.
/// </summary>
[Flags]
public enum VisualStyleState
{
    /// <summary>
    ///  Visual styles are not enabled.
    /// </summary>
    NoneEnabled = 0,

    /// <summary>
    ///  Visual styles enabled only for client area.
    /// </summary>
    ClientAreaEnabled = 0x2,

    /// <summary>
    ///  Visual styles enabled only for non-client area.
    /// </summary>
    NonClientAreaEnabled = 0x1,

    /// <summary>
    ///  Visual styles enabled only for client and non-client areas.
    /// </summary>
    ClientAndNonClientAreasEnabled = 0x3
}
