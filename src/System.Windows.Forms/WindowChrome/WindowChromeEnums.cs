// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The edges of a window whose frame stays outside the client area with a <see cref="WindowChrome"/>
///  (WPF's <c>System.Windows.Shell.NonClientFrameEdges</c>, same values).
/// </summary>
[Flags]
public enum NonClientFrameEdges
{
    /// <summary>The client area covers the whole visible window.</summary>
    None = 0,

    /// <summary>The left border of the theme stays.</summary>
    Left = 1,

    /// <summary>The top border of the theme stays (not the caption: <see cref="WindowChrome"/> replaces it).</summary>
    Top = 2,

    /// <summary>The right border of the theme stays.</summary>
    Right = 4,

    /// <summary>The bottom border of the theme stays.</summary>
    Bottom = 8,
}

/// <summary>
///  The edge or corner a control resizes its window from (<see cref="WindowChrome.SetResizeGripDirection"/>;
///  WPF's <c>System.Windows.Shell.ResizeGripDirection</c>, same values).
/// </summary>
public enum ResizeGripDirection
{
    None,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
}

/// <summary>
///  What a control stands for in the chrome of its window (<see cref="WindowChrome.SetHitTest"/>, a WinForms-NT
///  extension): the caption (drag, double click, system menu) or a caption button. On Windows the buttons answer
///  HTMINBUTTON, HTMAXBUTTON (the snap layouts of Windows 11) and HTCLOSE; the control still gets the mouse.
/// </summary>
public enum WindowChromeHitTest
{
    /// <summary>The rules of <see cref="WindowChrome"/> (caption band, resize border, client).</summary>
    Default,

    /// <summary>Always client: the control gets the mouse, also in the caption band (as IsHitTestVisibleInChrome).</summary>
    Client,

    /// <summary>The caption: dragging moves the window, a double click maximizes or restores it.</summary>
    Caption,

    /// <summary>A minimize button (HTMINBUTTON).</summary>
    Minimize,

    /// <summary>A maximize/restore button (HTMAXBUTTON: Windows 11 shows its snap layouts over it).</summary>
    Maximize,

    /// <summary>A close button (HTCLOSE).</summary>
    Close,
}
