// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class OrgChart
{
    // Two fingers zoom the chart continuously around their center (the Ctrl+wheel steps are for the mouse).
    private readonly NTPinchZoom _pinchZoom = new(1);

    protected override void OnPinch(PinchEventArgs e)
    {
        base.OnPinch(e);
        if (_pinchZoom.Take(e) is float factor)
        {
            EnsureLayout();
            SetZoom(_zoom * factor, e.Center);
        }
    }
}
