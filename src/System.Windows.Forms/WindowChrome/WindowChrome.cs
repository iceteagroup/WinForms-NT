// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  Extends the client area of a form over its caption and borders, as WPF's <c>System.Windows.Shell.WindowChrome</c>:
///  the content paints the title bar, the theme still draws the border, the rounded corners and (with
///  <see cref="UseAeroCaptionButtons"/>) the caption buttons over it, and the window keeps moving, resizing, snapping and
///  maximizing natively. Assign it with <see cref="Form.WindowChrome"/> or <see cref="SetWindowChrome"/>.
///  See docs/WINDOWCHROME.md.
/// </summary>
/// <remarks>
///  Negative values (<see cref="CaptionHeight"/> -1, a negative side of <see cref="ResizeBorderThickness"/>, a negative
///  corner of <see cref="CornerRadius"/>) take the value of the theme. Android and iOS ignore the chrome.
/// </remarks>
[TypeConverter(typeof(WindowChromeConverter))]
public sealed class WindowChrome
{
    /// <summary>A <see cref="GlassFrameThickness"/> that covers the whole window (WPF's GlassFrameCompleteThickness).</summary>
    public static readonly Padding GlassFrameCompleteThickness = new(-1);

    private static readonly Padding s_themeThickness = new(-1);
    private static readonly CornerRadius s_themeRadius = new(-1);
    private static readonly ConditionalWeakTable<Control, Attached> s_attached = [];

    private int _captionHeight = -1;
    private Padding _resizeBorderThickness = s_themeThickness;
    private CornerRadius _cornerRadius = s_themeRadius;
    private Padding _glassFrameThickness;
    private bool _useAeroCaptionButtons = true;
    private NonClientFrameEdges _nonClientFrameEdges;
    private Color _captionButtonForeColor;
    private WeakReference<Form>? _form;

    /// <summary>The forms that use this chrome (weak: a shared chrome does not keep its forms alive).</summary>
    private readonly List<WeakReference<Form>> _forms = [];

