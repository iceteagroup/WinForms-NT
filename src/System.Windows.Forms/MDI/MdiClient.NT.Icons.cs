// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Minimized MDI children (the Windows mode), as DefMDIChildProc and ArrangeIconicWindows place them: a minimized child
// is a caption bar of SystemInformation.MinimizedWindowSize.Width (160) pixels (NTFormChrome.GetMinimizedMdiChildSize:
// icon, truncated title, restore, maximize and close buttons) in a slot of a grid that starts at the bottom left of
// the client area (the top left when the MDI form's MdiChildrenMinimizedAnchorBottom is false), fills rows left to
// right and wraps upward. A minimized child takes the first free slot after the others; the user can drag it by its
// caption elsewhere, where it stays (Form.NTMinimizedMoved) until LayoutMdi(MdiLayout.ArrangeIcons) puts every
// minimized child back in the grid. The others are packed again (in their order) when a child is minimized or
// restored and when the client area is resized.
public sealed partial class MdiClient
{
    private bool _ntArrangingIcons;

    /// <summary>
    ///  Places the minimized children in the slots of the grid: all of them (<see cref="MdiLayout.ArrangeIcons"/>), or
    ///  those the user did not move, around the ones the user moved.
    /// </summary>
    internal void NTArrangeMinimized(bool all)
    {
        if (_ntTabs || _ntArrangingIcons)
        {
            return;
        }

        List<Form> icons = [.. _children.Where(c => c.Visible && !c.IsDisposed && c.WindowState == FormWindowState.Minimized)];
        if (icons.Count == 0)
        {
            return;
        }

        _ntArrangingIcons = true;
        try
        {
            Size area = ClientSize;
            bool bottom = (ParentInternal as Form)?.MdiChildrenMinimizedAnchorBottom ?? true;
            List<Rectangle> taken = [];
            foreach (Form icon in icons)
            {
                if (all)
                {
                    icon.NTMinimizedMoved = false;
                }
                else if (icon.NTMinimizedMoved)
                {
                    taken.Add(icon.Bounds);
                }
            }

            // In the order of their slots (the child minimized last after the others): packing keeps their order.
            int order = 0;
            foreach (Form icon in icons.Where(i => !i.NTMinimizedMoved).OrderBy(i => i.NTMinimizedSlot).ToArray())
            {
                Size size = NTFormChrome.GetMinimizedMdiChildSize(icon);
                Rectangle slot = FindSlot(size, area, bottom, taken);
                taken.Add(slot);
                icon.NTMinimizedSlot = order++;
                if (icon.Bounds != slot)
                {
                    icon.SetBounds(slot.X, slot.Y, slot.Width, slot.Height);
                }
            }
        }
        finally
        {
            _ntArrangingIcons = false;
        }
    }

    /// <summary>The first slot of the grid (left to right, then the next row up or down) that no taken rectangle overlaps.</summary>
    internal static Rectangle FindSlot(Size size, Size area, bool bottom, List<Rectangle> taken)
    {
        int columns = Math.Max(1, area.Width / Math.Max(1, size.Width));
        for (int index = 0; index < 4096; index++)
        {
            int row = index / columns, column = index % columns;
            Rectangle slot = new(column * size.Width, bottom ? area.Height - (row + 1) * size.Height : row * size.Height, size.Width, size.Height);
            if (!taken.Any(t => t.IntersectsWith(slot)))
            {
                return slot;
            }
        }

        return new Rectangle(0, bottom ? area.Height - size.Height : 0, size.Width, size.Height);
    }
}
