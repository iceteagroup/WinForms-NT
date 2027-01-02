// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  What a control has instead of its background (<see cref="Nt"/>): <see cref="GlassMaterial"/>,
///  <see cref="FrostedGlassMaterial"/>, <see cref="AcrylicMaterial"/> or <see cref="MetalMaterial"/>. See docs/MATERIALS.md.
/// </summary>
/// <remarks>
///  <para>
///   One material can be used for many controls. To change one of its properties repaints them.
///  </para>
/// </remarks>
[TypeConverter(typeof(SurfaceMaterialConverter))]
public abstract class SurfaceMaterial
{
    private protected SurfaceMaterial()
    {
    }

    private protected static float Checked(float value, float maximum = float.MaxValue, [CallerMemberName] string? name = null)
        => value >= 0 && value <= maximum ? value : throw new ArgumentOutOfRangeException(name, value, null);

    private protected void Change<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        NTMaterialPane.OnMaterialChanged(this);
    }
}

/// <summary>Whether a <see cref="BackdropMaterial"/> is light or dark.</summary>
public enum MaterialAppearance
{
    /// <summary>
    ///  <see cref="GlassMaterial"/> and every material with a tint of its own follow what is behind the control;
    ///  <see cref="FrostedGlassMaterial"/> and <see cref="AcrylicMaterial"/> follow the theme.
    /// </summary>
    Automatic,

    /// <summary>Light, with black text.</summary>
    Light,

    /// <summary>Dark, with white text.</summary>
    Dark,
}

/// <summary>A material that shows what is behind the control, blurred and with a tint.</summary>
public abstract class BackdropMaterial : SurfaceMaterial
{
    private MaterialAppearance _appearance;
    private Color _tint;
    private float? _tintOpacity;

    private protected BackdropMaterial()
    {
    }

    /// <summary>Whether the material is light or dark.</summary>
    [DefaultValue(MaterialAppearance.Automatic)]
    public MaterialAppearance Appearance
    {
        get => _appearance;
        set => Change(ref _appearance, Enum.IsDefined(value) ? value : throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MaterialAppearance)));
    }

    /// <summary>
    ///  The color over what is behind the control; its alpha is the strength. <see cref="Color.Empty"/>, the default, is
    ///  the light or dark tint of the material, and <see cref="Color.Transparent"/> is none.
    /// </summary>
    [DefaultValue(typeof(Color), "")]
    public Color Tint
    {
        get => _tint;
        set => Change(ref _tint, value);
    }

    /// <summary>
    ///  The strength of the tint, from 0 (clear) to 1 (nothing shows through); <see langword="null"/>, the default, takes
    ///  the one of the tint. Less makes the control more transparent, and text on it harder to read.
    /// </summary>
    [DefaultValue(null)]
    public float? TintOpacity
    {
        get => _tintOpacity;
        set => Change(ref _tintOpacity, value is { } opacity ? Checked(opacity, 1) : null);
    }

    /// <summary>Whether it turns light or dark with what is behind it, and not with the theme.</summary>
    internal bool FollowsPicture => _appearance == MaterialAppearance.Automatic && (IsClear || !_tint.IsEmpty);

    private protected abstract bool IsClear { get; }

    private protected abstract (Color Light, Color Dark) Tints { get; }

    private protected abstract GlassStyle CreateStyle();

    /// <summary>How System.Drawing-NT draws it, from light (0) to dark (1).</summary>
    internal GlassStyle GetStyle(float darkness)
    {
        GlassStyle style = CreateStyle();
        Color tint = _tint;
        if (tint.IsEmpty)
        {
            (Color light, Color dark) = Tints;
            int Mix(int a, int b) => (int)MathF.Round(a + ((b - a) * darkness));
            tint = Color.FromArgb(Mix(light.A, dark.A), Mix(light.R, dark.R), Mix(light.G, dark.G), Mix(light.B, dark.B));
        }

        style.Tint = _tintOpacity is { } opacity ? Color.FromArgb((int)MathF.Round(opacity * 255), tint) : tint;
        return style;
    }

    /// <summary>How bright the control looks over something of the <paramref name="brightness"/>: a tint of its own counts.</summary>
    internal float Over(float brightness)
    {
        if (_tint.IsEmpty)
        {
            return brightness;
        }

        float opacity = _tintOpacity ?? (_tint.A / 255f);
        float own = ((0.299f * _tint.R) + (0.587f * _tint.G) + (0.114f * _tint.B)) / 255;
        return (brightness * (1 - opacity)) + (own * opacity);
    }
}

/// <summary>
///  Clear glass: it blurs and bends what is behind the control, with light on its rim and a shadow. It turns light or dark
///  with what is behind it.
/// </summary>
public class GlassMaterial : BackdropMaterial
{
    // The bend of the glass of System.Drawing-NT, in pixels, for a refraction of 1.
    private const float FullRefraction = 32.5f;

