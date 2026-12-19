// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Remote;

// Touch input (pointer events of type "touch"): the fingers go to the core's NTTouchInput, which turns them into the
// input of Windows Forms as on every touch backend (taps, pans, long presses, pinches; docs/TOUCH-GESTURES.md). The
// page runs the fling after a lift and sends its steps (event 24), applied to the content the finger panned, so the
// page's prediction and the server's frames follow one curve (not two clocks that drift apart). Times are the DOM
// events' timeStamp (milliseconds of performance.now()).
public sealed partial class RemotePlatform
{
    // The page's primary finger (its other fingers carry their pointer id, event 26).
    private const int PrimaryFinger = 0;

    private NTTouchInput? _touchInput;

    private NTTouchInput Touch => _touchInput ??= new NTTouchInput(() => _metrics, buttons => _buttons = buttons, keys => _modifiers = keys)
    {
        ExternalFling = true,

        // A tap on a text editor opens the on-screen keyboard when the finger lifts (winforms-nt.js, armKeyboard).
        FingerDown = (window, point, client) => RemoteInterop.ArmKeyboard(client && ((RemoteWindow)window).TopLevel?.AcceptsTextEditingAt(point) == true),

        // A press held back (a tap, a pan or a long press): the window is activated now, as a press would.
        PressHeld = window =>
        {
            RemoteWindow remote = (RemoteWindow)window;
            if (remote.CanActivate)
            {
                Activate(remote);
            }

            SetMouseWindow(remote);
        },
    };

    /// <summary>Whether a fling is running (tests and measurements).</summary>
    public bool IsFlinging => _touchInput?.IsFlinging == true;

    /// <summary>
    ///  Statistics of the pre-painted scroll margin (measurements): strips of a scroll copied from the layer, strips
    ///  painted because the layer did not hold them, bands painted into layers.
    /// </summary>
    public static (int Composed, int Missed, int Bands) ScrollLayerStatistics
        => (NTScrollLayer.ComposedCount, NTScrollLayer.MissedCount, NTScrollLayer.BandCount);

    private void OnTouchDown(RemoteWindow window, PointF location, int clicks, double time) => Touch.Down(window, PrimaryFinger, location, time, clicks);

    private void OnTouchMove(RemoteWindow window, PointF location, double time) => Touch.Move(PrimaryFinger, location, time);

    private void OnTouchUp(RemoteWindow window, PointF location, double time, bool cancelled)
    {
        if (cancelled)
        {
            Touch.Cancel();
        }
        else
        {
            Touch.Up(PrimaryFinger, time);
        }
    }

    /// <summary>Another finger than the page's primary one (event 26): a pinch.</summary>
    private void OnOtherFinger(RemoteWindow window, int kind, int id, PointF location, double time)
    {
        // Ids of their own, apart from the primary finger's.
        int finger = id + 1;
        switch (kind)
        {
            case 0:
                Touch.Down(window, finger, location, time);
                break;
            case 1:
                Touch.Move(finger, location, time);
                break;
            default:
                Touch.Up(finger, time);
                break;
        }
    }

    private void StopFling() => _touchInput?.StopFling();

    /// <summary>A step of the page's fling: (dx, dy) CSS pixels of the finger's direction.</summary>
    private void OnFlingStep(int id, float dx, float dy)
    {
        if (_touchInput?.FlingWindow is RemoteWindow window && window.Id == id && _windows.ContainsKey(id))
        {
            _touchInput.FlingStep(dx, dy);
        }
    }
}
