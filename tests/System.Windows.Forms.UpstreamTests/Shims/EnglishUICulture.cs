// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit.v3;

[assembly: System.Windows.Forms.UpstreamTests.EnglishUICulture]

namespace System.Windows.Forms.UpstreamTests;

/// <summary>
///  The upstream tests expect the English resource strings ("(none)", exception messages): every test runs with the
///  en-US user interface culture, whatever the language of the machine, so that the satellite assemblies of
///  System.Windows.Forms (docs/LOCALIZATION.md) do not change what they see. dotnet/winforms runs them on English
///  machines.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class EnglishUICultureAttribute : BeforeAfterTestAttribute
{
    private CultureInfo? _original;

    /// <summary>The theory data is computed when the tests are discovered, before any test: English too.</summary>
    [ModuleInitializer]
    internal static void SetDefault()
        => CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (_original is not null)
        {
            CultureInfo.CurrentUICulture = _original;
        }
    }
}
