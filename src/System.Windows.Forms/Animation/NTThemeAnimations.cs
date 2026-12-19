// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>
///  The animations of the built-in windows: a form, a menu, a drop-down or a tooltip about to be shown plays the
///  <see cref="Animator"/> ShowAnimation of the control, else the animation the theme defines for its kind
///  (<c>"animations"</c> of the theme JSON: <c>Form.Show</c>, <c>Menu.Open</c>, <c>Dropdown.Open</c>,
///  <c>ToolTip.Show</c>; docs/THEMES.md); one that closes leaves a ghost playing the close animation of the theme
///  (<c>Form.Close</c>, <c>Menu.Close</c>, <c>Dropdown.Close</c>, <c>ToolTip.Hide</c>).
/// </summary>
internal static class NTThemeAnimations
{
    internal const string FormShow = "Form.Show";
    internal const string MenuOpen = "Menu.Open";
    internal const string DropdownOpen = "Dropdown.Open";
    internal const string ToolTipShow = "ToolTip.Show";
    internal const string FormClose = "Form.Close";
    internal const string MenuClose = "Menu.Close";
    internal const string DropdownClose = "Dropdown.Close";
    internal const string ToolTipHide = "ToolTip.Hide";

    /// <summary>The names of the theme animations.</summary>
    internal static readonly string[] Names = [FormShow, MenuOpen, DropdownOpen, ToolTipShow, FormClose, MenuClose, DropdownClose, ToolTipHide];

