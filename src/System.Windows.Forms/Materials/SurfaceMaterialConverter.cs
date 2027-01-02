// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>Makes a <see cref="SurfaceMaterial"/> from its name, for the designer and XAML: Glass, Metal, Wood and so on.</summary>
internal sealed class SurfaceMaterialConverter : ExpandableObjectConverter
{
    private static readonly string[] s_names = 
    [
        "None", "Glass", "FrostedGlass", "Acrylic", "Metal", "Wood", "CarbonFiber", "Leather", "Paper", "Stone", "Plastic", "Soft", "Holographic",
    ];

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        => value is not string text ? base.ConvertFrom(context, culture, value) : text.Trim().ToUpperInvariant() switch
        {
            "" or "NONE" => null,
            "GLASS" => new GlassMaterial(),
            "FROSTEDGLASS" => new FrostedGlassMaterial(),
            "ACRYLIC" => new AcrylicMaterial(),
            "METAL" => new MetalMaterial(),
            "WOOD" => new WoodMaterial(),
            "CARBONFIBER" => new CarbonFiberMaterial(),
            "LEATHER" => new LeatherMaterial(),
            "PAPER" => new PaperMaterial(),
            "STONE" => new StoneMaterial(),
            "PLASTIC" => new PlasticMaterial(),
            "SOFT" => new SoftMaterial(),
            "HOLOGRAPHIC" => new HolographicMaterial(),
            _ => throw new FormatException($"{text} is not a material. Use {string.Join(", ", s_names)}."),
        };

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && value is null or SurfaceMaterial)
        {
            return value is not SurfaceMaterial material ? "None" : NameOf(material);
        }

        if (destinationType == typeof(InstanceDescriptor) && value is SurfaceMaterial instance)
        {
            return new InstanceDescriptor(instance.GetType().GetConstructor(Type.EmptyTypes), null, isComplete: false);
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    private static string NameOf(SurfaceMaterial material) => material.GetType().Name.Replace("Material", "", StringComparison.Ordinal);

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        => new(Array.ConvertAll(s_names, name => ConvertFrom(name)));
}
