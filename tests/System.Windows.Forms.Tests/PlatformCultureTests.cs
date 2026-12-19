// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>The cultures of the platforms (<see cref="PlatformCulture"/>): POSIX locales, language tags, Linux environment.</summary>
public class PlatformCultureTests
{
    [Theory]
    [InlineData("de_DE.UTF-8", "de-DE")]
    [InlineData("de_DE@euro", "de-DE")]
    [InlineData("fr_CA.ISO-8859-1", "fr-CA")]
    [InlineData("pt_BR", "pt-BR")]
    [InlineData("zh_CN.UTF-8", "zh-CN")]
    [InlineData("zh_TW", "zh-TW")]
    [InlineData("sr_RS@latin", "sr-Latn-RS")]
    [InlineData("ja", "ja")]
    [InlineData("C", null)]
    [InlineData("C.UTF-8", null)]
    [InlineData("POSIX", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FromPosixLocale_MapsToCultures(string? locale, string? expected)
        => Assert.Equal(expected, PlatformCulture.FromPosixLocale(locale)?.Name);

    [Theory]
    [InlineData("de-CH", "de-CH")]
    [InlineData("zh-Hans-CN", "zh-Hans-CN")]
    [InlineData("zh-Hant-TW", "zh-Hant-TW")]
    [InlineData("es-419", "es-419")]
    [InlineData("pt_BR", "pt-BR")]
    [InlineData("en_US@rg=dezzzz", "en-US")]
    [InlineData("ja-JP-u-ca-japanese", "ja-JP")]
    [InlineData("iw-IL", "he-IL")]
    [InlineData("in-ID", "id-ID")]
    [InlineData("de-XY", "de")]
    [InlineData("und", null)]
    [InlineData("xx-YY", null)]
    [InlineData(null, null)]
    public void FromLanguageTag_MapsToCultures(string? tag, string? expected)
        => Assert.Equal(expected, PlatformCulture.FromLanguageTag(tag)?.Name);

    [Theory]
    [InlineData("LANG=de_DE.UTF-8", "de-DE", "de-DE")]
    [InlineData("LANG=en_US.UTF-8;LC_MESSAGES=fr_FR.UTF-8", "fr-FR", "en-US")]
    [InlineData("LANG=en_US.UTF-8;LC_TIME=de_AT.UTF-8", "en-US", "de-AT")]
    [InlineData("LANG=de_DE.UTF-8;LC_ALL=it_IT.UTF-8;LC_MESSAGES=fr_FR", "it-IT", "it-IT")]
    [InlineData("LANG=de_DE.UTF-8;LANGUAGE=ja:en", "ja", "de-DE")]
    [InlineData("LANG=de_DE.UTF-8;LANGUAGE=xx:pl_PL", "pl-PL", "de-DE")]
    [InlineData("LANG=C;LANGUAGE=ja", null, null)]
    [InlineData("", null, null)]
    public void FromPosixEnvironment_FollowsGettextPriorities(string variables, string? ui, string? format)
    {
        Dictionary<string, string> environment = variables.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Split('='))
            .ToDictionary(v => v[0], v => v[1]);
        Assert.Equal((ui, format), PlatformCulture.FromPosixEnvironment(name => environment.GetValueOrDefault(name)));
    }

    [Fact]
    public void Apply_ReplacesTheStartCultureButNotTheApplicationChoice()
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo? defaultUI = CultureInfo.DefaultThreadCurrentUICulture;
        CultureInfo? defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            // The culture .NET started with is replaced by the platform's languages, and again when they change.
            CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.InstalledUICulture;
            Assert.True(PlatformCulture.Apply("de-DE", "de-CH"));
            Assert.Equal("de-DE", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("de-CH", CultureInfo.CurrentCulture.Name);
            Assert.Equal("de-DE", CultureInfo.DefaultThreadCurrentUICulture?.Name);
            Assert.True(PlatformCulture.Apply("fr-FR", "fr-FR"));
            Assert.Equal("fr-FR", CultureInfo.CurrentUICulture.Name);

            // A culture the application set itself stays.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ja-JP");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ja-JP");
            Assert.False(PlatformCulture.Apply("it-IT", "it-IT"));
            Assert.Equal("ja-JP", CultureInfo.CurrentUICulture.Name);
            Assert.False(PlatformCulture.Apply(null, "unknown-language"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUI;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
        }
    }
}
