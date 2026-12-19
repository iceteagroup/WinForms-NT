// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Numerics;

namespace System.Windows.Forms;

/// <summary>
///  Right-to-left layout (WS_EX_LAYOUTRTL) painting support. <see cref="NTPainter"/> paints a mirrored control left to
///  right into a buffer that it flips horizontally (a "flipped" graphics, see <see cref="BeginFlipped"/>), so its shapes,
///  borders and scroll bars are mirrored without any change to its painting code. <see cref="Control.CreateGraphics"/>
///  of a mirrored control returns a graphics with a mirror transform (x → width − x) instead. Like GDI in a mirrored
///  device context, text must not be reversed: <see cref="TextRenderer"/> (and the WinForms-NT code that draws text,
///  icons and images for the mirrored controls) asks <see cref="CounterMirror"/> for a local reflection about the
///  text's layout box, so the box lands where the mirror puts it but its content reads left to right, aligned to the
///  mirrored side.
/// </summary>
/// <remarks>
///  <see cref="Graphics.DrawString(string?, Font, Brush, RectangleF)"/> called directly on a mirrored graphics draws
///  mirrored glyphs, as GDI+ does in a mirrored window on Windows (owner drawing is not supported with
///  RightToLeftLayout, see the Form.RightToLeftLayout documentation): use <see cref="TextRenderer"/>.
/// </remarks>
internal static class NTMirror
{
    /// <summary>Whether a mirrored control was ever realized: until then the text paths skip the transform check.</summary>
    private static volatile bool s_enabled;

    /// <summary>A mirrored control was realized (or a mirrored graphics created).</summary>
    internal static void OnMirroredControl() => s_enabled = true;

    internal static void OnMirroredGraphics() => s_enabled = true;

    /// <summary>The graphics of the flipped buffer the painter is painting a mirrored control into.</summary>
    [ThreadStatic]
    private static Graphics? t_flipped;

    /// <summary>Whether <paramref name="g"/> draws through a horizontal mirror (a mirrored control's painting).</summary>
    internal static bool IsMirrored(Graphics g)
        => ReferenceEquals(g, t_flipped) || (s_enabled && g.TransformElements.M11 < 0);

    /// <summary>Marks <paramref name="g"/> as drawing into a buffer that will be flipped horizontally.</summary>
    internal static FlippedScope BeginFlipped(Graphics g)
    {
        Graphics? previous = t_flipped;
        t_flipped = g;
        return new FlippedScope(previous);
    }

    internal readonly struct FlippedScope : IDisposable
    {
        private readonly Graphics? _previous;

        internal FlippedScope(Graphics? previous) => _previous = previous;

        public void Dispose() => t_flipped = _previous;
    }

    /// <summary>
    ///  If <paramref name="g"/> is mirrored, reflects its x axis about the center of <paramref name="bounds"/> until the
    ///  returned scope is disposed: what is drawn in <paramref name="bounds"/> then reads left to right while the box
    ///  stays at its mirrored position. <see cref="Scope.Active"/> tells whether the caller must also swap its
    ///  horizontal alignment (a left-aligned text goes to the right edge of a mirrored box, as in a mirrored DC).
    /// </summary>
    internal static Scope CounterMirror(Graphics g, RectangleF bounds)
    {
        bool flipped = ReferenceEquals(g, t_flipped);
        if (!flipped && !s_enabled)
        {
            return default;
        }

        Matrix3x2 transform = g.TransformElements;
        if (!flipped && transform.M11 >= 0)
        {
            return default;
        }

        float center2 = bounds.Left + bounds.Right;
        Matrix3x2 reflection = new(-1, 0, 0, 1, center2, 0);
        g.TransformElements = reflection * transform;
        return new Scope(g, transform);
    }

    /// <summary>Draws an image unmirrored in a mirrored graphics (Windows mirrors bitmaps unless NOMIRRORBITMAP; icons and images read better unmirrored).</summary>
    internal static void DrawImage(Graphics g, Image image, Rectangle bounds)
    {
        using Scope scope = CounterMirror(g, bounds);
        g.DrawImage(image, bounds);
    }

    /// <summary>Swaps <see cref="TextFormatFlags.Left"/> and <see cref="TextFormatFlags.Right"/>.</summary>
    internal static TextFormatFlags SwapHorizontal(TextFormatFlags flags)
    {
        if ((flags & TextFormatFlags.HorizontalCenter) != 0)
        {
            return flags;
        }

        return (flags & TextFormatFlags.Right) != 0 ? flags & ~TextFormatFlags.Right : flags | TextFormatFlags.Right;
    }

    /// <summary>Restores the transform a <see cref="CounterMirror"/> changed.</summary>
    internal readonly struct Scope : IDisposable
    {
        private readonly Graphics? _graphics;
        private readonly Matrix3x2 _transform;

        internal Scope(Graphics graphics, Matrix3x2 transform)
        {
            _graphics = graphics;
            _transform = transform;
        }

        /// <summary>Whether the graphics was mirrored (and is counter-mirrored until disposal).</summary>
        internal bool Active => _graphics is not null;

        public void Dispose()
        {
            if (_graphics is not null)
            {
                _graphics.TransformElements = _transform;
            }
        }
    }
}
