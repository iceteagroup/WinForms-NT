// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The input state of simulated input (the MCP agent, docs/MCP.md): input delivered through
///  <see cref="Platform.IPlatformWindowSink"/> instead of by the operating system. The native backends report the
///  operating system's modifier keys, buttons and pointer position; while simulated input holds keys or buttons (and
///  for a moment after it moved the pointer), <see cref="Control.ModifierKeys"/>, <see cref="Control.MouseButtons"/>,
///  <see cref="Control.MousePosition"/> and <see cref="Cursor.Position"/> report the simulated state instead.
/// </summary>
internal static class NTSyntheticInput
{
    // How long a simulated pointer position wins over the platform's after the last simulated mouse event.
    private const long PositionHoldTicks = 2 * TimeSpan.TicksPerSecond;

    private static Point s_position;
    private static long s_positionUntil;

    /// <summary>The modifier keys held by simulated input.</summary>
    internal static Keys Modifiers { get; set; }

    /// <summary>The mouse buttons held by simulated input.</summary>
    internal static MouseButtons Buttons { get; set; }

    /// <summary>Records the simulated pointer position (screen coordinates).</summary>
    internal static void MoveTo(Point screen)
    {
        s_position = screen;
        s_positionUntil = DateTime.UtcNow.Ticks + PositionHoldTicks;
    }

    /// <summary>The simulated pointer position, while it holds.</summary>
    internal static Point? Position => Buttons != MouseButtons.None || DateTime.UtcNow.Ticks < s_positionUntil ? s_position : null;

    /// <summary>Whether simulated input is being delivered right now (the sink cannot tell it from the platform's).</summary>
    internal static bool Delivering { get; set; }

    /// <summary>
    ///  Pointer input that is not simulated arrived (the user moved the mouse, a test's own input): the simulated position
    ///  stops holding at once, so the application sees the real pointer.
    /// </summary>
    internal static void OnPlatformPointer()
    {
        if (!Delivering)
        {
            s_positionUntil = 0;
        }
    }

    /// <summary>Forgets the simulated state (the agent's connection ended, tests).</summary>
    internal static void Reset()
    {
        Modifiers = Keys.None;
        Buttons = MouseButtons.None;
        s_positionUntil = 0;
    }
}
