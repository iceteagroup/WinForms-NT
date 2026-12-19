// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  Scriptable fakes of the native device features, for tests (<see cref="HeadlessPlatform.Device"/>). Each picker or
///  prompt calls a handler that the test sets (the default handlers behave like a user who cancels) and records its
///  request; the stores are in memory; events are injected with <see cref="OpenLink"/>, <see cref="TapNotification"/>,
///  <see cref="HeadlessGeolocation.Move"/> and the methods of <see cref="HeadlessPushNotifications"/>.
/// </summary>
public sealed class HeadlessDevice : IPlatformDevice
{
    public HeadlessDevice()
    {
        string root = Path.Combine(Path.GetTempPath(), "winformsnt-headless-device", Guid.NewGuid().ToString("N"));
        FileSystem = new HeadlessFileSystem(Path.Combine(root, "files"), Path.Combine(root, "cache"));
    }

    public HeadlessPermissions Permissions { get; } = new();

    public HeadlessLauncher Launcher { get; } = new();

    public HeadlessSharing Sharing { get; } = new();

    public HeadlessMedia Media { get; } = new();

    public HeadlessFilePicker FilePicker { get; } = new();

    public HeadlessDateTimePicker DateTimePicker { get; } = new();

    public HeadlessStatusBar StatusBar { get; } = new();

    public HeadlessSecureStorage SecureStorage { get; } = new();

    public HeadlessPreferences Preferences { get; } = new();

    public HeadlessFileSystem FileSystem { get; }

    public HeadlessGeolocation Geolocation { get; } = new();

    public HeadlessLocalNotifications LocalNotifications { get; } = new();

    public HeadlessPushNotifications PushNotifications { get; } = new();

    public HeadlessAppLinks AppLinks { get; } = new();

    public HeadlessContacts Contacts { get; } = new();

    public HeadlessAuthentication Authentication { get; } = new();

    public HeadlessBarcodeScanner BarcodeScanner { get; } = new();

    public HeadlessEmail Email { get; } = new();

    public HeadlessSms Sms { get; } = new();

    public HeadlessPhoneDialer PhoneDialer { get; } = new();

    public HeadlessMap Map { get; } = new();

    public HeadlessVibration Vibration { get; } = new();

    public HeadlessHapticFeedback HapticFeedback { get; } = new();

    public HeadlessSensors Sensors { get; } = new();

    public HeadlessFlashlight Flashlight { get; } = new();

    public HeadlessGeocoding Geocoding { get; } = new();

    public HeadlessAppShortcuts AppShortcuts { get; } = new();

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

    /// <summary>Simulates opening the application with a deep link.</summary>
    public void OpenLink(Uri uri) => PlatformDeviceEvents.RaiseLinkReceived(uri);

    /// <summary>Simulates a tap on a notification that was shown or scheduled.</summary>
    public void TapNotification(int id)
    {
        PlatformNotification? notification = LocalNotifications.Shown.Concat(LocalNotifications.Scheduled.Select(s => s.Notification)).LastOrDefault(n => n.Id == id);
        PlatformDeviceEvents.RaiseNotificationResponded(id, notification?.Title, notification?.Body, notification?.Data);
    }
}

public sealed class HeadlessPermissions : IPlatformPermissions
{
    /// <summary>The current statuses (missing: <see cref="PermissionStatus.Unknown"/>).</summary>
    public Dictionary<PermissionType, PermissionStatus> Statuses { get; } = [];

    /// <summary>The answer of the user to a request (default: grants).</summary>
    public Func<PermissionType, Task<PermissionStatus>> RequestHandler { get; set; } = _ => Task.FromResult(PermissionStatus.Granted);

    public List<PermissionType> Requests { get; } = [];

    public HashSet<PermissionType> Rationale { get; } = [];

    public int SettingsOpened { get; private set; }

    public PermissionStatus Check(PermissionType permission) => Statuses.TryGetValue(permission, out PermissionStatus status) ? status : PermissionStatus.Unknown;

    public async Task<PermissionStatus> RequestAsync(PermissionType permission)
    {
        Requests.Add(permission);
        PermissionStatus status = await RequestHandler(permission).ConfigureAwait(false);
        Statuses[permission] = status;
        return status;
    }

    public bool ShouldShowRationale(PermissionType permission) => Rationale.Contains(permission);

