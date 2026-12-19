// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Devices;

namespace GalleryMobile;

/// <summary>
///  The native features of the device (System.Windows.Forms.Devices.Device): pickers, share sheet, camera, file
///  dialogs, date pickers, permissions, location, notifications, storage, keyboards, status bar and deep links; contacts,
///  biometrics, barcodes, e-mail, SMS, dialer, maps, vibration and haptics.
///  Every result is written to the log at the bottom (and to logcat, tag "GalleryDevice", or to the console on iOS).
/// </summary>
internal sealed class DevicePage : Form
{
    private static readonly Color[] s_statusColors = [Color.Empty, Color.FromArgb(0, 120, 215), Color.FromArgb(16, 124, 16), Color.FromArgb(32, 32, 32)];

    private readonly TextBox _log = new();
    private readonly PictureBox _picture = new();
    private readonly PictureBox _code = new() { Size = new Size(110, 110), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(4), BackColor = Color.White };
    private readonly FlowLayoutPanel _flow = new();
    private int _statusColor;
    private string? _lastFile;

    public DevicePage()
    {
        Text = "Device features";
        FormBorderStyle = FormBorderStyle.None;

        Font headerFont = new(Font.FontFamily, 12f, FontStyle.Bold);
        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        Button back = new() { Text = "‹ Back", Dock = DockStyle.Left, Width = 80, FlatStyle = FlatStyle.Flat, ForeColor = Color.White };
        back.FlatAppearance.BorderSize = 0;
        back.Click += (s, e) => Close();
        Label title = new() { Text = $"Device (Valid = {Device.Valid})", Dock = DockStyle.Fill, ForeColor = Color.White, Font = headerFont, TextAlign = ContentAlignment.MiddleLeft };
        header.Controls.Add(title);
        header.Controls.Add(back);

        _flow.Dock = DockStyle.Fill;
        _flow.AutoScroll = true;
        _flow.Padding = new Padding(6);

        _log.Dock = DockStyle.Bottom;
        _log.Height = 110;
        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Font = new Font(FontFamily.GenericMonospace, 8.5f);

        _picture.Size = new Size(380, 150);
        _picture.SizeMode = PictureBoxSizeMode.Zoom;
        _picture.BorderStyle = BorderStyle.FixedSingle;
        _picture.BackColor = Color.FromArgb(240, 240, 240);
        _picture.Margin = new Padding(4);

        Section("Sheets and pickers");
        Add("Share text", async () => Log($"Share text: {await Device.Sharing.ShareTextAsync("WinForms-NT", $"Hello from WinForms-NT on {Application.Platform.Name}!")}"));
        Add("Share image", async () =>
        {
            string path = _lastFile ?? CreateSampleImage();
            Log($"Share {Path.GetFileName(path)}: {await Device.Sharing.ShareFileAsync("Share image", path)}");
        });
        Add("Pick photo", async () => Show("Pick photo", await Device.Media.PickPhotoAsync()));
        Add("Pick 3 photos", async () =>
        {
            IReadOnlyList<FileResult> files = await Device.Media.PickMultipleAsync(photos: true, videos: false, maximumCount: 3);
            Log($"Pick multiple: {files.Count} file(s) {string.Join(", ", files.Select(f => f.FileName))}");
            if (files.Count > 0)
            {
                Show("First", files[0]);
            }
        });
        Add("Take photo", async () =>
        {
            Log($"Camera: CaptureSupported = {Device.Media.CaptureSupported}");
            if (!Device.Media.CaptureSupported)
            {
                return;
            }

            Show("Take photo", await Device.Media.CapturePhotoAsync());
        });
        Add("Open file...", () =>
        {
            using OpenFileDialog dialog = new() { Filter = "Text and images|*.txt;*.png;*.jpg|All files|*.*", FilterIndex = 2 };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _lastFile = dialog.FileName;
                Log($"Open: {Path.GetFileName(dialog.FileName)}, {new FileInfo(dialog.FileName).Length} bytes\n  {dialog.ContentUris.FirstOrDefault()}");
            }
            else
            {
                Log("Open: cancelled");
            }
        });
        Add("Save file...", () =>
        {
            using SaveFileDialog dialog = new() { FileName = "winformsnt-note", DefaultExt = "txt", Filter = "Text|*.txt" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                File.WriteAllText(dialog.FileName, $"Saved by WinForms-NT at {DateTime.Now}\n");
                Log($"Save: {Path.GetFileName(dialog.FileName)}\n  {dialog.ContentUris.FirstOrDefault()}");
            }
            else
            {
                Log("Save: cancelled");
            }
        });
        Add("Pick folder...", () =>
        {
            using FolderBrowserDialog dialog = new() { Description = "Choose a folder" };
            Log(dialog.ShowDialog(this) == DialogResult.OK ? $"Folder: {dialog.SelectedPath}\n  {dialog.SelectedUri}" : "Folder: cancelled");
        });

