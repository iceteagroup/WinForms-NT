// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  Provides methods and fields to manage the input language. WinForms-NT does not switch keyboard layouts (the
///  platform does): an input language is identified by a culture, and the current one is the UI culture.
/// </summary>
public sealed class InputLanguage
{
    private static InputLanguage? s_current;

    private InputLanguage(CultureInfo culture)
    {
        Culture = culture;
        Handle = (nint)culture.KeyboardLayoutId;
    }

    /// <summary>The culture of the input language.</summary>
    public CultureInfo Culture { get; }

    /// <summary>The input language identifier (the keyboard layout id of the culture). There is no native handle.</summary>
    public IntPtr Handle { get; }

    /// <summary>The name of the keyboard layout (the culture's display name).</summary>
    public string LayoutName => Culture.DisplayName;

    public static InputLanguage CurrentInputLanguage
    {
        get => s_current ?? DefaultInputLanguage;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            s_current = value;
        }
    }

    public static InputLanguage DefaultInputLanguage => new(CultureInfo.CurrentUICulture);

    public static InputLanguageCollection InstalledInputLanguages => new([DefaultInputLanguage]);

    public static InputLanguage? FromCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return new InputLanguage(culture);
    }

    public override bool Equals(object? value) => value is InputLanguage other && other.Culture.Equals(Culture);

    public override int GetHashCode() => Culture.GetHashCode();
}
