// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the display bounds of a ListItem.
/// </summary>
public enum ItemBoundsPortion
{
    /// <summary>
    ///  Both the icon and label portions. In Report View, this includes subitems.
    /// </summary>
    Entire = 0,

    /// <summary>
    ///  Only the icon portion.
    /// </summary>
    Icon = 1,

    /// <summary>
    ///  Only the label portion.
    /// </summary>
    Label = 2,

    /// <summary>
    ///  Both the icon and label portions. In Report view, this <see cref="Entire"/>.
    /// </summary>
    ItemOnly = 3,
}
