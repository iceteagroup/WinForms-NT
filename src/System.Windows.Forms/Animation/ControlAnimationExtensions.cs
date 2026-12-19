// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>
///  Runs animations on controls: keyframe animations (<see cref="Animate(Control, Animation)"/>, CSS
///  <c>animation</c>) and property transitions (<see cref="AnimateTo(Control, string, object, TimeSpan, Easing?)"/>,
///  CSS <c>transition</c>). Use them on the UI thread. See docs/ANIMATIONS.md.
/// </summary>
public static class ControlAnimationExtensions
{
    /// <summary>
    ///  Plays <paramref name="animation"/> on <paramref name="control"/>. Opacity, translation, scale, rotation and clip
    ///  are visual (the layout does not change; the control and its children are composed from a layer while it runs);
    ///  colors and the width/height factors are set on the control at every frame. With reduced motion
    ///  (<see cref="AnimationSettings.IsReducedMotion"/>) the animation jumps to its end and the returned handle is
    ///  already finished.
    /// </summary>
    public static AnimationHandle Animate(this Control control, Animation animation)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(animation);
        return new NTKeyframePlayer(control, animation).Start();
    }

    /// <summary>
    ///  Plays <paramref name="animations"/> together, as the list form of the CSS <c>animation</c> property: each one on
    ///  its own timeline (its delay, duration, iterations and fill), a later animation of the list overriding the
    ///  properties of an earlier one (or adding to them, <see cref="Animation.Composition"/>). The handle controls them
    ///  all; it finishes when the last one ends.
    /// </summary>
    public static AnimationHandle Animate(this Control control, IEnumerable<Animation> animations)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(animations);
        Animation[] list = [.. animations];
        if (list.Length == 0 || list.Any(a => a is null))
        {
            throw new ArgumentException("The list is empty or holds null.", nameof(animations));
        }

        return new NTKeyframePlayer(control, list).Start();
    }

    /// <summary>
    ///  Plays the animation described by the CSS <c>animation</c> shorthand <paramref name="css"/> (see
    ///  <see cref="Animation.Parse(string)"/>), or the animations of its list form (<c>"fade-in 200ms, slide-in-up 300ms
    ///  100ms"</c>, see <see cref="Animation.ParseList(string)"/>) together.
    /// </summary>
    public static AnimationHandle Animate(this Control control, string css)
    {
        ArgumentNullException.ThrowIfNull(control);
        IReadOnlyList<Animation> animations = Animation.ParseList(css);
        return animations.Count == 1 ? control.Animate(animations[0]) : control.Animate((IEnumerable<Animation>)animations);
    }

    /// <summary>Cancels every animation and transition of <paramref name="control"/>, including the values held by finished ones.</summary>
    public static void StopAnimations(this Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        foreach (NTAnimationPlayer player in NTAnimationPlayers.Of(control))
        {
            // A finished animation that holds its values: they are removed, the handle stays finished.
            player.Handle.Cancel();
        }
    }

    /// <summary>The animations of <paramref name="control"/> that run or hold values.</summary>
    public static IReadOnlyList<AnimationHandle> GetAnimations(this Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return [.. NTAnimationPlayers.Of(control).Select(p => p.Handle)];
    }

    /// <summary>
    ///  Animates a property of <paramref name="control"/> from its current value to <paramref name="value"/> through its
    ///  setter, at every frame (the layout follows). The properties are a fixed, trimming-safe table (no reflection):
    ///  <c>Width</c>, <c>Height</c>, <c>Left</c>, <c>Top</c>, <c>Location</c>, <c>Size</c>, <c>Bounds</c>,
    ///  <c>ClientSize</c>, <c>Padding</c>, <c>Margin</c>, <c>BackColor</c>, <c>ForeColor</c>, and <c>Opacity</c> of
    ///  forms and drop-downs. A transition of the same property in progress is replaced, from where it is. Use
    ///  <see cref="AnimateTo{T}(Control, Func{T}, Action{T}, T, TimeSpan, Func{T, T, double, T}, Easing?)"/> for other
    ///  properties.
    /// </summary>
    /// <param name="control">The control.</param>
    /// <param name="property">The property name (case-insensitive).</param>
    /// <param name="value">The final value, of the type of the property (numbers are converted for int and double properties).</param>
    /// <param name="duration">The duration of the transition.</param>
    /// <param name="easing">The timing function; <see cref="Easing.Ease"/> by default.</param>
    /// <exception cref="ArgumentException">The property is not in the table, or <paramref name="value"/> has the wrong type.</exception>
    public static AnimationHandle AnimateTo(this Control control, string property, object value, TimeSpan duration, Easing? easing = null)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);
        switch (property.ToLowerInvariant())
        {
            case "width":
                return Int(control, "Width", () => control.Width, v => control.Width = v, value, duration, easing);
            case "height":
                return Int(control, "Height", () => control.Height, v => control.Height = v, value, duration, easing);
            case "left":
                return Int(control, "Left", () => control.Left, v => control.Left = v, value, duration, easing);
            case "top":
                return Int(control, "Top", () => control.Top, v => control.Top = v, value, duration, easing);
            case "location":
                return control.AnimateTo("Location", () => control.Location, v => control.Location = v, Cast<Point>(value, property), duration, LerpPoint, easing);
            case "size":
                return control.AnimateTo("Size", () => control.Size, v => control.Size = v, Cast<Size>(value, property), duration, LerpSize, easing);
            case "clientsize":
                return control.AnimateTo("ClientSize", () => control.ClientSize, v => control.ClientSize = v, Cast<Size>(value, property), duration, LerpSize, easing);
            case "bounds":
                return control.AnimateTo("Bounds", () => control.Bounds, v => control.Bounds = v, Cast<Rectangle>(value, property), duration, LerpRectangle, easing);
            case "padding":
                return control.AnimateTo("Padding", () => control.Padding, v => control.Padding = v, Cast<Padding>(value, property), duration, LerpPadding, easing);
            case "margin":
                return control.AnimateTo("Margin", () => control.Margin, v => control.Margin = v, Cast<Padding>(value, property), duration, LerpPadding, easing);
            case "backcolor":
                return control.AnimateTo("BackColor", () => NTTheme.Resolve(control.BackColor), v => control.BackColor = v, Cast<Color>(value, property), duration, AnimationTimeline.LerpColor, easing);
            case "forecolor":
                return control.AnimateTo("ForeColor", () => NTTheme.Resolve(control.ForeColor), v => control.ForeColor = v, Cast<Color>(value, property), duration, AnimationTimeline.LerpColor, easing);
            case "opacity" when control is Form form:
                return control.AnimateTo("Opacity", () => form.Opacity, v => form.Opacity = v, ToDouble(value, property), duration, LerpDouble, easing);
            case "opacity" when control is ToolStripDropDown dropDown:
                return control.AnimateTo("Opacity", () => dropDown.Opacity, v => dropDown.Opacity = v, ToDouble(value, property), duration, LerpDouble, easing);
            default:
                throw new ArgumentException($"The property '{property}' of {control.GetType().Name} cannot be animated by name (docs/ANIMATIONS.md lists them); use the AnimateTo overload with a getter and a setter.", nameof(property));
        }
    }

    /// <summary>
    ///  Animates any value through <paramref name="getter"/> and <paramref name="setter"/>: from the current value to
    ///  <paramref name="value"/>, interpolated by <paramref name="interpolate"/> (a, b, t). A transition with the same
    ///  <paramref name="key"/> in progress is replaced (by default, the key is the setter delegate).
    /// </summary>
    public static AnimationHandle AnimateTo<T>(this Control control, Func<T> getter, Action<T> setter, T value, TimeSpan duration, Func<T, T, double, T> interpolate, Easing? easing = null, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(setter);
        return control.AnimateTo(key ?? "custom#" + setter.GetHashCode().ToString(Globalization.CultureInfo.InvariantCulture), getter, setter, value, duration, interpolate, easing);
    }

    private static AnimationHandle AnimateTo<T>(this Control control, string property, Func<T> getter, Action<T> setter, T value, TimeSpan duration, Func<T, T, double, T> interpolate, Easing? easing)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(getter);
        ArgumentNullException.ThrowIfNull(setter);
        ArgumentNullException.ThrowIfNull(interpolate);
        return new NTTransitionPlayer<T>(control, property, getter, setter, value, duration, easing, interpolate).Start();
    }

    private static AnimationHandle Int(Control control, string property, Func<int> get, Action<int> set, object value, TimeSpan duration, Easing? easing)
        => control.AnimateTo(property, get, set, (int)Math.Round(ToDouble(value, property)), duration, LerpInt, easing);

    private static T Cast<T>(object value, string property)
        => value is T typed ? typed : throw new ArgumentException($"The value of '{property}' must be a {typeof(T).Name}.", nameof(value));

    private static double ToDouble(object value, string property) => value switch
    {
        int i => i,
        double d => d,
        float f => f,
        long l => l,
        decimal m => (double)m,
        short s => s,
        byte b => b,
        _ => throw new ArgumentException($"The value of '{property}' must be a number.", nameof(value)),
    };

    internal static int LerpInt(int a, int b, double t) => (int)Math.Round(a + ((b - a) * t));

    internal static double LerpDouble(double a, double b, double t) => a + ((b - a) * t);

    internal static Point LerpPoint(Point a, Point b, double t) => new(LerpInt(a.X, b.X, t), LerpInt(a.Y, b.Y, t));

    internal static Size LerpSize(Size a, Size b, double t) => new(LerpInt(a.Width, b.Width, t), LerpInt(a.Height, b.Height, t));

    internal static Rectangle LerpRectangle(Rectangle a, Rectangle b, double t)
        => new(LerpInt(a.X, b.X, t), LerpInt(a.Y, b.Y, t), LerpInt(a.Width, b.Width, t), LerpInt(a.Height, b.Height, t));

    internal static Padding LerpPadding(Padding a, Padding b, double t)
        => new(LerpInt(a.Left, b.Left, t), LerpInt(a.Top, b.Top, t), LerpInt(a.Right, b.Right, t), LerpInt(a.Bottom, b.Bottom, t));
}
