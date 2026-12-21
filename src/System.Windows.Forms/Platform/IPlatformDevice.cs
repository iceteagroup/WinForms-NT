// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Optional platform capability: the native device features of a mobile platform (system pickers and sheets,
///  permissions, sensors, OS services), exposed to applications by <see cref="Device"/>. A platform returns it from
///  <see cref="IPlatform.Device"/>; each module is <see langword="null"/> when the platform does not have it (the
///  defaults), and <see cref="Device"/> then reports the module as unsupported or uses a desktop fallback.
/// </summary>
/// <remarks>
///  <para>
///  Threading: the members are called on the WinForms UI thread. Asynchronous members must not block it: they start
///  the native work (on the platform's own main thread, for example the Android main thread) and complete their task
///  from any thread; <see cref="Device"/> resumes the caller on the UI thread. A user cancellation completes the task
///  with <see langword="null"/>/<see langword="false"/> (or cancels it), never with an exception.
///  </para>
///  <para>
///  Unsolicited events (a deep link, a tapped notification) are reported with <see cref="PlatformDeviceEvents"/>.
///  </para>
/// </remarks>
public interface IPlatformDevice
{
    /// <summary>Runtime permissions (<see cref="Device.Permissions"/>).</summary>
    IPlatformPermissions? Permissions => null;

    /// <summary>Opening URLs and other apps (<see cref="Device.Launcher"/>). Without it, <see cref="IPlatform.OpenUri"/> is used.</summary>
    IPlatformLauncher? Launcher => null;

    /// <summary>The share sheet (<see cref="Device.Sharing"/>).</summary>
    IPlatformSharing? Sharing => null;

    /// <summary>Photo/video pickers and camera capture (<see cref="Device.Media"/>).</summary>
    IPlatformMedia? Media => null;

    /// <summary>
    ///  The system document pickers, used by <see cref="OpenFileDialog"/>, <see cref="SaveFileDialog"/> and
    ///  <see cref="FolderBrowserDialog"/> instead of the managed dialogs (see <see cref="CommonDialog.UseNativeDialog"/>).
    /// </summary>
    IPlatformFilePicker? FilePicker => null;

    /// <summary>The system date and time pickers, used by the drop-down of <see cref="DateTimePicker"/>.</summary>
    IPlatformDateTimePicker? DateTimePicker => null;

    /// <summary>The status bar (<see cref="Device.StatusBar"/>).</summary>
    IPlatformStatusBar? StatusBar => null;

    /// <summary>Encrypted key/value storage (<see cref="Device.SecureStorage"/>).</summary>
    IPlatformSecureStorage? SecureStorage => null;

    /// <summary>Application preferences (<see cref="Device.Preferences"/>). Without it, a JSON file is used.</summary>
    IPlatformPreferences? Preferences => null;

    /// <summary>The application's folders and packaged files (<see cref="Device.FileSystem"/>). Without it, the standard folders are used.</summary>
    IPlatformFileSystem? FileSystem => null;

    /// <summary>Location (<see cref="Device.Geolocation"/>).</summary>
    IPlatformGeolocation? Geolocation => null;

    /// <summary>Local notifications (<see cref="Device.LocalNotification"/>, <see cref="NotifyIcon.ShowBalloonTip(int)"/>).</summary>
    IPlatformLocalNotifications? LocalNotifications => null;

    /// <summary>
    ///  The platform's push service (<see cref="Device.PushNotifications"/>; iOS: APNs). The application can set another
    ///  one (<see cref="DevicePushNotifications.Provider"/>).
    /// </summary>
    IPushNotificationProvider? PushNotifications => null;

    /// <summary>Deep links (<see cref="Device.AppLinks"/>).</summary>
    IPlatformAppLinks? AppLinks => null;

    /// <summary>The contact picker (<see cref="Device.Contacts"/>).</summary>
    IPlatformContacts? Contacts => null;

    /// <summary>Biometric authentication (<see cref="Device.Authentication"/>).</summary>
    IPlatformAuthentication? Authentication => null;

