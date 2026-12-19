// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>What made a pointer event: a mouse (or touchpad), a finger, or a pen (docs/TOUCH-GESTURES.md).</summary>
public enum PointerSource
{
    /// <summary>A mouse or a touchpad, and the events raised by code.</summary>
    Mouse,

    /// <summary>A finger on a touch screen.</summary>
    Touch,

    /// <summary>A pen or stylus.</summary>
    Pen,
}
