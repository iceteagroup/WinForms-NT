// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Numerics;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Devices;

/// <summary>
///  The native features of the device (mobile platforms): system pickers and sheets, permissions, location,
///  notifications, secure storage... One module per area, with the module and member names of Wisej.NET Hybrid
///  (<c>Wisej.Hybrid.Device</c>), so that code moves between the two unchanged.
/// </summary>
/// <remarks>
///  <para>
///  The modules are implemented by the platform (<see cref="IPlatform.Device"/>; on Android by
///  <c>System.Windows.Forms.Android</c>). On a platform without a module, its <c>IsSupported</c> is
///  <see langword="false"/> and its action methods throw <see cref="PlatformNotSupportedException"/>, except where a
///  desktop fallback exists: <see cref="Launcher"/> (the shell), <see cref="FileSystem"/> (the standard folders),
///  <see cref="Preferences"/> (a JSON file), <see cref="Permissions"/> (reports <see cref="PermissionStatus.Unknown"/>),
///  <see cref="StatusBar"/> (keeps its values), <see cref="AppLinks"/> (no link), <see cref="Email"/>,
///  <see cref="PhoneDialer"/> and <see cref="Map"/> (<c>mailto:</c>, <c>tel:</c> and map web links opened by the shell),
///  <see cref="Authentication"/> (reports <see cref="BiometricAvailability.NotAvailable"/>) and
///  <see cref="DeviceBarcodeScanner.DecodeImageAsync"/> (with an application decoder).
///  </para>
///  <para>
///  Asynchronous methods never block the UI thread and complete on it; a user cancellation completes them with
///  <see langword="null"/> or <see langword="false"/>, not with an exception. The synchronous variants that wait for
///  the user (<see cref="DevicePermissions.Request"/>, <see cref="DeviceGeolocation.GetLocation"/>) run a modal loop
///  like <see cref="Form.ShowDialog()"/>.
///  </para>
///  <para>
///  The namespace is <c>System.Windows.Forms.Devices</c> (not <c>System.Windows.Forms</c>) so that types such as
///  <see cref="Location"/> or <see cref="PermissionStatus"/> do not clash with application types.
///  </para>
/// </remarks>
public static class Device
{
    private static DevicePermissions? s_permissions;
    private static DeviceLauncher? s_launcher;
    private static DeviceSharing? s_sharing;
    private static DeviceMedia? s_media;
    private static DeviceStatusBar? s_statusBar;
    private static DeviceSecureStorage? s_secureStorage;
    private static DevicePreferences? s_preferences;
    private static DeviceFileSystem? s_fileSystem;
    private static DeviceGeolocation? s_geolocation;
    private static DeviceLocalNotification? s_localNotification;
    private static DevicePushNotifications? s_pushNotifications;
    private static DeviceAppLinks? s_appLinks;
    private static DeviceContacts? s_contacts;
    private static DeviceAuthentication? s_authentication;
    private static DeviceBarcodeScanner? s_barcodeScanner;
    private static DeviceEmail? s_email;
    private static DeviceSms? s_sms;
    private static DevicePhoneDialer? s_phoneDialer;
    private static DeviceMap? s_map;
    private static DeviceVibration? s_vibration;
    private static DeviceHapticFeedback? s_hapticFeedback;
    private static DeviceAccelerometer? s_accelerometer;
    private static DeviceSensor<GyroscopeReading>? s_gyroscope;
    private static DeviceSensor<MagnetometerReading>? s_magnetometer;
    private static DeviceCompass? s_compass;
    private static DeviceSensor<BarometerReading>? s_barometer;
    private static DeviceSensor<OrientationReading>? s_orientationSensor;
    private static DeviceFlashlight? s_flashlight;
    private static DeviceGeocoding? s_geocoding;
    private static DeviceAppShortcuts? s_appShortcuts;
    private static DeviceAI? s_ai;

    /// <summary>
    ///  Whether the application runs on a platform with native device features (a mobile platform), as Wisej.NET
    ///  Hybrid's <c>Device.Valid</c> tells whether the application runs in the mobile container.
    /// </summary>
    public static bool Valid => Native is not null;

    /// <summary>Runtime permissions: check, request, rationale, app settings.</summary>
    public static DevicePermissions Permissions => s_permissions ??= new();

    /// <summary>Opens URLs and other apps.</summary>
    public static DeviceLauncher Launcher => s_launcher ??= new();