    /// <summary>The barcode scanner (<see cref="Device.BarcodeScanner"/>).</summary>
    IPlatformBarcodeScanner? BarcodeScanner => null;

    /// <summary>The e-mail composer (<see cref="Device.Email"/>). Without it, a <c>mailto:</c> link is opened.</summary>
    IPlatformEmail? Email => null;

    /// <summary>The text message composer (<see cref="Device.Sms"/>).</summary>
    IPlatformSms? Sms => null;

    /// <summary>The phone dialer (<see cref="Device.PhoneDialer"/>). Without it, a <c>tel:</c> link is opened.</summary>
    IPlatformPhoneDialer? PhoneDialer => null;

    /// <summary>The map application (<see cref="Device.Map"/>). Without it, a map web page is opened.</summary>
    IPlatformMap? Map => null;

    /// <summary>The vibration motor (<see cref="Device.Vibration"/>).</summary>
    IPlatformVibration? Vibration => null;

    /// <summary>Haptic feedback (<see cref="Device.HapticFeedback"/>).</summary>
    IPlatformHapticFeedback? HapticFeedback => null;

    /// <summary>
    ///  The motion and environment sensors (<see cref="Device.Accelerometer"/>, <see cref="Device.Gyroscope"/>,
    ///  <see cref="Device.Magnetometer"/>, <see cref="Device.Compass"/>, <see cref="Device.Barometer"/>,
    ///  <see cref="Device.OrientationSensor"/>).
    /// </summary>
    IPlatformSensors? Sensors => null;

    /// <summary>The flashlight (<see cref="Device.Flashlight"/>).</summary>
    IPlatformFlashlight? Flashlight => null;

    /// <summary>Geocoding (<see cref="Device.Geocoding"/>). The application can set its own service instead.</summary>
    IPlatformGeocoding? Geocoding => null;

    /// <summary>The shortcuts of the application on the home screen (<see cref="Device.AppShortcuts"/>).</summary>
    IPlatformAppShortcuts? AppShortcuts => null;

    /// <summary>The on-device language model (<see cref="Device.AI"/>).</summary>
    IPlatformAI? AI => null;
}

/// <summary>Runtime permissions. See <see cref="DevicePermissions"/>.</summary>
public interface IPlatformPermissions
{
    PermissionStatus Check(PermissionType permission);

    /// <summary>Shows the system permission prompt (if needed) and completes with the resulting status.</summary>
    Task<PermissionStatus> RequestAsync(PermissionType permission);

    bool ShouldShowRationale(PermissionType permission);

    /// <summary>Opens the settings page of the application. Returns whether it could be opened.</summary>
    bool OpenAppSettings();
}

/// <summary>Opening URLs and other apps. See <see cref="DeviceLauncher"/>.</summary>
public interface IPlatformLauncher
{
    Task<bool> CanOpenAsync(Uri uri);

    Task<bool> OpenAsync(Uri uri);

    /// <summary>Opens a local file with the app associated with its type.</summary>
    Task<bool> OpenFileAsync(string path, string? contentType);
}

/// <summary>What to share with <see cref="IPlatformSharing"/>.</summary>
public sealed class PlatformShareRequest
{
    /// <summary>The title of the share sheet (and the subject, for apps that use one).</summary>
    public string? Title { get; init; }

    public string? Text { get; init; }

    public Uri? Uri { get; init; }

    /// <summary>Local files to share, with their content type (or <see langword="null"/> to infer it from the extension).</summary>
    public IReadOnlyList<(string Path, string? ContentType)> Files { get; init; } = [];
}

/// <summary>The share sheet. See <see cref="DeviceSharing"/>.</summary>
public interface IPlatformSharing
{
    /// <summary>Shows the share sheet. Completes with whether it was shown.</summary>
    Task<bool> ShareAsync(PlatformShareRequest request);
}

/// <summary>Kinds of media for <see cref="IPlatformMedia"/>.</summary>
[Flags]
public enum PlatformMediaKind
{
    Photo = 1,
    Video = 2,
}

