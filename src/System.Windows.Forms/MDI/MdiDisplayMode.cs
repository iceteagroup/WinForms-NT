// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies how a multiple-document interface (MDI) container shows its MDI child forms
///  (<see cref="Form.MdiDisplayMode"/>). WinForms-NT extension.
/// </summary>
public enum MdiDisplayMode
{
    /// <summary>
    ///  The MDI children are overlapping windows inside the MDI client area, with their own caption and borders (the
    ///  Windows Forms behavior).
    /// </summary>
    Windows = 0,

    /// <summary>
    ///  The MDI children are tabs: a tab strip at the top (or bottom) of the MDI client area shows one tab per visible
    ///  child, and the active child fills the rest of the area without caption or borders.
    /// </summary>
    Tabs = 1,
}
