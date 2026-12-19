// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform.iOS;
using Foundation;

namespace GalleryMobile;

/// <summary>
///  The cold start deep link check (CI, tools/ios/coldlink.sh): another app (the Northwind sample's smoke run) opens
///  <c>winformsnt://gallery/device?smoke=cold</c> while the gallery is not running. iOS launches the gallery with the URL:
///  <see cref="DeviceAppLinks.LaunchUri"/> is set, <see cref="DeviceAppLinks.LinkReceived"/> reaches the handler
///  attached while the application initializes, and the main form opens the Device page. The result goes to
///  <c>Documents/coldlink/result.txt</c> with a screenshot, then the app exits.
/// </summary>
internal static class ColdLinkSmoke
{
    private static Uri? s_received;

    internal static void Attach() => Device.AppLinks.LinkReceived += (s, e) => s_received ??= e.Uri;

    internal static void OnMainFormShown(Form main)
    {
        if (Device.AppLinks.LaunchUri is not { } launch || !launch.Query.Contains("smoke=cold", StringComparison.Ordinal))
        {
            return;
        }

        System.Windows.Forms.Timer timer = new() { Interval = 2500 };
        timer.Tick += (s, e) =>
        {
            timer.Dispose();
            string documents = NSSearchPath.GetDirectories(NSSearchPathDirectory.DocumentDirectory, NSSearchPathDomain.User)[0];
            string directory = Path.Combine(documents, "coldlink");
            Directory.CreateDirectory(directory);
            bool devicePage = Application.OpenForms.Cast<Form>().Any(f => f is DevicePage);
            string startup = IOSPlatform.TimeToFirstFrame is { } total ? $"{total.TotalMilliseconds:F0} ms" : "unknown";
            string result = $"LaunchUri {launch}; LinkReceived {s_received?.ToString() ?? "(none)"}; Device page {(devicePage ? "open" : "not open")}; first frame {startup} after the process started ({IOSPlatform.CodeExecution})";
            Console.WriteLine($"COLDLINK: {result}");
            File.WriteAllText(Path.Combine(directory, "result.txt"), result + Environment.NewLine);
            File.WriteAllBytes(Path.Combine(directory, "coldlink.png"), WinFormsApplicationDelegate.Platform!.CaptureScreen());
            Environment.Exit(0);
        };
        timer.Start();
    }
}
