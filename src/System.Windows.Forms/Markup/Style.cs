namespace System.Windows.Forms.Markup;

/// <summary>A style that can be applied to controls of type <typeparamref name="T"/> or derived from it.</summary>
public interface IStyle<in T> where T : Control
{
    /// <summary>Applies the style to <paramref name="control"/>.</summary>
    void Apply(T control);
}

/// <summary>
///  A reusable set of property values for controls of type <typeparamref name="T"/>, applied with
///  <see cref="MarkupExtensions.Style{T, TStyled}(T, IStyle{TStyled})"/>. A style of a base type applies to derived types:
///  a <c>Style&lt;ButtonBase&gt;</c> styles buttons, check boxes and radio buttons.
///  <code>
///  static readonly Style&lt;Button&gt; Primary = new(b => b.FlatStyle(FlatStyle.Flat).Background(Color.RoyalBlue).Foreground(Color.White));
///  new Button().Text("Save").Style(Primary);
///  </code>
/// </summary>
public sealed class Style<T> : IStyle<T> where T : Control
{
    private readonly List<Action<T>> _setters = [];
    private readonly List<IStyle<T>> _basedOn = [];

    /// <summary>A style made of <paramref name="setters"/>, applied in this order.</summary>
    public Style(params Action<T>[] setters) => _setters.AddRange(setters);

    /// <summary>Adds a setter and returns the style.</summary>
    public Style<T> Set(Action<T> setter)
    {
        ArgumentNullException.ThrowIfNull(setter);
        _setters.Add(setter);
        return this;
    }

    /// <summary>Applies <paramref name="style"/> first (a base style: this style's setters win) and returns the style.</summary>
    public Style<T> BasedOn(IStyle<T> style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _basedOn.Add(style);
        return this;
    }

    /// <inheritdoc/>
    public void Apply(T control)
    {
        foreach (IStyle<T> style in _basedOn)
            style.Apply(control);
        foreach (Action<T> setter in _setters)
            setter(control);
    }
}

public static partial class MarkupExtensions
{
    /// <summary>Applies <paramref name="style"/> (a style of the control's type or of a base type) to the control.</summary>
    public static T Style<T, TStyled>(this T control, IStyle<TStyled> style) where T : TStyled where TStyled : Control
    {
        ArgumentNullException.ThrowIfNull(style);
        style.Apply(control);
        return control;
    }
}
