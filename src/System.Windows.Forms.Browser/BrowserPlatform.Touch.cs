// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Browser;

// Touch input (pointer events of type "touch"): the fingers go to the core's NTTouchInput, which turns them into the
// input of Windows Forms as on every touch backend (taps, pans, flings, long presses, pinches; docs/TOUCH-GESTURES.md).
// The fling after a lift runs on requestAnimationFrame (the frame event, StepFling), each frame at the curve's position
// for its time. Times are the DOM events' timeStamp and requestAnimationFrame's time (milliseconds of performance.now()).
public sealed partial class BrowserPlatform
{
    // The page's primary finger (its other fingers carry their pointer id, event 26).
    private const int PrimaryFinger = 0;

    private NTTouchInput? _touchInput;

    private NTTouchInput Touch => _touchInput ??= new NTTouchInput(() => _metrics, buttons => _buttons = buttons, keys => _modifiers = keys)
    {
        // A tap on a text editor opens the on-screen keyboard when the finger lifts (winforms-nt.js, armKeyboard).
        FingerDown = (window, point, client) => BrowserInterop.ArmKeyboard(client && ((BrowserWindow)window).TopLevel?.AcceptsTextEditingAt(point) == true),

        // A press held back (a tap, a pan or a long press): the window is activated now, as a press would.
        PressHeld = window =>
        {
            BrowserWindow browser = (BrowserWindow)window;
            if (browser.CanActivate)
            {
                Activate(browser);
            }

            SetMouseWindow(browser);
        },

        FlingStarted = BrowserInterop.RequestFrame,
    };

    /// <summary>Whether a fling is running (tests and measurements).</summary>
    public bool IsFlinging => _touchInput?.IsFlinging == true;

    /// <summary>
    ///  Statistics of the pre-painted scroll margin (measurements): strips of a scroll copied from the layer, strips
    ///  painted because the layer did not hold them, bands painted into layers.
    /// </summary>
    public static (int Composed, int Missed, int Bands) ScrollLayerStatistics
        => (NTScrollLayer.ComposedCount, NTScrollLayer.MissedCount, NTScrollLayer.BandCount);

    private void OnTouchDown(BrowserWindow window, PointF location, int clicks, double time) => Touch.Down(window, PrimaryFinger, location, time, clicks);

    private void OnTouchMove(BrowserWindow window, PointF location, double time) => Touch.Move(PrimaryFinger, location, time);

    private void OnTouchUp(BrowserWindow window, PointF location, double time, bool cancelled)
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
    private void OnOtherFinger(BrowserWindow window, int kind, int id, PointF location, double time)
    {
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

    /// <summary>A frame (requestAnimationFrame time): the step of the fling for that frame, and the next frame while it runs.</summary>
    private void StepFling(double frameTime)
    {
        if (_touchInput is not { IsFlinging: true } touch)
        {
            return;
        }

        touch.StepFling(frameTime);
        if (touch.IsFlinging)
        {
            BrowserInterop.RequestFrame();
        }
    }
}
