// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Devices;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of the Device page: drives the native features through the page's buttons (results in its log) and
///  the Device API, takes a screenshot of each system sheet and dismisses it. The CI script grants the location
///  permission and sets the simulated location before the launch, and runs the simulator commands the run asks for
///  (open a deep link, move the location, switch to dark mode).
/// </summary>
internal static class DeviceSmoke
{
    internal static async Task RunAsync(Form page)
    {
        FlowLayoutPanel flow = Smoke.All(page).OfType<FlowLayoutPanel>().First();
        TextBox log = Smoke.All(page).OfType<TextBox>().First(t => t.ReadOnly && t.Multiline);
        Smoke.Log($"Device.Valid {Device.Valid}; Media {Device.Media.IsSupported}, CaptureSupported {Device.Media.CaptureSupported}, Geolocation {Device.Geolocation.IsSupported}");
        Smoke.Check(Device.Valid, "Device.Valid is false");

        async Task Click(string text)
        {
            Button button = Smoke.Find<Button>(page, text);
            flow.ScrollControlIntoView(button);
            await Smoke.Delay(200);
            button.PerformClick();
        }

        // Storage: Keychain, NSUserDefaults, the sandbox folders.
        Device.Preferences.Set("smoke", 42);
        Smoke.Check(Device.Preferences.Get("smoke", 0) == 42 && Device.Preferences.ContainsKey("smoke"), "Preferences round trip");
        Device.Preferences.Remove("smoke");
        Smoke.Check(!Device.Preferences.ContainsKey("smoke"), "Preferences.Remove");
        try
        {
            string secret = Guid.NewGuid().ToString("N");
            Device.SecureStorage.Set("smoke-token", secret);
            string? back = Device.SecureStorage.Get("smoke-token");
            Smoke.Log($"SecureStorage: {(back == secret ? "round trip OK" : $"read back \"{back}\"")}");
            Smoke.Check(back == secret, "SecureStorage round trip (Keychain)");
            Device.SecureStorage.Remove("smoke-token");
        }
        catch (Exception ex)
        {
            Smoke.Fail($"SecureStorage: {ex.Message}");
        }

        Smoke.Log($"AppData {Device.FileSystem.AppDataDirectory}; Cache {Device.FileSystem.CacheDirectory}; UserAppDataPath {Application.UserAppDataPath}");
        Smoke.Check(Directory.Exists(Device.FileSystem.AppDataDirectory), "AppDataDirectory does not exist");
        Clipboard.SetText("WinForms-NT clipboard");
        Smoke.Check(Clipboard.GetText() == "WinForms-NT clipboard", "Clipboard text round trip (UIPasteboard)");
        await Click("Secure storage");
        await Click("Preferences");
        await Click("Folders");

        // Status bar: a colored strip under the bar (white text on blue), then hidden (the working area grows).
        Rectangle area = Screen.PrimaryScreen!.WorkingArea;
        Device.StatusBar.BackColor = Color.FromArgb(0, 120, 215);
        Smoke.Check(Device.StatusBar.TextColor == StatusBarTextColor.White, "white status bar text on blue");
        await Smoke.Shot("status-bar-blue");
        Device.StatusBar.Visible = false;
        await Smoke.Delay(600);
        Smoke.Log($"status bar hidden: working area {Screen.PrimaryScreen!.WorkingArea} (was {area})");
        await Smoke.Shot("status-bar-hidden");
        Device.StatusBar.Visible = true;
        Device.StatusBar.BackColor = Color.Empty;

