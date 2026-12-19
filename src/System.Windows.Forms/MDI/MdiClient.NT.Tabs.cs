// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT extension: tabbed MDI (Form.MdiDisplayMode). In the Tabs mode the MDI client hosts a tab strip
// (MdiTabStrip, a child window that is not in Controls) and lays every visible MDI child over the rest of its client
// area; the children under the active one are neither painted nor hit-tested (Form.NTIsObscured).
public sealed partial class MdiClient
{
    private readonly List<Form> _ntTabOrder = [];
    private bool _ntTabs;
    private MdiTabStrip? _ntTabStrip;
    private bool _ntInTabLayout;
    private int _ntRemovedTabPosition = -1;

    /// <summary>Whether the MDI children are shown as tabs.</summary>
    internal bool NTTabs => _ntTabs;

    /// <summary>The tab strip in the Tabs mode.</summary>
    internal MdiTabStrip? NTTabStrip => _ntTabStrip;

    /// <summary>All the MDI children in the order of their tabs (reordered by dragging), visible or not.</summary>
    internal IReadOnlyList<Form> NTTabOrder => _ntTabOrder;

    /// <summary>
    ///  The visible MDI children in display order: the order of the tabs in the Tabs mode, the order of creation in
    ///  the Windows mode (Ctrl+Tab, the window list).
    /// </summary>
    internal Form[] NTDisplayOrder => [.. (_ntTabs ? _ntTabOrder : _children).Where(c => c.Visible && !c.IsDisposed)];

    /// <summary>The area the active tab fills (client coordinates).</summary>
    internal Rectangle NTTabContentBounds
    {
        get
        {
            Size client = ClientSize;
            int strip = _ntTabStrip?.NTStripHeight ?? 0;
            int height = Math.Max(0, client.Height - strip);
            return _ntTabStrip?.NTBottom == true ? new Rectangle(0, 0, client.Width, height) : new Rectangle(0, Math.Min(strip, client.Height), client.Width, height);
        }
    }

    /// <summary>Switches to the display mode of the MDI container (<see cref="Form.MdiDisplayMode"/>) and its tab options.</summary>
    internal void NTSyncDisplayMode()
    {
        Form? container = ParentInternal as Form;
        bool tabs = container is not null && !IsDisposed && container.MdiDisplayMode == MdiDisplayMode.Tabs;
        if (tabs == _ntTabs)
        {
            if (tabs)
            {
                _ntTabStrip!.NTInvalidateLayout();
                NTLayoutTabs();
            }

            return;
        }

        Form[] children = [.. _children];
        if (tabs)
        {
            foreach (Form child in children)
            {
                child.NTEnterMdiTab();
            }

            _ntTabs = true;
            _ntTabStrip = new MdiTabStrip(this);
            NTAddChildWindow(_ntTabStrip);
            foreach (Form child in children)
            {
                child.NTUpdateNonClient();
            }

            NTLayoutTabs();
        }
        else
        {
            _ntTabs = false;
            if (_ntTabStrip is { } strip)
            {
                _ntTabStrip = null;
                NTRemoveChildWindow(strip);
                strip.Dispose();
            }

            foreach (Form child in children)
            {
                child.NTLeaveMdiTab();
            }

            // The active child comes to the front, as it was shown.
            container?.ActiveMdiChildInternal?.BringToFront();
        }

        container?.NTUpdateMdiControlStrip();
        Invalidate(invalidateChildren: true);
        container?.NTRaiseMdiDisplayModeChanged();
    }

    /// <summary>The text or the icon of a child changed.</summary>
    internal void NTOnTabChanged() => _ntTabStrip?.NTInvalidateLayout();

    /// <summary>A child was added, removed, shown or hidden.</summary>
    internal void NTOnTabsChanged()
    {
        if (_ntTabs)
        {
            _ntTabStrip?.NTInvalidateLayout();
            NTLayoutTabs();
        }
    }

    /// <summary>Another child became the active one: it is painted above the others and its tab is shown.</summary>
    internal void NTOnActiveChildChanged()
    {
        if (_ntTabs)
        {
            _ntTabStrip?.NTInvalidateLayout();
            Invalidate(invalidateChildren: true);
        }
    }