/// <summary>Photo/video pickers and the camera. See <see cref="DeviceMedia"/>.</summary>
public interface IPlatformMedia
{
    /// <summary>Whether the device has a camera app that can capture photos and videos.</summary>
    bool CaptureSupported { get; }

    /// <summary>
    ///  Shows the system photo/video picker. Completes with the chosen files (copied to local paths), or
    ///  <see langword="null"/> when the user cancelled.
    /// </summary>
    Task<IReadOnlyList<FileResult>?> PickAsync(PlatformMediaKind kind, int maximumCount);

    /// <summary>Opens the camera. Completes with the captured file, or <see langword="null"/> when the user cancelled.</summary>
    Task<FileResult?> CaptureAsync(PlatformMediaKind kind);
}

/// <summary>An open request for <see cref="IPlatformFilePicker"/>.</summary>
public sealed class PlatformFileOpenRequest
{
    public string? Title { get; init; }

    /// <summary>The accepted content types (<c>*/*</c> for all).</summary>
    public IReadOnlyList<string> ContentTypes { get; init; } = ["*/*"];

    public bool Multiple { get; init; }
}

/// <summary>A save request for <see cref="IPlatformFilePicker"/>.</summary>
public sealed class PlatformFileSaveRequest
{
    public string? Title { get; init; }

    /// <summary>The proposed file name.</summary>
    public string SuggestedName { get; init; } = string.Empty;

    public string ContentType { get; init; } = "application/octet-stream";
}

/// <summary>
///  The document pickers of the system. The results have local paths (<see cref="FileResult.FullPath"/>) so that
///  <see cref="FileDialog.FileName"/> works: picked documents are copied to the cache, saved documents are a local file
///  that the platform writes back to the chosen document (and <see cref="FileResult.OpenWrite"/> writes to it directly).
/// </summary>
public interface IPlatformFilePicker
{
    Task<IReadOnlyList<FileResult>?> OpenAsync(PlatformFileOpenRequest request);

    Task<FileResult?> SaveAsync(PlatformFileSaveRequest request);

    /// <summary>
    ///  Picks a folder. <see cref="FileResult.FullPath"/> is a file system path when the folder has one that the app
    ///  can read, else the document URI; <see cref="FileResult.ContentUri"/> is the URI.
    /// </summary>
    Task<FileResult?> PickFolderAsync(string? title);
}

/// <summary>The system date and time pickers (the drop-down of <see cref="DateTimePicker"/>).</summary>
public interface IPlatformDateTimePicker
{
    /// <summary>Shows the date picker. Completes with the chosen date, or <see langword="null"/> when cancelled.</summary>
    Task<DateTime?> PickDateAsync(DateTime value, DateTime minimum, DateTime maximum);

    /// <summary>Shows the time picker. Completes with the chosen time of day, or <see langword="null"/> when cancelled.</summary>
    Task<TimeSpan?> PickTimeAsync(TimeSpan value, bool is24Hour);
}

/// <summary>The status bar. See <see cref="DeviceStatusBar"/>.</summary>
public interface IPlatformStatusBar
{
    Color BackColor { get; set; }

    StatusBarTextColor TextColor { get; set; }

    bool Visible { get; set; }
}

/// <summary>Encrypted key/value storage. See <see cref="DeviceSecureStorage"/>.</summary>
public interface IPlatformSecureStorage
{
    string? Get(string key);

    void Set(string key, string value);

    bool Remove(string key);

    void RemoveAll();
}

/// <summary>
///  Application preferences, stored as invariant strings (<see cref="DevicePreferences"/> converts the values).
///  <paramref name="sharedName"/> selects a named store (<see langword="null"/>: the default one).
/// </summary>
public interface IPlatformPreferences
{
    string? Get(string key, string? sharedName);

    void Set(string key, string? value, string? sharedName);

    bool ContainsKey(string key, string? sharedName);

    void Remove(string key, string? sharedName);

    void Clear(string? sharedName);
}