    /// <summary>
    ///  The height of the caption band at the top of the client area, where a press drags the window (unless the
    ///  control under the mouse is hit-test visible in the chrome). -1 (the default): the caption height of the theme,
    ///  border included (the height of the title bar the form would have).
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [DefaultValue(-1)]
    [Description("The height of the caption band (-1: the caption height of the theme).")]
    public int CaptionHeight
    {
        get => _captionHeight;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            Set(ref _captionHeight, value);
        }
    }

    /// <summary>
    ///  The bands along the window edges (from the edges of <see cref="Control.Bounds"/>) that resize a sizable window.
    ///  A negative side (the default, -1 on every side) takes the resize border of the theme: the invisible resize
    ///  margin and the visible border (4 pixels at the top, where the frame has no margin).
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Description("The resize bands along the window edges (negative: the theme's).")]
    public Padding ResizeBorderThickness
    {
        get => _resizeBorderThickness;
        set => Set(ref _resizeBorderThickness, value);
    }

    private bool ShouldSerializeResizeBorderThickness() => _resizeBorderThickness != s_themeThickness;

    private void ResetResizeBorderThickness() => ResizeBorderThickness = s_themeThickness;

    /// <summary>
    ///  The radius of each corner of the window. A negative corner (the default) takes the theme's radius (metric
    ///  <c>Window.CornerRadius</c>: 8 in the windows11 themes); 0 is square. Maximized windows are always square.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("The radius of the window corners (negative: the theme's).")]
    public CornerRadius CornerRadius
    {
        get => _cornerRadius;
        set => Set(ref _cornerRadius, value);
    }

    private bool ShouldSerializeCornerRadius() => _cornerRadius != s_themeRadius;

    private void ResetCornerRadius() => CornerRadius = s_themeRadius;

    /// <summary>
    ///  The bands of the window, from the edges of the visible frame, where the theme paints its frame material (the
    ///  caption color, active and inactive) under the content: controls with a transparent background show the title
    ///  bar color there, as WPF content shows the DWM glass. 0 (the default): none; a negative side
    ///  (<see cref="GlassFrameCompleteThickness"/>): the whole window. It does not change the client area.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("The frame bands painted with the caption color under the content (-1: the whole window).")]
    public Padding GlassFrameThickness
    {
        get => _glassFrameThickness;
        set => Set(ref _glassFrameThickness, value);
    }

    private bool ShouldSerializeGlassFrameThickness() => _glassFrameThickness != Padding.Empty;

    private void ResetGlassFrameThickness() => GlassFrameThickness = Padding.Empty;

    /// <summary>
    ///  Whether the theme draws the caption buttons (minimize, maximize/restore, close; the traffic lights at the top
    ///  left in the macOS themes) over the content, with their hover and pressed states.
    /// </summary>
    [SRCategory(nameof(SR.CatWindowStyle))]
    [DefaultValue(true)]
    [Description("Whether the theme's caption buttons are drawn over the content.")]
    public bool UseAeroCaptionButtons
    {
        get => _useAeroCaptionButtons;
        set => Set(ref _useAeroCaptionButtons, value);
    }

    /// <summary>The edges whose theme border stays outside the client area (none by default).</summary>
    [SRCategory(nameof(SR.CatLayout))]
    [DefaultValue(NonClientFrameEdges.None)]
    [Description("The edges whose theme border stays outside the client area.")]
    public NonClientFrameEdges NonClientFrameEdges
    {
        get => _nonClientFrameEdges;
        set
        {
            if (((int)value & ~0xF) != 0)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(NonClientFrameEdges));
            }

            Set(ref _nonClientFrameEdges, value);
        }
    }

    /// <summary>
    ///  The glyph color of the theme caption buttons (WinForms-NT extension): <see cref="Color.Empty"/> (the default)
    ///  uses the theme's; another color also gives the hover and pressed faces (that color at 10 % and 20 %), for a
    ///  title bar painted darker or lighter than the theme's.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("The glyph color of the caption buttons (empty: the theme's).")]
    public Color CaptionButtonForeColor
    {
        get => _captionButtonForeColor;
        set => Set(ref _captionButtonForeColor, value);
    }

    private bool ShouldSerializeCaptionButtonForeColor() => !_captionButtonForeColor.IsEmpty;

    private void ResetCaptionButtonForeColor() => CaptionButtonForeColor = Color.Empty;

    /// <summary>
    ///  Where the theme caption buttons are, in the client coordinates of the form that uses this chrome (the last one
    ///  it was assigned to); empty without buttons or form (WinForms-NT extension, to lay out the title bar content).
    /// </summary>
    [Browsable(false)]
    public Rectangle CaptionButtonsBounds => Form is { } form ? NTFormChrome.GetCaptionButtonsBounds(form) : Rectangle.Empty;

    /// <summary>The form this chrome was last assigned to.</summary>
    internal Form? Form => _form is not null && _form.TryGetTarget(out Form? form) && !form.IsDisposed && form.WindowChrome == this ? form : null;

    /// <summary><paramref name="form"/> uses this chrome now.</summary>
    internal void Attach(Form form)
    {
        Detach(form);
        _forms.Add(new WeakReference<Form>(form));
        _form = new WeakReference<Form>(form);
    }

    /// <summary><paramref name="form"/> no longer uses this chrome.</summary>
    internal void Detach(Form form)
        => _forms.RemoveAll(r => !r.TryGetTarget(out Form? f) || f == form || f.IsDisposed);

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        foreach (WeakReference<Form> reference in _forms.ToArray())
        {
            if (reference.TryGetTarget(out Form? form) && !form.IsDisposed && form.WindowChrome == this)
            {
                form.NTOnWindowChromeChanged();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Effective values (negative = theme)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether <see cref="GlassFrameThickness"/> covers the whole window (a negative side, as WPF).</summary>
    internal bool IsGlassComplete => _glassFrameThickness.Left < 0 || _glassFrameThickness.Top < 0 || _glassFrameThickness.Right < 0 || _glassFrameThickness.Bottom < 0;

    internal bool HasExplicitRadius => _cornerRadius.TopLeft > 0 || _cornerRadius.TopRight > 0 || _cornerRadius.BottomRight > 0 || _cornerRadius.BottomLeft > 0;

    // ---------------------------------------------------------------------------------------------------------
    // Attached properties
    // ---------------------------------------------------------------------------------------------------------

    private sealed class Attached
    {
        public bool? HitTestVisible;
        public ResizeGripDirection Grip;
        public WindowChromeHitTest HitTest;
    }

    /// <summary>Gives <paramref name="form"/> a chrome (<see langword="null"/>: the normal themed frame). Same as <see cref="Form.WindowChrome"/>.</summary>
    public static void SetWindowChrome(Form form, WindowChrome? chrome)
    {
        ArgumentNullException.ThrowIfNull(form);
        form.WindowChrome = chrome;
    }

    /// <summary>The chrome of <paramref name="form"/>, <see langword="null"/> for the normal themed frame.</summary>
    public static WindowChrome? GetWindowChrome(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        return form.WindowChrome;
    }

    /// <summary>
    ///  Whether <paramref name="control"/> (and, unless they set their own value, its children) gets the mouse in the
    ///  caption band. As WPF, the value is inherited: <see cref="GetIsHitTestVisibleInChrome"/> returns the value of the
    ///  nearest ancestor that set one, <see langword="false"/> by default.
    /// </summary>
    public static void SetIsHitTestVisibleInChrome(Control control, bool value)
    {
        ArgumentNullException.ThrowIfNull(control);
        s_attached.GetOrCreateValue(control).HitTestVisible = value;
    }

    /// <summary>Whether <paramref name="control"/> gets the mouse in the caption band (inherited: see <see cref="SetIsHitTestVisibleInChrome"/>).</summary>
    public static bool GetIsHitTestVisibleInChrome(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        for (Control? c = control; c is not null; c = c.ParentInternal)
        {
            if (s_attached.TryGetValue(c, out Attached? attached) && attached.HitTestVisible is { } visible)
            {
                return visible;
            }
        }

        return false;
    }

    /// <summary>Makes <paramref name="control"/> a resize grip of its window: a press on it resizes from that edge or corner.</summary>
    public static void SetResizeGripDirection(Control control, ResizeGripDirection value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (value is < ResizeGripDirection.None or > ResizeGripDirection.Left)
        {
            throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(ResizeGripDirection));
        }

        s_attached.GetOrCreateValue(control).Grip = value;
    }

    /// <summary>The resize direction of <paramref name="control"/> (<see cref="ResizeGripDirection.None"/> by default).</summary>
    public static ResizeGripDirection GetResizeGripDirection(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return s_attached.TryGetValue(control, out Attached? attached) ? attached.Grip : ResizeGripDirection.None;
    }

    /// <summary>
    ///  What <paramref name="control"/> stands for in the chrome (WinForms-NT extension): the caption (a draggable logo
    ///  or empty title bar area), or a minimize, maximize or close button whose click the application implements with
    ///  <see cref="SystemCommands"/> (the platform knows them: snap layouts over Maximize on Windows 11).
    /// </summary>
    public static void SetHitTest(Control control, WindowChromeHitTest value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (value is < WindowChromeHitTest.Default or > WindowChromeHitTest.Close)
        {
            throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(WindowChromeHitTest));
        }

        s_attached.GetOrCreateValue(control).HitTest = value;
    }

    /// <summary>What <paramref name="control"/> stands for in the chrome (<see cref="WindowChromeHitTest.Default"/> by default).</summary>
    public static WindowChromeHitTest GetHitTest(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return s_attached.TryGetValue(control, out Attached? attached) ? attached.HitTest : WindowChromeHitTest.Default;
    }

    /// <summary>The value <paramref name="control"/> itself set (not inherited), for the hit test walk.</summary>
    internal static (bool? HitTestVisible, ResizeGripDirection Grip, WindowChromeHitTest HitTest) GetOwnValues(Control control)
        => s_attached.TryGetValue(control, out Attached? attached) ? (attached.HitTestVisible, attached.Grip, attached.HitTest) : (null, ResizeGripDirection.None, WindowChromeHitTest.Default);
}

/// <summary>
///  The designer converter of <see cref="WindowChrome"/>: expandable, "(none)" or "(WindowChrome)" in the property grid,
///  serialized by the CodeDom serializer as <c>new WindowChrome()</c> followed by the properties that differ from their
///  defaults.
/// </summary>
public class WindowChromeConverter : ExpandableObjectConverter
{
    private const string NoneText = "(none)";
    private const string ChromeText = "(WindowChrome)";

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string text)
        {
            text = text.Trim();
            return text.Length == 0 || string.Equals(text, NoneText, StringComparison.OrdinalIgnoreCase)
                ? null
                : context?.PropertyDescriptor?.GetValue(context.Instance) as WindowChrome ?? new WindowChrome();
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string))
        {
            return value is WindowChrome ? ChromeText : NoneText;
        }

        if (destinationType == typeof(InstanceDescriptor) && value is WindowChrome)
        {
            // Not complete: the serializer then assigns the properties that ShouldSerialize.
            return new InstanceDescriptor(typeof(WindowChrome).GetConstructor(Type.EmptyTypes), null, isComplete: false);
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        => new(new object?[] { null, context?.PropertyDescriptor?.GetValue(context.Instance) as WindowChrome ?? new WindowChrome() });
}