        // Permissions and location (granted by `xcrun simctl privacy`, position set by `xcrun simctl location`).
        Smoke.Log($"Permissions: location {Device.Permissions.Check(PermissionType.LocationWhenInUse)}, camera {Device.Permissions.Check(PermissionType.Camera)}, photos {Device.Permissions.Check(PermissionType.Photos)}, notifications {Device.Permissions.Check(PermissionType.Notifications)}");
        Location? location = await Device.Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(15)));
        Smoke.Log(location is null ? "Location: none" : $"Location: {location.Latitude:F4}, {location.Longitude:F4} ±{location.Accuracy:F0} m, mock {location.IsFromMockProvider}");
        Smoke.Check(location is not null && Math.Abs(location.Latitude - 41.8902) < 0.01, "GetLocationAsync did not return the simulated location (41.8902, 12.4922)");
        Location? moved = null;
        void OnChanged(object? s, GeolocationLocationChangedEventArgs e) => moved = e.Location;
        Device.Geolocation.LocationChanged += OnChanged;
        bool listening = await Device.Geolocation.StartListeningForegroundAsync(new GeolocationRequest(GeolocationAccuracy.High));
        if (await Smoke.SimulatorCommand("move", "location 45.4642,9.1900"))
        {
            await Smoke.WaitFor(() => moved is not null && Math.Abs(moved.Latitude - 45.4642) < 0.01, 10000);
            Smoke.Log($"LocationChanged: {moved?.Latitude:F4}, {moved?.Longitude:F4} (listening {listening})");
            Smoke.Check(moved is not null && Math.Abs(moved.Latitude - 45.4642) < 0.01, "LocationChanged did not report the new simulated location");
        }

        Device.Geolocation.LocationChanged -= OnChanged;
        Device.Geolocation.StopListening();
        await Click("Location");
        await Smoke.WaitFor(() => log.Text.Contains("Location: 4", StringComparison.Ordinal), 15000);
        await Smoke.Shot("location");

        // Deep link: the app opens its own URL scheme (Info.plist CFBundleURLTypes) with the launcher; iOS delivers it to
        // application:openURL:options:. (`xcrun simctl openurl` works too, but iOS asks "Open in ...?" first.)
        Uri? link = null;
        void OnLink(object? s, AppLinkReceivedEventArgs e) => link = e.Uri;
        Device.AppLinks.LinkReceived += OnLink;
        bool opened = await Device.Launcher.OpenAsync("winformsnt://gallery/device?from=smoke");
        await Smoke.WaitFor(() => link is not null, 10000);
        Smoke.Log($"Launcher.OpenAsync {opened}; LinkReceived: {link}");
        Smoke.Check(link?.Query == "?from=smoke", "the deep link did not reach Device.AppLinks.LinkReceived");
        Device.AppLinks.LinkReceived -= OnLink;
        Smoke.Log($"Launcher: CanOpen https {await Device.Launcher.CanOpenAsync("https://github.com/dotnet/winforms")}, maps {await Device.Launcher.CanOpenAsync("maps://?q=Colosseum")}");

        // System sheets: share, photo picker, document pickers (open, save, folder). Each is shot and cancelled.
        Smoke.After(0, () => Smoke.ShootAndDismissSheet("share-sheet"));
        bool shared = await Device.Sharing.ShareTextAsync("WinForms-NT", "Hello from WinForms-NT on iOS!");
        Smoke.Check(!shared, "the cancelled share sheet reported success");
        Smoke.After(0, () => Smoke.ShootAndDismissSheet("photo-picker"));
        FileResult? photo = await Device.Media.PickPhotoAsync();
        Smoke.Check(photo is null, "the cancelled photo picker returned a file");

        Smoke.After(300, () => Smoke.ShootAndDismissSheet("open-file-dialog"));
        using (OpenFileDialog open = new() { Filter = "Images|*.png;*.jpg|All files|*.*" })
        {
            Smoke.Check(open.ShowDialog(page) == DialogResult.Cancel, "the cancelled OpenFileDialog did not return Cancel");
        }

        Smoke.After(300, () => Smoke.ShootAndDismissSheet("save-file-dialog"));
        using (SaveFileDialog save = new() { FileName = "winformsnt-note", DefaultExt = "txt", Filter = "Text|*.txt" })
        {
            Smoke.Check(save.ShowDialog(page) == DialogResult.Cancel, "the cancelled SaveFileDialog did not return Cancel");
        }

        Smoke.After(300, () => Smoke.ShootAndDismissSheet("folder-dialog"));
        using (FolderBrowserDialog folder = new())
        {
            Smoke.Check(folder.ShowDialog(page) == DialogResult.Cancel, "the cancelled FolderBrowserDialog did not return Cancel");
        }

        // DateTimePicker: a tap on the drop-down button opens UIDatePicker in a sheet (date, then a time-only picker).
        foreach (DateTimePicker picker in Smoke.All(page).OfType<DateTimePicker>().Take(2))
        {
            flow.ScrollControlIntoView(picker);
            await Smoke.Delay(300);
            Point button = picker.PointToScreen(new Point(picker.Width - 10, picker.Height / 2));
            Smoke.Platform.SimulateTap(button);
            await Smoke.ShootAndDismissSheet(picker.Format == DateTimePickerFormat.Time ? "time-picker" : "date-picker");
        }

        // Keyboards: the traits of PlatformTextInputOptions (number pad, e-mail, password; return keys).
        foreach ((string name, Func<TextBox, bool> match) in new (string, Func<TextBox, bool>)[]
        {
            ("number", t => t.KeyboardType == SoftKeyboardType.Number),
            ("email", t => t.KeyboardType == SoftKeyboardType.Email),
            ("password", t => t.UseSystemPasswordChar),
        })
        {
            TextBox box = Smoke.All(page).OfType<TextBox>().First(match);
            flow.ScrollControlIntoView(box);
            await Smoke.Delay(300);
            await Smoke.Tap(box);
            bool keyboard = await Smoke.WaitFor(() => Smoke.Platform.IsKeyboardRequested, 3000);
            Smoke.Check(box.Focused && keyboard, $"{name}: a tap did not focus the box and open the keyboard");
            await Smoke.Delay(800);
            await Smoke.SystemShot($"keyboard-{name}");
        }

        Smoke.Find<Button>(page, "Share text").Focus();
        await Smoke.WaitFor(() => !Smoke.Platform.IsKeyboardRequested, 3000);

        // Dark mode: `xcrun simctl ui appearance dark` (the page follows SystemColorMode.System).
        if (await Smoke.SimulatorCommand("dark", "appearance dark"))
        {
            await Smoke.Delay(1500);
            await Smoke.Shot("dark-mode");
            await Smoke.SimulatorCommand("light", "appearance light");
            await Smoke.Delay(1000);
        }

        // The second batch: contacts, biometrics, barcodes, e-mail, SMS, dialer, maps, vibration, haptics.
        await CommunicationSmoke.RunAsync(page, flow, log);

        // Notifications last: the first one shows the authorization prompt, which stays on screen.
        int id = Device.LocalNotification.Show("WinForms-NT", "A notification from the smoke run.", data: "smoke");
        Smoke.Log($"Notification #{id}, permission {Device.Permissions.Check(PermissionType.Notifications)}");
        await Smoke.Delay(2500);
        await Smoke.SystemShot("notification-prompt");
    }
}
