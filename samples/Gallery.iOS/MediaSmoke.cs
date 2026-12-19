// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The media part of the gallery's smoke run (docs/MEDIA.md): the Media page plays the generated color bars clip with
///  AVFoundation (<see cref="MediaPage.RunSelfTestAsync"/>: opened, playing, a decoded frame with the SMPTE bars), then a
///  screenshot. Its result is logged as MEDIATEST PASSED/FAILED but does not fail the run yet: the AVFoundation backend
///  of iOS has not been run on a simulator so far (WINFORMS_NT_SMOKE_MEDIA_STRICT=1 makes a failure fail the run).
/// </summary>
internal static class MediaSmoke
{
    internal static async Task RunAsync(Form main)
    {
        if (main is not MainForm gallery)
        {
            Smoke.Fail("media: the main form is not the gallery");
            return;
        }

        MediaPage.LogSink = text => Smoke.Log($"media: {text}");
        MediaPage page = gallery.ShowMediaPage();
        List<string> failures = await page.RunSelfTestAsync(Smoke.Delay);
        if (System.Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE_MEDIA_STRICT") == "1")
        {
            foreach (string failure in failures)
            {
                Smoke.Fail($"media: {failure}");
            }
        }

        await Smoke.Shot("media-page", system: false);
        page.Close();
        await Smoke.Delay(300);
    }
}
