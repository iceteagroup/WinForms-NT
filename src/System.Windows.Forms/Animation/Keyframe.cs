// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>
///  One keyframe of an <see cref="Animation"/>, like a block of a CSS <c>@keyframes</c> rule. Every value is optional:
///  a property without a value at this offset is interpolated between the neighboring keyframes that have one, and the
///  base value of the control (opacity 1, no translation, scale 1, no rotation, no clip, the current colors) stands in
///  for missing 0 % and 100 % keyframes, as in CSS.
/// </summary>
/// <remarks>
///  <see cref="Opacity"/>, <see cref="Translate"/>, <see cref="TranslateRelative"/>, <see cref="Scale"/>,
///  <see cref="Rotate"/> and <see cref="Clip"/> are visual: they change how the control is composed on the screen, not its
///  bounds, so the layout does not change while they play. <see cref="BackColor"/>, <see cref="ForeColor"/>,
///  <see cref="WidthFactor"/> and <see cref="HeightFactor"/> go through the properties of the control at every frame.
/// </remarks>
public sealed record Keyframe
{
    /// <summary>Creates a keyframe at <paramref name="offset"/> (0 to 1, 0.5 is <c>50%</c>).</summary>
    public Keyframe(double offset)
    {
        if (!(offset >= 0 && offset <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        Offset = offset;
    }

    /// <summary>The position of the keyframe in an iteration, from 0 to 1.</summary>
    public double Offset { get; init; }

    /// <summary>The opacity, from 0 (invisible) to 1 (opaque).</summary>
    public double? Opacity { get; init; }

    /// <summary>The translation in logical pixels (CSS <c>translate(x, y)</c> with <c>px</c>).</summary>
    public PointF? Translate { get; init; }

    /// <summary>The translation as a fraction of the size of the control (CSS <c>translateX(-100%)</c> is -1, 0).</summary>
    public PointF? TranslateRelative { get; init; }

    /// <summary>The scale factors around <see cref="Origin"/> (CSS <c>scale(x, y)</c>).</summary>
    public SizeF? Scale { get; init; }

    /// <summary>The rotation in degrees, clockwise, around <see cref="Origin"/> (CSS <c>rotate(45deg)</c>).</summary>
    public double? Rotate { get; init; }

    /// <summary>
    ///  The point scale and rotation happen around, relative to the size of the control (CSS <c>transform-origin</c>;
    ///  the default is the center, 0.5, 0.5). Not interpolated: the first keyframe that sets it wins.
    /// </summary>
    public PointF? Origin { get; init; }

    /// <summary>The back color, set on the control at every frame.</summary>
    public Color? BackColor { get; init; }

    /// <summary>The fore color, set on the control at every frame.</summary>
    public Color? ForeColor { get; init; }

    /// <summary>
    ///  The visible part of the control, relative to its size: (0, 0, 1, 1) shows everything, (0, 0, 0.5, 1) the left
    ///  half (CSS <c>clip-path: inset(0 50% 0 0)</c>). Used by the wipe and reveal presets.
    /// </summary>
    public RectangleF? Clip { get; init; }

    /// <summary>
    ///  The width as a fraction of the width the control had when the animation started (or before it was collapsed),
    ///  set through <see cref="Control.Width"/> at every frame, so the layout follows (WinForms-NT extension).
    /// </summary>
    public double? WidthFactor { get; init; }

    /// <summary>The height as a fraction of the base height (see <see cref="WidthFactor"/>); the collapse and expand presets.</summary>
    public double? HeightFactor { get; init; }

    /// <summary>
    ///  The timing function from this keyframe to the next one (CSS <c>animation-timing-function</c> inside a keyframe);
    ///  <see langword="null"/> uses the <see cref="Animation.Easing"/> of the animation.
    /// </summary>
    public Easing? Easing { get; init; }
}
