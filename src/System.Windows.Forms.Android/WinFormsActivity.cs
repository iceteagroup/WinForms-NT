// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using AActivity = Android.App.Activity;
using ABundle = Android.OS.Bundle;
using AConfigChanges = Android.Content.PM.ConfigChanges;
using AConfiguration = Android.Content.Res.Configuration;
using ASoftInput = Android.Views.SoftInput;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  An activity that runs a Windows Forms application with WinForms-NT: derive from it, mark the derived class with
///  <c>[Activity(MainLauncher = true, ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]</c> and
///  return the main form from <see cref="CreateMainForm"/>.
/// </summary>
/// <example>
///  <code>
///  [Activity(Label = "My App", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
///      ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]
///  public sealed class MainActivity : WinFormsActivity
///  {
///      protected override Form CreateMainForm() => new MainForm();
///  }
///  </code>
/// </example>
/// <remarks>
///  <para>
///  The forms fill the activity (no window frame); a dialog covers its owner; menus and dropdowns are drawn above.
///  The layout works in dp (Android density-independent pixels = 96-DPI WinForms pixels) and the forms are rendered
///  at the display density. Touch is turned into mouse, wheel and right-click input (see the remarks of
///  <see cref="AndroidPlatform"/>); the soft keyboard is shown while a text box has the focus, and the forms are
///  resized to stay above it.
///  </para>
///  <para>
///  WinForms-NT is per-process: the platform is created by the first activity; a later activity (after the previous
///  one was finished with the Back button) shows a new main form. Rotation, split screen and dark mode changes are
///  handled without restarting the activity (<see cref="HandledConfigurationChanges"/>). The Back button closes the
///  open menu or dropdown, else the top form (a dialog returns Cancel; closing the main form finishes the activity).
///  While the activity is paused the timers do not run.
///  </para>
///  <para>
///  Windows Forms runs on its own UI thread (<see cref="AndroidPlatform.UIThread"/>), not on the Android main thread,
///  so that modal loops (<see cref="Form.ShowDialog()"/>, <see cref="MessageBox"/>) work: <see cref="CreateMainForm"/>,
///  <see cref="OnInitializeApplication"/> and all the form code run there. Code called by Android on the main thread
///  (activity callbacks, Android listeners) reaches the forms with <see cref="Control.BeginInvoke(Delegate)"/>.
///  </para>
/// </remarks>
public abstract class WinFormsActivity : AActivity
{
    /// <summary>
    ///  The configuration changes the activity handles without being restarted: use it for
    ///  <c>[Activity(ConfigurationChanges = ...)]</c>.
    /// </summary>
    public const AConfigChanges HandledConfigurationChanges = AConfigChanges.Orientation | AConfigChanges.ScreenSize
        | AConfigChanges.SmallestScreenSize | AConfigChanges.ScreenLayout | AConfigChanges.KeyboardHidden
        | AConfigChanges.Keyboard | AConfigChanges.UiMode | AConfigChanges.Density | AConfigChanges.Navigation
        | AConfigChanges.Locale | AConfigChanges.LayoutDirection;

    private static AndroidPlatform? s_platform;
    private static Form? s_mainForm;
    private WinFormsView? _view;

    /// <summary>The platform, once the first activity was created.</summary>
    public static AndroidPlatform? Platform => s_platform;

    /// <summary>The main form, once created.</summary>
    public static Form? MainForm => s_mainForm is { IsDisposed: false } ? s_mainForm : null;

    /// <summary>The view that shows the forms.</summary>
    protected WinFormsView? View => _view;

    /// <summary>
    ///  Creates the main form, on the Windows Forms UI thread, once the view has its size (so the form starts at the
    ///  screen size).
    /// </summary>
    protected abstract Form CreateMainForm();

    /// <summary>
    ///  Called once per process on the Windows Forms UI thread, after the platform is installed and before the main
    ///  form is created: the place for
    ///  <see cref="System.Windows.Forms.Application.SetTheme(string)"/>, <see cref="System.Windows.Forms.Application.SetColorMode"/>, the culture...
    /// </summary>
    protected virtual void OnInitializeApplication()
    {
    }

