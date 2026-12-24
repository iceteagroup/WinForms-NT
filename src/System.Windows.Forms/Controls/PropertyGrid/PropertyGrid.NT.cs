// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

public partial class PropertyGrid
{
    // Parts of the grid, for tests and tools.
    internal PropertyGridInternal.PropertyGridView NTGridView => _gridView;

    internal ToolStrip NTToolStrip => _toolStrip;

    internal Control NTHelpPane => _helpPane;

    internal Control NTCommandsPane => _commandsPane;

    /// <summary>
    ///  ScaleHelper.CopyAndScaleToSize: a copy of <paramref name="bitmap"/> with the given size (the same bitmap when it
    ///  already has it).
    /// </summary>
    private static Bitmap NTCopyAndScaleToSize(Bitmap bitmap, Size size)
    {
        if (bitmap.Size == size)
        {
            return bitmap;
        }

        Bitmap scaled = new(size.Width, size.Height);
        using Graphics g = Graphics.FromImage(scaled);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(bitmap, new Rectangle(Point.Empty, size));
        NTStockGlyphs.OnCopied(bitmap, scaled);
        return scaled;
    }
}
