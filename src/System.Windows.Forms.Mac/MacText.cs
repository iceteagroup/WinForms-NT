// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Resources;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The texts of the macOS backend (the application menu): resource strings of System.Windows.Forms (SR.resx, with
///  its satellite assemblies), in the current UI culture.
/// </summary>
internal static class MacText
{
    private static readonly ResourceManager s_resources = new("System.Windows.Forms.Resources.SR", typeof(Form).Assembly);

    /// <summary>The resource string <paramref name="name"/>, or <paramref name="fallback"/>.</summary>
    internal static string Get(string name, string fallback)
    {
        try
        {
            return s_resources.GetString(name) ?? fallback;
        }
        catch (MissingManifestResourceException)
        {
            return fallback;
        }
    }

    /// <summary>The resource string <paramref name="name"/> formatted with <paramref name="argument"/>.</summary>
    internal static string Format(string name, string fallback, string argument)
        => string.Format(CultureInfo.CurrentCulture, Get(name, fallback), argument);
}
