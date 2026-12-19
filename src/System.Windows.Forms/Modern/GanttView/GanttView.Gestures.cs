// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class GanttView
{
    // Two fingers change the time scale (Months, Weeks, Days) around their center, a scale each 1.6 times apart.
    private readonly NTPinchZoom _pinchZoom = new(1.6f);

    protected override void OnPinch(PinchEventArgs e)
    {
        base.OnPinch(e);
        if (_pinchZoom.Take(e) is float steps)
        {
            EnsureRows();
            Zoom((int)steps, e.Center.X);
        }
    }
}
