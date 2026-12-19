// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Drawing;

namespace System.Windows.Forms;
internal static class ModernCompatibilityExtensions
{
    internal static bool IsDefined<T>(this T value) where T : struct, Enum
    {
        return Enum.IsDefined(typeof(T), value);
    }

    internal static bool IsFinite(this double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static T ParseEnum<T>(string value, bool ignoreCase = false) where T : struct, Enum
    {
        return (T)Enum.Parse(typeof(T), value, ignoreCase);
    }

    internal static void ThrowIfNull(object value, string paramName)
    {
        if (value == null) throw new ArgumentNullException(paramName);
    }

    internal static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
    {
        if (dictionary.ContainsKey(key)) return false;
        dictionary.Add(key, value);
        return true;
    }

    internal static int Clamp(int value, int min, int max)
    {
        if (min > max) throw new ArgumentException("Minimum cannot exceed maximum.");
        return value < min ? min : value > max ? max : value;
    }

    internal static long Clamp(long value, long min, long max)
    {
        if (min > max) throw new ArgumentException("Minimum cannot exceed maximum.");
        return value < min ? min : value > max ? max : value;
    }

    internal static double Clamp(double value, double min, double max)
    {
        if (min > max) throw new ArgumentException("Minimum cannot exceed maximum.");
        return value < min ? min : value > max ? max : value;
    }

    internal static double Log2(double value)
    {
        return Math.Log(value, 2);
    }
}

internal sealed class ModernReferenceEqualityComparer : IEqualityComparer<object>
{
    internal static readonly ModernReferenceEqualityComparer Instance = new ModernReferenceEqualityComparer();

    private ModernReferenceEqualityComparer() { }

    public new bool Equals(object x, object y) => ReferenceEquals(x, y);

    public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
}
