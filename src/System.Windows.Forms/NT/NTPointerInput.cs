// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The source of the pointer input (docs/TOUCH-GESTURES.md, phase 1). A backend says what device the input it delivers
///  comes from (<see cref="Report"/>: a finger that went down, a mouse that moved); the core stamps that source on the
///  <see cref="MouseEventArgs"/> made while it dispatches platform input (<see cref="Dispatch"/>), those the controls make
///  from them included (a grid's cell events). Events raised by code outside a dispatch are <see cref="PointerSource.Mouse"/>.
/// </summary>
internal static class NTPointerInput
{
    [ThreadStatic]
    private static int t_dispatching;

    /// <summary>The source of the last pointer input a backend delivered (<see cref="Control.LastPointerSource"/>).</summary>
    internal static PointerSource Last { get; private set; }

    /// <summary>The source stamped on a <see cref="MouseEventArgs"/> made now.</summary>
    internal static PointerSource Current => t_dispatching > 0 ? Last : PointerSource.Mouse;

    /// <summary>
    ///  A backend delivers input of <paramref name="source"/> from now on: a finger went down (the mouse events made from
    ///  it, delayed ones included: a tap's release, a long press, a fling, are of that source), a mouse or a pen moved.
    /// </summary>
    internal static void Report(PointerSource source) => Last = source;

    /// <summary>While the core dispatches platform input: the mouse events made meanwhile carry <see cref="Last"/>.</summary>
    internal static DispatchScope Dispatch() => new(0);

    internal readonly ref struct DispatchScope
    {
        internal DispatchScope(int unused) => t_dispatching++;

        public void Dispose() => t_dispatching--;
    }
}
