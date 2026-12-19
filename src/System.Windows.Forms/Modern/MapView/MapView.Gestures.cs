// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class MapView
{
    // Two fingers zoom the map around their center, a level each time they are twice as far apart (or half).
    private readonly NTPinchZoom _pinchZoom = new(2);

    protected override void OnPinch(PinchEventArgs e)
    {
        base.OnPinch(e);
        if (_pinchZoom.Take(e) is float steps)
        {
            ZoomBy((int)steps, e.Center);
        }
    }
}
