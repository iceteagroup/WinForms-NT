// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Devices;

/// <summary>The device permissions (the names of Wisej.NET Hybrid's <c>PermissionType</c>).</summary>
public enum PermissionType
{
    /// <summary>Read the calendar.</summary>
    CalendarRead,

    /// <summary>Write the calendar.</summary>
    CalendarWrite,

    /// <summary>The camera.</summary>
    Camera,

    /// <summary>Read the contacts.</summary>
    ContactsRead,

    /// <summary>Write the contacts.</summary>
    ContactsWrite,

    /// <summary>The flashlight.</summary>
    Flashlight,

    /// <summary>The location, also while the application is in the background.</summary>
    LocationAlways,

    /// <summary>The location while the application is used.</summary>
    LocationWhenInUse,

    /// <summary>The media files (images, videos, audio) of the shared storage.</summary>
    Media,

    /// <summary>The microphone.</summary>
    Microphone,

    /// <summary>Phone features (calls, phone state).</summary>
    Phone,

    /// <summary>The photos and videos of the shared storage.</summary>
    Photos,

    /// <summary>Reminders (iOS).</summary>
    Reminders,

    /// <summary>Body sensors.</summary>
    Sensors,

    /// <summary>Send and read SMS.</summary>
    Sms,

    /// <summary>Speech recognition.</summary>
    Speech,

    /// <summary>Read the shared storage.</summary>
    StorageRead,

    /// <summary>Write the shared storage.</summary>
    StorageWrite,

    /// <summary>Post notifications (Android 13+; granted on earlier versions while notifications are enabled).</summary>
    Notifications,
}

/// <summary>The status of a permission (the names of Wisej.NET Hybrid's <c>PermissionStatus</c>).</summary>
public enum PermissionStatus
{
    /// <summary>Not granted or requested yet, or unknown (also: the platform has no runtime permissions).</summary>
    Unknown,

    /// <summary>The user denied the permission.</summary>
    Denied,

    /// <summary>The feature is disabled (for example notifications turned off for the app).</summary>
    Disabled,

    /// <summary>The user granted the permission.</summary>
    Granted,

    /// <summary>The permission is restricted (parental controls, policies).</summary>
    Restricted,

    /// <summary>The permission is granted in a limited form (a selection of photos, approximate location).</summary>
    Limited,
}

/// <summary>The color of the status bar icons and text (Wisej.NET Hybrid's <c>StatusBarTextColor</c>).</summary>
public enum StatusBarTextColor
{
    /// <summary>Dark icons, for a light status bar.</summary>
    Black,

    /// <summary>Light icons, for a dark status bar.</summary>
    White,
}

/// <summary>The accuracy of a location request.</summary>
public enum GeolocationAccuracy
{
    /// <summary>The platform default (medium).</summary>
    Default,

    /// <summary>About 3000 m.</summary>
    Lowest,

    /// <summary>About 1000 m.</summary>
    Low,

    /// <summary>About 100 m (network).</summary>
    Medium,

    /// <summary>About 10 m (GPS).</summary>
    High,

    /// <summary>The best the device can do.</summary>
    Best,
}

/// <summary>The criteria of a location request.</summary>
public sealed class GeolocationRequest
{
    public GeolocationRequest()
    {
    }

    public GeolocationRequest(GeolocationAccuracy accuracy)
    {
        DesiredAccuracy = accuracy;
    }

    public GeolocationRequest(GeolocationAccuracy accuracy, TimeSpan timeout)
    {
        DesiredAccuracy = accuracy;
        Timeout = timeout;
    }

    /// <summary>The desired accuracy.</summary>
    public GeolocationAccuracy DesiredAccuracy { get; set; } = GeolocationAccuracy.Default;

    /// <summary>How long to wait for a location (default 30 seconds).</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>For listening: the minimum time between two updates.</summary>
    public TimeSpan MinimumTime { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>iOS 14+ only (temporary full accuracy). Ignored on Android.</summary>
    public bool RequestFullAccuracy { get; set; }
}

/// <summary>A location reported by the device.</summary>
public sealed class Location
{
    public Location()
    {
    }

    public Location(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
        Timestamp = DateTimeOffset.UtcNow;
    }

    public Location(double latitude, double longitude, DateTimeOffset timestamp)
    {
        Latitude = latitude;
        Longitude = longitude;
        Timestamp = timestamp;
    }

    public Location(double latitude, double longitude, double altitude)
        : this(latitude, longitude)
    {
        Altitude = altitude;
    }

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    /// <summary>The altitude in meters, if known.</summary>
    public double? Altitude { get; set; }

    /// <summary>The horizontal accuracy in meters, if known.</summary>
    public double? Accuracy { get; set; }

