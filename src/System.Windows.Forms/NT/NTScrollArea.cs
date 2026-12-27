// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  How a control that scrolls its own content (a list, a tree, a grid) scrolls, in logical units of its client area
///  (<see cref="Control.NTScrollArea"/>): what the remote client needs to scroll it before the server answers
///  (docs/REMOTE.md, "Local scrolling"). It says what the control's own wheel and touch code does.
/// </summary>
/// <param name="Bounds">What scrolls (without scroll bars; with the headers that move with the content).</param>
/// <param name="Position">How far it is scrolled: pixels, or rows vertically with <paramref name="Line"/>.</param>
/// <param name="Max">The largest position.</param>
/// <param name="Line">The height of a row for a control that scrolls by rows vertically; 0: by pixels.</param>
internal sealed record NTScrollArea(Rectangle Bounds, Point Position, Point Max, int Line)
{
    /// <summary>The largest number of rows on each side for which <see cref="Before"/> and <see cref="After"/> say the distances.</summary>
    internal const int KnownRows = 64;

    /// <summary>What a wheel notch scrolls vertically: rows with <see cref="Line"/>, else pixels.</summary>
    public int Wheel { get; init; }

    /// <summary>The pixels a sideways wheel notch scrolls.</summary>
    public int WheelX { get; init; }

    /// <summary>Whether the part of a row a wheel event is worth is kept for the next one (else an event scrolls one row at least).</summary>
    public bool KeepsWheelRest { get; init; }

    /// <summary>The distances from the first row shown to the rows before it, the nearest first, when the heights differ.</summary>
    public int[] Before { get; init; } = [];

    /// <summary>The distances from the first row shown to the rows after it, when the heights differ.</summary>
    public int[] After { get; init; } = [];

    /// <summary>The parts that move, and the axes they move on, when not all of it moves on both.</summary>
    public (Rectangle Bounds, bool Horizontal, bool Vertical)[] Parts { get; init; } = [];

    /// <summary>How the keys scroll it, when it has the keyboard.</summary>
    public NTScrollKeys? Keys { get; init; }

    /// <summary>Whether the vertical wheel scrolls it sideways (<see cref="WheelX"/> a notch).</summary>
    public bool TurnsWheel { get; init; }

    /// <summary>What stays the same for this area of a control with several (<see cref="Control.NTScrollAreas"/>); null: the control.</summary>
    public object? Key { get; init; }

    /// <summary>The area's scroll bars, in client coordinates; null: the control's (<see cref="Control.NTDragBars"/>).</summary>
    public NTScrollBar[]? Bars { get; init; }

    /// <summary>What is drawn over the content and stays where it is.</summary>
    public Rectangle[] Fixed { get; init; } = [];

    /// <summary>Where the movement does something else than scroll the area.</summary>
    public Rectangle[] Opaque { get; init; } = [];

    /// <summary>
    ///  The distances to the rows around the first one: <paramref name="height"/> gives the height of the row that many
    ///  rows after the first one shown (negative: before it), or null past the ends. Empty lists when the heights are all
    ///  <paramref name="line"/>.
    /// </summary>
    internal static (int[] Before, int[] After) Distances(int line, Func<int, int?> height)
    {
        List<int> before = [];
        List<int> after = [];
        bool differ = false;
        for (int n = 1, distance = 0; n <= KnownRows && height(-n) is { } h; n++)
        {
            differ |= h != line;
            before.Add(distance += h);
        }

        for (int n = 0, distance = 0; n < KnownRows && height(n) is { } h; n++)
        {
            differ |= h != line;
            after.Add(distance += h);
        }

        return differ ? ([.. before], [.. after]) : ([], []);
    }
}

/// <summary>
///  How the arrow and page keys scroll a list, a tree or a grid with the keyboard (docs/REMOTE.md, "Local scrolling"):
///  the arrow presses that move only the selection before it scrolls (backwards and forwards), what a press then scrolls
///  and what a page key scrolls (in the units of the position), and which of Home and End go to its ends.
/// </summary>
internal readonly record struct NTScrollKeys(int Back, int Forward, int Line, int Page, NTScrollEnds Ends)
{
    /// <summary>
    ///  The keys of a list with row <paramref name="current"/> selected, rows <paramref name="first"/> to
    ///  <paramref name="first"/> + <paramref name="visible"/> - 1 entirely in view; a row is <paramref name="row"/> units.
    ///  Null without a selection in view.
    /// </summary>
    internal static NTScrollKeys? Of(int current, int first, int visible, int row, NTScrollEnds ends)
        => current < first || current >= first + visible ? null
            : new(current - first, first + visible - 1 - current, row, Math.Max(1, visible - 1) * row, ends);
}

/// <summary>Which of Home and End scroll to the ends.</summary>
internal enum NTScrollEnds
{
    None,
    Alone,
    WithControl,
}
