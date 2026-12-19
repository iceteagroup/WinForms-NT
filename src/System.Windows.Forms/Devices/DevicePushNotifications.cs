// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Devices;

/// <summary>
///  Remote (push) notifications: the permission, the registration with the push service of the platform (the device
///  token the application sends to its server), and the notifications and data messages the server sends. iOS: Apple
///  Push Notification service (APNs), built in. Android: no built-in provider (Firebase Cloud Messaging needs the Google
///  services libraries and the app's Firebase configuration, which WinForms-NT does not bundle): the application sets
///  <see cref="Provider"/> to an <see cref="IPushNotificationProvider"/> over FCM (or another service), see
///  docs/MOBILE-NATIVE.md. Desktop: no provider unless the application sets one.
/// </summary>
/// <remarks>
///  <para>
///  The flow: <see cref="RequestPermissionAsync"/> (alerts, sounds, badges), then <see cref="RegisterAsync"/>, which
///  completes with the device token (or <see langword="null"/>, with <see cref="RegistrationFailed"/> raised); the
///  application sends the token to its server, again whenever <see cref="TokenChanged"/> is raised. A notification
///  received while the application is in the foreground raises <see cref="MessageReceived"/> (and is shown as a
///  banner unless <see cref="ShowInForeground"/> is <see langword="false"/>); a data-only message (iOS
///  <c>content-available</c>) raises it too. A tap on a notification raises <see cref="NotificationTapped"/>, also when
///  the tap launched the application: events raised before a handler is attached are kept for the first handler.
///  </para>
///  <para>
///  Events are raised on the UI thread. Providers report through <see cref="PlatformDeviceEvents"/>
///  (<see cref="PlatformDeviceEvents.RaisePushTokenChanged"/>, <see cref="PlatformDeviceEvents.RaisePushMessageReceived"/>,
///  <see cref="PlatformDeviceEvents.RaisePushNotificationTapped"/>, <see cref="PlatformDeviceEvents.RaisePushRegistrationFailed"/>)
///  from any thread, also before the WinForms platform runs (the events are then delivered once it runs).
///  </para>
/// </remarks>
public sealed class DevicePushNotifications
{
    private const string TokenPreference = "winformsnt.push.token";
    private const int MaxPending = 64;

    private static readonly ConcurrentQueue<Action<DevicePushNotifications>> s_early = new();

    private IPushNotificationProvider? _provider;
    private bool _providerSet;
    private string? _token;
    private bool _tokenLoaded;
    private EventHandler<PushNotificationEventArgs>? _messageReceived;
    private EventHandler<PushNotificationEventArgs>? _notificationTapped;
    private readonly List<PushNotificationEventArgs> _pendingMessages = [];
    private readonly List<PushNotificationEventArgs> _pendingTaps = [];

    internal DevicePushNotifications()
    {
    }

    /// <summary>
    ///  The push service: the platform's (iOS: APNs) unless the application sets another one (Android: an FCM provider).
    ///  Setting <see langword="null"/> goes back to the platform's.
    /// </summary>
    public IPushNotificationProvider? Provider
    {
        get => _providerSet ? _provider : Device.Native?.PushNotifications;
        set
        {
            _provider = value;
            _providerSet = value is not null;
        }
    }

    /// <summary>Whether a push service is available (<see cref="Provider"/> is set).</summary>
    public bool IsSupported => Provider is not null;

    /// <summary>The name of the push service (<c>APNs</c>, <c>FCM</c>...), or <see langword="null"/>.</summary>
    public string? Service => Provider?.Name;

    /// <summary>
    ///  The last device token received (also from a previous run of the application: it is kept in the preferences), or
    ///  <see langword="null"/>.
    /// </summary>
    public string? Token
    {
        get
        {
            if (!_tokenLoaded)
            {
                _tokenLoaded = true;
                _token ??= LoadToken();
            }

            return _token;
        }
    }

    /// <summary>Whether <see cref="RegisterAsync"/> succeeded and <see cref="Unregister"/> was not called since.</summary>
    public bool IsRegistered { get; private set; }

