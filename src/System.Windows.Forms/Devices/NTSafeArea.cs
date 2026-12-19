// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The safe area of an edge-to-edge mobile screen: the part not covered by the status bar, the navigation bar, a
///  display cutout or the on-screen keyboard. Full-screen forms are laid out in it (<see cref="Screen.WorkingArea"/>).
/// </summary>
internal static class NTSafeArea
{
    /// <summary>
    ///  The working area of a screen of <paramref name="screen"/> logical units whose edges are covered by
    ///  <paramref name="insets"/> (system bars and cutouts) and whose bottom is covered by a keyboard of
    ///  <paramref name="keyboardHeight"/> units (the keyboard covers the navigation bar, it does not add to it).
    ///  Never smaller than 1x1.
    /// </summary>
    internal static Rectangle WorkingArea(Size screen, Padding insets, int keyboardHeight)
    {
        int left = Math.Clamp(insets.Left, 0, screen.Width);
        int top = Math.Clamp(insets.Top, 0, screen.Height);
        int right = Math.Clamp(insets.Right, 0, screen.Width - left);
        int bottom = Math.Clamp(Math.Max(insets.Bottom, keyboardHeight), 0, screen.Height - top);
        return new Rectangle(left, top, Math.Max(1, screen.Width - left - right), Math.Max(1, screen.Height - top - bottom));
    }
}
