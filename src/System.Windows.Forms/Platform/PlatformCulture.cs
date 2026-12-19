// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The user interface language and the formats of the user, as the platform reports them, applied to
///  <see cref="CultureInfo.CurrentUICulture"/> (the resources: texts of the dialogs, satellite assemblies) and
///  <see cref="CultureInfo.CurrentCulture"/> (number, date and time formats). .NET already follows the user on Windows
///  and reads LANG/LC_ALL on Unix; a backend calls <see cref="Apply"/> where .NET does not see the user's choice: the
///  preferred languages of macOS, iOS and Android (an application started from the Finder has no LANG), LANGUAGE and
///  LC_MESSAGES on Linux, and a language changed while the application runs. See docs/LOCALIZATION.md.
/// </summary>
public static class PlatformCulture
{
    private static CultureInfo? s_appliedUI;
    private static CultureInfo? s_appliedFormat;

    /// <summary>
    ///  Makes <paramref name="uiLanguage"/> (a BCP 47 language tag or a POSIX locale: "de-CH", "zh-Hans-CN", "pt_BR")
    ///  the user interface culture and <paramref name="formatLocale"/> the formatting culture of the application, for
    ///  the calling (UI) thread and the threads it starts. A culture the application chose itself (set before) is kept:
    ///  only the culture .NET started with, or one applied here before, is replaced. Null or unknown names change
    ///  nothing. Returns whether a culture changed.
    /// </summary>
    public static bool Apply(string? uiLanguage, string? formatLocale)
    {
        bool changed = false;
        if (FromLanguageTag(uiLanguage) is { } ui && IsReplaceable(CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture, s_appliedUI)
            && !ui.Equals(CultureInfo.CurrentUICulture))
        {
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = ui;
            s_appliedUI = ui;
            changed = true;
        }

        if (FromLanguageTag(formatLocale) is { } format && IsReplaceable(CultureInfo.CurrentCulture, CultureInfo.InstalledUICulture, s_appliedFormat)
            && !format.Equals(CultureInfo.CurrentCulture))
        {
            CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = format;
            s_appliedFormat = format;
            changed = true;
        }

        return changed;
    }

    private static bool IsReplaceable(CultureInfo current, CultureInfo start, CultureInfo? applied)
        => current.Equals(applied) || current.Equals(start) || current.Equals(CultureInfo.InvariantCulture);

    /// <summary>
    ///  Applies the languages of the POSIX environment (Linux and the other Unix systems): the user interface language
    ///  from LANGUAGE (GNU gettext's priority list), LC_ALL, LC_MESSAGES or LANG, the formats from LC_ALL, LC_TIME or
    ///  LANG. .NET only reads LC_ALL and LANG.
    /// </summary>
    public static bool ApplyPosixEnvironment()
    {
        (string? ui, string? format) = FromPosixEnvironment(Environment.GetEnvironmentVariable);
        return Apply(ui, format);
    }

    /// <summary>
    ///  The user interface language and the format locale of a POSIX environment (<paramref name="getVariable"/>), as
    ///  culture names, null where the variables say nothing (unset, "C" or "POSIX").
    /// </summary>
    public static (string? UILanguage, string? FormatLocale) FromPosixEnvironment(Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        string? First(params string[] names) => names.Select(getVariable).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        string? messages = First("LC_ALL", "LC_MESSAGES", "LANG");
        string? format = FromPosixLocale(First("LC_ALL", "LC_TIME", "LANG"))?.Name;
        string? ui = FromPosixLocale(messages)?.Name;

        // LANGUAGE is a priority list ("de_AT:de:en"), ignored by gettext when the locale is "C".
        if (ui is not null && getVariable("LANGUAGE") is { Length: > 0 } languages)
        {
            ui = languages.Split(':', StringSplitOptions.RemoveEmptyEntries).Select(l => FromPosixLocale(l)?.Name).FirstOrDefault(n => n is not null) ?? ui;
        }

        return (ui, format);
    }

    /// <summary>
    ///  The culture of a POSIX locale name ("de_DE.UTF-8", "sr_RS@latin", "pt_BR"), null for "C", "POSIX" or a name
    ///  .NET does not know.
    /// </summary>
    public static CultureInfo? FromPosixLocale(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
        {
            return null;
        }

        string name = locale.Trim();
        string? modifier = null;
        int at = name.IndexOf('@');
        if (at >= 0)
        {
            modifier = name[(at + 1)..];
            name = name[..at];
        }

        int dot = name.IndexOf('.');
        if (dot >= 0)
        {
            name = name[..dot];
        }

        if (name.Length == 0 || name is "C" or "POSIX")
        {
            return null;
        }

        string[] parts = name.Split('_');
        string? script = modifier?.ToLowerInvariant() switch
        {
            "latin" => "Latn",
            "cyrillic" => "Cyrl",
            "devanagari" => "Deva",
            _ => null,
        };

        if (script is not null)
        {
            return FromLanguageTag(parts.Length > 1 ? $"{parts[0]}-{script}-{parts[1]}" : $"{parts[0]}-{script}") ?? FromLanguageTag(name);
        }

        return FromLanguageTag(name);
    }

    /// <summary>
    ///  The culture of a language tag as the platforms report it: BCP 47 ("de-CH", "zh-Hans-CN", "es-419"), with
    ///  underscores ("pt_BR"), Apple's extensions ("en_US@rg=dezzzz") or Java's legacy codes ("iw", "in", "ji"). A tag
    ///  .NET does not know falls back to its language ("de-XY" is "de"); null when even that is unknown.
    /// </summary>
    public static CultureInfo? FromLanguageTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        string name = tag.Trim().Replace('_', '-');
        int cut = name.IndexOfAny(['@', '.']);
        if (cut >= 0)
        {
            name = name[..cut];
        }

        // Unicode extensions ("-u-ca-japanese", "-u-rg-chzzzz"): not part of a .NET culture name.
        int extension = name.IndexOf("-u-", StringComparison.OrdinalIgnoreCase);
        if (extension >= 0)
        {
            name = name[..extension];
        }

        string[] parts = name.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[0] is "und" or "C" or "POSIX")
        {
            return null;
        }

        parts[0] = parts[0].ToLowerInvariant() switch
        {
            "iw" => "he",
            "in" => "id",
            "ji" => "yi",
            string language => language,
        };

        for (int count = parts.Length; count > 0; count--)
        {
            try
            {
                CultureInfo culture = CultureInfo.GetCultureInfo(string.Join('-', parts, 0, count), predefinedOnly: true);
                if (!culture.Equals(CultureInfo.InvariantCulture))
                {
                    return culture;
                }
            }
            catch (CultureNotFoundException)
            {
            }
        }

        return null;
    }
}