    /// <summary>The error of the last failed registration, or <see langword="null"/>.</summary>
    public string? LastError { get; private set; }

    /// <summary>
    ///  Whether a notification received while the application is in the foreground is also shown by the system (a
    ///  banner, in the notification list, with its sound). <see cref="MessageReceived"/> is raised either way. Default:
    ///  <see langword="true"/>.
    /// </summary>
    public bool ShowInForeground { get; set; } = true;

    /// <summary>Raised on the UI thread when the push service gives a new device token (registration or refresh).</summary>
    public event EventHandler<PushTokenChangedEventArgs>? TokenChanged;

    /// <summary>Raised on the UI thread when the registration with the push service fails.</summary>
    public event EventHandler<PushRegistrationFailedEventArgs>? RegistrationFailed;

    /// <summary>
    ///  Raised on the UI thread when a notification or a data message is received while the application runs. Messages
    ///  received before the first handler is attached are delivered to it.
    /// </summary>
    public event EventHandler<PushNotificationEventArgs>? MessageReceived
    {
        add => _messageReceived = Attach(_messageReceived, value, _pendingMessages, OnMessageReceived);
        remove => _messageReceived -= value;
    }

    /// <summary>
    ///  Raised on the UI thread when the user taps a push notification of the application, while it runs or to launch
    ///  it (<see cref="PushNotificationEventArgs.Launched"/>). A tap that started the application is delivered to the
    ///  first handler attached.
    /// </summary>
    public event EventHandler<PushNotificationEventArgs>? NotificationTapped
    {
        add => _notificationTapped = Attach(_notificationTapped, value, _pendingTaps, OnNotificationTapped);
        remove => _notificationTapped -= value;
    }

    /// <summary>
    ///  Asks for the permission to show notifications (alerts, sounds, badges): the same as
    ///  <see cref="DevicePermissions.RequestAsync"/> with <see cref="PermissionType.Notifications"/>. Data messages and
    ///  the registration itself do not need it.
    /// </summary>
    public Task<PermissionStatus> RequestPermissionAsync()
    {
        if (Provider is null)
        {
            throw Device.NotSupported(nameof(Device.PushNotifications));
        }

        return Device.Permissions.RequestAsync(PermissionType.Notifications);
    }

    /// <summary>
    ///  Registers with the push service and completes on the UI thread with the device token, or with
    ///  <see langword="null"/> when the registration failed (<see cref="LastError"/>, <see cref="RegistrationFailed"/>).
    ///  The token may change: send it to the server again on <see cref="TokenChanged"/>.
    /// </summary>
    public Task<string?> RegisterAsync()
    {
        IPushNotificationProvider provider = Provider ?? throw Device.NotSupported(nameof(Device.PushNotifications));
        return NTDeviceTasks.OnUIThread(Register(provider), null);

        async Task<string?> Register(IPushNotificationProvider provider)
        {
            try
            {
                string token = await provider.RegisterAsync().ConfigureAwait(false);
                if (string.IsNullOrEmpty(token))
                {
                    throw new InvalidOperationException($"{provider.Name} returned no token.");
                }

                NTDispatcher.Post(() =>
                {
                    IsRegistered = true;
                    LastError = null;
                    OnTokenReceived(token);
                });
                return token;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                NTDispatcher.Post(() => OnRegistrationFailed(ex.Message));
                return null;
            }
        }
    }

    /// <summary>The same as <see cref="RegisterAsync"/>, waiting in a modal loop.</summary>
    public string? Register() => NTDeviceTasks.Wait(RegisterAsync());

    /// <summary>
    ///  Unregisters from the push service: the server's notifications are no longer delivered (the application should
    ///  also tell its server). The stored <see cref="Token"/> is forgotten.
    /// </summary>
    public Task UnregisterAsync()
    {
        IPushNotificationProvider provider = Provider ?? throw Device.NotSupported(nameof(Device.PushNotifications));
        IsRegistered = false;
        _token = null;
        _tokenLoaded = true;
        SaveToken(null);
        return NTDeviceTasks.OnUIThread(Unregister(provider), false);

        static async Task<bool> Unregister(IPushNotificationProvider provider)
        {
            await provider.UnregisterAsync().ConfigureAwait(false);
            return true;
        }
    }

