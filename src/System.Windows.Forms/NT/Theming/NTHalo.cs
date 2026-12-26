// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The outer soft shadows (<see cref="NTShadow"/>) of the raised part a control consists of (a button, a card), and the
///  shape that casts them, in the coordinates of the control's client area. The control draws them inside its bounds with
///  the part; what is past its bounds, <see cref="NTPainter"/> draws on the surroundings, below the controls there.
/// </summary>
internal readonly record struct NTHalo(IReadOnlyList<NTShadow> Shadows, Rectangle Shape, float Radius)
{
    /// <summary>The farthest reach of a halo so far; 0 without any (themes without soft shadows): nothing to look for.</summary>
    internal static int MaxReach { get; private set; }

    /// <summary>How far the shadows reach past the shape, in logical pixels.</summary>
    internal int Reach
    {
        get
        {
            float reach = 0;
            foreach (NTShadow s in Shadows)
            {
                if (!s.Inner)
                {
                    reach = Math.Max(reach, Math.Max(Math.Abs(s.X), Math.Abs(s.Y)) + s.Blur);
                }
            }

            return (int)MathF.Ceiling(reach) + 1;
        }
    }

    /// <summary>The halo of a theme part drawn in <paramref name="bounds"/>; null when it has no outer shadows.</summary>
    internal static NTHalo? Of(string className, int part, int state, Rectangle bounds)
    {
        NTPartStyle style = NTVisualStyles.GetStyle(className, part, state);
        if (style.Shadows is not { Count: > 0 } shadows || !shadows.Any(s => !s.Inner))
        {
            return null;
        }

        NTHalo halo = new(shadows, NTThemePainter.GetShapeBounds(style, bounds), style.Radius ?? 0);
        MaxReach = Math.Max(MaxReach, halo.Reach);
        return halo;
    }

    /// <summary>Draws the shadows; the origin of <paramref name="g"/> is the control's client area.</summary>
    internal void Paint(Graphics g) => NTSoftShadow.Draw(g, NTTheme.Current, Shadows, Shape, Radius, inner: false);
}