    /// <summary>
    ///  The tab activated when <paramref name="child"/> is closed or hidden: the next visible tab, or the previous one
    ///  when it was the last (as document tabs do). <see langword="null"/> when there is none.
    /// </summary>
    internal Form? NTNeighborTab(Form child)
    {
        int position = _ntTabOrder.IndexOf(child);
        bool removed = position < 0;
        if (removed)
        {
            // Already removed from the order (closed): its old position.
            position = _ntRemovedTabPosition;
        }

        if (position < 0)
        {
            return null;
        }

        for (int i = removed ? position : position + 1; i < _ntTabOrder.Count; i++)
        {
            if (_ntTabOrder[i] is { Visible: true, IsDisposed: false } next && next != child)
            {
                return next;
            }
        }

        for (int i = Math.Min(position, _ntTabOrder.Count) - 1; i >= 0; i--)
        {
            if (_ntTabOrder[i] is { Visible: true, IsDisposed: false } previous && previous != child)
            {
                return previous;
            }
        }

        return null;
    }

    /// <summary>Moves the tab of <paramref name="child"/> to <paramref name="index"/> among the visible tabs.</summary>
    internal void NTMoveTab(Form child, int index)
    {
        Form[] visible = NTDisplayOrder;
        int from = Array.IndexOf(visible, child);
        if (from < 0 || index < 0 || index >= visible.Length || from == index)
        {
            return;
        }

        // The tab takes the place of the visible tab at index (hidden children keep their places in between).
        Form target = visible[index];
        _ntTabOrder.Remove(child);
        int targetPosition = _ntTabOrder.IndexOf(target);
        _ntTabOrder.Insert(index > from ? targetPosition + 1 : targetPosition, child);
        _ntTabStrip?.NTInvalidateLayout();
        (ParentInternal as Form)?.UpdateMdiWindowListStrip();
    }

    /// <summary>Places the tab strip and lays every visible child over the content area.</summary>
    internal void NTLayoutTabs()
    {
        if (!_ntTabs || _ntInTabLayout || _ntTabStrip is not { } strip)
        {
            return;
        }

        _ntInTabLayout = true;
        try
        {
            Size client = ClientSize;
            int height = Math.Min(strip.NTStripHeight, client.Height);
            strip.Bounds = strip.NTBottom
                ? new Rectangle(0, client.Height - height, client.Width, height)
                : new Rectangle(0, 0, client.Width, height);
            Rectangle content = NTTabContentBounds;
            foreach (Form child in _children)
            {
                if (child.Visible && !child.IsDisposed)
                {
                    child.NTSetMdiTabBounds(content);
                }
            }
        }
        finally
        {
            _ntInTabLayout = false;
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        NTLayoutTabs();
        NTLayoutMaximizedChildren();

        // The minimized children follow the bottom of the client area (MdiClient.NT.Icons.cs).
        if (!_ntTabs && levent.AffectedControl == this)
        {
            NTArrangeMinimized(all: false);
        }
    }

    /// <summary>
    ///  The Windows mode: a maximized child follows the size of the client, with its frame outside it
    ///  (<see cref="Form.NTMaximizedMdiChildBounds"/>).
    /// </summary>
    private void NTLayoutMaximizedChildren()
    {
        if (_ntTabs)
        {
            return;
        }

        foreach (Form child in _children)
        {
            if (child.Visible && !child.IsDisposed && child.WindowState == FormWindowState.Maximized)
            {
                Rectangle bounds = child.NTMaximizedMdiChildBounds(ClientSize);
                if (child.Bounds != bounds)
                {
                    child.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                }
            }
        }
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        NTSyncDisplayMode();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _ntTabStrip?.NTInvalidateLayout();
        NTLayoutTabs();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _ntTabStrip?.NTInvalidateLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _ntTabStrip is { } strip)
        {
            _ntTabStrip = null;
            _ntTabs = false;
            NTRemoveChildWindow(strip);
            strip.Dispose();
        }

        base.Dispose(disposing);
    }
}
