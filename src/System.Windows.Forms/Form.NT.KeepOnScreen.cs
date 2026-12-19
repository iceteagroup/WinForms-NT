// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Windows kept on the screen where the platform asks for it (IPlatform.KeepsWindowsOnScreen: the browser backend, where
// the screen is a page that can be as small as a phone; docs/WASM.md, "Dialogs and other windows"): dialogs, message
// boxes, owned and other forms open centered on the working area, never larger than it, with their caption on screen,
// and are fitted again when the screen changes its size.
public partial class Form
{
    // Shown at least once since it was created (the first show centers, later ones only keep it inside).
    private bool _ntShownOnScreen;

    // The location the form was centered at: a form still there is centered again when the screen changes.
    private Point? _ntCenteredLocation;

    // Bounds being applied from the platform window (a drag of the caption or a border): not constrained here.
    private bool _ntApplyingPlatformBounds;

    // The size the application (or the user, resizing) asked for: a form shrunk to a small screen grows back to it when
    // the screen grows (a phone rotated to landscape).
    private Size? _ntDesiredSize;

    // Fitted at least once (the first fit also notices a form that centered itself).
    private bool _ntShownBefore;

    // The form is being fitted (its desired size is kept).
    private bool _ntFittingToScreen;

    /// <summary>Whether this form is a window that the platform keeps on the screen (<see cref="Platform.IPlatform.KeepsWindowsOnScreen"/>).</summary>
    private bool NTKeepsOnScreen
        => GetTopLevel() && !IsMdiChild && !NTIsSurface && NTPlatform.IsInitialized && NTPlatform.Current.KeepsWindowsOnScreen;

    /// <summary>The working area the form is kept in: the primary screen's (a page has one screen).</summary>
    private static Rectangle NTScreenArea => Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.WorkingArea;

    /// <summary>
    ///  The form is about to be shown (after Load): the first time, centered on the working area unless the
    ///  application placed it itself (<see cref="FormStartPosition.Manual"/>: then only moved inside), and made no
    ///  larger than the working area (as far as <see cref="MinimumSize"/> allows); later shows keep it inside.
    /// </summary>
    private void NTPlaceOnScreen()
    {
        if (!NTKeepsOnScreen || !IsHandleCreated)
        {
            // Without a window yet, the start position is applied when it is created, and the form placed after Load.
            return;
        }

        bool first = !_ntShownOnScreen;
        _ntShownOnScreen = true;
        if (WindowState != FormWindowState.Normal)
        {
            return;
        }

        if (first)
        {
            _ntDesiredSize = Size;
        }

        NTFitToScreen(center: first && (FormStartPosition)_formState[s_formStateStartPos] != FormStartPosition.Manual);
    }

    /// <summary>Fits the form in the working area (at the size it was asked to have, as far as it fits), centered or moved inside.</summary>
    private void NTFitToScreen(bool center)
    {
        Rectangle area = NTScreenArea;
        if (area.IsEmpty)
        {
            return;
        }

        bool first = !_ntShownBefore;
        _ntShownBefore = true;
        Rectangle bounds = NTConstrainToScreen(new Rectangle(Location, _ntDesiredSize ?? Size), area, center);
        if (bounds != Bounds)
        {
            _ntFittingToScreen = true;
            try
            {
                SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
            }
            finally
            {
                _ntFittingToScreen = false;
            }
        }

        // Centered by us, or by the form itself (a message box centers itself on its owner, the page): kept centered
        // when the screen changes.
        _ntCenteredLocation = center || (first && NTIsCentered(area)) ? Location : null;
    }

    private bool NTIsCentered(Rectangle area)
    {
        Rectangle b = Bounds;
        return Math.Abs(b.X + b.Width / 2 - (area.X + area.Width / 2)) <= 2 && Math.Abs(b.Y + b.Height / 2 - (area.Y + area.Height / 2)) <= 2;
    }

    /// <summary>
    ///  <paramref name="bounds"/> no larger than <paramref name="area"/> (the minimum size wins over the area) and
    ///  inside it, centered when <paramref name="center"/>; a form larger than the area keeps its top-left corner
    ///  (the caption and the system menu) on screen.
    /// </summary>
    private Rectangle NTConstrainToScreen(Rectangle bounds, Rectangle area, bool center)
    {
        Size min = MinimumSize;
        int width = Math.Max(Math.Min(bounds.Width, area.Width), min.Width);
        int height = Math.Max(Math.Min(bounds.Height, area.Height), min.Height);
        int x = center ? area.X + (area.Width - width) / 2 : bounds.X;
        int y = center ? area.Y + (area.Height - height) / 2 : bounds.Y;
        x = Math.Max(area.X, Math.Min(x, area.Right - width));
        y = Math.Max(area.Y, Math.Min(y, area.Bottom - height));
        return new Rectangle(x, y, width, height);
    }

    /// <summary>Bounds set by code on a shown form kept on the screen: constrained to the working area.</summary>
    private void NTConstrainBoundsToScreen(ref int x, ref int y, ref int width, ref int height, ref BoundsSpecified specified)
    {
        if (_ntApplyingPlatformBounds || !_ntShownOnScreen || !Visible || WindowState != FormWindowState.Normal || !NTKeepsOnScreen)
        {
            return;
        }

        Rectangle area = NTScreenArea;
        if (area.IsEmpty)
        {
            return;
        }

        if ((specified & BoundsSpecified.Size) != 0 && !_ntFittingToScreen)
        {
            _ntDesiredSize = new Size(width, height);
        }

        Rectangle constrained = NTConstrainToScreen(new Rectangle(x, y, width, height), area, center: false);
        if (constrained != new Rectangle(x, y, width, height))
        {
            (x, y, width, height) = (constrained.X, constrained.Y, constrained.Width, constrained.Height);
            specified |= BoundsSpecified.All;
        }
    }

    /// <summary>
    ///  The screen changed its size (the page was resized, a phone rotated): the forms kept on the screen are fitted
    ///  again, those still where they were centered are centered again. Called by the platforms that keep windows on
    ///  the screen (<see cref="Platform.IPlatform.KeepsWindowsOnScreen"/>).
    /// </summary>
    internal static void NTFitWindowsToScreen()
    {
        if (!NTPlatform.IsInitialized || !NTPlatform.Current.KeepsWindowsOnScreen)
        {
            return;
        }

        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
        {
            if (form.IsDisposed || !form._ntShownOnScreen || !form.Visible || form.WindowState != FormWindowState.Normal || !form.NTKeepsOnScreen)
            {
                continue;
            }

            form.NTOnScreenResized();
        }
    }

    /// <summary>
    ///  The screen this form is kept on changed its size: fitted again, centered again when it is still where it was
    ///  centered. Dialogs that lay themselves out for the screen (message boxes, task dialogs: a card over the screen
    ///  on a phone) lay themselves out again.
    /// </summary>
    internal virtual void NTOnScreenResized() => NTFitToScreen(center: _ntCenteredLocation == Location);

    /// <summary>A dialog laid itself out again for the screen (its new size is the one to keep): centered in it.</summary>
    internal void NTCenterOnScreen()
    {
        if (_ntShownOnScreen && Visible && WindowState == FormWindowState.Normal && NTKeepsOnScreen)
        {
            _ntDesiredSize = Size;
            NTFitToScreen(center: true);
        }
    }

    /// <summary>The user resized the window (its border): the size to keep when the screen changes.</summary>
    private void NTOnPlatformResized(Size size)
    {
        if (_ntShownOnScreen && WindowState == FormWindowState.Normal && size != Size)
        {
            _ntDesiredSize = size;
        }
    }
}