/// <summary>The application's folders and packaged files. See <see cref="DeviceFileSystem"/>.</summary>
public interface IPlatformFileSystem
{
    /// <summary>The private folder of the application for data that is kept (backed up).</summary>
    string AppDataDirectory { get; }

    /// <summary>The private folder for data that the system may delete.</summary>
    string CacheDirectory { get; }

    /// <summary>Opens a file packaged with the application (an Android asset, an iOS bundle resource).</summary>
    Stream OpenAppPackageFile(string fileName);

    bool AppPackageFileExists(string fileName);
}

/// <summary>Location. See <see cref="DeviceGeolocation"/>. Callers check the location permission first.</summary>
public interface IPlatformGeolocation
{
    /// <summary>The last known location, without waiting, or <see langword="null"/>.</summary>
    Location? GetLastKnownLocation();

    /// <summary>A current location. Completes with <see langword="null"/> on timeout or cancellation.</summary>
    Task<Location?> GetLocationAsync(GeolocationRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///  Starts listening for location changes. <paramref name="changed"/> and <paramref name="failed"/> may be called
    ///  on any thread. Returns whether listening started.
    /// </summary>
    bool StartListening(GeolocationRequest request, Action<Location> changed, Action<string> failed);

    void StopListening();
}

/// <summary>A notification for <see cref="IPlatformLocalNotifications"/>.</summary>
public sealed class PlatformNotification
{
    public int Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Body { get; init; } = string.Empty;

    /// <summary>Application data returned with the tap (<see cref="LocalNotificationEventArgs.Data"/>).</summary>
    public string? Data { get; init; }

    /// <summary>The badge number, or -1 for none.</summary>
    public int Badge { get; init; } = -1;

    /// <summary>The notification channel (Android 8+), or <see langword="null"/> for the default channel.</summary>
    public string? ChannelId { get; init; }
}

/// <summary>
///  Local notifications. A tap on one reaches the application with
///  <see cref="PlatformDeviceEvents.RaiseNotificationResponded"/>. See <see cref="DeviceLocalNotification"/>.
/// </summary>
public interface IPlatformLocalNotifications
{
    /// <summary>Shows the notification now. Returns whether it was posted (notifications may be disabled).</summary>
    bool Show(PlatformNotification notification);

    /// <summary>Shows the notification at <paramref name="when"/> (local time), even if the application is not running.</summary>
    bool Schedule(PlatformNotification notification, DateTime when);

    void Cancel(int id);

    void CancelAll();

    /// <summary>Creates (or updates) a notification channel (Android 8+; ignored elsewhere).</summary>
    void CreateChannel(string id, string name, bool important);
}

/// <summary>Deep links: the platform reports links with <see cref="PlatformDeviceEvents.RaiseLinkReceived"/>.</summary>
public interface IPlatformAppLinks
{
    /// <summary>The link that launched the application, or <see langword="null"/>.</summary>
    Uri? LaunchUri { get; }
}

/// <summary>The contact picker. See <see cref="DeviceContacts"/>.</summary>
public interface IPlatformContacts
{
    /// <summary>Shows the system contact picker. Completes with the chosen contact, or <see langword="null"/> when cancelled.</summary>
    Task<Contact?> PickContactAsync();
}

/// <summary>Biometric authentication. See <see cref="DeviceAuthentication"/>.</summary>
public interface IPlatformAuthentication
{
    /// <summary>The kind of biometric sensor (also when nothing is enrolled).</summary>
    BiometricKind Kind { get; }

    /// <summary>Whether biometrics can be used now.</summary>
    BiometricAvailability GetAvailability(bool allowDeviceCredential);

    /// <summary>
    ///  Shows the biometric prompt. Completes with the result (<see cref="BiometricResult.Canceled"/> when
    ///  <paramref name="cancellationToken"/> dismisses it).
    /// </summary>
    Task<BiometricResult> AuthenticateAsync(BiometricRequest request, CancellationToken cancellationToken);
}

/// <summary>A scan request for <see cref="IPlatformBarcodeScanner"/>.</summary>
public sealed class PlatformBarcodeScanRequest
{
    public BarcodeFormat Formats { get; init; } = BarcodeFormat.All;