    /// <inheritdoc/>
    protected override void OnCreate(ABundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // The windows shrink above the soft keyboard (see WinFormsView: full-screen themes are measured instead).
        Window?.SetSoftInputMode(ASoftInput.AdjustResize | ASoftInput.StateHidden);

        _view = new WinFormsView(this);
        SetContentView(_view);
        PreferHighestRefreshRate();

        if (s_platform is null)
        {
            s_platform = new AndroidPlatform(this, _view);
            System.Windows.Forms.Application.SetPlatform(s_platform);
            s_platform.Start(OnInitializeApplication);
        }
        else
        {
            s_platform.Attach(this, _view);
        }

        _view.SetBackgroundColor(s_platform.BackgroundColor);
        _view.SizeChanged += OnFirstSize;

        // Edge to edge: the view goes under the status bar; the windows are laid out in the safe area.
        if (EdgeToEdge && _view.Parent is global::Android.Views.View content && content.Parent is global::Android.Views.View root)
        {
            content.SetFitsSystemWindows(false);
            root.SetFitsSystemWindows(false);
        }

        s_platform.ApplySystemBars();
        HandleIntent(Intent, launch: savedInstanceState is null);
    }

    /// <summary>
    ///  Asks for the highest refresh rate of the display at the current resolution (90 or 120 Hz on most recent phones):
    ///  scrolling and flings then advance on every refresh. A preferred refresh rate, not a pinned display mode
    ///  (preferredDisplayModeId), so the system still picks the mode (Android's high refresh rate guidance); it may
    ///  still lower the rate (battery saver, the user's "motion smoothness" setting).
    /// </summary>
    private void PreferHighestRefreshRate()
    {
        try
        {
#pragma warning disable CA1422 // DefaultDisplay: obsolete on API 30+, where Activity.Display is used
            global::Android.Views.Display? display = OperatingSystem.IsAndroidVersionAtLeast(30) ? Display : WindowManager?.DefaultDisplay;
#pragma warning restore CA1422
            if (display?.GetMode() is not { } current || display.GetSupportedModes() is not { } modes || Window is not { } window)
            {
                return;
            }

            global::Android.Views.Display.Mode best = current;
            foreach (global::Android.Views.Display.Mode mode in modes)
            {
                if (mode.PhysicalWidth == current.PhysicalWidth && mode.PhysicalHeight == current.PhysicalHeight
                    && mode.RefreshRate > best.RefreshRate)
                {
                    best = mode;
                }
            }

            global::Android.Views.WindowManagerLayoutParams attributes = window.Attributes!;
            attributes.PreferredRefreshRate = best.RefreshRate;
            window.Attributes = attributes;
            global::Android.Util.Log.Info("WinFormsNT.Frames", $"display {current.PhysicalWidth}x{current.PhysicalHeight} at {current.RefreshRate:0} Hz, preferred refresh rate {best.RefreshRate:0} Hz");
        }
        catch (Java.Lang.Exception)
        {
        }
    }

    /// <summary>
    ///  Whether the forms are laid out edge to edge: the activity draws behind the status bar (with
    ///  <see cref="System.Windows.Forms.Devices.Device.StatusBar"/>'s color) and the display cutout, and the forms fill
    ///  the safe area (<see cref="Screen.WorkingArea"/>). <see langword="true"/> by default.
    /// </summary>
    public virtual bool EdgeToEdge => true;

