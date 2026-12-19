// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms;

/// <summary>What a browser says about itself and the page it shows (<see cref="Browser"/>).</summary>
/// <param name="UserAgent">The browser's user agent string (<c>navigator.userAgent</c>).</param>
/// <param name="Url">The address of the page (<c>location.href</c>).</param>
/// <param name="Referrer">The page that linked to it (<c>document.referrer</c>), or empty.</param>
/// <param name="OperatingSystem">
///  The operating system the browser reports (<c>navigator.userAgentData.platform</c>, else <c>navigator.platform</c>):
///  "Windows", "macOS", "Android", "iPhone", "Linux x86_64"...
/// </param>
/// <param name="Languages">The user's languages, the preferred first (<c>navigator.languages</c>).</param>
/// <param name="TimeZone">The IANA time zone of the browser (<c>Intl.DateTimeFormat().resolvedOptions().timeZone</c>).</param>
/// <param name="IsMobile">Whether the browser says it runs on a phone or a tablet.</param>
/// <param name="Features">
///  The device features the browser has: "vibrate" (<c>navigator.vibrate</c>), "share" (<c>navigator.share</c>),
///  "geolocation" (<c>navigator.geolocation</c>).
/// </param>
public sealed record BrowserInfo(
    string UserAgent,
    string Url,
    string Referrer,
    string OperatingSystem,
    IReadOnlyList<string> Languages,
    string TimeZone,
    bool IsMobile,
    IReadOnlyList<string> Features)
{
    /// <summary>Nothing known (not in a browser).</summary>
    public static BrowserInfo Empty { get; } = new("", "", "", "", [], "", false, []);

    /// <summary>Whether the browser has the device feature <paramref name="name"/> (see <see cref="Features"/>).</summary>
    public bool Has(string name) => Features.Contains(name);

    /// <summary>The info a page sends as JSON: {"ua", "url", "ref", "os", "langs", "tz", "mobile"}.</summary>
    internal static BrowserInfo FromJson(System.Text.Json.JsonElement json)
    {
        string Text(string name) => json.ValueKind == System.Text.Json.JsonValueKind.Object && json.TryGetProperty(name, out System.Text.Json.JsonElement value)
            && value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? "" : "";

        List<string> Texts(string name)
        {
            List<string> list = [];
            if (json.ValueKind == System.Text.Json.JsonValueKind.Object && json.TryGetProperty(name, out System.Text.Json.JsonElement array)
                && array.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                list.AddRange(array.EnumerateArray().Where(l => l.ValueKind == System.Text.Json.JsonValueKind.String).Select(l => l.GetString()!));
            }

            return list;
        }

        bool mobile = json.ValueKind == System.Text.Json.JsonValueKind.Object && json.TryGetProperty("mobile", out System.Text.Json.JsonElement m)
            && m.ValueKind == System.Text.Json.JsonValueKind.True;
        return new(Text("ua"), Text("url"), Text("ref"), Text("os"), Texts("langs"), Text("tz"), mobile, Texts("caps"));
    }

    /// <summary>The culture of the user's preferred language, or <see langword="null"/>.</summary>
    internal CultureInfo? Culture()
    {
        foreach (string language in Languages)
        {
            try
            {
                return CultureInfo.GetCultureInfo(language);
            }
            catch (CultureNotFoundException)
            {
            }
        }

        return null;
    }

    /// <summary>The browser's time zone, or <see langword="null"/> when this system does not know it.</summary>
    internal TimeZoneInfo? FindTimeZone()
    {
        if (TimeZone.Length == 0)
        {
            return null;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}

/// <summary>A script run in the page (<see cref="Browser.EvalAsync"/>) threw, or its value could not be serialized.</summary>
public sealed class BrowserScriptException(string message) : Exception(message);
