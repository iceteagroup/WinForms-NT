// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Encapsulates insertion-mark information
/// </summary>
public sealed class ListViewInsertionMark
{
    private readonly ListView _listView;

    private int _index;
    private Color _color = Color.Empty;
    private bool _appearsAfterItem;

    internal ListViewInsertionMark(ListView listView)
    {
        _listView = listView;
    }

    /// <summary>
    ///  Specifies whether the insertion mark appears
    ///  after the item - otherwise it appears
    ///  before the item (the default).
    /// </summary>
    public bool AppearsAfterItem
    {
        get
        {
            return _appearsAfterItem;
        }
        set
        {
            if (_appearsAfterItem != value)
            {
                _appearsAfterItem = value;

                if (_listView.IsHandleCreated)
                {
                    UpdateListView();
                }
            }
        }
    }

    /// <summary>
    ///  Returns bounds of the insertion-mark.
    /// </summary>
    public Rectangle Bounds => _listView.IsHandleCreated && NTIsSet ? _listView.NTGetInsertionMarkBounds(_index, _appearsAfterItem) : Rectangle.Empty;

    /// <summary>Whether the mark was set (LVM_SETINSERTMARK); the list view shows none before.</summary>
    internal bool NTIsSet { get; private set; }

    /// <summary>
    ///  The color of the insertion-mark.
    /// </summary>
    public Color Color
    {
        get
        {
            if (_color.IsEmpty)
            {
                // LVM_GETINSERTMARKCOLOR: the window text color by default.
                return SystemColors.WindowText;
            }

            return _color;
        }
        set
        {
            if (_color != value)
            {
                _color = value;
                if (_listView.IsHandleCreated)
                {
                    UpdateListView();
                }
            }
        }
    }

    /// <summary>
    ///  Item next to which the insertion-mark appears.
    /// </summary>
    public int Index
    {
        get
        {
            return _index;
        }
        set
        {
            if (_index != value)
            {
                _index = value;
                if (_listView.IsHandleCreated)
                {
                    UpdateListView();
                }
            }
        }
    }

    /// <summary>
    ///  Performs a hit-test at the specified insertion point and returns the closest item.
    /// </summary>
    public int NearestIndex(Point pt) => _listView.IsHandleCreated ? _listView.NTInsertionMarkNearestIndex(pt) : -1;

    internal void UpdateListView()
    {
        NTIsSet = true;
        _listView.NTOnInsertionMarkChanged();
    }
}
