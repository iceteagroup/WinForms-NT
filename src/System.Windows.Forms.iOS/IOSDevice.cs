// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;
using System.Windows.Forms.Devices;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The native device features of iOS (<see cref="IPlatformDevice"/>, exposed by <see cref="Device"/>). Everything runs
///  on the main thread, which is also the WinForms UI thread: system sheets and pickers are presented by the root view
///  controller and complete their tasks from their delegate callbacks, while the WinForms message loop keeps running.
/// </summary>
/// <remarks>
///  A sheet that is swiped away, or dismissed by <see cref="IOSPlatform.DismissPresented"/>, completes its task as
///  cancelled. Features that need a usage description in Info.plist (camera, photos, location) report
///  <see cref="PermissionStatus.Denied"/> when it is missing instead of letting iOS terminate the application.
/// </remarks>
internal sealed partial class IOSDevice : IPlatformDevice
{
    private readonly IOSPlatform _platform;
    private Action? _cancelPresented;

    internal IOSDevice(IOSPlatform platform)
    {
        _platform = platform;
        Permissions = new IOSPermissions(this);
        Launcher = new IOSLauncher(this);
        Sharing = new IOSSharing(this);
        Media = new IOSMedia(this);
        FilePicker = new IOSFilePicker(this);
        DateTimePicker = new IOSDateTimePicker(this);
        StatusBar = new IOSStatusBar(platform);
        SecureStorage = new IOSSecureStorage();
        Preferences = new IOSPreferences();
        FileSystem = new IOSFileSystem();
        Geolocation = new IOSGeolocation(this);
        LocalNotifications = new IOSNotifications(this);
        PushNotifications = new IOSPushNotifications();
        AppLinks = new IOSAppLinks();
        Contacts = new IOSContacts(this);
        Authentication = new IOSAuthentication();
        BarcodeScanner = new IOSBarcodeScanner(this);
        Email = new IOSEmail(this);
        Sms = new IOSSms(this);
        PhoneDialer = new IOSPhoneDialer();
        Map = new IOSMap();
        Vibration = new IOSVibration();
        HapticFeedback = new IOSHapticFeedback();
        Sensors = new IOSSensors();
        Flashlight = new IOSFlashlight();
        Geocoding = new IOSGeocoding();
        AppShortcuts = new IOSAppShortcuts();
        if (OperatingSystem.IsIOSVersionAtLeast(26) && IOSAI.IsPresent)
        {
            AI = new IOSAI();
        }
    }

    internal IOSPlatform Platform => _platform;

    public IOSPermissions Permissions { get; }

    public IOSLauncher Launcher { get; }

    public IOSSharing Sharing { get; }

    public IOSMedia Media { get; }

    public IOSFilePicker FilePicker { get; }

    public IOSDateTimePicker DateTimePicker { get; }

    public IOSStatusBar StatusBar { get; }

    public IOSSecureStorage SecureStorage { get; }

    public IOSPreferences Preferences { get; }

    public IOSFileSystem FileSystem { get; }

    public IOSGeolocation Geolocation { get; }

    public IOSNotifications LocalNotifications { get; }

    public IOSPushNotifications PushNotifications { get; }

    public IOSAppLinks AppLinks { get; }

    public IOSContacts Contacts { get; }

    public IOSAuthentication Authentication { get; }

    public IOSBarcodeScanner BarcodeScanner { get; }

    public IOSEmail Email { get; }

    public IOSSms Sms { get; }

    public IOSPhoneDialer PhoneDialer { get; }

    public IOSMap Map { get; }

    public IOSVibration Vibration { get; }

    public IOSHapticFeedback HapticFeedback { get; }

    public IOSSensors Sensors { get; }

    public IOSFlashlight Flashlight { get; }

    public IOSGeocoding Geocoding { get; }

    public IOSAppShortcuts AppShortcuts { get; }

    /// <summary>Apple Intelligence (iOS 26 or later), or <see langword="null"/>.</summary>
    public IPlatformAI? AI { get; }

    IPlatformPermissions? IPlatformDevice.Permissions => Permissions;

    IPlatformLauncher? IPlatformDevice.Launcher => Launcher;

    IPlatformSharing? IPlatformDevice.Sharing => Sharing;

    IPlatformMedia? IPlatformDevice.Media => Media;

    IPlatformFilePicker? IPlatformDevice.FilePicker => FilePicker;

    IPlatformDateTimePicker? IPlatformDevice.DateTimePicker => DateTimePicker;

    IPlatformStatusBar? IPlatformDevice.StatusBar => StatusBar;

    IPlatformSecureStorage? IPlatformDevice.SecureStorage => SecureStorage;

    IPlatformPreferences? IPlatformDevice.Preferences => Preferences;

    IPlatformFileSystem? IPlatformDevice.FileSystem => FileSystem;

    IPlatformGeolocation? IPlatformDevice.Geolocation => Geolocation;

    IPlatformLocalNotifications? IPlatformDevice.LocalNotifications => LocalNotifications;

    IPushNotificationProvider? IPlatformDevice.PushNotifications => PushNotifications;

