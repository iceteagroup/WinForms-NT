// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Devices;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of the second batch of device features on the Device page: the contact picker (a contact of the
///  simulator is tapped with idb), biometrics (Face ID/Touch ID enrolled and matched through the simulator's
///  BiometricKit notifications), the barcode reader (no camera in the simulator; Vision reads a generated QR code),
///  e-mail, SMS and dialer (the simulator has no mail account, no messaging and no phone: their fallbacks), Apple Maps
///  (the app comes back after a screenshot of Maps), vibration and haptics.
/// </summary>
internal static class CommunicationSmoke
{
    private static bool SystemShots => Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE_SYSTEM_SHOTS") == "1";

    internal static async Task RunAsync(Form page, FlowLayoutPanel flow, TextBox log)
    {
        Smoke.Log($"Batch 2: contacts {Device.Contacts.IsSupported}, biometrics {Device.Authentication.Kind}/{Device.Authentication.Availability}, scanner {Device.BarcodeScanner.IsSupported} (needs decoder {Device.BarcodeScanner.NeedsDecoder}), e-mail {Device.Email.IsComposeSupported}, SMS {Device.Sms.IsComposeSupported}, dialer {Device.PhoneDialer.IsSupported}, vibration {Device.Vibration.IsSupported}, haptics {Device.HapticFeedback.IsSupported}");
        Smoke.Check(Device.Contacts.IsSupported && Device.Authentication.IsSupported && Device.Email.IsSupported && Device.Sms.IsSupported, "a batch 2 module is missing on iOS");

        async Task<string> Click(string text, string waitFor, int milliseconds = 10000)
        {
            Button button = Smoke.Find<Button>(page, text);
            flow.ScrollControlIntoView(button);
            await Smoke.Delay(200);
            int start = log.TextLength;
            button.PerformClick();
            await Smoke.WaitFor(() => log.Text.IndexOf(waitFor, start, StringComparison.Ordinal) >= 0, milliseconds);
            return log.Text[start..];
        }

        // Contacts: the picker of the system; idb taps a contact of the simulator (else the picker is dismissed).
        Smoke.After(0, async () =>
        {
            bool presented = await Smoke.WaitFor(() => Smoke.Platform.IsPresenting, 5000);
            Smoke.Check(presented, "the contact picker was not presented");
            await Smoke.Delay(1500);
            await Smoke.SimulatorCommand("contact-picker", "tap John Appleseed@130,313");
            if (!await Smoke.WaitFor(() => !Smoke.Platform.IsPresenting, 6000))
            {
                Smoke.Log("contact picker: nothing was tapped, dismissing");
                Smoke.Platform.DismissPresented();
            }
        });
        Contact? contact = await Device.Contacts.PickContactAsync();
        Smoke.Log(contact is null
            ? "Contact: none (cancelled)"
            : $"Contact: {contact.DisplayName}; phones {string.Join(", ", contact.Phones.Select(p => $"{p.PhoneNumber} [{p.Label}]"))}; e-mails {string.Join(", ", contact.Emails)}; photo {contact.PhotoPath is not null}");
        await Smoke.WaitFor(() => !Smoke.Platform.IsPresenting, 3000);

        // Biometrics: not enrolled, then enrolled (Face ID on the iPhone, Touch ID on the iPad) and matched.
        BiometricAvailability before = Device.Authentication.Availability;
        string notEnrolled = await Click("Biometrics", "Biometrics: ", 5000);
        Smoke.Log($"Biometrics before enrolling: {before}; {notEnrolled.Trim().Replace(Environment.NewLine, " | ")}");
        await Smoke.Shot("biometrics-not-enrolled", system: false);
        if (await Smoke.SimulatorCommand("enroll", "biometric enroll"))
        {
            await Smoke.WaitFor(() => Device.Authentication.Availability != before, 5000);
            Smoke.Log($"Biometrics after enrolling: kind {Device.Authentication.Kind}, {Device.Authentication.Availability}");
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
            Task<BiometricResult> authentication = Device.Authentication.AuthenticateAsync("Unlock the Device page (smoke run)", "WinForms-NT", timeout.Token);
            await Smoke.Delay(2000);

            // The first Face ID use asks for the permission (NSFaceIDUsageDescription): idb taps OK.
            if (Device.Authentication.Kind == BiometricKind.Face)
            {
                await Smoke.SimulatorCommand("faceid-permission", "tap OK");
                await Smoke.Delay(1500);
            }

            await Smoke.SimulatorCommand("biometric-prompt", "biometric match");
            await Smoke.WaitFor(() => authentication.IsCompleted, 10000);
            if (!authentication.IsCompleted)
            {
                await timeout.CancelAsync();
                await Smoke.WaitFor(() => authentication.IsCompleted, 5000);
            }

            Smoke.Check(authentication.IsCompleted, "AuthenticateAsync did not complete");
            Smoke.Log($"Biometrics: {(authentication.IsCompleted ? authentication.Result.ToString() : "pending")}");

            // A prompt cancelled by the application.
            using CancellationTokenSource cancel = new();
            Task<BiometricResult> cancelled = Device.Authentication.AuthenticateAsync("Cancelled by the smoke run", cancellationToken: cancel.Token);
            await Smoke.Delay(1500);
            await Smoke.SystemShot("biometric-prompt-before-cancel");
            await cancel.CancelAsync();
            await Smoke.WaitFor(() => cancelled.IsCompleted, 5000);
            Smoke.Check(cancelled.IsCompleted && cancelled.Result == BiometricResult.Canceled, $"a cancelled prompt returned {(cancelled.IsCompleted ? cancelled.Result : "nothing")}");
            await Smoke.Delay(800);
        }

        // Barcodes: no camera in the simulator (the scanner is unsupported); Vision reads a generated QR code.
        Smoke.Log($"Scanner: supported {Device.BarcodeScanner.IsSupported}, camera {Device.Media.CaptureSupported}");
        if (!Device.BarcodeScanner.IsSupported)
        {
            try
            {
                _ = Device.BarcodeScanner.ScanAsync();
                Smoke.Fail("ScanAsync without a camera did not throw");
            }
            catch (PlatformNotSupportedException ex)
            {
                Smoke.Log($"ScanAsync: {ex.Message}");
            }
        }

        string decoded = await Click("Decode QR image", "Decode: ", 20000);
        Smoke.Log($"Decode QR image: {decoded.Trim()}");
        await Smoke.Shot("barcode-decode-image", system: false);

        // E-mail and SMS: no mail account and no messaging in the simulator; their link fallbacks.
        Smoke.Log($"E-mail: compose {Device.Email.IsComposeSupported}, mailto {await Device.Launcher.CanOpenAsync("mailto:someone@example.com")}");
        if (Device.Email.IsComposeSupported)
        {
            await Away("email", 5, () => Device.Email.ComposeAsync("Hello", "From the smoke run.", "someone@example.com"));
        }
        else
        {
            Smoke.Log($"E-mail: {(await Click("Send e-mail", "E-mail: F", 8000)).Trim().Replace(Environment.NewLine, " | ")}");
        }

        if (Device.Sms.IsComposeSupported)
        {
            await Away("sms", 5, () => Device.Sms.ComposeAsync("From the smoke run", "+15550100"));
        }
        else
        {
            Smoke.Log($"SMS: {(await Click("Send SMS", "SMS: F", 8000)).Trim().Replace(Environment.NewLine, " | ")}");
        }

        if (Device.PhoneDialer.IsSupported)
        {
            await Away("dialer", 4, () => Device.PhoneDialer.OpenAsync("+1 555 0100"));
        }
        else
        {
            Smoke.Log($"Dialer: {(await Click("Phone dialer", "Dialer: F", 8000)).Trim().Replace(Environment.NewLine, " | ")}");
        }

        await Smoke.Shot("communication-fallbacks", system: false);

        // Apple Maps is another app: going there sends the gallery to the background, where its timers stop, and the scripted
        // run never resumes (runs 22 and 23: Maps opened at the Colosseum, then the run hung). Opening Maps was verified
        // there and its links are unit-tested (NTMapLinks), so the run only checks that maps can be opened.
        Smoke.Log($"Maps: supported {Device.Map.IsSupported}");
        Smoke.Check(Device.Map.IsSupported, "Maps: not supported");

        // Vibration and haptics: iPhone only (the simulator does not vibrate; the calls must not fail).
        if (Device.Vibration.IsSupported)
        {
            Device.Vibration.Vibrate(300);
            Device.HapticFeedback.Perform(HapticFeedbackType.Success);
            Device.HapticFeedback.Perform(HapticFeedbackType.Click);
            Device.HapticFeedback.Perform(HapticFeedbackType.Selection);
            Smoke.Log("Vibration and haptics performed");
        }
        else
        {
            Smoke.Check(Assert<PlatformNotSupportedException>(() => Device.Vibration.Vibrate(300)), "Vibrate on a device without a motor did not throw");
            Smoke.Log("Vibration and haptics: not supported on this device");
        }
    }

    private static bool Assert<T>(Action action) where T : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (T)
        {
            return true;
        }
    }

    /// <summary>
    ///  Opens another app with <paramref name="open"/>: the CI script takes a screenshot of it after
    ///  <paramref name="seconds"/> and brings the gallery back (<c>xcrun simctl launch</c>).
    /// </summary>
    private static async Task Away(string name, int seconds, Func<Task<bool>> open)
    {
        if (!SystemShots)
        {
            Smoke.Log($"{name}: not opened (no CI script to bring the app back)");
            return;
        }

        string request = Path.Combine(Smoke.Directory, "requests", "b2-" + name);
        File.WriteAllText(request, $"cmd:away {seconds}\n");
        await Smoke.Delay(700);
        Task<bool> opened = open();
        bool back = await Smoke.WaitFor(() => File.Exists(request + ".done"), (seconds + 30) * 1000);
        await Smoke.WaitFor(() => opened.IsCompleted, 5000);
        Smoke.Log($"{name}: opened {(opened.IsCompleted ? opened.Result.ToString() : "pending")}, back {back}");
        Smoke.Check(opened.IsCompleted && opened.Result, $"{name}: the app was not opened");
        await Smoke.Delay(1000);
    }
}