    /// <summary>The same as <see cref="UnregisterAsync"/>, without waiting.</summary>
    public void Unregister() => _ = UnregisterAsync();

    internal void OnTokenReceived(string token)
    {
        string? previous = Token;
        _token = token;
        if (previous == token)
        {
            return;
        }

        SaveToken(token);
        TokenChanged?.Invoke(this, new PushTokenChangedEventArgs(token, previous, Service));
    }

    internal void OnRegistrationFailed(string error)
    {
        IsRegistered = false;
        LastError = error;
        RegistrationFailed?.Invoke(this, new PushRegistrationFailedEventArgs(error, Service));
    }

    internal void OnMessageReceived(PushNotificationEventArgs e) => Raise(_messageReceived, _pendingMessages, e);

    internal void OnNotificationTapped(PushNotificationEventArgs e) => Raise(_notificationTapped, _pendingTaps, e);

    private void Raise(EventHandler<PushNotificationEventArgs>? handler, List<PushNotificationEventArgs> pending, PushNotificationEventArgs e)
    {
        if (handler is null)
        {
            if (pending.Count >= MaxPending)
            {
                pending.RemoveAt(0);
            }

            pending.Add(e);
            return;
        }

        handler.Invoke(this, e);
    }

    private static EventHandler<PushNotificationEventArgs>? Attach(
        EventHandler<PushNotificationEventArgs>? handlers,
        EventHandler<PushNotificationEventArgs>? value,
        List<PushNotificationEventArgs> pending,
        Action<PushNotificationEventArgs> raise)
    {
        bool first = handlers is null;
        handlers += value;
        if (first && handlers is not null && pending.Count > 0)
        {
            PushNotificationEventArgs[] events = [.. pending];
            pending.Clear();
            NTDispatcher.Post(() =>
            {
                foreach (PushNotificationEventArgs e in events)
                {
                    raise(e);
                }
            });
        }

        return handlers;
    }