    /// <summary>The share sheet: text, links and files.</summary>
    public static DeviceSharing Sharing => s_sharing ??= new();

    /// <summary>The same as <see cref="Sharing"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static DeviceSharing Share => Sharing;

    /// <summary>Photo and video pickers, camera capture.</summary>
    public static DeviceMedia Media => s_media ??= new();

    /// <summary>The status bar: color, icons, visibility.</summary>
    public static DeviceStatusBar StatusBar => s_statusBar ??= new();

    /// <summary>Encrypted key/value storage for secrets.</summary>
    public static DeviceSecureStorage SecureStorage => s_secureStorage ??= new();

    /// <summary>Application preferences (settings).</summary>
    public static DevicePreferences Preferences => s_preferences ??= new();

    /// <summary>The application folders and packaged files.</summary>
    public static DeviceFileSystem FileSystem => s_fileSystem ??= new();

    /// <summary>The location of the device.</summary>
    public static DeviceGeolocation Geolocation => s_geolocation ??= new();

    /// <summary>Local notifications.</summary>
    public static DeviceLocalNotification LocalNotification => s_localNotification ??= new();

    /// <summary>Remote (push) notifications: registration, device token, received and tapped notifications.</summary>
    public static DevicePushNotifications PushNotifications
    {
        get
        {
            s_pushNotifications ??= new();
            DevicePushNotifications.FlushEarly();
            return s_pushNotifications;
        }
    }

    /// <summary>Deep links.</summary>
    public static DeviceAppLinks AppLinks => s_appLinks ??= new();

    /// <summary>The contact picker.</summary>
    public static DeviceContacts Contacts => s_contacts ??= new();

    /// <summary>Biometric authentication (fingerprint, face).</summary>
    public static DeviceAuthentication Authentication => s_authentication ??= new();

    /// <summary>The barcode and QR code scanner.</summary>
    public static DeviceBarcodeScanner BarcodeScanner => s_barcodeScanner ??= new();

    /// <summary>The e-mail composer.</summary>
    public static DeviceEmail Email => s_email ??= new();

    /// <summary>The text message composer.</summary>
    public static DeviceSms Sms => s_sms ??= new();

    /// <summary>The phone dialer.</summary>
    public static DevicePhoneDialer PhoneDialer => s_phoneDialer ??= new();

    /// <summary>The map application.</summary>
    public static DeviceMap Map => s_map ??= new();

    /// <summary>The vibration motor.</summary>
    public static DeviceVibration Vibration => s_vibration ??= new();

    /// <summary>Haptic feedback.</summary>
    public static DeviceHapticFeedback HapticFeedback => s_hapticFeedback ??= new();

    /// <summary>The accelerometer: the acceleration of the device (in g) and shakes.</summary>
    public static DeviceAccelerometer Accelerometer => s_accelerometer ??= new();

    /// <summary>The gyroscope: the rotation speed of the device (radians per second).</summary>
    public static DeviceSensor<GyroscopeReading> Gyroscope
        => s_gyroscope ??= new(SensorType.Gyroscope, static s => new GyroscopeReading(new Vector3(s.Values.X, s.Values.Y, s.Values.Z), s.Timestamp));

    /// <summary>The magnetometer: the magnetic field around the device (microteslas).</summary>
    public static DeviceSensor<MagnetometerReading> Magnetometer
        => s_magnetometer ??= new(SensorType.Magnetometer, static s => new MagnetometerReading(new Vector3(s.Values.X, s.Values.Y, s.Values.Z), s.Timestamp));

    /// <summary>The compass: the heading of the device from the magnetic north (degrees).</summary>
    public static DeviceCompass Compass => s_compass ??= new();

    /// <summary>The barometer: the air pressure (hectopascals).</summary>
    public static DeviceSensor<BarometerReading> Barometer
        => s_barometer ??= new(SensorType.Barometer, static s => new BarometerReading(s.Values.X, s.Timestamp));

    /// <summary>The orientation sensor: the orientation of the device in space (a quaternion).</summary>
    public static DeviceSensor<OrientationReading> OrientationSensor
        => s_orientationSensor ??= new(SensorType.OrientationSensor, static s => new OrientationReading(new Quaternion(s.Values.X, s.Values.Y, s.Values.Z, s.Values.W), s.Timestamp));

    /// <summary>The flashlight (the torch of the camera).</summary>
    public static DeviceFlashlight Flashlight => s_flashlight ??= new();

