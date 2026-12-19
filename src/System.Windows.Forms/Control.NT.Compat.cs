// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// Public members of Control with no native dependency that were not part of the first port.
public partial class Control
{
    private ControlVersionInfo VersionInfo
    {
        get
        {
            if (!Properties.TryGetValue(s_controlVersionInfoProperty, out ControlVersionInfo? info))
            {
                info = new(this);
                Properties.AddValue(s_controlVersionInfoProperty, info);
            }

            return info;
        }
    }

    /// <summary>Retrieves the company name of this specific component.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlCompanyNameDescr))]
    public string CompanyName => VersionInfo.CompanyName;

    /// <summary>Retrieves the product name of this specific component.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlProductNameDescr))]
    public string ProductName => VersionInfo.ProductName;

    /// <summary>Retrieves the product version of this specific component.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlProductVersionDescr))]
    public string ProductVersion => VersionInfo.ProductVersion;

    /// <summary>
    ///  Resets the mouse leave listeners. The window manager tracks enter/leave/hover itself: nothing to reset.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void ResetMouseEventArgs()
    {
    }

    /// <summary>
    ///  Creates a new bitmap scaled for the device units: when displayed on the device, the scaled image has the size
    ///  the original image would have at 96 DPI.
    /// </summary>
    public void ScaleBitmapLogicalToDevice(ref Bitmap logicalBitmap)
    {
        if (logicalBitmap is null)
        {
            return;
        }

        Size size = ScaleHelper.ScaleToDpi(logicalBitmap.Size, DeviceDpi);
        if (size == logicalBitmap.Size)
        {
            return;
        }

        Bitmap scaled = new(size.Width, size.Height);
        using (Graphics g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(logicalBitmap, new Rectangle(Point.Empty, size));
        }

        logicalBitmap.Dispose();
        logicalBitmap = scaled;
    }
}
