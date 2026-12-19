// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// State kept for the managed list view (ListView.NT*.cs): index hint, cached label width.
public partial class ListViewItem
{
    // The width of the item text in the list view font (-1: not measured).
    internal int _ntTextWidth = -1;
    internal Font? _ntTextWidthFont;

    /// <summary>The last known display index (a hint for <see cref="ListView.GetDisplayIndex"/>).</summary>
    internal int _lastIndexHint => _lastIndex;

    internal void NTSetIndexHint(int index) => _lastIndex = index;

    /// <summary>The state image index stored in the item (LVIS_STATEIMAGEMASK of the native item).</summary>
    internal int NTStateImageIndex
    {
        get => SavedStateImageIndex;
        set => SavedStateImageIndex = value;
    }
}

/// <summary>The LVIS_* item state flags of the native list view, used by the ported upstream code.</summary>
[Flags]
internal enum LIST_VIEW_ITEM_STATE_FLAGS : uint
{
    LVIS_FOCUSED = 0x0001,
    LVIS_SELECTED = 0x0002,
    LVIS_CUT = 0x0004,
    LVIS_DROPHILITED = 0x0008,
    LVIS_ACTIVATING = 0x0020,
    LVIS_OVERLAYMASK = 0x0F00,
    LVIS_STATEIMAGEMASK = 0xF000,
}
