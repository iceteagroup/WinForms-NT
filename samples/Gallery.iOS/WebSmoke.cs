// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The web view part of the gallery's smoke run: the WebBrowser page on WKWebView (<see cref="WebPage.RunSelfTestAsync"/>:
///  a page from DocumentText, window.external both ways, InvokeScript, file pages, a link, GoBack, the engine snapshot),
///  then a simulator screenshot (the platform's own screenshot does not contain the WKWebView, which WebKit composites
///  out of process).
/// </summary>
internal static class WebSmoke
{
    internal static async Task RunAsync(Form main)
    {
        if (main is not MainForm gallery)
        {
            Smoke.Fail("web view: the main form is not the gallery");
            return;
        }

        WebPage.LogSink = text => Smoke.Log($"web: {text}");
        WebPage page = gallery.ShowWebPage();
        List<string> failures = await page.RunSelfTestAsync(Smoke.Delay);
        foreach (string failure in failures)
        {
            Smoke.Fail($"web view: {failure}");
        }

        await Smoke.Shot("web-page");
        page.Close();
        await Smoke.Delay(300);
    }
}