    /// <summary>Called before the platform window of a top-level control is shown: starts its show animation, if any.</summary>
    internal static void BeforeShow(Control control)
    {
        AnimationHandle? handle = null;
        try
        {
            handle = Animator.NTAnimateTopLevelShow(control);
            if (handle is null && AnimationSettings.ThemeAnimationsEnabled && !NTAnimationSettings.IsReducedMotion
                && control.NTThemeShowAnimationName is { } name && GetAnimation(name, control) is { } animations)
            {
                handle = control.Animate(Orient(control, animations));
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            // An animation never prevents a window from showing.
            Debug.Fail(ex.ToString());
        }

        SetSystemTransitions(control, handle);
    }

    /// <summary>
    ///  The system animations of the window of <paramref name="control"/> about to be shown: off while its own show
    ///  animation <paramref name="handle"/> plays (Win32: DWM played its open animation at the same time), on again
    ///  when it ends, so that minimize and restore keep theirs; on when it shows without an animation of its own.
    /// </summary>
    private static void SetSystemTransitions(Control control, AnimationHandle? handle)
    {
        if (control.NTOwnWindow is not { IsDisposed: false } window)
        {
            return;
        }

        if (handle is not { IsActive: true })
        {
            window.Window.SystemTransitionsEnabled = true;
            return;
        }

        window.Window.SystemTransitionsEnabled = false;
        handle.Completed += (_, _) =>
        {
            if (!window.IsDisposed && control.NTOwnWindow == window)
            {
                window.Window.SystemTransitionsEnabled = true;
            }
        };
    }

    /// <summary>
    ///  Called before the platform window of a top-level control is hidden or destroyed (Hide, Close, a menu that
    ///  closes): with a close animation in the theme, a ghost window with the last frame plays it
    ///  (<see cref="NTGhostWindow"/>), while the real window closes at once.
    /// </summary>
    internal static void BeforeHide(Control control)
    {
        try
        {
            if (!AnimationSettings.ThemeAnimationsEnabled
                || control.NTOwnWindow is not { IsDisposed: false } window || !window.Window.Visible
                || control.NTThemeCloseAnimationName is not { } name
                || control is Form { WindowState: FormWindowState.Minimized }
                || (Animator.InUse && Animator.NTHasHideAnimation(control))
                || NTAnimationSettings.IsReducedMotion
                || GetAnimation(name, control) is not { } animations)
            {
                return;
            }

            double opacity = control switch
            {
                Form form => form.Opacity,
                ToolStripDropDown dropDown => dropDown.Opacity,
                _ => 1,
            };
            if (NTGhostWindow.Play(window, Orient(control, animations), opacity) is not null)
            {
                // The ghost plays the close animation: the system must not animate the window it replaces (Win32: DWM
                // faded the real window out behind the shrinking ghost, and the window seemed to come back before
                // going away). Shown again, the window gets them back (BeforeShow).
                window.Window.SystemTransitionsEnabled = false;
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            // An animation never prevents a window from closing.
            Debug.Fail(ex.ToString());
        }
    }

    /// <summary>Where a popup opened, relative to what it opened from.</summary>
    [Flags]
    internal enum OpenDirection
    {
        /// <summary>Below and to the right: the direction the theme animations are written for.</summary>
        Default = 0,

        /// <summary>Above its anchor (a menu at the bottom of the screen, a combo box list without room below).</summary>
        Up = 1,

        /// <summary>To the left of its anchor (a submenu without room on the right, or opened leftwards).</summary>
        Left = 2,
    }

    /// <summary>The direction <paramref name="control"/> (a popup) opened in, from its bounds and its anchor.</summary>
    internal static OpenDirection DirectionOf(Control control)
        => control.NTPopupAnchor is { } anchor ? DirectionOf(control.Bounds, anchor) : OpenDirection.Default;

    /// <summary>
    ///  The direction a popup at <paramref name="bounds"/> opened in from <paramref name="anchor"/> (screen coordinates;
    ///  an empty rectangle is a point): up when its middle is above the anchor, left when its middle is left of it
    ///  (submenus overlap their parent by a few pixels; a menu pushed up by the bottom of the screen opened upwards).
    /// </summary>
    internal static OpenDirection DirectionOf(Rectangle bounds, Rectangle anchor)
    {
        OpenDirection direction = OpenDirection.Default;
        if (bounds.Height > 0 && bounds.Top + (bounds.Height / 2.0) < anchor.Top)
        {
            direction |= OpenDirection.Up;
        }

        if (bounds.Width > 0 && bounds.Left + (bounds.Width / 2.0) < anchor.Left)
        {
            direction |= OpenDirection.Left;
        }

        return direction;
    }

    /// <summary>
    ///  The theme animations of a popup oriented to the direction it opened in: mirrored vertically when it opened
    ///  upwards (a slide down becomes a slide up), horizontally when it opened leftwards.
    /// </summary>
    internal static IReadOnlyList<Animation> Orient(Control control, IReadOnlyList<Animation> animations)
    {
        OpenDirection direction = DirectionOf(control);
        if (direction == OpenDirection.Default)
        {
            return animations;
        }

        return [.. animations.Select(a => Mirror(a, horizontal: direction.HasFlag(OpenDirection.Left), vertical: direction.HasFlag(OpenDirection.Up)))];
    }

    /// <summary>
    ///  <paramref name="animation"/> with its keyframes mirrored: the translations of the mirrored axes negated, the
    ///  rotation reversed (once per mirrored axis), the origin and the clip reflected.
    /// </summary>
    internal static Animation Mirror(Animation animation, bool horizontal, bool vertical)
    {
        if (!horizontal && !vertical)
        {
            return animation;
        }

        float sx = horizontal ? -1 : 1, sy = vertical ? -1 : 1;
        bool reverse = horizontal != vertical;
        return animation with
        {
            Keyframes = [.. animation.Keyframes.Select(k => k with
            {
                Translate = k.Translate is { } t ? new PointF(t.X * sx, t.Y * sy) : null,
                TranslateRelative = k.TranslateRelative is { } r ? new PointF(r.X * sx, r.Y * sy) : null,
                Rotate = k.Rotate is { } rotate && reverse ? -rotate : k.Rotate,
                Origin = k.Origin is { } o ? new PointF(horizontal ? 1 - o.X : o.X, vertical ? 1 - o.Y : o.Y) : null,
                Clip = k.Clip is { } c
                    ? new RectangleF(horizontal ? 1 - c.Right : c.X, vertical ? 1 - c.Bottom : c.Y, c.Width, c.Height)
                    : null,
            })],
        };
    }

    /// <summary>The animation of the current theme named <paramref name="name"/>, or <see langword="null"/> (none, or invalid).</summary>
    internal static IReadOnlyList<Animation>? GetAnimation(string name, Control? control = null)
    {
        // The theme of the window (a menu of a part with its own theme plays that theme's animation).
        string? css = (NTTheme.ThemeOf(control) ?? NTTheme.Current).GetAnimation(name);
        if (string.IsNullOrWhiteSpace(css) || css.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Animation.TryParseList(css, out IReadOnlyList<Animation>? animations) ? animations : null;
    }
}
