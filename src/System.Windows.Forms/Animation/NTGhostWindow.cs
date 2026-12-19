// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Animation;

/// <summary>
///  The "ghost" of a window that closed with a theme close animation (<c>Form.Close</c>, <c>Menu.Close</c>,
///  <c>Dropdown.Close</c>, <c>ToolTip.Hide</c>): the real window closes synchronously (FormClosed, disposal and the
///  focus change happen as without animations), and this borderless window, showing the last frame of the real one,
///  plays the exit animation, then disposes itself.
/// </summary>
/// <remarks>
///  The ghost is a top-level platform window of the tooltip kind owned by no window: it takes no input (Win32
///  WS_EX_TRANSPARENT, macOS ignoresMouseEvents, X11 an empty input shape, skipped by the hit testing of Android and
///  iOS), is never activated and has no task bar button. It has per-pixel alpha, so scale and rotation are presented
///  like those of any transparent window (<see cref="NTTopLevelWindow.SetAnimationPresentation"/>). On Android and iOS,
///  where the windows are layers composed by the backend in one surface view, it is an overlay layer of that surface.
/// </remarks>
internal sealed class NTGhostWindow : Control
{
    private static readonly List<NTGhostWindow> s_active = [];

    private readonly Bitmap _frame;
    private readonly IReadOnlyList<Animation> _animations;

    private NTGhostWindow(Bitmap frame, Rectangle bounds, IReadOnlyList<Animation> animations, double baseOpacity)
    {
        _frame = frame;
        _animations = animations;
        BaseOpacity = baseOpacity;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.Selectable, false);
        Bounds = bounds;
        SetTopLevelInternal(true);
    }

    /// <summary>The ghosts playing now (tests, diagnostics).</summary>
    internal static IReadOnlyList<NTGhostWindow> Active => s_active;

    /// <summary>The opacity of the window that closed (a form's <see cref="Form.Opacity"/>): the animation multiplies it.</summary>
    internal double BaseOpacity { get; }

    /// <summary>The last frame of the closed window (surface pixels).</summary>
    internal Bitmap Frame => _frame;

    /// <summary>The exit animation (a handle once the ghost is shown).</summary>
    internal AnimationHandle? ExitAnimation { get; private set; }

    /// <summary>
    ///  Shows a ghost of <paramref name="window"/> (about to be hidden or destroyed) playing <paramref name="animations"/>.
    ///  Returns it, or <see langword="null"/> when there is nothing to show.
    /// </summary>
    internal static NTGhostWindow? Play(NTTopLevelWindow window, IReadOnlyList<Animation> animations, double baseOpacity)
    {
        if (window.IsDisposed || !window.Window.Visible || animations.Any(a => double.IsPositiveInfinity(a.IterationCount)))
        {
            return null;
        }

        Bitmap? frame = window.CaptureFrame();
        if (frame is null)
        {
            return null;
        }

        // Where the window is on the screen now (a show animation may still move it).
        Rectangle bounds = window.Root.Bounds;
        bounds.Offset(window.AnimationOffset);
        NTGhostWindow ghost = new(frame, bounds, animations, baseOpacity);
        s_active.Add(ghost);
        try
        {
            ghost.Visible = true;
        }
        catch
        {
            ghost.Dispose();
            throw;
        }

        if (ghost.ExitAnimation is not { IsActive: true })
        {
            ghost.Dispose();
            return null;
        }

        return ghost;
    }

    /// <summary>Disposes every ghost (tests, the end of the application).</summary>
    internal static void DisposeAll()
    {
        foreach (NTGhostWindow ghost in s_active.ToArray())
        {
            ghost.Dispose();
        }
    }

    private protected override PlatformWindowOptions NTGetWindowOptions() => new()
    {
        Kind = PlatformWindowKind.Tooltip,
        Owner = null,
        Bounds = Bounds,
        Title = string.Empty,
        Resizable = false,
        ShowInTaskbar = false,
        Transparent = true,
    };

    internal override bool NTIsTransparentSurface => true;

    internal override bool NTCanActivate => false;

    internal override string? NTThemeShowAnimationName => null;

    internal override string? NTThemeCloseAnimationName => null;

    private protected override void NTShowTopLevelWindow(NTTopLevelWindow window)
    {
        // The first frame is already animated (as BeforeShow does for the windows that open).
        window.Window.Opacity = BaseOpacity;
        ExitAnimation = this.Animate(_animations);
        ExitAnimation.Completed += (_, _) => Dispose();
        if (!ExitAnimation.IsActive)
        {
            return;
        }

        // Shown, then painted: Paint presents nothing while the window is hidden, and the ghost must be on the screen
        // before the window it replaces hides (BeforeHide returns), or one frame shows neither and the window seems to
        // close twice (Win32: a layered window shows nothing until its first UpdateLayeredWindow, so showing it first
        // shows no empty frame).
        window.InvalidateAll();
        window.Window.Show(activate: false);
        window.Paint();
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        CompositingMode compositing = g.CompositingMode;
        InterpolationMode interpolation = g.InterpolationMode;
        PixelOffsetMode pixelOffset = g.PixelOffsetMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_frame, new Rectangle(Point.Empty, Size), new Rectangle(Point.Empty, _frame.Size), GraphicsUnit.Pixel);
        g.CompositingMode = compositing;
        g.InterpolationMode = interpolation;
        g.PixelOffsetMode = pixelOffset;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            s_active.Remove(this);
            _frame.Dispose();
        }

        base.Dispose(disposing);
    }
}