    /// <summary>Geocoding: the locations of an address and the addresses at a location.</summary>
    public static DeviceGeocoding Geocoding => s_geocoding ??= new();

    /// <summary>The shortcuts of the application on the home screen.</summary>
    public static DeviceAppShortcuts AppShortcuts => s_appShortcuts ??= new();

    /// <summary>The on-device language model (Gemini Nano on Android, Apple Intelligence on iOS) as an <c>IChatClient</c>.</summary>
    public static DeviceAI AI => s_ai ??= new();

    /// <summary>The device features of the current platform, or <see langword="null"/>.</summary>
    internal static IPlatformDevice? Native => NTPlatform.IsInitialized ? NTPlatform.Current.Device : null;

    /// <summary>Only for tests: forgets the state of the modules (events, listeners, the desktop preferences).</summary>
    internal static void ResetForTests()
    {
        s_permissions = null;
        s_launcher = null;
        s_sharing = null;
        s_media = null;
        s_statusBar = null;
        s_secureStorage = null;
        s_preferences = null;
        s_fileSystem = null;
        s_geolocation?.StopListening();
        s_geolocation = null;
        s_localNotification = null;
        s_pushNotifications = null;
        s_appLinks = null;
        s_contacts = null;
        s_authentication = null;
        s_barcodeScanner = null;
        s_email = null;
        s_sms = null;
        s_phoneDialer = null;
        s_map = null;
        s_vibration = null;
        s_hapticFeedback = null;
        s_accelerometer?.Stop();
        s_accelerometer = null;
        s_gyroscope?.Stop();
        s_gyroscope = null;
        s_magnetometer?.Stop();
        s_magnetometer = null;
        s_compass?.Stop();
        s_compass = null;
        s_barometer?.Stop();
        s_barometer = null;
        s_orientationSensor?.Stop();
        s_orientationSensor = null;
        s_flashlight = null;
        s_geocoding = null;
        s_appShortcuts = null;
        s_ai = null;
    }

    internal static PlatformNotSupportedException NotSupported(string module)
        => new($"Device.{module} is not supported on the {(NTPlatform.IsInitialized ? NTPlatform.Current.Name : "current")} platform. Check Device.{module}.IsSupported.");
}

/// <summary>
///  The asynchronous plumbing of the device modules: platform tasks complete on any thread; the module tasks complete
///  on the UI thread, with the default result on cancellation.
/// </summary>
internal static class NTDeviceTasks
{
    /// <summary>
    ///  A task that completes on the UI thread with the result of <paramref name="platformTask"/>, or with
    ///  <paramref name="cancelled"/> when it was cancelled.
    /// </summary>
    internal static Task<T> OnUIThread<T>(Task<T> platformTask, T cancelled)
    {
        NTDispatcher.EnsureUIThread();
        TaskCompletionSource<T> completion = new();
        // Completed through the UI thread queue (also when the platform task is already complete), so that the code
        // after the call runs first, as with a real picker.
        platformTask.ContinueWith(
            t => NTDispatcher.Post(() =>
            {
                if (t.IsCanceled || (t.IsFaulted && t.Exception!.InnerException is OperationCanceledException))
                {
                    completion.TrySetResult(cancelled);
                }
                else if (t.IsFaulted)
                {
                    completion.TrySetException(t.Exception!.InnerExceptions);
                }
                else
                {
                    completion.TrySetResult(t.Result);
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return completion.Task;
    }

    /// <summary>
    ///  Waits for <paramref name="task"/> on the UI thread in a modal loop (the windows keep painting, input and
    ///  timers keep running), like <see cref="Form.ShowDialog()"/>; off the UI thread, blocks.
    /// </summary>
    internal static T Wait<T>(Task<T> task)
    {
        if (!NTDispatcher.IsUIThread)
        {
            return task.GetAwaiter().GetResult();
        }

        if (!task.IsCompleted)
        {
            Application.ThrowIfCannotBlock("This synchronous method of Device or of a common dialog", "its asynchronous counterpart (the method with the Async suffix)");

            // Wake the loop when the task completes.
            task.ContinueWith(static _ => NTDispatcher.Post(static () => { }), TaskScheduler.Default);
            Application.RunModalLoop(() => task.IsCompleted);
            if (!task.IsCompleted)
            {
                // Application.Exit ended the loop.
                return default!;
            }
        }

        return task.GetAwaiter().GetResult();
    }
}
