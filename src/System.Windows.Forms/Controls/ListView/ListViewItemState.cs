// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Gives state information about a ListView item/sub-item. Used with owner draw.
/// </summary>
[Flags]
public enum ListViewItemStates
{
    Checked = 0x0008,
    Default = 0x0020,
    Focused = 0x0010,
    Grayed = 0x0002,
    Hot = 0x0040,
    Indeterminate = 0x0100,
    Marked = 0x0080,
    Selected = 0x0001,
    ShowKeyboardCues = 0x0200
}
