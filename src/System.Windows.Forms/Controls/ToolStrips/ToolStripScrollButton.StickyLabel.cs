// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

internal partial class ToolStripScrollButton
{
    /// <summary>
    ///  The scroll arrow of a dropdown menu. Upstream it was a <c>Label</c> showing an image; WinForms-NT paints
    ///  the image itself (no dependency on the Label port).
    /// </summary>
    internal class StickyLabel : Control
    {
        private readonly bool _upDirection;
        private Image? _image;

        internal StickyLabel(bool up)
        {
            _upDirection = up;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            TabStop = false;
        }

        internal ToolStripScrollButton? OwnerScrollButton { get; set; }

        internal bool UpDirection
            => _upDirection;

        public static bool FreezeLocationChange
            => false;

        public Image? Image
        {
            get => _image;
            set
            {
                _image = value;
                Invalidate();
            }
        }

        public ContentAlignment ImageAlign { get; set; } = ContentAlignment.MiddleCenter;

        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            if (((specified & BoundsSpecified.Location) != 0) && FreezeLocationChange)
            {
                return;
            }

            base.SetBoundsCore(x, y, width, height, specified);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_image is null)
            {
                return;
            }

            Rectangle bounds = new(
                (Width - _image.Width) / 2,
                (Height - _image.Height) / 2,
                _image.Width,
                _image.Height);

            if (NTStockGlyphs.TryDraw(e.Graphics, _image, bounds, ForeColor, Enabled))
            {
                return;
            }

            if (Enabled)
            {
                e.Graphics.DrawImage(_image, bounds);
            }
            else
            {
                ControlPaint.DrawImageDisabled(e.Graphics, _image, bounds.X, bounds.Y, BackColor);
            }
        }
    }
}