    private float _blur;
    private float _refraction = 0.8f;
    private float _thickness = 15;
    private float _highlight = 0.85f;
    private float _saturation = 1.35f;

    public GlassMaterial()
        : this(3)
    {
    }

    private protected GlassMaterial(float blur) => _blur = blur;

    /// <summary>How much what is behind the glass is blurred, in pixels. 0 is clear.</summary>
    public float Blur
    {
        get => _blur;
        set => Change(ref _blur, Checked(value));
    }

    /// <summary>How far the edge bends what is behind it: 0 not at all, 1 a lot.</summary>
    [DefaultValue(0.8f)]
    public float Refraction
    {
        get => _refraction;
        set => Change(ref _refraction, Checked(value));
    }

    /// <summary>The width of the rounded edge, which bends what is behind it, in pixels.</summary>
    [DefaultValue(15f)]
    public float Thickness
    {
        get => _thickness;
        set => Change(ref _thickness, Checked(value));
    }

    /// <summary>The strength of the light on the rim, from 0 to 1.</summary>
    [DefaultValue(0.85f)]
    public float Highlight
    {
        get => _highlight;
        set => Change(ref _highlight, Checked(value, 1));
    }

    /// <summary>The saturation of what is behind the glass: 1 keeps it, 0 is gray.</summary>
    [DefaultValue(1.35f)]
    public float Saturation
    {
        get => _saturation;
        set => Change(ref _saturation, Checked(value));
    }

    private protected virtual float DefaultBlur => 3;

    private bool ShouldSerializeBlur() => _blur != DefaultBlur;

    private void ResetBlur() => Blur = DefaultBlur;

    private protected override bool IsClear => true;

    private protected override (Color Light, Color Dark) Tints => (GlassStyle.Light.Tint, GlassStyle.Dark.Tint);

    private protected override GlassStyle CreateStyle() => new()
    {
        BlurRadius = _blur,
        Refraction = _refraction * FullRefraction,
        EdgeWidth = _thickness,
        Highlight = _highlight,
        Saturation = _saturation,
    };
}

/// <summary>Frosted glass, for panels with text: more blur and more tint than <see cref="GlassMaterial"/>, light or dark as the theme is.</summary>
public class FrostedGlassMaterial : GlassMaterial
{
    public FrostedGlassMaterial()
        : base(8)
    {
    }

    private protected override float DefaultBlur => 8;

    private protected override bool IsClear => false;

    // Black text on the light one and white text on the dark one can be read over anything.
    private protected override (Color Light, Color Dark) Tints => (Color.FromArgb(132, 250, 251, 255), Color.FromArgb(150, 36, 38, 46));
}

/// <summary>
///  Acrylic: a strong blur and a tint, flat, without the bent edge and the light of glass. It is light or dark as the theme is.
/// </summary>
public class AcrylicMaterial : BackdropMaterial
{
    private float _blur = 20;

    /// <summary>How much what is behind the control is blurred, in pixels.</summary>
    [DefaultValue(20f)]
    public float Blur
    {
        get => _blur;
        set => Change(ref _blur, Checked(value));
    }

    private protected override bool IsClear => false;

    private protected override (Color Light, Color Dark) Tints => (Color.FromArgb(150, 249, 249, 249), Color.FromArgb(160, 40, 40, 40));

    private protected override GlassStyle CreateStyle() => new()
    {
        BlurRadius = _blur,
        Refraction = 0,
        EdgeWidth = 0,
        Highlight = 0,
        Saturation = 1.25f,
    };
}

/// <summary>The surface of a <see cref="MetalMaterial"/>.</summary>
public enum MetalFinish
{
    /// <summary>Fine horizontal scratches and a soft light.</summary>
    Brushed,

    /// <summary>Smooth, with the reflection of a horizon.</summary>
    Polished,
}

/// <summary>A plate of metal, with a lit rim and a shadow. Nothing shows through; text on it is black or white, as its color is.</summary>
public class MetalMaterial : SurfaceMaterial
{
    private static readonly Color s_steel = Color.FromArgb(196, 200, 206);

    private Color _color = s_steel;
    private MetalFinish _finish;
    private float _highlight = 0.85f;

    /// <summary>The color of the metal; steel by default. Its alpha is not used.</summary>
    [DefaultValue(typeof(Color), "196, 200, 206")]
    public Color Color
    {
        get => _color;
        set => Change(ref _color, value.IsEmpty ? s_steel : value);
    }

    /// <summary>Brushed or polished.</summary>
    [DefaultValue(MetalFinish.Brushed)]
    public MetalFinish Finish
    {
        get => _finish;
        set => Change(ref _finish, Enum.IsDefined(value) ? value : throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MetalFinish)));
    }

    /// <summary>The strength of the light on it, from 0 to 1.</summary>
    [DefaultValue(0.85f)]
    public float Highlight
    {
        get => _highlight;
        set => Change(ref _highlight, Checked(value, 1));
    }
}
