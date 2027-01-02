// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

/// <summary>
///  A plate of a material nothing shows through, with light on it and a shadow. Text on it is black or white, as its color
///  is. System.Drawing-NT draws it (<see cref="ImageEffects.DrawSurface"/>).
/// </summary>
public abstract class OpaqueMaterial : SurfaceMaterial
{
    private Color _color;
    private float _highlight = 0.85f;

    private protected OpaqueMaterial()
    {
    }

    /// <summary>The color of the material; <see cref="Color.Empty"/> gives it its own again. Its alpha is not used.</summary>
    public Color Color
    {
        get => _color.IsEmpty ? DefaultColor : _color;
        set => Change(ref _color, value);
    }

    private bool ShouldSerializeColor() => !_color.IsEmpty;

    private void ResetColor() => Color = Color.Empty;

    /// <summary>The strength of the light on it, from 0 to 1.</summary>
    [DefaultValue(0.85f)]
    public float Highlight
    {
        get => _highlight;
        set => Change(ref _highlight, Checked(value, 1));
    }

    private protected virtual Color DefaultColor => CreateStyle().Color;

    private protected abstract SurfaceStyle CreateStyle();

    /// <summary>How System.Drawing-NT draws it, on a control on <paramref name="background"/>.</summary>
    internal SurfaceStyle GetStyle(Color background)
    {
        SurfaceStyle style = CreateStyle();
        Color color = Color;
        style.Color = NTTheme.Resolve(color.IsEmpty ? background : color);
        style.Highlight = _highlight;
        return style;
    }

    private protected static T Defined<T>(T value) where T : struct, Enum
        => Enum.IsDefined(value) ? value : throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
}

/// <summary>The surface of a <see cref="MetalMaterial"/>.</summary>
public enum MetalFinish
{
    /// <summary>Fine horizontal scratches and a soft light.</summary>
    Brushed,

    /// <summary>Smooth, with the reflection of a horizon.</summary>
    Polished,
}

/// <summary>A plate of metal; steel by default.</summary>
public class MetalMaterial : OpaqueMaterial
{
    private MetalFinish _finish;

    /// <summary>Brushed or polished.</summary>
    [DefaultValue(MetalFinish.Brushed)]
    public MetalFinish Finish
    {
        get => _finish;
        set => Change(ref _finish, Defined(value));
    }

    private protected override SurfaceStyle CreateStyle() => new MetalStyle { Polished = _finish == MetalFinish.Polished };
}

/// <summary>A board of wood with its grain along it; oak by default.</summary>
public class WoodMaterial : OpaqueMaterial
{
    private protected override SurfaceStyle CreateStyle() => new WoodStyle();
}

/// <summary>Woven carbon fiber under a clear coat; dark gray by default.</summary>
public class CarbonFiberMaterial : OpaqueMaterial
{
    private protected override SurfaceStyle CreateStyle() => new CarbonFiberStyle();
}

/// <summary>Leather with a fine grain; saddle brown by default.</summary>
public class LeatherMaterial : OpaqueMaterial
{
    private bool _stitched;

    /// <summary>Whether a seam runs along the edge.</summary>
    [DefaultValue(false)]
    public bool Stitched
    {
        get => _stitched;
        set => Change(ref _stitched, value);
    }

    private protected override SurfaceStyle CreateStyle() => new LeatherStyle { Stitched = _stitched };
}

/// <summary>A sheet of slightly rough, matte paper; warm white by default.</summary>
public class PaperMaterial : OpaqueMaterial
{
    private protected override SurfaceStyle CreateStyle() => new PaperStyle();
}

/// <summary>The stone of a <see cref="StoneMaterial"/>.</summary>
public enum StoneKind
{
    /// <summary>Polished, with veins; white by default.</summary>
    Marble,

    /// <summary>Split, with fine layers; dark gray by default.</summary>
    Slate,

    /// <summary>Cast, with pores and stains; gray by default.</summary>
    Concrete,
}

/// <summary>A slab of marble, slate or concrete.</summary>
public class StoneMaterial : OpaqueMaterial
{
    private StoneKind _kind;

    /// <summary>Which stone it is.</summary>
    [DefaultValue(StoneKind.Marble)]
    public StoneKind Kind
    {
        get => _kind;
        set => Change(ref _kind, Defined(value));
    }

    private protected override SurfaceStyle CreateStyle() => new StoneStyle
    {
        Pattern = _kind switch { StoneKind.Slate => StonePattern.Slate, StoneKind.Concrete => StonePattern.Concrete, _ => StonePattern.Marble },
    };
}

/// <summary>The surface of a <see cref="PlasticMaterial"/>.</summary>
public enum PlasticFinish
{
    /// <summary>With the reflection of a lamp.</summary>
    Glossy,

    /// <summary>Without a reflection.</summary>
    Matte,
}

/// <summary>A piece of plastic; blue by default.</summary>
public class PlasticMaterial : OpaqueMaterial
{
    private PlasticFinish _finish;

    /// <summary>Glossy or matte.</summary>
    [DefaultValue(PlasticFinish.Glossy)]
    public PlasticFinish Finish
    {
        get => _finish;
        set => Change(ref _finish, Defined(value));
    }

    private protected override SurfaceStyle CreateStyle() => new PlasticStyle { Matte = _finish == PlasticFinish.Matte };
}

/// <summary>
///  A soft surface of the color of what the control lies on, raised or pressed in: only light from the upper left and
///  shadow at the lower right show it.
/// </summary>
public class SoftMaterial : OpaqueMaterial
{
    private bool _pressed;

    /// <summary>Whether it is pressed in, and not raised.</summary>
    [DefaultValue(false)]
    public bool Pressed
    {
        get => _pressed;
        set => Change(ref _pressed, value);
    }

    // That of the parent.
    private protected override Color DefaultColor => Color.Empty;

    private protected override SurfaceStyle CreateStyle() => new SoftStyle { Pressed = _pressed };
}

/// <summary>A holographic foil that shines in all colors; silver by default.</summary>
public class HolographicMaterial : OpaqueMaterial
{
    private protected override SurfaceStyle CreateStyle() => new HolographicStyle();
}