    public bool OpenAppSettings()
    {
        SettingsOpened++;
        return true;
    }
}

public sealed class HeadlessLauncher : IPlatformLauncher
{
    public List<Uri> Opened { get; } = [];

    public List<string> OpenedFiles { get; } = [];

    /// <summary>Which links an app can open (default: http, https, mailto, tel, geo).</summary>
    public Func<Uri, bool> CanOpen { get; set; } = uri => uri.Scheme is "http" or "https" or "mailto" or "tel" or "geo";

    public Task<bool> CanOpenAsync(Uri uri) => Task.FromResult(CanOpen(uri));

    public Task<bool> OpenAsync(Uri uri)
    {
        if (!CanOpen(uri))
        {
            return Task.FromResult(false);
        }

        Opened.Add(uri);
        return Task.FromResult(true);
    }

    public Task<bool> OpenFileAsync(string path, string? contentType)
    {
        OpenedFiles.Add(path);
        return Task.FromResult(File.Exists(path));
    }
}

public sealed class HeadlessSharing : IPlatformSharing
{
    public List<PlatformShareRequest> Requests { get; } = [];

    public Func<PlatformShareRequest, Task<bool>> Handler { get; set; } = _ => Task.FromResult(true);

    public Task<bool> ShareAsync(PlatformShareRequest request)
    {
        Requests.Add(request);
        return Handler(request);
    }
}

public sealed class HeadlessMedia : IPlatformMedia
{
    public bool CaptureSupported { get; set; } = true;

    public List<(PlatformMediaKind Kind, int MaximumCount)> PickRequests { get; } = [];

    public List<PlatformMediaKind> CaptureRequests { get; } = [];

    /// <summary>The picker (default: the user cancels).</summary>
    public Func<PlatformMediaKind, int, Task<IReadOnlyList<FileResult>?>> PickHandler { get; set; } = (_, _) => Task.FromResult<IReadOnlyList<FileResult>?>(null);

    /// <summary>The camera (default: the user cancels).</summary>
    public Func<PlatformMediaKind, Task<FileResult?>> CaptureHandler { get; set; } = _ => Task.FromResult<FileResult?>(null);

    public Task<IReadOnlyList<FileResult>?> PickAsync(PlatformMediaKind kind, int maximumCount)
    {
        PickRequests.Add((kind, maximumCount));
        return PickHandler(kind, maximumCount);
    }

    public Task<FileResult?> CaptureAsync(PlatformMediaKind kind)
    {
        CaptureRequests.Add(kind);
        return CaptureHandler(kind);
    }
}

public sealed class HeadlessFilePicker : IPlatformFilePicker
{
    public List<PlatformFileOpenRequest> OpenRequests { get; } = [];

    public List<PlatformFileSaveRequest> SaveRequests { get; } = [];

    public List<string?> FolderRequests { get; } = [];

    public Func<PlatformFileOpenRequest, Task<IReadOnlyList<FileResult>?>> OpenHandler { get; set; } = _ => Task.FromResult<IReadOnlyList<FileResult>?>(null);

    public Func<PlatformFileSaveRequest, Task<FileResult?>> SaveHandler { get; set; } = _ => Task.FromResult<FileResult?>(null);

    public Func<string?, Task<FileResult?>> FolderHandler { get; set; } = _ => Task.FromResult<FileResult?>(null);

    public Task<IReadOnlyList<FileResult>?> OpenAsync(PlatformFileOpenRequest request)
    {
        OpenRequests.Add(request);
        return OpenHandler(request);
    }

    public Task<FileResult?> SaveAsync(PlatformFileSaveRequest request)
    {
        SaveRequests.Add(request);
        return SaveHandler(request);
    }

    public Task<FileResult?> PickFolderAsync(string? title)
    {
        FolderRequests.Add(title);
        return FolderHandler(title);
    }
}

public sealed class HeadlessDateTimePicker : IPlatformDateTimePicker
{
    public List<(DateTime Value, DateTime Minimum, DateTime Maximum)> DateRequests { get; } = [];

    public List<(TimeSpan Value, bool Is24Hour)> TimeRequests { get; } = [];

    public Func<DateTime, DateTime, DateTime, Task<DateTime?>> DateHandler { get; set; } = (_, _, _) => Task.FromResult<DateTime?>(null);