        DateTimePicker date = new() { Width = 185, Margin = new Padding(4, 8, 4, 4), MinDate = DateTime.Today.AddYears(-1), MaxDate = DateTime.Today.AddYears(1) };
        DateTimePicker time = new() { Width = 120, Margin = new Padding(4, 8, 4, 4), Format = DateTimePickerFormat.Time };
        date.ValueChanged += (s, e) => Log($"Date: {date.Value:d}");
        date.CloseUp += (s, e) => Log("Date: CloseUp");
        time.ValueChanged += (s, e) => Log($"Time: {time.Value:t}");
        _flow.Controls.Add(date);
        _flow.Controls.Add(time);
        _flow.SetFlowBreak(time, true);
        _flow.Controls.Add(_picture);
        _flow.SetFlowBreak(_picture, true);

        Section("Permissions and location");
        Add("Camera permission", async () =>
        {
            Log($"Camera: {Device.Permissions.Check(PermissionType.Camera)}, rationale {Device.Permissions.ShouldShowRationale(PermissionType.Camera)}");
            Log($"Camera request: {await Device.Permissions.RequestAsync(PermissionType.Camera)}");
        });
        Add("App settings", () => Log($"Settings: {Device.Permissions.OpenAppSettings()}"));
        Add("Location", async () =>
        {
            Log("Location: locating...");
            Location? location = await Device.Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(20)));
            Log(location is null ? "Location: none (denied, disabled or timeout)" : $"Location: {location.Latitude:F5}, {location.Longitude:F5} ±{location.Accuracy:F0} m{(location.IsFromMockProvider ? " (mock)" : "")}");
        });
        Add("Listen location", async () =>
        {
            if (Device.Geolocation.IsListening)
            {
                Device.Geolocation.StopListening();
                Log("Location: stopped listening");
                return;
            }

            Log($"Location: listening {await Device.Geolocation.StartListeningForegroundAsync(new GeolocationRequest(GeolocationAccuracy.High))}");
        });
        Device.Geolocation.LocationChanged += OnLocationChanged;

        Section("Notifications");
        Add("Notify now", () => Log($"Notification #{Device.LocalNotification.Show("WinForms-NT", "A notification from the Device page.", data: "now")}"));
        Add("Notify in 10 s", () => Log($"Scheduled #{Device.LocalNotification.Schedule("WinForms-NT", "Scheduled 10 seconds ago.", DateTime.Now.AddSeconds(10), data: "later")}"));
        Add("Balloon tip", () =>
        {
            NotifyIcon icon = new() { Visible = true, Text = "Gallery" };
            icon.BalloonTipClicked += (s, e) => Log("NotifyIcon: BalloonTipClicked");
            icon.ShowBalloonTip(3000, "NotifyIcon", "ShowBalloonTip posts a notification.", ToolTipIcon.Info);
            Log("NotifyIcon: balloon tip shown");
        });
        Device.LocalNotification.Responded += OnNotificationResponded;

        Section("Storage");
        Add("Secure storage", () =>
        {
            string secret = Guid.NewGuid().ToString("N")[..12];
            Device.SecureStorage.Set("token", secret);
            string? back = Device.SecureStorage.Get("token");
            Log($"SecureStorage: set {secret}, got {back}, equal {secret == back}");
        });
        Add("Preferences", () =>
        {
            int count = Device.Preferences.Get("launches", 0) + 1;
            Device.Preferences.Set("launches", count);
            Device.Preferences.Set("lastVisit", DateTime.Now);
            Log($"Preferences: count {count}, contains {Device.Preferences.ContainsKey("launches")}");
        });
        Add("Folders", () => Log($"AppData {Device.FileSystem.AppDataDirectory}\nCache {Device.FileSystem.CacheDirectory}\nUserAppDataPath {Application.UserAppDataPath}"));

        Section("Keyboards (tap a box)");
        AddInput("Number", new TextBox { KeyboardType = SoftKeyboardType.Number, ReturnKey = SoftKeyboardReturnKey.Next });
        NumericUpDown amount = new() { Width = 120, DecimalPlaces = 2, Minimum = -1000, Maximum = 1000, Margin = new Padding(4) };
        AddInput("Decimal (NumericUpDown)", amount);
        AddInput("Phone (mask)", new MaskedTextBox("(999) 000-0000") { ReturnKey = SoftKeyboardReturnKey.Next });
        AddInput("E-mail", new TextBox { KeyboardType = SoftKeyboardType.Email, AutofillHint = AutofillHint.Email, ReturnKey = SoftKeyboardReturnKey.Next });
        AddInput("URL", new TextBox { KeyboardType = SoftKeyboardType.Url, ReturnKey = SoftKeyboardReturnKey.Go });
        AddInput("Password", new TextBox { UseSystemPasswordChar = true, AutofillHint = AutofillHint.Password, ReturnKey = SoftKeyboardReturnKey.Done });
        TextBox search = new() { KeyboardType = SoftKeyboardType.Search, ReturnKey = SoftKeyboardReturnKey.Search };
        search.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Log($"Search: {search.Text}");
            }
        };
        AddInput("Search", search);
        AddInput("Sentences", new TextBox { AutoCapitalize = SoftKeyboardCapitalization.Sentences, AutoCorrect = true, ReturnKey = SoftKeyboardReturnKey.Send });

        Section("Contacts, biometrics, barcodes");
        Add("Pick contact", async () =>
        {
            Contact? contact = await Device.Contacts.PickContactAsync();
            if (contact is null)
            {
                Log("Contact: cancelled");
                return;
            }

            Log($"Contact: {contact.DisplayName} (given {contact.GivenName}, family {contact.FamilyName})\n  phones {string.Join(", ", contact.Phones.Select(p => $"{p.PhoneNumber} [{p.Label}]"))}\n  e-mails {string.Join(", ", contact.Emails)}; photo {(contact.PhotoPath is null ? "none" : Path.GetFileName(contact.PhotoPath))}");
            if (contact.PhotoPath is not null)
            {
                Show("Contact photo", new FileResult(contact.PhotoPath));
            }
        });
        Add("Biometrics", async () =>
        {
            Log($"Biometrics: supported {Device.Authentication.IsSupported}, kind {Device.Authentication.Kind}, availability {Device.Authentication.Availability}");
            BiometricResult result = await Device.Authentication.AuthenticateAsync("Unlock the Device page", "WinForms-NT");
            Log($"Biometrics: {result}");
        });
        Add("Scan barcode", async () =>
        {
            Log($"Scanner: supported {Device.BarcodeScanner.IsSupported}, needs a decoder {Device.BarcodeScanner.NeedsDecoder}, decoder {Device.BarcodeScanner.Decoder?.GetType().Name ?? "none"}");
            if (!Device.BarcodeScanner.IsSupported)
            {
                return;
            }

            BarcodeResult? result = await Device.BarcodeScanner.ScanAsync(BarcodeFormat.All, "Scan a QR code or a barcode");
            Log(result is null ? "Scan: cancelled" : $"Scan: {result.Format} \"{result.Text}\"");
        });
        Add("Decode QR image", async () =>
        {
            string path = Path.Combine(Device.FileSystem.CacheDirectory, "winformsnt-qr.png");
            GalleryBarcodes.CreateQrPng("WinForms-NT " + DateTime.Now.ToString("HH:mm:ss"), path);
            using (FileStream stream = File.OpenRead(path))
            {
                Image? old = _code.Image;
                _code.Image = Image.FromStream(stream);
                old?.Dispose();
            }

            IReadOnlyList<BarcodeResult> codes = await Device.BarcodeScanner.DecodeImageAsync(path, BarcodeFormat.QrCode);
            Log($"Decode: {codes.Count} code(s) {string.Join(", ", codes.Select(c => $"{c.Format} \"{c.Text}\""))}");
        });
        _flow.Controls.Add(_code);

        Section("E-mail, SMS, phone, maps");
        Add("Send e-mail", async () =>
        {
            EmailMessage message = new("Hello from WinForms-NT", $"Sent from the Device page on {Application.Platform.Name}.", "someone@example.com")
            {
                Cc = ["copy@example.com"],
                Attachments = { new EmailAttachment(_lastFile ?? CreateSampleImage()) },
            };
            Log($"E-mail: compose supported {Device.Email.IsComposeSupported}");
            Log($"E-mail: {await Device.Email.ComposeAsync(message)}");
        });
        Add("Send SMS", async () =>
        {
            Log($"SMS: supported {Device.Sms.IsSupported}, compose {Device.Sms.IsComposeSupported}");
            Log($"SMS: {await Device.Sms.ComposeAsync("Hello from WinForms-NT!", "+1 555 0100")}");
        });
        Add("Phone dialer", async () =>
        {
            Log($"Dialer: supported {Device.PhoneDialer.IsSupported}");
            Log($"Dialer: {await Device.PhoneDialer.OpenAsync("+1 (555) 010-0123")}");
        });
        Add("Map: Colosseum", async () => Log($"Map: {await Device.Map.OpenAsync(41.8902, 12.4922, new MapLaunchOptions { Name = "Colosseum" })}"));
        Add("Map: walk to Duomo", async () => Log($"Map directions: {await Device.Map.OpenAsync("Piazza del Duomo, Milano", new MapLaunchOptions { Name = "Duomo", NavigationMode = NavigationMode.Walking })}"));

        Section("Vibration and haptics");
        Add("Vibrate", () =>
        {
            Log($"Vibration: supported {Device.Vibration.IsSupported}");
            if (Device.Vibration.IsSupported)
            {
                Device.Vibration.Vibrate(400);
                Log("Vibration: 400 ms");
            }
        });
        Add("Haptic click", () => Haptic(HapticFeedbackType.Click));
        Add("Haptic success", () => Haptic(HapticFeedbackType.Success));

        Section("Status bar, links");
        Add("Status bar color", () =>
        {
            _statusColor = (_statusColor + 1) % s_statusColors.Length;
            Device.StatusBar.BackColor = s_statusColors[_statusColor];
            Log($"StatusBar: {Device.StatusBar.BackColor.Name}, icons {Device.StatusBar.TextColor}; working area {Screen.PrimaryScreen!.WorkingArea}");
        });
        Add("Hide/show bar", () =>
        {
            Device.StatusBar.Visible = !Device.StatusBar.Visible;
            Log($"StatusBar: visible {Device.StatusBar.Visible}");
        });
        Add("Deep link info", () => Log($"LaunchUri {Device.AppLinks.LaunchUri?.ToString() ?? "(none)"}; last {Device.AppLinks.LastUri?.ToString() ?? "(none)"}"));
        Add("Open map (geo:)", async () =>
        {
            string url = "geo:41.8902,12.4922?q=Colosseum";
            Log($"Launcher: CanOpen {await Device.Launcher.CanOpenAsync(url)}, Open {await Device.Launcher.OpenAsync(url)}");
        });
        Device.AppLinks.LinkReceived += OnLinkReceived;

        // Android has no barcode reader of its own: the gallery plugs in ZXing.Net (iOS reads codes with the system).
        Device.BarcodeScanner.Decoder ??= GalleryBarcodes.Decoder;

        Controls.Add(_flow);
        Controls.Add(_log);
        Controls.Add(header);

        Log($"Platform {Application.Platform.Name}; Media {Device.Media.IsSupported}, Geolocation {Device.Geolocation.IsSupported}, SecureStorage {Device.SecureStorage.IsSupported}");
        Log($"Contacts {Device.Contacts.IsSupported}, biometrics {Device.Authentication.Kind}/{Device.Authentication.Availability}, scanner {Device.BarcodeScanner.IsSupported}, e-mail {Device.Email.IsComposeSupported}, SMS {Device.Sms.IsComposeSupported}, dialer {Device.PhoneDialer.IsSupported}, vibration {Device.Vibration.IsSupported}, haptics {Device.HapticFeedback.IsSupported}");
        if (Device.AppLinks.LaunchUri is { } launch)
        {
            Log($"Launched with {launch}");
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Device.Geolocation.LocationChanged -= OnLocationChanged;
        Device.Geolocation.StopListening();
        Device.LocalNotification.Responded -= OnNotificationResponded;
        Device.AppLinks.LinkReceived -= OnLinkReceived;
        base.OnFormClosed(e);
    }

    private void Haptic(HapticFeedbackType type)
    {
        Log($"Haptics: supported {Device.HapticFeedback.IsSupported}");
        if (Device.HapticFeedback.IsSupported)
        {
            Device.HapticFeedback.Perform(type);
            Log($"Haptics: {type}");
        }
    }

    private void OnLocationChanged(object? sender, GeolocationLocationChangedEventArgs e)
        => Log($"LocationChanged: {e.Location.Latitude:F5}, {e.Location.Longitude:F5}");

    private void OnNotificationResponded(object? sender, LocalNotificationEventArgs e)
        => Log($"Notification tapped: #{e.Id} \"{e.Title}\" data={e.Data}");

    private void OnLinkReceived(object? sender, AppLinkReceivedEventArgs e)
    {
        Log($"LinkReceived: {e.Uri}");

        // winformsnt://gallery/device?run=Button%20text clicks a button of the page (for scripted runs: adb shell am start -d ...).
        const string Run = "run=";
        int start = e.Uri.Query.IndexOf(Run, StringComparison.Ordinal);
        if (start >= 0)
        {
            string text = Uri.UnescapeDataString(e.Uri.Query[(start + Run.Length)..].Split('&')[0]);
            if (_flow.Controls.OfType<Button>().FirstOrDefault(b => b.Text == text) is { } button)
            {
                _flow.ScrollControlIntoView(button);
                BeginInvoke(button.PerformClick);
            }
        }
    }

    private void Section(string text)
    {
        if (_flow.Controls.Count > 0)
        {
            _flow.SetFlowBreak(_flow.Controls[_flow.Controls.Count - 1], true);
        }

        Label label = new() { Text = text, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(4, 10, 4, 2) };
        _flow.Controls.Add(label);
        _flow.SetFlowBreak(label, true);
    }

    private void Add(string text, Action action)
    {
        Button button = new() { Text = text, Width = 185, Height = 34, Margin = new Padding(4) };
        button.Click += (s, e) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log($"{text}: {ex.GetType().Name}: {ex.Message}");
            }
        };
        _flow.Controls.Add(button);
    }

    private void Add(string text, Func<System.Threading.Tasks.Task> action)
        => Add(text, (Action)(async () =>
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Log($"{text}: {ex.GetType().Name}: {ex.Message}");
            }
        }));

    private void AddInput(string label, Control input)
    {
        Label caption = new() { Text = label, Width = 150, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4) };
        if (input.Width < 150 || input is TextBoxBase)
        {
            input.Width = 210;
        }

        input.Margin = new Padding(4);
        _flow.Controls.Add(caption);
        _flow.Controls.Add(input);
        _flow.SetFlowBreak(input, true);
    }

    private void Show(string what, FileResult? file)
    {
        if (file is null)
        {
            Log($"{what}: cancelled");
            return;
        }

        _lastFile = file.FullPath;
        Log($"{what}: {file.FileName} ({file.ContentType}, {file.Length} bytes)");
        try
        {
            using Stream stream = file.OpenRead();
            Image image = Image.FromStream(stream);
            Image? old = _picture.Image;
            _picture.Image = image;
            old?.Dispose();
        }
        catch (Exception ex)
        {
            Log($"{what}: cannot show the image ({ex.Message})");
        }
    }

    private static string CreateSampleImage()
    {
        string path = Path.Combine(Device.FileSystem.CacheDirectory, "winformsnt-sample.png");
        using Bitmap bitmap = new(320, 200);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(0, 120, 215));
            using Font font = new(FontFamily.GenericSansSerif, 20f, FontStyle.Bold);
            g.DrawString("WinForms-NT", font, Brushes.White, 40, 80);
        }

        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    private void Log(string text)
    {
        string line = $"{DateTime.Now:HH:mm:ss} {text}";
#if ANDROID
        global::Android.Util.Log.Info("GalleryDevice", line);
#else
        Console.WriteLine($"GalleryDevice: {line}");
#endif
        _log.AppendText((_log.TextLength > 0 ? Environment.NewLine : string.Empty) + line.Replace("\n", Environment.NewLine));
    }
}