    /// <summary>
    ///  Deep links (<c>ACTION_VIEW</c> with a URI: declare an intent filter on the activity, see docs/MOBILE-NATIVE.md)
    ///  and taps on notifications: reported to <see cref="System.Windows.Forms.Devices.Device.AppLinks"/>,
    ///  <see cref="System.Windows.Forms.Devices.Device.LocalNotification"/> and (FCM notifications)
    ///  <see cref="System.Windows.Forms.Devices.Device.PushNotifications"/>.
    /// </summary>
    private static void HandleIntent(global::Android.Content.Intent? intent, bool launch)
    {
        if (intent is null)
        {
            return;
        }

        if (AndroidNotifications.From(intent) is { } notification)
        {
            // Once: a recreated activity gets the same intent again.
            intent.RemoveExtra(AndroidNotifications.ExtraId);
            PlatformDeviceEvents.RaiseNotificationResponded(notification.Id, notification.Title, notification.Body, notification.Data);
        }

        if (AndroidPushNotifications.FromIntent(intent) is { } push)
        {
            // A push notification shown by FCM while the app was in the background (once, as above).
            intent.RemoveExtra(AndroidPushNotifications.MessageIdExtra);
            PlatformDeviceEvents.RaisePushNotificationTapped(push, launch);
        }

        if (intent.GetStringExtra(AndroidAppShortcuts.ExtraId) is { Length: > 0 } shortcut)
        {
            // A shortcut of the home screen (Device.AppShortcuts), once as above.
            intent.RemoveExtra(AndroidAppShortcuts.ExtraId);
            PlatformDeviceEvents.RaiseAppShortcutActivated(shortcut, launch);
        }

        if (intent.Action == global::Android.Content.Intent.ActionView && intent.DataString is { } data)
        {
            AndroidAppLinks.OnLink(data, launch);
            intent.SetData(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnNewIntent(global::Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        HandleIntent(intent, launch: false);
    }

    /// <inheritdoc/>
    protected override void OnActivityResult(int requestCode, [global::Android.Runtime.GeneratedEnum] global::Android.App.Result resultCode, global::Android.Content.Intent? data)
    {
        if (s_platform?.DeviceFeatures.OnActivityResult(requestCode, resultCode, data) != true)
        {
            base.OnActivityResult(requestCode, resultCode, data);
        }
    }

    /// <inheritdoc/>
    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [global::Android.Runtime.GeneratedEnum] global::Android.Content.PM.Permission[] grantResults)
    {
        if (s_platform?.DeviceFeatures.OnRequestPermissionsResult(requestCode) != true)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        }
    }

    /// <inheritdoc/>
    protected override void OnDestroy()
    {
        if (IsFinishing && s_platform is { } platform && platform.Activity == this)
        {
            platform.DeviceFeatures.CancelPending();
        }

        base.OnDestroy();
    }

    private void OnFirstSize()
    {
        if (_view is null || s_platform is not { } platform || _view.Width == 0)
        {
            return;
        }

        _view.SizeChanged -= OnFirstSize;

        // On the UI thread, once the platform knows the screen size.
        platform.Post(() =>
        {
            if (MainForm is not null)
            {
                return;
            }

            Form form = CreateMainForm();
            s_mainForm = form;
            form.FormClosed += (s, e) =>
            {
                if (s_mainForm == form)
                {
                    s_mainForm = null;
                    platform.RunOnMainThread(() =>
                    {
                        if (!platform.Activity.IsFinishing)
                        {
                            platform.Activity.Finish();
                        }
                    });
                }
            };
            form.Show();
        });
    }

    /// <inheritdoc/>
    protected override void OnPause()
    {
        s_platform?.OnPause();
        base.OnPause();
    }

    /// <inheritdoc/>
    protected override void OnResume()
    {
        base.OnResume();
        s_platform?.OnResume();
    }

    /// <inheritdoc/>
    public override void OnConfigurationChanged(AConfiguration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        s_platform?.OnConfigurationChanged(newConfig);
    }

    /// <summary>Picture in picture started or ended (MediaPlayerView.PictureInPicture): the view follows.</summary>
    public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, AConfiguration? newConfig)
    {
        base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);
        s_platform?.PictureInPictureMode.OnModeChanged(isInPictureInPictureMode);
    }

#pragma warning disable CS0672 // OnBackPressed is obsolete on API 33+ (predictive back); WinForms-NT supports API 24+.
    /// <summary>The Back button: closes the open popup, else the top form (see <see cref="WinFormsActivity"/>).</summary>
    public override void OnBackPressed()
    {
        if (s_platform?.OnBack() != true)
        {
            base.OnBackPressed();
        }
    }
#pragma warning restore CS0672
}
