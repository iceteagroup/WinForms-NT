// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  The radii of the four corners of a rectangle, in logical pixels (WPF's <c>System.Windows.CornerRadius</c>, with
///  integer values like <see cref="Padding"/>). Used by <see cref="WindowChrome.CornerRadius"/>, where a negative
///  corner means the radius of the theme (metric <c>Window.CornerRadius</c>).
/// </summary>
[TypeConverter(typeof(CornerRadiusConverter))]
[Serializable]
public struct CornerRadius : IEquatable<CornerRadius>
{
    /// <summary>The same radius on every corner.</summary>
    public CornerRadius(int uniformRadius)
    {
        TopLeft = TopRight = BottomRight = BottomLeft = uniformRadius;
    }

    /// <summary>A radius per corner, clockwise from the top left (the order of WPF).</summary>
    public CornerRadius(int topLeft, int topRight, int bottomRight, int bottomLeft)
    {
        TopLeft = topLeft;
        TopRight = topRight;
        BottomRight = bottomRight;
        BottomLeft = bottomLeft;
    }

    /// <summary>The radius of the top left corner.</summary>
    [RefreshProperties(RefreshProperties.All)]
    public int TopLeft { get; set; }

    /// <summary>The radius of the top right corner.</summary>
    [RefreshProperties(RefreshProperties.All)]
    public int TopRight { get; set; }

    /// <summary>The radius of the bottom right corner.</summary>
    [RefreshProperties(RefreshProperties.All)]
    public int BottomRight { get; set; }

    /// <summary>The radius of the bottom left corner.</summary>
    [RefreshProperties(RefreshProperties.All)]
    public int BottomLeft { get; set; }

    /// <summary>Whether the four corners have the same radius.</summary>
    [Browsable(false)]
    public readonly bool IsUniform => TopLeft == TopRight && TopLeft == BottomRight && TopLeft == BottomLeft;

    public readonly bool Equals(CornerRadius other)
        => TopLeft == other.TopLeft && TopRight == other.TopRight && BottomRight == other.BottomRight && BottomLeft == other.BottomLeft;

    public override readonly bool Equals([NotNullWhen(true)] object? obj) => obj is CornerRadius other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(TopLeft, TopRight, BottomRight, BottomLeft);

    public static bool operator ==(CornerRadius left, CornerRadius right) => left.Equals(right);

    public static bool operator !=(CornerRadius left, CornerRadius right) => !left.Equals(right);

    public override readonly string ToString() => $"{{TopLeft={TopLeft},TopRight={TopRight},BottomRight={BottomRight},BottomLeft={BottomLeft}}}";
}

/// <summary>Converts <see cref="CornerRadius"/> from and to "topLeft, topRight, bottomRight, bottomLeft" (or one radius).</summary>
public class CornerRadiusConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text)
        {
            return base.ConvertFrom(context, culture, value);
        }

        text = text.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        culture ??= CultureInfo.CurrentCulture;
        string[] parts = text.Split([culture.TextInfo.ListSeparator, ","], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        int[] values = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, culture, out values[i]))
            {
                values = [];
                break;
            }
        }

        return values.Length switch
        {
            1 => new CornerRadius(values[0]),
            4 => new CornerRadius(values[0], values[1], values[2], values[3]),
            _ => throw new ArgumentException(string.Format(SR.TextParseFailedFormat, text, "topLeft, topRight, bottomRight, bottomLeft"), nameof(value)),
        };
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (value is CornerRadius radius)
        {
            if (destinationType == typeof(string))
            {
                culture ??= CultureInfo.CurrentCulture;
                return string.Join($"{culture.TextInfo.ListSeparator} ", radius.TopLeft, radius.TopRight, radius.BottomRight, radius.BottomLeft);
            }

            if (destinationType == typeof(InstanceDescriptor))
            {
                return radius.IsUniform
                    ? new InstanceDescriptor(typeof(CornerRadius).GetConstructor([typeof(int)]), new object[] { radius.TopLeft })
                    : new InstanceDescriptor(
                        typeof(CornerRadius).GetConstructor([typeof(int), typeof(int), typeof(int), typeof(int)]),
                        new object[] { radius.TopLeft, radius.TopRight, radius.BottomRight, radius.BottomLeft });
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
    {
        ArgumentNullException.ThrowIfNull(propertyValues);
        try
        {
            return new CornerRadius(
                (int)propertyValues[nameof(CornerRadius.TopLeft)]!,
                (int)propertyValues[nameof(CornerRadius.TopRight)]!,
                (int)propertyValues[nameof(CornerRadius.BottomRight)]!,
                (int)propertyValues[nameof(CornerRadius.BottomLeft)]!);
        }
        catch (Exception ex) when (ex is InvalidCastException or NullReferenceException)
        {
            throw new ArgumentException(SR.PropertyValueInvalidEntry, nameof(propertyValues), ex);
        }
    }

    public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

    [RequiresUnreferencedCode(TrimmingConstants.TypeConverterGetPropertiesMessage)]
    public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object value, Attribute[]? attributes)
        => TypeDescriptor.GetProperties(typeof(CornerRadius), attributes)
            .Sort([nameof(CornerRadius.TopLeft), nameof(CornerRadius.TopRight), nameof(CornerRadius.BottomRight), nameof(CornerRadius.BottomLeft)]);

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;
}