    public Func<TimeSpan, bool, Task<TimeSpan?>> TimeHandler { get; set; } = (_, _) => Task.FromResult<TimeSpan?>(null);

    public Task<DateTime?> PickDateAsync(DateTime value, DateTime minimum, DateTime maximum)
    {
        DateRequests.Add((value, minimum, maximum));
        return DateHandler(value, minimum, maximum);
    }

    public Task<TimeSpan?> PickTimeAsync(TimeSpan value, bool is24Hour)
    {
        TimeRequests.Add((value, is24Hour));
        return TimeHandler(value, is24Hour);
    }
}

public sealed class HeadlessStatusBar : IPlatformStatusBar
{
    public Color BackColor { get; set; }

    public StatusBarTextColor TextColor { get; set; }

    public bool Visible { get; set; } = true;
}

public sealed class HeadlessSecureStorage : IPlatformSecureStorage
{
    public Dictionary<string, string> Values { get; } = [];

    public string? Get(string key) => Values.TryGetValue(key, out string? value) ? value : null;

    public void Set(string key, string value) => Values[key] = value;

    public bool Remove(string key) => Values.Remove(key);

    public void RemoveAll() => Values.Clear();
}

public sealed class HeadlessPreferences : IPlatformPreferences
{
    public Dictionary<string, Dictionary<string, string>> Stores { get; } = [];

    private Dictionary<string, string> Store(string? sharedName)
    {
        string name = sharedName ?? string.Empty;
        if (!Stores.TryGetValue(name, out Dictionary<string, string>? store))
        {
            Stores[name] = store = [];
        }

        return store;
    }

    public string? Get(string key, string? sharedName) => Store(sharedName).TryGetValue(key, out string? value) ? value : null;

    public void Set(string key, string? value, string? sharedName)
    {
        if (value is null)
        {
            Store(sharedName).Remove(key);
        }
        else
        {
            Store(sharedName)[key] = value;
        }
    }

    public bool ContainsKey(string key, string? sharedName) => Store(sharedName).ContainsKey(key);

    public void Remove(string key, string? sharedName) => Store(sharedName).Remove(key);

    public void Clear(string? sharedName) => Store(sharedName).Clear();
}

public sealed class HeadlessFileSystem : IPlatformFileSystem
{
    public HeadlessFileSystem(string appDataDirectory, string cacheDirectory)
    {
        AppDataDirectory = appDataDirectory;
        CacheDirectory = cacheDirectory;
    }

    public string AppDataDirectory { get; }

    public string CacheDirectory { get; }

    /// <summary>The packaged files (name → content).</summary>
    public Dictionary<string, byte[]> PackageFiles { get; } = [];

    public Stream OpenAppPackageFile(string fileName)
        => PackageFiles.TryGetValue(fileName, out byte[]? content) ? new MemoryStream(content, writable: false) : throw new FileNotFoundException(fileName);

    public bool AppPackageFileExists(string fileName) => PackageFiles.ContainsKey(fileName);
}

public sealed class HeadlessGeolocation : IPlatformGeolocation
{
    private Action<Location>? _changed;
    private Action<string>? _failed;

    /// <summary>The location the device reports (<see langword="null"/>: none, the request times out).</summary>
    public Location? Location { get; set; }

    public List<GeolocationRequest> Requests { get; } = [];

    public bool Listening => _changed is not null;

    public Location? GetLastKnownLocation() => Location;

    public async Task<Location?> GetLocationAsync(GeolocationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (Location is { } location)
        {
            return location;
        }

        try
        {
            await Task.Delay(request.Timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
        }

        return null;
    }

    public bool StartListening(GeolocationRequest request, Action<Location> changed, Action<string> failed)
    {
        _changed = changed;
        _failed = failed;
        return true;
    }

    public void StopListening()
    {
        _changed = null;
        _failed = null;
    }

    /// <summary>Simulates a new location (reported to the listener from another thread, like a real provider).</summary>
    public void Move(Location location)
    {
        Location = location;
        Action<Location>? changed = _changed;
        if (changed is not null)
        {
            Task.Run(() => changed(location)).Wait();
        }
    }

    /// <summary>Simulates a provider error.</summary>
    public void Fail(string error) => _failed?.Invoke(error);
}

public sealed class HeadlessLocalNotifications : IPlatformLocalNotifications
{
    public List<PlatformNotification> Shown { get; } = [];

