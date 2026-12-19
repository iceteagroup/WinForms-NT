// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Turns wheel deltas into a scroll distance for controls that scroll a fixed number of pixels per notch (120 units).
///  Deltas smaller than a notch (touchpads, touch panning: one unit per pixel, and the browser on a high density
///  screen: a notch is 100 CSS pixels divided by the device pixel ratio) accumulate until they make a pixel, instead of
///  being rounded to nothing by <c>delta / 120</c>. The rest is dropped when the direction changes.
/// </summary>
internal struct WheelPixels
{
    private int _rest;

    /// <summary>
    ///  The pixels to scroll for <paramref name="delta"/> (positive towards the top, as <see cref="MouseEventArgs.Delta"/>)
    ///  at <paramref name="pixelsPerNotch"/> pixels per notch.
    /// </summary>
    internal int Take(int delta, int pixelsPerNotch)
    {
        if (Math.Sign(delta) != Math.Sign(_rest))
        {
            _rest = 0;
        }

        int units = (delta * pixelsPerNotch) + _rest;
        int pixels = units / 120;
        _rest = units - (pixels * 120);
        return pixels;
    }
}
