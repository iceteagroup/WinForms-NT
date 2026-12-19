// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>Application-wide settings of the animations.</summary>
public static class AnimationSettings
{
    /// <summary>
    ///  Overrides the reduce motion setting: <see langword="true"/> makes every animation jump to its end (and complete at
    ///  once), <see langword="false"/> plays them whatever the system says, <see langword="null"/> (the default) follows
    ///  the system (see <see cref="IsReducedMotion"/>).
    /// </summary>
    public static bool? ReduceMotion { get; set; }

    /// <summary>
    ///  Whether animations jump to their end now: <see cref="ReduceMotion"/> when set; else <see langword="true"/> with
    ///  the environment variable <c>WINFORMS_NT_ANIMATIONS=0</c>, the AppContext switch
    ///  <c>System.Windows.Forms.Animations.Disabled</c>, <see cref="SystemInformation.UIEffectsEnabled"/> false, or the
    ///  reduce motion setting of the system (Windows: "Animation effects" off; macOS and iOS: Reduce motion; Android:
    ///  animator duration scale 0; GNOME: animations off).
    /// </summary>
    public static bool IsReducedMotion => NTAnimationSettings.IsReducedMotion;

    /// <summary>
    ///  Whether the theme animations (menus, drop-downs, tooltips and forms opening: docs/THEMES.md) play. Defaults to
    ///  <see langword="true"/>; explicit animations (<see cref="ControlAnimationExtensions"/>, <see cref="Animator"/>) do
    ///  not depend on it.
    /// </summary>
    public static bool ThemeAnimationsEnabled { get; set; } = true;
}