    IPlatformAppLinks? IPlatformDevice.AppLinks => AppLinks;

    IPlatformContacts? IPlatformDevice.Contacts => Contacts;

    IPlatformAuthentication? IPlatformDevice.Authentication => Authentication;

    IPlatformBarcodeScanner? IPlatformDevice.BarcodeScanner => BarcodeScanner;

    IPlatformEmail? IPlatformDevice.Email => Email;

    IPlatformSms? IPlatformDevice.Sms => Sms;

    IPlatformPhoneDialer? IPlatformDevice.PhoneDialer => PhoneDialer;

    IPlatformMap? IPlatformDevice.Map => Map;

    IPlatformVibration? IPlatformDevice.Vibration => Vibration;

    IPlatformHapticFeedback? IPlatformDevice.HapticFeedback => HapticFeedback;

    IPlatformSensors? IPlatformDevice.Sensors => Sensors;

    IPlatformFlashlight? IPlatformDevice.Flashlight => Flashlight;

    IPlatformGeocoding? IPlatformDevice.Geocoding => Geocoding;

    IPlatformAppShortcuts? IPlatformDevice.AppShortcuts => AppShortcuts;

    IPlatformAI? IPlatformDevice.AI => AI;

    internal static void Log(string message) => IOSPlatform.Log(message);

    /// <summary>Whether Info.plist declares <paramref name="key"/> (a usage description).</summary>
    internal static bool HasInfoKey(string key)
    {
        if (NSBundle.MainBundle.ObjectForInfoDictionary(key) is not null)
        {
            return true;
        }

        Log($"Info.plist has no {key}: the feature is denied");
        return false;
    }

    /// <summary>
    ///  Presents a system view controller (sheet, picker) above the forms. <paramref name="onCancel"/> runs when it is
    ///  swiped away or dismissed by <see cref="DismissPresented"/> (the task completes as cancelled; it must be
    ///  idempotent, the controller's own callback may also run).
    /// </summary>
    internal void Present(UIViewController controller, Action onCancel)
    {
        _cancelPresented = onCancel;
        if (controller.PresentationController is { } presentation)
        {
            presentation.Delegate = new DismissDelegate(onCancel);
        }

        _platform.Controller.Present(controller);
    }

    /// <summary>Dismisses the presented sheet or picker as if the user cancelled it.</summary>
    internal bool DismissPresented()
    {
        UIViewController? presented = _platform.Controller.PresentedViewController;
        Action? cancel = _cancelPresented;
        _cancelPresented = null;
        if (presented is null)
        {
            return false;
        }

        presented.DismissViewController(true, () => cancel?.Invoke());
        return true;
    }

    /// <summary>A sheet was closed by its controller (Done, Cancel, a choice): nothing to cancel any more.</summary>
    internal void OnPresentedFinished() => _cancelPresented = null;

    /// <summary>From <see cref="WinFormsApplicationDelegate.FinishedLaunching"/>: the launch URL and notification.</summary>
    internal void OnLaunching(NSDictionary? options)
    {
        LocalNotifications.Initialize();
        IOSPushNotifications.OnLaunching(options);
        if (options?[UIApplication.LaunchOptionsUrlKey] is NSUrl url)
        {
            IOSAppLinks.OnLink(url.AbsoluteString, launch: true);
        }
    }

    /// <summary>A directory of the caches (created).</summary>
    internal static string CacheDirectory(string name)
    {
        string path = Path.Combine(IOSFileSystem.Caches, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A file name that does not exist yet in <paramref name="directory"/>.</summary>
    internal static string UniquePath(string directory, string name)
    {
        string path = Path.Combine(directory, name);
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        for (int i = 1; File.Exists(path) || Directory.Exists(path); i++)
        {
            path = Path.Combine(directory, $"{stem} ({i}){extension}");
        }

        return path;
    }

    private sealed class DismissDelegate : UIAdaptivePresentationControllerDelegate
    {
        private readonly Action _onCancel;

        internal DismissDelegate(Action onCancel) => _onCancel = onCancel;

        public override void DidDismiss(UIPresentationController presentationController) => _onCancel();
    }
}

/// <summary>Deep links: custom URL schemes (<c>CFBundleURLTypes</c>), the launch link of the process.</summary>
internal sealed class IOSAppLinks : IPlatformAppLinks
{
    private static Uri? s_launchUri;

    public Uri? LaunchUri => s_launchUri;

    /// <summary>
    ///  Called by the application delegate with the URL it was launched with (<paramref name="launch"/>: only recorded,
    ///  iOS then also calls <c>application:openURL:options:</c>) or opened with (raises the event).
    /// </summary>
    internal static void OnLink(string? data, bool launch)
    {
        if (string.IsNullOrEmpty(data) || !Uri.TryCreate(data, UriKind.Absolute, out Uri? uri))
        {
            return;
        }

        if (launch)
        {
            s_launchUri ??= uri;
            return;
        }

        PlatformDeviceEvents.RaiseLinkReceived(uri);
    }
}
