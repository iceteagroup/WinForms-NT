// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
///  What the AT-SPI2 bridge (<see cref="AtSpiWindow"/>) needs from the platform window it describes, implemented by the
///  SDL3 and the X11 backends (both compile the sources of src/Shared/Linux).
/// </summary>
internal interface IAtSpiWindowHost
{
    bool Visible { get; }

    string Title { get; }

    /// <summary>The bounds of the window in logical units.</summary>
    Rectangle Bounds { get; }

    /// <summary>The kind of the window (normal, owned, popup, tooltip).</summary>
    PlatformWindowKind Kind { get; }

    /// <summary>Device (screen) pixels per logical unit of the window. Read from the D-Bus reader thread.</summary>
    float Factor { get; }

    /// <summary>The screen position, in pixels, of the origin of the window's surface. Read from the D-Bus reader thread.</summary>
    Point NativeOrigin { get; }

    void Activate();

    /// <summary>Runs an action on the UI thread at the end of the current event pass.</summary>
    void Defer(Action action);
}
