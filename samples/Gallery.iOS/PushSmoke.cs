// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms.Devices;
using Foundation;
using ObjCRuntime;
using UserNotifications;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of push notifications (<see cref="Device.PushNotifications"/>, APNs): the registration (a token when
///  the simulator can register, else the error, reported but not a failure: it depends on the host Mac), a push sent with
///  <c>xcrun simctl push</c> while the app is in the foreground (<c>MessageReceived</c> with the custom data), one sent
///  while it is in the background with a tap on its banner (<c>NotificationTapped</c>; when no tool can tap, the
///  notification center delegate is called with a response to the delivered notification, and the log says so), and a
///  data-only push (<c>content-available</c>, reported only). Needs the notification authorization (granted by
///  <see cref="NotificationSmoke"/> before).
/// </summary>
internal static class PushSmoke
{
    internal static async Task RunAsync()
    {
        DevicePushNotifications push = Device.PushNotifications;
        Smoke.Check(push.IsSupported && push.Service == "APNs", $"push notifications: supported {push.IsSupported}, service {push.Service}");

        // The registration: a token, or the reason (no aps-environment entitlement, no APNs in the simulator...).
        string? failure = null;
        string? changed = null;
        push.RegistrationFailed += (s, e) => failure = e.Error;
        push.TokenChanged += (s, e) => changed = e.Token;
        Task<string?> registration = push.RegisterAsync();
        bool answered = await Smoke.WaitFor(() => registration.IsCompleted, 20000);
        string? token = answered ? registration.Result : null;
        Smoke.Log(token is not null
            ? $"PUSH-RESULT: registered with APNs, token {token[..Math.Min(8, token.Length)]}... ({token.Length / 2} bytes), TokenChanged {(changed == token ? "raised" : "not raised")}"
            : $"PUSH-RESULT: registration {(answered ? "failed" : "not answered in 20 s")}: {failure ?? push.LastError ?? "(no error)"}");
        if (token is not null)
        {
            Smoke.Check(token.All(Uri.IsHexDigit), "the APNs token is not hexadecimal");
            Smoke.Check(push.Token == token && push.IsRegistered, "the token was not kept");
        }

        PermissionStatus status = Device.Permissions.Check(PermissionType.Notifications);
        if (status != PermissionStatus.Granted)
        {
            Smoke.Log($"PUSH-RESULT: notifications {status}, delivery not verified");
            return;
        }

        PushNotificationEventArgs? received = null;
        PushNotificationEventArgs? tapped = null;
        void OnReceived(object? s, PushNotificationEventArgs e) => received = e;
        void OnTapped(object? s, PushNotificationEventArgs e) => tapped = e;
        push.MessageReceived += OnReceived;
        push.NotificationTapped += OnTapped;
        try
        {
            // In the foreground: the notification center delegate raises MessageReceived; the banner shows too.
            bool sent = await SendAsync("push-foreground", """{"aps":{"alert":{"title":"WinForms-NT push","body":"Pushed while the app is in the foreground"},"sound":"default"},"order":"42","meta":{"source":"simctl"}}""");
            bool shown = await Smoke.WaitFor(() => received is not null, 10000);
            Smoke.Log(shown
                ? $"PUSH-RESULT: foreground push received: \"{received!.Title}\" / \"{received.Body}\", order {received.Data.GetValueOrDefault("order")}, meta {received.Data.GetValueOrDefault("meta")}"
                : $"PUSH-RESULT: the foreground push was not received (simctl push {(sent ? "ran" : "unavailable")})");
            if (sent)
            {
                Smoke.Check(shown && received?.Data.GetValueOrDefault("order") == "42" && received.Title == "WinForms-NT push", "the foreground push was not received with its data");
                await Smoke.Delay(700);
                await Smoke.SystemShot("push-banner");
            }

            // In the background: the CI script opens Settings, pushes, takes a screenshot of the banner and taps it.
            tapped = null;
            WritePayload("push-background", """{"aps":{"alert":{"title":"WinForms-NT push","body":"Pushed while the app is in the background"}},"order":"43"}""");
            bool background = await Smoke.SimulatorCommand("push-background", "pushbackground push-background.apns 4 Pushed while the app is in the background");
            await Smoke.WaitFor(() => tapped is not null, 6000);
            if (tapped is not null)
            {
                Smoke.Log($"PUSH-RESULT: background push banner tapped (real tap), NotificationTapped order {tapped.Data.GetValueOrDefault("order")}");
            }
            else if (background)
            {
                bool simulated = SimulateTap("43");
                await Smoke.WaitFor(() => tapped is not null, 3000);
                Smoke.Log($"PUSH-RESULT: tap simulated through the notification center delegate ({(simulated ? "called" : "the push was not delivered")}), NotificationTapped {(tapped is null ? "none" : $"order {tapped.Data.GetValueOrDefault("order")}")}");
            }

            if (background)
            {
                Smoke.Check(tapped?.Data.GetValueOrDefault("order") == "43", "NotificationTapped was not raised for the background push");
            }

            // A data-only push: application:didReceiveRemoteNotification:fetchCompletionHandler: (reported only).
            received = null;
            await SendAsync("push-data", """{"aps":{"content-available":1},"sync":"orders"}""");
            bool data = await Smoke.WaitFor(() => received is not null, 6000);
            Smoke.Log($"PUSH-RESULT: data-only push {(data ? $"received (sync {received!.Data.GetValueOrDefault("sync")}, alert {received.Message.HasAlert})" : "not received")}");
        }
        finally
        {
            push.MessageReceived -= OnReceived;
            push.NotificationTapped -= OnTapped;
        }

        if (token is not null)
        {
            await push.UnregisterAsync();
            Smoke.Log($"push: unregistered, token {push.Token ?? "forgotten"}");
        }
    }

    /// <summary>Writes the APNs payload <paramref name="name"/>.apns into Documents/smoke, where the CI script reads it.</summary>
    private static void WritePayload(string name, string json)
        => File.WriteAllText(Path.Combine(Smoke.Directory, name + ".apns"), json);

    /// <summary>Sends a payload with <c>xcrun simctl push</c> (the CI script). Returns whether a script answered.</summary>
    private static Task<bool> SendAsync(string name, string json)
    {
        WritePayload(name, json);
        return Smoke.SimulatorCommand(name, $"push {name}.apns");
    }

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendResponse(IntPtr receiver, IntPtr selector, IntPtr notification, IntPtr action);

    /// <summary>
    ///  Calls the notification center delegate as a tap on the delivered push notification whose <c>order</c> is
    ///  <paramref name="order"/> would, with a default action response made by UserNotifications itself.
    /// </summary>
    private static bool SimulateTap(string order)
    {
        UNNotification[] delivered = UNUserNotificationCenter.Current.GetDeliveredNotificationsAsync().GetAwaiter().GetResult();
        UNNotification? notification = delivered.FirstOrDefault(n => n.Request.Content.UserInfo["order"]?.ToString() == order);
        Smoke.Log($"push: {delivered.Length} delivered, the background push {(notification is null ? "missing" : "found")}");
        if (notification is null || UNUserNotificationCenter.Current.Delegate is not { } centerDelegate)
        {
            return false;
        }

        Class responseClass = new("UNNotificationResponse");
        Selector create = new("responseWithNotification:actionIdentifier:");
        IntPtr handle = SendResponse(responseClass.Handle, create.Handle, notification.Handle, ((NSString)"com.apple.UNNotificationDefaultActionIdentifier").Handle);
        if (Runtime.GetNSObject<UNNotificationResponse>(handle) is not { } response)
        {
            return false;
        }

        centerDelegate.DidReceiveNotificationResponse(UNUserNotificationCenter.Current, response, () => { });
        return true;
    }
}