    private static string? LoadToken()
    {
        try
        {
            return Device.Native is not null ? Device.Preferences.Get<string?>(TokenPreference, null) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void SaveToken(string? token)
    {
        try
        {
            if (Device.Native is null)
            {
                return;
            }

            if (token is null)
            {
                Device.Preferences.Remove(TokenPreference);
            }
            else
            {
                Device.Preferences.Set(TokenPreference, token);
            }
        }
        catch (Exception)
        {
            // No preferences: the token is only kept in memory.
        }
    }

    /// <summary>
    ///  Runs <paramref name="action"/> on the UI thread with the module; before the WinForms platform is installed (a
    ///  push service that starts with the process), once it is.
    /// </summary>
    internal static void Dispatch(Action<DevicePushNotifications> action)
    {
        if (NTPlatform.IsInitialized)
        {
            NTDispatcher.Post(() => action(Device.PushNotifications));
        }
        else
        {
            s_early.Enqueue(action);
        }
    }

    /// <summary>Delivers the events reported before the platform was installed (from <see cref="Device.PushNotifications"/>).</summary>
    internal static void FlushEarly()
    {
        if (s_early.IsEmpty || !NTPlatform.IsInitialized)
        {
            return;
        }

        while (s_early.TryDequeue(out Action<DevicePushNotifications>? action))
        {
            NTDispatcher.Post(() => action(Device.PushNotifications));
        }
    }
}

/// <summary>
///  A push service for <see cref="DevicePushNotifications"/>: the platform's (<see cref="IPlatformDevice.PushNotifications"/>,
///  iOS APNs) or the application's (<see cref="DevicePushNotifications.Provider"/>, for example over Firebase Cloud
///  Messaging on Android). It reports tokens, messages and taps with <see cref="PlatformDeviceEvents"/>.
/// </summary>
public interface IPushNotificationProvider
{
    /// <summary>The name of the service (<c>APNs</c>, <c>FCM</c>...).</summary>
    string Name { get; }

    /// <summary>
    ///  Registers the device with the service and completes, on any thread, with its token; fails (throws) with the
    ///  reason when the registration fails.
    /// </summary>
    Task<string> RegisterAsync();

    /// <summary>Unregisters the device (deletes the token).</summary>
    Task UnregisterAsync();
}

/// <summary>A push notification or data message (<see cref="DevicePushNotifications"/>).</summary>
public sealed class PushNotificationMessage
{
    /// <summary>Creates a message.</summary>
    public PushNotificationMessage(string? title, string? body, IReadOnlyDictionary<string, string>? data = null, string? messageId = null, string? payload = null)
    {
        Title = title;
        Body = body;
        Data = data ?? ReadOnlyDictionary<string, string>.Empty;
        MessageId = messageId;
        Payload = payload;
    }

    /// <summary>The title shown, or <see langword="null"/> (a data-only message).</summary>
    public string? Title { get; }

    /// <summary>The text shown, or <see langword="null"/>.</summary>
    public string? Body { get; }

    /// <summary>
    ///  The custom data of the message: the keys of the payload outside <c>aps</c> on iOS (values that are not strings as
    ///  JSON), the data of an FCM message on Android.
    /// </summary>
    public IReadOnlyDictionary<string, string> Data { get; }

    /// <summary>The identifier of the message given by the service, or <see langword="null"/>.</summary>
    public string? MessageId { get; }

    /// <summary>The whole payload as JSON when the platform has one (iOS: the notification's user info), or <see langword="null"/>.</summary>
    public string? Payload { get; }

    /// <summary>Whether the message is shown to the user (has a title or a body), as opposed to a data-only message.</summary>
    public bool HasAlert => !string.IsNullOrEmpty(Title) || !string.IsNullOrEmpty(Body);
}

/// <summary>Provides data for <see cref="DevicePushNotifications.MessageReceived"/> and <see cref="DevicePushNotifications.NotificationTapped"/>.</summary>
public sealed class PushNotificationEventArgs : EventArgs
{
    public PushNotificationEventArgs(PushNotificationMessage message, bool launched = false)
    {
        Message = message ?? throw new ArgumentNullException(nameof(message));
        Launched = launched;
    }

    public PushNotificationMessage Message { get; }

    /// <summary>For a tap: whether it launched the application (it was not running).</summary>
    public bool Launched { get; }

    /// <summary>The same as <see cref="PushNotificationMessage.Title"/>.</summary>
    public string? Title => Message.Title;

    /// <summary>The same as <see cref="PushNotificationMessage.Body"/>.</summary>
    public string? Body => Message.Body;

    /// <summary>The same as <see cref="PushNotificationMessage.Data"/>.</summary>
    public IReadOnlyDictionary<string, string> Data => Message.Data;
}

/// <summary>Provides data for <see cref="DevicePushNotifications.TokenChanged"/>.</summary>
public sealed class PushTokenChangedEventArgs : EventArgs
{
    public PushTokenChangedEventArgs(string token, string? previousToken, string? service)
    {
        Token = token;
        PreviousToken = previousToken;
        Service = service;
    }

    /// <summary>The new device token (APNs: hexadecimal; FCM: the registration token).</summary>
    public string Token { get; }

    /// <summary>The token known before (also from a previous run), or <see langword="null"/>.</summary>
    public string? PreviousToken { get; }

    /// <summary>The name of the push service.</summary>
    public string? Service { get; }
}

/// <summary>Provides data for <see cref="DevicePushNotifications.RegistrationFailed"/>.</summary>
public sealed class PushRegistrationFailedEventArgs : EventArgs
{
    public PushRegistrationFailedEventArgs(string error, string? service)
    {
        Error = error;
        Service = service;
    }

    /// <summary>The reason given by the platform (for example a missing <c>aps-environment</c> entitlement).</summary>
    public string Error { get; }

    /// <summary>The name of the push service.</summary>
    public string? Service { get; }
}
