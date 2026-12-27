// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The application delegate of a Windows Forms application on iOS and iPadOS with WinForms-NT: derive from it, mark
///  the derived class with <c>[Register("AppDelegate")]</c>, return the main form from <see cref="CreateMainForm"/>
///  and start it from <c>Main</c> with <c>UIApplication.Main(args, null, typeof(AppDelegate))</c>.
/// </summary>
/// <example>
///  <code>
///  [Register("AppDelegate")]
///  public sealed class AppDelegate : WinFormsApplicationDelegate
///  {
///      protected override Form CreateMainForm() => new MainForm();
///
///      static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
///  }
///  </code>
/// </example>
/// <remarks>
///  <para>
///  The forms fill the screen (no window frame) and are laid out in the safe area; a dialog covers its owner; menus and
///  dropdowns are drawn above. The layout works in points (= 96-DPI WinForms pixels) and the forms are rendered at the
///  screen scale. Touch is turned into mouse, wheel and right-click input (see <see cref="IOSPlatform"/>); the
///  keyboard is shown while a text box has the focus, and the forms are resized to stay above it.
///  </para>
///  <para>
///  Windows Forms runs on the main thread, in a message loop that runs the main run loop (see
///  <see cref="IOSPlatform"/>): <see cref="OnInitializeApplication"/>, <see cref="CreateMainForm"/> and all the form code
///  run there, and modal loops (<see cref="Form.ShowDialog()"/>, <see cref="MessageBox"/>) work. The application has
///  one window, in one scene (the package adds the scene manifest to Info.plist, see <see cref="WinFormsSceneDelegate"/>;
///  without one, the UIApplicationDelegate life cycle). Rotation, split view and dark mode
///  changes need no restart; timers stop in the background. The left edge swipe closes the open popup, else the top
///  dialog (with Cancel). Closing the main form shows a new one (iOS applications do not quit).
///  </para>
/// </remarks>
public abstract class WinFormsApplicationDelegate : UIApplicationDelegate
{
    private static readonly System.Diagnostics.Stopwatch s_created = System.Diagnostics.Stopwatch.StartNew();
    private static IOSPlatform? s_platform;
    private static Form? s_mainForm;

    /// <summary>The time since the application delegate type was first used (the start of the managed launch).</summary>
    internal static TimeSpan SinceCreated => s_created.Elapsed;

    /// <summary>The platform, once the application finished launching.</summary>
    public static IOSPlatform? Platform => s_platform;

    /// <summary>The main form, once created.</summary>
    public static Form? MainForm => s_mainForm is { IsDisposed: false } ? s_mainForm : null;

    /// <inheritdoc/>
    public override UIWindow? Window { get; set; }

    /// <summary>The root view controller.</summary>
    protected WinFormsViewController? ViewController { get; private set; }

    /// <summary>Creates the main form, on the main thread, once the view has its size (so the form starts at the screen size).</summary>
    protected abstract Form CreateMainForm();

    /// <summary>
    ///  Called once on the UI thread, after the platform is installed and before the main form is created: the place for
    ///  <see cref="System.Windows.Forms.Application.SetTheme(string)"/>, <see cref="System.Windows.Forms.Application.SetColorMode"/>, the culture...
    /// </summary>
    protected virtual void OnInitializeApplication()
    {
    }

    /// <summary>Called once the main form is shown (for example to drive the application in a test).</summary>
    protected virtual void OnMainFormShown(Form form)
    {
    }

    /// <inheritdoc/>
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        ViewController = new WinFormsViewController();
        bool scenes = WinFormsSceneDelegate.IsEnabled;
        if (!scenes)
        {
            Window = new UIWindow(UIScreen.MainScreen.Bounds) { RootViewController = ViewController };
            Window.MakeKeyAndVisible();
        }

        IOSPlatform platform = new(ViewController);
        s_platform = platform;
        System.Windows.Forms.Application.SetPlatform(platform);
        platform.DeviceFeatures.OnLaunching(launchOptions);

