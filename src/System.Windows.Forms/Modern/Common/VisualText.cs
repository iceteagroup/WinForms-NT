// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  The built-in texts of the visual modern controls (ChipLabel, Avatar, ChartView, EmptyState...): the resource
///  strings <c>NTModern_&lt;key&gt;</c> of SR.resx, in the current UI culture (see docs/LOCALIZATION.md).
/// </summary>
internal static class VisualText
{
    /// <summary>
    ///  Returns <paramref name="value"/> when it is not null, otherwise the built-in text <paramref name="key"/> for the
    ///  current UI culture (or English).
    /// </summary>
    internal static string Get(string key, string? value) => value ?? ControlText.Get(key, null);

    /// <summary>Formats a "{0}" template, returning the template itself when it is not a valid format.</summary>
    internal static string Format(string template, params object?[] args)
    {
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }
}
