// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="Device.PushNotifications"/> with the scriptable push service of <see cref="HeadlessDevice"/>: registration,
///  token changes (kept in the preferences), failures, messages, taps (also before a handler is attached), the
///  application's own provider, and the desktop without a provider.
/// </summary>
public class PushNotificationTests : HeadlessTest, IDisposable
{
    private readonly HeadlessDevice _device = new();

    public PushNotificationTests()
    {
        Platform.Device = _device;
    }

    public new void Dispose()
    {
        Platform.Device = null;
        base.Dispose();
    }

    private static T Run<T>(Task<T> task)
    {
        long end = Environment.TickCount64 + 5000;
        while (!task.IsCompleted && Environment.TickCount64 < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }

        Assert.True(task.IsCompleted, "The task did not complete.");
        return task.GetAwaiter().GetResult();
    }

    [Fact]
    public void WithoutAProvider_IsNotSupported()
    {
        Platform.Device = null;
        try
        {
            Assert.False(Device.PushNotifications.IsSupported);
            Assert.Null(Device.PushNotifications.Service);
            Assert.Null(Device.PushNotifications.Token);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.PushNotifications.RegisterAsync(); });
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.PushNotifications.RequestPermissionAsync(); });
        }
        finally
        {
            Platform.Device = _device;
        }
    }

    [Fact]
    public void Register_CompletesWithTheToken_AndRaisesTokenChangedOnce()
    {
        List<PushTokenChangedEventArgs> changes = [];
        Device.PushNotifications.TokenChanged += (s, e) => changes.Add(e);
        Assert.True(Device.PushNotifications.IsSupported);
        Assert.Equal("Headless", Device.PushNotifications.Service);
        Assert.False(Device.PushNotifications.IsRegistered);

        Assert.Equal("headless-push-token", Run(Device.PushNotifications.RegisterAsync()));
        DoEvents();
        Assert.True(Device.PushNotifications.IsRegistered);
        Assert.Equal("headless-push-token", Device.PushNotifications.Token);
        PushTokenChangedEventArgs change = Assert.Single(changes);
        Assert.Equal("headless-push-token", change.Token);
        Assert.Null(change.PreviousToken);
        Assert.Equal("Headless", change.Service);

        // The same token again (the next launch registers again): no change.
        Run(Device.PushNotifications.RegisterAsync());
        DoEvents();
        Assert.Single(changes);
        Assert.Equal(2, _device.PushNotifications.Registrations);

        // The service refreshes the token.
        _device.PushNotifications.RefreshToken("token-2");
        DoEvents();
        Assert.Equal(2, changes.Count);
        Assert.Equal("token-2", changes[1].Token);
        Assert.Equal("headless-push-token", changes[1].PreviousToken);
        Assert.Equal("token-2", Device.PushNotifications.Token);
    }

    [Fact]
    public void Token_IsKeptInThePreferences_ForTheNextRun()
    {
        Run(Device.PushNotifications.RegisterAsync());
        DoEvents();
        Device.ResetForTests();

        // A new run: the token is known before registering, and the same token is no change.
        Assert.Equal("headless-push-token", Device.PushNotifications.Token);
        int changes = 0;
        Device.PushNotifications.TokenChanged += (s, e) => changes++;
        Run(Device.PushNotifications.RegisterAsync());
        DoEvents();
        Assert.Equal(0, changes);

        // Unregistering forgets it.
        Device.PushNotifications.Unregister();
        DoEvents();
        Assert.Equal(1, _device.PushNotifications.Unregistrations);
        Assert.False(Device.PushNotifications.IsRegistered);
        Assert.Null(Device.PushNotifications.Token);
        Device.ResetForTests();
        Assert.Null(Device.PushNotifications.Token);
    }

    [Fact]
    public void FailedRegistration_CompletesWithNull_AndRaisesRegistrationFailed()
    {
        _device.PushNotifications.RegisterHandler = () => Task.FromException<string>(new InvalidOperationException("no valid aps-environment entitlement string found for application"));
        string? error = null;
        Device.PushNotifications.RegistrationFailed += (s, e) => error = e.Error;

        Assert.Null(Run(Device.PushNotifications.RegisterAsync()));
        DoEvents();
        Assert.Contains("aps-environment", error);
        Assert.Equal(error, Device.PushNotifications.LastError);
        Assert.False(Device.PushNotifications.IsRegistered);
        Assert.Null(Device.PushNotifications.Token);

        // A failure reported later by the service.
        _device.PushNotifications.Fail("token refresh failed");
        DoEvents();
        Assert.Equal("token refresh failed", error);
    }

    [Fact]
    public void Messages_AreRaisedOnTheUIThread_WithTheirData()
    {
        List<PushNotificationEventArgs> received = [];
        Thread? thread = null;
        Device.PushNotifications.MessageReceived += (s, e) =>
        {
            received.Add(e);
            thread = Thread.CurrentThread;
        };

        PushNotificationMessage message = new("Order shipped", "Order 42 left the warehouse", new Dictionary<string, string> { ["order"] = "42" }, "m-1");
        Task.Run(() => _device.PushNotifications.Receive(message)).Wait();
        Assert.Empty(received);
        DoEvents();
        PushNotificationEventArgs e = Assert.Single(received);
        Assert.Same(NTDispatcher.UIThread, thread);
        Assert.Equal("Order shipped", e.Title);
        Assert.Equal("42", e.Data["order"]);
        Assert.Equal("m-1", e.Message.MessageId);
        Assert.True(e.Message.HasAlert);
        Assert.False(e.Launched);

        // A data-only message.
        _device.PushNotifications.Receive(new PushNotificationMessage(null, null, new Dictionary<string, string> { ["sync"] = "1" }));
        DoEvents();
        Assert.False(received[1].Message.HasAlert);
        Assert.Equal("1", received[1].Data["sync"]);
    }

    [Fact]
    public void TapThatLaunchedTheApp_IsDeliveredToTheFirstHandler()
    {
        _device.PushNotifications.Tap(new PushNotificationMessage("Launch", "Body", new Dictionary<string, string> { ["page"] = "orders" }), launched: true);
        _device.PushNotifications.Receive(new PushNotificationMessage("Early", null));
        DoEvents();

        PushNotificationEventArgs? tapped = null;
        Device.PushNotifications.NotificationTapped += (s, e) => tapped = e;
        DoEvents();
        Assert.NotNull(tapped);
        Assert.True(tapped.Launched);
        Assert.Equal("orders", tapped.Data["page"]);

        // Later taps go to the handler directly.
        _device.PushNotifications.Tap(new PushNotificationMessage("Running", "Body"));
        DoEvents();
        Assert.Equal("Running", tapped.Title);
        Assert.False(tapped.Launched);

        // The early message waits for a MessageReceived handler.
        string? early = null;
        Device.PushNotifications.MessageReceived += (s, e) => early = e.Title;
        DoEvents();
        Assert.Equal("Early", early);
    }

    [Fact]
    public void ApplicationProvider_ReplacesThePlatformOne()
    {
        FakeFcm fcm = new();
        Platform.Device = null;
        try
        {
            Assert.False(Device.PushNotifications.IsSupported);
            Device.PushNotifications.Provider = fcm;
            Assert.True(Device.PushNotifications.IsSupported);
            Assert.Equal("FCM", Device.PushNotifications.Service);
            Assert.Equal("fcm-token", Run(Device.PushNotifications.RegisterAsync()));
            DoEvents();
            Assert.Equal("fcm-token", Device.PushNotifications.Token);

            Device.PushNotifications.Provider = null;
            Assert.False(Device.PushNotifications.IsSupported);
        }
        finally
        {
            Platform.Device = _device;
        }

        Device.PushNotifications.Provider = fcm;
        Assert.Same(fcm, Device.PushNotifications.Provider);
        Device.PushNotifications.Provider = null;
        Assert.Same(_device.PushNotifications, Device.PushNotifications.Provider);
    }

    [Fact]
    public void RequestPermission_AsksForNotifications()
    {
        List<PermissionType> asked = [];
        _device.Permissions.RequestHandler = p =>
        {
            asked.Add(p);
            return Task.FromResult(PermissionStatus.Granted);
        };

        Assert.Equal(PermissionStatus.Granted, Run(Device.PushNotifications.RequestPermissionAsync()));
        Assert.Equal([PermissionType.Notifications], asked);
    }

    private sealed class FakeFcm : IPushNotificationProvider
    {
        public string Name => "FCM";

        public Task<string> RegisterAsync() => Task.FromResult("fcm-token");

        public Task UnregisterAsync() => Task.CompletedTask;
    }
}
