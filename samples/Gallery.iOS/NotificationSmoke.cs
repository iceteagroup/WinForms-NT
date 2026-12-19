// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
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
///  The smoke run of local notifications: the authorization (granted by the CI script before the launch, or by tapping
///  Allow on the prompt), a notification delivered in the foreground (<c>Presented</c>, banner), one scheduled while
///  the app is in the background (banner over another app) and its tap (<c>Responded</c>). The CI script taps with the
///  simulator's accessibility (tools/ios/tap.sh); when no tool can tap, the response is simulated by calling the
///  notification center delegate with a response to the delivered notification, and the log says so.
/// </summary>
internal static class NotificationSmoke
{
    internal static async Task RunAsync()
    {
        PermissionStatus status = Device.Permissions.Check(PermissionType.Notifications);
        Smoke.Log($"notifications: permission {status} at the start");
        if (status == PermissionStatus.Unknown)
        {
            // The prompt: the CI script taps Allow.
            Task<PermissionStatus> request = Device.Permissions.RequestAsync(PermissionType.Notifications);
            await Smoke.Delay(1500);
            await Smoke.SystemShot("notification-prompt");
            await Smoke.SimulatorCommand("allow-notifications", "tap Allow");
            await Smoke.WaitFor(() => request.IsCompleted, 8000);
            status = request.IsCompleted ? request.Result : Device.Permissions.Check(PermissionType.Notifications);
            Smoke.Log($"notifications: permission {status} after the prompt{(request.IsCompleted ? string.Empty : " (not answered)")}");
        }

        if (status != PermissionStatus.Granted)
        {
            Smoke.Log("NOTIFY-RESULT: not authorized, delivery not verified");
            return;
        }

        // Delivered in the foreground: the delegate's willPresent raises Presented, the banner shows.
        LocalNotificationEventArgs? presented = null;
        LocalNotificationEventArgs? responded = null;
        void OnPresented(object? s, LocalNotificationEventArgs e) => presented = e;
        void OnResponded(object? s, LocalNotificationEventArgs e) => responded = e;
        Device.LocalNotification.Presented += OnPresented;
        Device.LocalNotification.Responded += OnResponded;
        try
        {
            int id = Device.LocalNotification.Show("WinForms-NT", "Delivered while the app is in the foreground", data: "foreground");
            bool shown = await Smoke.WaitFor(() => presented is not null, 8000);
            Smoke.Log($"notifications: #{id} presented {shown} ({presented?.Data})");
            Smoke.Check(shown && presented?.Data == "foreground", "the foreground notification was not presented");
            await Smoke.Delay(700);
            await Smoke.SystemShot("notification-banner");
            int delivered = (await UNUserNotificationCenter.Current.GetDeliveredNotificationsAsync()).Length;
            Smoke.Log($"notifications: {delivered} delivered (notification center)");

            // A tap on the banner.
            bool tapped = await Smoke.SimulatorCommand("tap-banner", "tap Delivered while the app is in the foreground");
            await Smoke.WaitFor(() => responded is not null, 4000);
            Smoke.Log(responded is not null
                ? $"NOTIFY-RESULT: foreground banner tapped, Responded #{responded.Id} ({responded.Data})"
                : $"notifications: the banner was not tapped (tap tool {(tapped ? "ran" : "unavailable")})");

            // Scheduled while the app is in the background: the CI script opens Settings, waits for the banner, takes a
            // screenshot and taps it, which brings the app back with Responded.
            responded = null;
            int scheduled = Device.LocalNotification.Schedule("WinForms-NT", "Scheduled 4 seconds ago", DateTime.Now.AddSeconds(4), data: "scheduled");
            Smoke.Log($"notifications: #{scheduled} scheduled in 4 s; the app goes to the background");
            await Smoke.SimulatorCommand("background", "background 9 Scheduled 4 seconds ago");
            await Smoke.WaitFor(() => responded is not null, 6000);
            if (responded is not null)
            {
                Smoke.Log($"NOTIFY-RESULT: background banner tapped (real tap), Responded #{responded.Id} ({responded.Data})");
                Smoke.Check(responded.Data == "scheduled", "Responded did not carry the data of the scheduled notification");
                return;
            }

            // No tool could tap: the response goes through the same delegate method a tap calls.
            bool simulated = SimulateTap("scheduled");
            await Smoke.WaitFor(() => responded is not null, 3000);
            Smoke.Log($"NOTIFY-RESULT: tap simulated through the notification center delegate ({(simulated ? "called" : "not possible")}), Responded {(responded is null ? "none" : $"#{responded.Id} ({responded.Data})")}");
            Smoke.Check(responded?.Data == "scheduled", "Responded was not raised for the scheduled notification");
        }
        finally
        {
            Device.LocalNotification.Presented -= OnPresented;
            Device.LocalNotification.Responded -= OnResponded;
        }
    }

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendResponse(IntPtr receiver, IntPtr selector, IntPtr notification, IntPtr action);

    /// <summary>
    ///  Calls the notification center delegate as a tap on the delivered notification whose data is <paramref name="data"/>
    ///  would (<c>userNotificationCenter:didReceiveNotificationResponse:withCompletionHandler:</c>), with a default
    ///  action response made by UserNotifications itself.
    /// </summary>
    private static bool SimulateTap(string data)
    {
        UNNotification[] delivered = UNUserNotificationCenter.Current.GetDeliveredNotificationsAsync().GetAwaiter().GetResult();
        UNNotification? notification = delivered.FirstOrDefault(n => n.Request.Content.UserInfo["winformsnt.data"]?.ToString() == data);
        Smoke.Log($"notifications: {delivered.Length} delivered, the scheduled one {(notification is null ? "missing" : "found")}");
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