    /// <summary>A hint shown in the scanner (for example "Scan the QR code of the ticket").</summary>
    public string? Prompt { get; init; }

    /// <summary>The decoder registered by the application (<see cref="DeviceBarcodeScanner.Decoder"/>), if any.</summary>
    public IBarcodeDecoder? Decoder { get; init; }
}

/// <summary>
///  The barcode scanner: a camera preview of the system (iOS VisionKit or AVFoundation) or of the platform package
///  (Android Camera2) that decodes the frames with the system reader or with the application's
///  <see cref="IBarcodeDecoder"/>. See <see cref="DeviceBarcodeScanner"/>.
/// </summary>
public interface IPlatformBarcodeScanner
{
    /// <summary>Whether the device has a camera the scanner can use.</summary>
    bool HasCamera { get; }

    /// <summary>
    ///  Whether the platform has no barcode reader of its own: scanning needs an application decoder
    ///  (<see cref="PlatformBarcodeScanRequest.Decoder"/>), and <see cref="DecodeImageAsync"/> is not called (the
    ///  decoder reads the pictures).
    /// </summary>
    bool NeedsDecoder { get; }

    /// <summary>Shows the scanner. Completes with the first code read, or <see langword="null"/> when cancelled.</summary>
    Task<BarcodeResult?> ScanAsync(PlatformBarcodeScanRequest request, CancellationToken cancellationToken);

    /// <summary>Reads the codes of a picture with the system reader (platforms that have one).</summary>
    Task<IReadOnlyList<BarcodeResult>> DecodeImageAsync(string path, BarcodeFormat formats);
}

/// <summary>The e-mail composer. See <see cref="DeviceEmail"/>.</summary>
public interface IPlatformEmail
{
    /// <summary>Whether an e-mail can be composed (a mail account or a mail app).</summary>
    bool IsComposeSupported { get; }

    /// <summary>
    ///  Shows the composer with <paramref name="message"/>. Completes with <see langword="true"/> when the message was
    ///  handed to the composer (iOS: sent or saved as a draft; Android: a mail app was opened).
    /// </summary>
    Task<bool> ComposeAsync(EmailMessage message);
}

/// <summary>The text message composer. See <see cref="DeviceSms"/>.</summary>
public interface IPlatformSms
{
    bool IsComposeSupported { get; }

    /// <summary>Shows the composer. Completes like <see cref="IPlatformEmail.ComposeAsync"/>.</summary>
    Task<bool> ComposeAsync(SmsMessage message);
}

/// <summary>The phone dialer. See <see cref="DevicePhoneDialer"/>.</summary>
public interface IPlatformPhoneDialer
{
    /// <summary>Whether the device can place calls (a dialer app).</summary>
    bool IsSupported { get; }

    /// <summary>Opens the dialer with <paramref name="number"/> (the user starts the call). Completes with whether it opened.</summary>
    Task<bool> OpenAsync(string number);
}

/// <summary>A place to show with <see cref="IPlatformMap"/>: coordinates or an address.</summary>
public sealed class PlatformMapRequest
{
    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    /// <summary>The address when there are no coordinates.</summary>
    public string? Address { get; init; }

    public string? Name { get; init; }

    public NavigationMode NavigationMode { get; init; }

    /// <summary>Whether the request has coordinates.</summary>
    public bool HasCoordinates => Latitude is not null && Longitude is not null;
}

/// <summary>The map application. See <see cref="DeviceMap"/>.</summary>
public interface IPlatformMap
{
    /// <summary>Opens the map application at the place (or with directions to it). Completes with whether it opened.</summary>
    Task<bool> OpenAsync(PlatformMapRequest request);
}

/// <summary>The vibration motor. See <see cref="DeviceVibration"/>.</summary>
public interface IPlatformVibration
{
    bool IsSupported { get; }