        // The message loop starts from a run loop timer (not a dispatch block), after this method returned: with scenes,
        // once the window is in its scene, or without it when iOS launches the application in the background (a push).
        NSTimer.CreateScheduledTimer(scenes ? 1 : 0, false, _ => Start());
        return true;
    }

    private static bool s_started;

    private void Start()
    {
        if (!s_started && s_platform is { } platform)
        {
            s_started = true;
            platform.Run(OnInitializeApplication, ShowMainForm);
        }
    }

    /// <summary>The scene connected: the window with the forms, in it (again, when iOS had released the scene).</summary>
    internal UIWindow ShowInScene(UIWindowScene scene)
    {
        if (Window is { } previous)
        {
            previous.RootViewController = null;
        }

        UIWindow window = new(scene) { RootViewController = ViewController };
        Window = window;
        window.MakeKeyAndVisible();
        NSTimer.CreateScheduledTimer(0, false, _ => Start());
        return window;
    }

    /// <summary>The scene of the application's window (the scene life cycle): <see cref="WinFormsSceneDelegate"/>.</summary>
    public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession, UISceneConnectionOptions options)
    {
        UISceneConfiguration configuration = connectingSceneSession.Configuration;
        if (configuration.DelegateClass is not null)
        {
            return configuration; // the application's own scene manifest names a scene delegate
        }

        return new UISceneConfiguration("Default", connectingSceneSession.Role) { DelegateType = typeof(WinFormsSceneDelegate) };
    }

    private void ShowMainForm()
    {
        if (MainForm is not null || s_platform is not { } platform)
        {
            return;
        }

        Form form;
        try
        {
            form = CreateMainForm();
        }
        catch (Exception ex)
        {
            IOSPlatform.Log(ex.ToString());
            return;
        }

        s_mainForm = form;
        form.FormClosed += (s, e) =>
        {
            if (s_mainForm == form)
            {
                s_mainForm = null;
                platform.Post(ShowMainForm);
            }
        };
        form.Show();
        OnMainFormShown(form);
    }

    /// <summary>
    ///  The user picked a shortcut of the application on the home screen (<see cref="Devices.Device.AppShortcuts"/>), also
    ///  when it starts the application. An application that overrides it calls the base method.
    /// </summary>
    public override void PerformActionForShortcutItem(UIApplication application, UIApplicationShortcutItem shortcutItem, UIOperationHandler completionHandler)
    {
        PlatformDeviceEvents.RaiseAppShortcutActivated(shortcutItem.Type, launched: MainForm is null);
        completionHandler(true);
    }

    /// <summary>A custom URL scheme link (declared in Info.plist, <c>CFBundleURLTypes</c>): <see cref="Devices.Device.AppLinks"/>.</summary>
    public override bool OpenUrl(UIApplication app, NSUrl url, NSDictionary options)
    {
        IOSAppLinks.OnLink(url.AbsoluteString, launch: false);
        return true;
    }

    /// <summary>
    ///  APNs gave the device token (<see cref="Devices.Device.PushNotifications"/>). An application that overrides it
    ///  calls the base method.
    /// </summary>
    public override void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken)
        => IOSPushNotifications.OnRegistered(deviceToken);

    /// <summary>The registration with APNs failed (<see cref="Devices.Device.PushNotifications"/>). Overrides call the base method.</summary>
    public override void FailedToRegisterForRemoteNotifications(UIApplication application, NSError error)
        => IOSPushNotifications.OnRegistrationFailed(error);

    /// <summary>
    ///  A remote notification for the app: data-only pushes (<c>content-available</c>, with <c>remote-notification</c>
    ///  in <c>UIBackgroundModes</c>) raise <see cref="Devices.DevicePushNotifications.MessageReceived"/>. Overrides call
    ///  the base method (which calls <paramref name="completionHandler"/>).
    /// </summary>
    public override void DidReceiveRemoteNotification(UIApplication application, NSDictionary userInfo, Action<UIBackgroundFetchResult> completionHandler)
        => IOSPushNotifications.OnRemoteNotification(application, userInfo, completionHandler);

    /// <inheritdoc/>
    public override void OnActivated(UIApplication application) => s_platform?.OnResume();

    /// <inheritdoc/>
    public override void OnResignActivation(UIApplication application)
    {
    }

    /// <inheritdoc/>
    public override void WillEnterForeground(UIApplication application)
    {
    }

    /// <inheritdoc/>
    public override void DidEnterBackground(UIApplication application) => s_platform?.OnPause();

    /// <inheritdoc/>
    public override void ReceiveMemoryWarning(UIApplication application) => s_platform?.OnMemoryWarning();
}
