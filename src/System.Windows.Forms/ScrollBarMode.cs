// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  WinForms-NT extension: how the scroll bars of scrollable controls are presented (see
///  <see cref="Application.ScrollBarMode"/>). Not part of the Windows Forms API.
/// </summary>
public enum ScrollBarMode
{
    /// <summary>The platform's preference: overlay on mobile platforms (Android, iOS), classic elsewhere.</summary>
    Auto,

    /// <summary>Desktop scroll bars: arrows, track and thumb in the non-client area; they take layout space.</summary>
    Classic,

    /// <summary>
    ///  Mobile scroll indicators: they take no layout space; a thin rounded thumb is drawn over the content while it
    ///  scrolls and fades out shortly after. They cannot be clicked or dragged (input goes to the content).
    /// </summary>
    Overlay,
}