    public List<(PlatformNotification Notification, DateTime When)> Scheduled { get; } = [];

    public List<int> Cancelled { get; } = [];

    public Dictionary<string, (string Name, bool Important)> Channels { get; } = [];

    public bool Show(PlatformNotification notification)
    {
        Shown.Add(notification);
        PlatformDeviceEvents.RaiseNotificationPresented(notification.Id, notification.Title, notification.Body, notification.Data);
        return true;
    }

    public bool Schedule(PlatformNotification notification, DateTime when)
    {
        Scheduled.Add((notification, when));
        return true;
    }

    public void Cancel(int id)
    {
        Cancelled.Add(id);
        Shown.RemoveAll(n => n.Id == id);
        Scheduled.RemoveAll(s => s.Notification.Id == id);
    }

    public void CancelAll()
    {
        Shown.Clear();
        Scheduled.Clear();
    }

    public void CreateChannel(string id, string name, bool important) => Channels[id] = (name, important);
}

/// <summary>
///  A scriptable push service: <see cref="RegisterHandler"/> answers the registrations (default: the token
///  <see cref="Token"/>); <see cref="Receive"/>, <see cref="Tap"/>, <see cref="RefreshToken"/> and <see cref="Fail"/> inject
///  what the service would report.
/// </summary>
public sealed class HeadlessPushNotifications : IPushNotificationProvider
{
    public string Name { get; set; } = "Headless";

    /// <summary>The token the default handler registers with.</summary>
    public string Token { get; set; } = "headless-push-token";

    /// <summary>Answers <see cref="RegisterAsync"/> (throw for a failed registration).</summary>
    public Func<Task<string>>? RegisterHandler { get; set; }

    public int Registrations { get; private set; }

    public int Unregistrations { get; private set; }

    public Task<string> RegisterAsync()
    {
        Registrations++;
        return RegisterHandler?.Invoke() ?? Task.FromResult(Token);
    }

    public Task UnregisterAsync()
    {
        Unregistrations++;
        return Task.CompletedTask;
    }

    /// <summary>The service gives a new token.</summary>
    public void RefreshToken(string token)
    {
        Token = token;
        PlatformDeviceEvents.RaisePushTokenChanged(token);
    }

    /// <summary>The service reports a failure (for example the token could not be refreshed).</summary>
    public void Fail(string error) => PlatformDeviceEvents.RaisePushRegistrationFailed(error);

    /// <summary>A message arrives while the application runs.</summary>
    public void Receive(PushNotificationMessage message) => PlatformDeviceEvents.RaisePushMessageReceived(message);

    /// <summary>The user taps a notification (<paramref name="launched"/>: it starts the application).</summary>
    public void Tap(PushNotificationMessage message, bool launched = false) => PlatformDeviceEvents.RaisePushNotificationTapped(message, launched);
}

public sealed class HeadlessAppLinks : IPlatformAppLinks
{
    public Uri? LaunchUri { get; set; }
}

public sealed class HeadlessContacts : IPlatformContacts
{
    public int Requests { get; private set; }

    /// <summary>The picker (default: the user cancels).</summary>
    public Func<Task<Contact?>> Handler { get; set; } = () => Task.FromResult<Contact?>(null);

    public Task<Contact?> PickContactAsync()
    {
        Requests++;
        return Handler();
    }
}

public sealed class HeadlessAuthentication : IPlatformAuthentication
{
    public BiometricKind Kind { get; set; } = BiometricKind.Fingerprint;

    public BiometricAvailability Availability { get; set; } = BiometricAvailability.Available;

    public List<BiometricRequest> Requests { get; } = [];

    /// <summary>
    ///  The prompt (default: succeeds when <see cref="Availability"/> is available, else reports it). The token is the
    ///  caller's: a handler that waits should observe it.
    /// </summary>
    public Func<BiometricRequest, CancellationToken, Task<BiometricResult>> Handler { get; set; }

    public HeadlessAuthentication()
    {
        Handler = (_, _) => Task.FromResult(Availability switch
        {
            BiometricAvailability.Available => BiometricResult.Succeeded,
            BiometricAvailability.NotEnrolled => BiometricResult.NotEnrolled,
            BiometricAvailability.Lockout => BiometricResult.Lockout,
            _ => BiometricResult.NotAvailable,
        });
    }