    void Vibrate(TimeSpan duration);

    void Cancel();
}

/// <summary>Haptic feedback. See <see cref="DeviceHapticFeedback"/>.</summary>
public interface IPlatformHapticFeedback
{
    bool IsSupported { get; }

    void Perform(HapticFeedbackType type);
}

/// <summary>
///  Events that the native side reports to <see cref="Device"/>. Callable from any thread: the events are raised on
///  the WinForms UI thread.
/// </summary>
public static class PlatformDeviceEvents
{
    /// <summary>The application was opened with a link (a deep link, while running or at launch).</summary>
    public static void RaiseLinkReceived(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        NTDispatcher.Post(() => Device.AppLinks.OnLinkReceived(uri));
    }

    /// <summary>
    ///  The user picked a shortcut of the application on the home screen (<paramref name="launched"/>: it started the
    ///  application).
    /// </summary>
    public static void RaiseAppShortcutActivated(string id, bool launched = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        NTDispatcher.Post(() => Device.AppShortcuts.OnActivated(new AppShortcutActivatedEventArgs(id, launched)));
    }

    /// <summary>The user tapped a notification of the application.</summary>
    public static void RaiseNotificationResponded(int id, string? title, string? body, string? data)
        => NTDispatcher.Post(() => Device.LocalNotification.OnResponded(new LocalNotificationEventArgs(id, title ?? string.Empty, body ?? string.Empty, data)));

    /// <summary>A notification of the application was shown while it runs.</summary>
    public static void RaiseNotificationPresented(int id, string? title, string? body, string? data)
        => NTDispatcher.Post(() => Device.LocalNotification.OnPresented(new LocalNotificationEventArgs(id, title ?? string.Empty, body ?? string.Empty, data)));

    /// <summary>
    ///  The push service gave a device token (registration or refresh; <see cref="DevicePushNotifications.TokenChanged"/>
    ///  is raised when it differs from the known one). Callable from any thread, also before the platform runs.
    /// </summary>
    public static void RaisePushTokenChanged(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        DevicePushNotifications.Dispatch(push => push.OnTokenReceived(token));
    }

    /// <summary>The registration with the push service failed, or the token could not be refreshed.</summary>
    public static void RaisePushRegistrationFailed(string error)
        => DevicePushNotifications.Dispatch(push => push.OnRegistrationFailed(error ?? string.Empty));

    /// <summary>A push notification or data message was received while the application runs.</summary>
    public static void RaisePushMessageReceived(PushNotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        DevicePushNotifications.Dispatch(push => push.OnMessageReceived(new PushNotificationEventArgs(message)));
    }

    /// <summary>The user tapped a push notification (<paramref name="launched"/>: the tap started the application).</summary>
    public static void RaisePushNotificationTapped(PushNotificationMessage message, bool launched = false)
    {
        ArgumentNullException.ThrowIfNull(message);
        DevicePushNotifications.Dispatch(push => push.OnNotificationTapped(new PushNotificationEventArgs(message, launched)));
    }
}

/// <summary>
///  How a text editor wants the on-screen keyboard (<see cref="IPlatformWindow.SetTextInputOptions"/>): computed by
///  WinForms-NT from the focused control (see <see cref="TextBoxBase.KeyboardType"/>).
/// </summary>
public sealed record PlatformTextInputOptions
{
    public SoftKeyboardType KeyboardType { get; init; }

    public SoftKeyboardReturnKey ReturnKey { get; init; }

    public bool Multiline { get; init; }

    public bool AutoCorrect { get; init; }

    public SoftKeyboardCapitalization Capitalization { get; init; }

    public AutofillHint AutofillHint { get; init; }

    /// <summary>For <see cref="SoftKeyboardType.Number"/> and <see cref="SoftKeyboardType.Decimal"/>: negative values are allowed.</summary>
    public bool Signed { get; init; }

    /// <summary>The default options: a single-line text editor.</summary>
    public static PlatformTextInputOptions Default { get; } = new();
}
