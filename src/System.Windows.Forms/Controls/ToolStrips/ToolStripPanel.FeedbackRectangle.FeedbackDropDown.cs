// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

public partial class ToolStripPanel
{
    private partial class FeedbackRectangle
    {
        private class FeedbackDropDown : ToolStripDropDown
        {
            private const int MaxPaintsToService = 20;
            private int _numPaintsServiced; // member variable to protect against reentrancy

            public FeedbackDropDown(Rectangle bounds) : base()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint, false);
                SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
                SetStyle(ControlStyles.CacheText, true);
                AutoClose = false;
                AutoSize = false;
                DropShadowEnabled = false;
                Bounds = bounds;

                // Set a clipping region with the center excluded.
                Region region = new(bounds);
                bounds.Inflate(-1, -1);
                region.Exclude(bounds);
                Region = region;
            }

            // ForceSynchronousPaint - peeks through the message queue, looking for WM_PAINTs
            // calls UpdateWindow on the hwnd to force the paint to happen now.
            //
            // When we're changing the location of the feedback dropdown, we need to
            // force WM_PAINTS to happen, as things that don't respond to WM_ERASEBKGND
            // have bits of the dropdown region drawn all over them.
            private void ForceSynchronousPaint()
            {
                if (IsDisposed || _numPaintsServiced != 0)
                {
                    return;
                }

                // NT: paint now (upstream pumped the WM_PAINT messages of the windows underneath).
                try
                {
                    _numPaintsServiced++;
                    Update();
                }
                finally
                {
                    _numPaintsServiced = 0;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // Respond to everything in WM_ERASEBKGND.
                Renderer.DrawToolStripBackground(new ToolStripRenderEventArgs(e.Graphics, this));
                Renderer.DrawToolStripBorder(new ToolStripRenderEventArgs(e.Graphics, this));
            }

            protected override void OnOpening(CancelEventArgs e)
            {
                base.OnOpening(e);
                e.Cancel = false;
            }

            public void MoveTo(Point newLocation)
            {
                Location = newLocation;

                // If we don't force a paint here, we'll only send WM_ERASEBKGNDs right away
                // and leave rectangles all over controls that don't respond to that window message.
                ForceSynchronousPaint();
            }

            // Upstream: WM_NCHITTEST answered HTTRANSPARENT (the mouse goes to the windows underneath).
            internal override Platform.PlatformHitTest NTHitTestWindow(Point location) => Platform.PlatformHitTest.Transparent;
        }
    }
}