    /// <summary>The vertical accuracy in meters, if known.</summary>
    public double? VerticalAccuracy { get; set; }

    /// <summary>The speed in meters per second, if known.</summary>
    public double? Speed { get; set; }

    /// <summary>The course in degrees from true north, if known.</summary>
    public double? Course { get; set; }

    /// <summary>When the location was determined (UTC).</summary>
    public DateTimeOffset Timestamp { get; set; }

    /// <summary>Whether the location comes from a mock provider (emulators, test tools).</summary>
    public bool IsFromMockProvider { get; set; }

    /// <summary>Whether the reading has a reduced accuracy (iOS approximate location; always false on Android).</summary>
    public bool ReducedAccuracy { get; set; }

    /// <summary>The distance in kilometers between two locations (haversine formula).</summary>
    public static double CalculateDistance(Location start, Location end)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        const double EarthRadiusKm = 6371.0;
        double dLat = ToRadians(end.Latitude - start.Latitude);
        double dLon = ToRadians(end.Longitude - start.Longitude);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(ToRadians(start.Latitude)) * Math.Cos(ToRadians(end.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

        static double ToRadians(double degrees) => degrees * Math.PI / 180;
    }

    public override string ToString()
        => string.Create(Globalization.CultureInfo.InvariantCulture, $"Latitude: {Latitude}, Longitude: {Longitude}, Accuracy: {Accuracy}");
}

/// <summary>Provides data for <see cref="DeviceGeolocation.LocationChanged"/>.</summary>
public sealed class GeolocationLocationChangedEventArgs : EventArgs
{
    public GeolocationLocationChangedEventArgs(Location location) => Location = location;

    public Location Location { get; }
}

/// <summary>Provides data for <see cref="DeviceGeolocation.ListeningFailed"/>.</summary>
public sealed class GeolocationListeningFailedEventArgs : EventArgs
{
    public GeolocationListeningFailedEventArgs(string error) => Error = error;

    public string Error { get; }
}

/// <summary>Provides data for the events of <see cref="DeviceLocalNotification"/>.</summary>
public sealed class LocalNotificationEventArgs : EventArgs
{
    public LocalNotificationEventArgs(int id, string title, string body, string? data)
    {
        Id = id;
        Title = title;
        Body = body;
        Data = data;
    }

    /// <summary>The identifier returned by <see cref="DeviceLocalNotification.Show"/> or <see cref="DeviceLocalNotification.Schedule"/>.</summary>
    public int Id { get; }

    public string Title { get; }

    public string Body { get; }

    /// <summary>The application data passed when the notification was created.</summary>
    public string? Data { get; }
}

/// <summary>Provides data for <see cref="DeviceAppLinks.LinkReceived"/>.</summary>
public sealed class AppLinkReceivedEventArgs : EventArgs
{
    public AppLinkReceivedEventArgs(Uri uri) => Uri = uri;

    /// <summary>The link the application was opened with.</summary>
    public Uri Uri { get; }
}

/// <summary>
///  A file returned by a picker (<see cref="DeviceMedia"/>, the native file dialogs): a local copy with its name and
///  content type. Platforms may derive from it (for example to write back to a document the user chose).
/// </summary>
public class FileResult
{
    public FileResult(string fullPath, string? contentType = null, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(fullPath);
        FullPath = fullPath;
        FileName = string.IsNullOrEmpty(fileName) ? Path.GetFileName(fullPath) : fileName;
        ContentType = string.IsNullOrEmpty(contentType) ? NTMimeTypes.FromFileName(FileName) : contentType;
    }

    /// <summary>The local path of the file.</summary>
    public string FullPath { get; }

    /// <summary>The name of the file as the user sees it (the document name).</summary>
    public string FileName { get; }

    /// <summary>The MIME type, for example <c>image/jpeg</c>.</summary>
    public string ContentType { get; }

    /// <summary>The URI of the document the file comes from (an Android <c>content://</c> URI), if any.</summary>
    public string? ContentUri { get; init; }

    /// <summary>The size in bytes, or -1 when unknown (a folder, a missing file).</summary>
    public long Length => File.Exists(FullPath) ? new FileInfo(FullPath).Length : -1;

    /// <summary>Opens the file for reading.</summary>
    public virtual Stream OpenRead() => new FileStream(FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);

    /// <summary>Opens the file for reading.</summary>
    public Task<Stream> OpenReadAsync() => Task.FromResult(OpenRead());

    /// <summary>Opens the file (or the document it comes from) for writing; the content is replaced.</summary>
    public virtual Stream OpenWrite() => new FileStream(FullPath, FileMode.Create, FileAccess.ReadWrite);

    public override string ToString() => FileName;
}