    public BiometricAvailability GetAvailability(bool allowDeviceCredential) => Availability;

    public Task<BiometricResult> AuthenticateAsync(BiometricRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Handler(request, cancellationToken);
    }
}

public sealed class HeadlessBarcodeScanner : IPlatformBarcodeScanner
{
    public bool HasCamera { get; set; } = true;

    /// <summary>Like Android (default): the frames are decoded by the application decoder.</summary>
    public bool NeedsDecoder { get; set; } = true;

    public List<PlatformBarcodeScanRequest> Requests { get; } = [];

    /// <summary>
    ///  The camera frames the scanner "sees" (default: none). With <see cref="NeedsDecoder"/>, the default handler
    ///  hands them to the request's decoder, like the Android scanner, and completes with the first code.
    /// </summary>
    public List<BarcodeLuminanceImage> Frames { get; } = [];

    /// <summary>The scanner (default: decodes <see cref="Frames"/>, else the user cancels).</summary>
    public Func<PlatformBarcodeScanRequest, CancellationToken, Task<BarcodeResult?>> Handler { get; set; }

    /// <summary>The system reader of pictures (when <see cref="NeedsDecoder"/> is false).</summary>
    public Func<string, BarcodeFormat, Task<IReadOnlyList<BarcodeResult>>> ImageHandler { get; set; } = (_, _) => Task.FromResult<IReadOnlyList<BarcodeResult>>([]);

    public HeadlessBarcodeScanner()
    {
        Handler = (request, token) => Task.Run(() =>
        {
            foreach (BarcodeLuminanceImage frame in Frames)
            {
                token.ThrowIfCancellationRequested();
                if (request.Decoder?.Decode(frame, request.Formats) is { } result)
                {
                    return result;
                }
            }

            return (BarcodeResult?)null;
        });
    }

    public Task<BarcodeResult?> ScanAsync(PlatformBarcodeScanRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Handler(request, cancellationToken);
    }

    public Task<IReadOnlyList<BarcodeResult>> DecodeImageAsync(string path, BarcodeFormat formats) => ImageHandler(path, formats);
}

public sealed class HeadlessEmail : IPlatformEmail
{
    public bool IsComposeSupported { get; set; } = true;

    public List<EmailMessage> Messages { get; } = [];

    /// <summary>The composer (default: the message is handed over).</summary>
    public Func<EmailMessage, Task<bool>> Handler { get; set; } = _ => Task.FromResult(true);

    public Task<bool> ComposeAsync(EmailMessage message)
    {
        Messages.Add(message);
        return Handler(message);
    }
}

public sealed class HeadlessSms : IPlatformSms
{
    public bool IsComposeSupported { get; set; } = true;

    public List<SmsMessage> Messages { get; } = [];

    public Func<SmsMessage, Task<bool>> Handler { get; set; } = _ => Task.FromResult(true);

    public Task<bool> ComposeAsync(SmsMessage message)
    {
        Messages.Add(message);
        return Handler(message);
    }
}

public sealed class HeadlessPhoneDialer : IPlatformPhoneDialer
{
    public bool IsSupported { get; set; } = true;

    public List<string> Numbers { get; } = [];

    public Task<bool> OpenAsync(string number)
    {
        Numbers.Add(number);
        return Task.FromResult(IsSupported);
    }
}

public sealed class HeadlessMap : IPlatformMap
{
    public List<PlatformMapRequest> Requests { get; } = [];

    public Task<bool> OpenAsync(PlatformMapRequest request)
    {
        Requests.Add(request);
        return Task.FromResult(true);
    }
}

public sealed class HeadlessVibration : IPlatformVibration
{
    public bool IsSupported { get; set; } = true;

    public List<TimeSpan> Vibrations { get; } = [];

    public int Cancellations { get; private set; }

    public void Vibrate(TimeSpan duration) => Vibrations.Add(duration);

    public void Cancel() => Cancellations++;
}

public sealed class HeadlessHapticFeedback : IPlatformHapticFeedback
{
    public bool IsSupported { get; set; } = true;

    public List<HapticFeedbackType> Performed { get; } = [];

    public void Perform(HapticFeedbackType type) => Performed.Add(type);
}
